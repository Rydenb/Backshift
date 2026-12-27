using System;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Backshift.Core;
using Microsoft.Win32.SafeHandles;

namespace Backshift.Windows
{
    /// <summary>One end of the connection between the two desktops: a JSON message per line.</summary>
    internal sealed class LinkEnd : IDisposable
    {
        private readonly PipeStream _pipe;
        private readonly StreamReader _reader;
        private readonly object _gate = new object();

        public LinkEnd(PipeStream pipe)
        {
            _pipe = pipe;
            _reader = new StreamReader(pipe, new UTF8Encoding(false));
        }

        /// <summary>Waits for the next message. Returns null once the other side is gone.</summary>
        public LinkMessage Receive()
        {
            try
            {
                string line = _reader.ReadLine();
                return line == null ? null : Json.Read<LinkMessage>(line);
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                return null;
            }
        }

        public bool Send(LinkMessage message) => SendLine(Json.Write(message));

        public bool SendLine(string json)
        {
            byte[] line = Encoding.UTF8.GetBytes(json + "\n");
            try
            {
                lock (_gate) _pipe.Write(line, 0, line.Length);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                return false;
            }
        }

        public void Dispose() => _pipe.Dispose();
    }

    internal static class Link
    {
        // Pipes are shared by all sessions on the PC, so the name includes who it belongs to.
        private static readonly string Owner = WindowsIdentity.GetCurrent().User.Value;
        private static readonly string Name = "Backshift-" + Owner;

        /// <summary>
        /// Opens the app's end. Only this Windows user and Windows itself may connect,
        /// and never from another computer.
        /// </summary>
        public static NamedPipeServerStream CreateServer()
        {
            string access = "D:P(A;;GA;;;" + Owner + ")(A;;GA;;;SY)";
            if (!Native.ConvertStringSecurityDescriptorToSecurityDescriptor(access, 1, out IntPtr descriptor, IntPtr.Zero))
                throw new Win32Exception();
            try
            {
                var security = new Native.SECURITY_ATTRIBUTES
                {
                    nLength = Marshal.SizeOf(typeof(Native.SECURITY_ATTRIBUTES)),
                    lpSecurityDescriptor = descriptor
                };
                SafePipeHandle handle = Native.CreateNamedPipe(@"\\.\pipe\" + Name,
                    Native.PIPE_ACCESS_DUPLEX | Native.FILE_FLAG_OVERLAPPED, Native.PIPE_REJECT_REMOTE_CLIENTS,
                    Native.PIPE_UNLIMITED_INSTANCES, 65536, 65536, 0, ref security);
                if (handle.IsInvalid) throw new Win32Exception();
                return new NamedPipeServerStream(PipeDirection.InOut, true, false, handle);
            }
            finally
            {
                Native.LocalFree(descriptor);
            }
        }

        /// <summary>Connects to the app if it's running. Its first message says which session it's in.</summary>
        public static LinkEnd Connect(int waitMilliseconds, out LinkMessage welcome)
        {
            welcome = null;
            var pipe = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                pipe.Connect(waitMilliseconds);
            }
            catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
            {
                pipe.Dispose();
                return null;
            }
            if (!IsOurs(pipe))
            {
                Log.Write("Something else uses Backshift's name for its link");
                pipe.Dispose();
                return null;
            }
            var end = new LinkEnd(pipe);
            welcome = end.Receive();
            if (welcome != null && welcome.Type == LinkMessage.Welcome) return end;
            end.Dispose();
            return null;
        }

        /// <summary>Any account on this PC could open a pipe with this name first and tell the helper what to start.</summary>
        private static bool IsOurs(NamedPipeClientStream pipe)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return true;
            try
            {
                var owner = (SecurityIdentifier)pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
                // An app that runs as administrator makes things that belong to all administrators.
                return owner.Value == Owner || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <summary>The app's side: waits for the helper in the second desktop and passes its messages to the window.</summary>
    internal sealed class LinkHost
    {
        private readonly SynchronizationContext _window;
        private readonly bool _preview;
        private readonly object _gate = new object();
        private LinkEnd _helper;

        public LinkHost(SynchronizationContext window, bool preview)
        {
            _window = window;
            _preview = preview;
        }

        public event Action<LinkMessage> Received;
        public event Action HelperArrived;
        public event Action HelperLeft;
        public event Action ShowRequested;

        public bool HasHelper
        {
            get { lock (_gate) return _helper != null; }
        }

        public void Listen() => new Thread(AcceptAll) { IsBackground = true, Name = "Link" }.Start();

        public void Send(LinkMessage message)
        {
            LinkEnd helper;
            lock (_gate) helper = _helper;
            helper?.Send(message);
        }

        private void AcceptAll()
        {
            while (true)
            {
                try
                {
                    NamedPipeServerStream pipe = Link.CreateServer();
                    pipe.WaitForConnection();
                    new Thread(() => Serve(pipe)) { IsBackground = true, Name = "Link client" }.Start();
                }
                catch (Exception ex) when (ex is IOException || ex is Win32Exception)
                {
                    Log.Write("Link trouble: " + ex.Message);
                    Thread.Sleep(1000);
                }
            }
        }

        private void Serve(PipeStream pipe)
        {
            using (var end = new LinkEnd(pipe))
            {
                end.Send(new LinkMessage { Type = LinkMessage.Welcome, Session = ChildSession.Current, Child = _preview ? 0 : ChildSession.Id ?? 0, Preview = _preview });
                LinkMessage first = end.Receive();
                if (first == null) return;
                if (first.Type == LinkMessage.ShowWindow)
                {
                    Post(() => ShowRequested?.Invoke());
                    return;
                }
                if (first.Type != LinkMessage.Hello) return;
                if (!_preview && first.Session == ChildSession.Current)
                {
                    Log.Write("Ignored a helper on this desktop");
                    return;
                }

                Log.Write("Helper connected from session " + first.Session);
                lock (_gate) _helper = end;
                Post(() => HelperArrived?.Invoke());

                LinkMessage message;
                while ((message = end.Receive()) != null)
                {
                    LinkMessage received = message;
                    Post(() => Received?.Invoke(received));
                }

                lock (_gate) if (_helper == end) _helper = null;
                Log.Write("Helper disconnected");
                Post(() => HelperLeft?.Invoke());
            }
        }

        private void Post(Action action) => _window.Post(_ => action(), null);
    }
}
