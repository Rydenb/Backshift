using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Backshift.Core;
using Microsoft.Win32;

namespace Backshift.Windows
{
    /// <summary>Shows a second desktop inside a panel.</summary>
    internal interface IDesktopView : IDisposable
    {
        /// <summary>The second desktop is signed in and drawing.</summary>
        event Action SignedIn;

        /// <summary>The picture is gone. The text says why, or is null when it was a normal sign-out.</summary>
        event Action<string> Lost;

        void Open(Settings settings);
        void Disconnect();

        /// <summary>
        /// While false, the person's mouse and keys don't reach the second desktop. Otherwise just
        /// moving the mouse across the picture would move the macro's mouse too.
        /// </summary>
        bool TakesInput { get; set; }
        bool HasFocus { get; }

        /// <summary>Connected, or busy connecting.</summary>
        bool IsConnected { get; }

        /// <summary>Connected, and not busy with it anymore.</summary>
        bool IsUp { get; }
    }

    // ---- What the app needs from Windows' Remote Desktop control (mstscax.dll) ----

    /// <summary>https://learn.microsoft.com/windows/win32/termserv/imsrdpextendedsettings</summary>
    [ComImport, Guid("302D8188-0052-4807-806A-362B628F9AC5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMsRdpExtendedSettings
    {
        // The order matters: these are positions in a table, not names.
        void put_Property([MarshalAs(UnmanagedType.BStr)] string name, [In, MarshalAs(UnmanagedType.Struct)] ref object value);

        [return: MarshalAs(UnmanagedType.Struct)]
        object get_Property([MarshalAs(UnmanagedType.BStr)] string name);
    }

    /// <summary>
    /// The events used here. https://learn.microsoft.com/windows/win32/termserv/imstscaxevents-interface
    /// </summary>
    [ComImport, Guid("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    public interface IMsTscAxEvents
    {
        [DispId(2)] void OnConnected();
        [DispId(3)] void OnLoginComplete();
        [DispId(4)] void OnDisconnected(int reason);
        [DispId(10)] void OnFatalError(int code);
        [DispId(22)] void OnLogonError(int code);
    }

    /// <summary>The control itself. AxHost is how WinForms holds an ActiveX control.</summary>
    internal sealed class RemoteDesktopControl : AxHost
    {
        // MsRdpClient10NotSafeForScripting first, version 8 for older builds of Windows 10.
        private static readonly string[] ClassIds = { "A0C63C30-F08D-4AB4-907C-34905D770C7D", "A3BC03A0-041D-42E3-AD22-882B7865C9C5" };

        private ConnectionPointCookie _connection;

        public RemoteDesktopControl() : base(FindClassId()) { }

        public event Action SignedIn;
        public event Action<int> Disconnected;

        private static string FindClassId()
        {
            foreach (string id in ClassIds)
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(@"CLSID\{" + id + "}"))
                {
                    if (key != null) return id;
                }
            }
            throw new InvalidOperationException("Windows' Remote Desktop control is missing on this PC.");
        }

        protected override void CreateSink() =>
            _connection = new ConnectionPointCookie(GetOcx(), new Sink(this), typeof(IMsTscAxEvents));

        protected override void DetachSink()
        {
            _connection?.Disconnect();
            _connection = null;
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        public sealed class Sink : IMsTscAxEvents
        {
            private readonly RemoteDesktopControl _owner;

            internal Sink(RemoteDesktopControl owner) => _owner = owner;

            public void OnConnected() => Log.Write("Connected to the second desktop");

            public void OnLoginComplete()
            {
                Log.Write("Signed in to the second desktop");
                _owner.SignedIn?.Invoke();
            }

            public void OnDisconnected(int reason) => _owner.Disconnected?.Invoke(reason);
            public void OnFatalError(int code) => Log.Write("Remote Desktop control: fatal error " + code);
            public void OnLogonError(int code) => Log.Write("Remote Desktop control: sign-in event " + code);
        }
    }

    internal sealed class RemoteDesktopView : IDesktopView
    {
        private const string ClientKey = @"Software\Microsoft\Terminal Server Client";
        private const string MinimizedValue = "RemoteDesktop_SuppressWhenMinimized";

        private readonly Control _host;
        private RemoteDesktopControl _control;
        private bool _takesInput;

        public RemoteDesktopView(Control host) => _host = host;

        public event Action SignedIn;
        public event Action<string> Lost;

        public bool TakesInput
        {
            get => _takesInput;
            set
            {
                _takesInput = value;
                if (_control == null) return;
                // A disabled window still draws, but Windows sends its mouse and key input to the parent.
                _control.Enabled = value;
                if (value) _control.Focus();
            }
        }

        public bool HasFocus
        {
            get
            {
                if (_control == null || !_control.IsHandleCreated) return false;
                IntPtr focus = Native.GetFocus();
                return focus != IntPtr.Zero && (focus == _control.Handle || Native.IsChild(_control.Handle, focus));
            }
        }

        public bool IsConnected => HasConnection(_control);
        public bool IsUp => ConnectionOf(_control) == 1;

        private static bool HasConnection(RemoteDesktopControl control) => ConnectionOf(control) != 0;

        /// <summary>0 is not connected, 1 connected, 2 connecting.</summary>
        private static int ConnectionOf(RemoteDesktopControl control)
        {
            object client = control?.GetOcx();
            return client == null ? 0 : Convert.ToInt32(Get(client, "Connected"));
        }

        public void Open(Settings settings)
        {
            Drop();
            KeepDrawingWhenMinimized(true);

            // A fresh control each time: several settings can't change once it has been connected.
            _control = new RemoteDesktopControl { Dock = DockStyle.Fill };
            _control.SignedIn += () => SignedIn?.Invoke();
            _control.Disconnected += OnDisconnected;
            _control.BeginInit();
            _host.Controls.Add(_control);
            _control.EndInit();
            _control.CreateControl();

            object client = _control.GetOcx();
            Set(client, "Server", "localhost");
            Set(client, "DesktopWidth", settings.Width);
            Set(client, "DesktopHeight", settings.Height);
            TrySet(client, "ColorDepth", 32);

            object advanced = Get(client, "AdvancedSettings9");
            // Windows refuses to connect to a child session without this one.
            Set(advanced, "EnableCredSspSupport", true);
            TrySet(advanced, "SmartSizing", true);
            TrySet(advanced, "GrabFocusOnConnect", false);
            TrySet(advanced, "EnableAutoReconnect", true);
            TrySet(advanced, "MaxReconnectAttempts", 20);
            TrySet(advanced, "AudioRedirectionMode", settings.Sound ? 0u : 2u);
            // Share nothing between the desktops. A macro that uses the clipboard would overwrite yours.
            foreach (string shared in new[] { "RedirectClipboard", "RedirectDrives", "RedirectPrinters", "RedirectPorts", "RedirectSmartCards" })
                TrySet(advanced, shared, false);

            // Keep Alt+Tab and the Windows key on the person's own desktop.
            TryDo("KeyboardHookMode", () => Set(Get(client, "SecuredSettings2"), "KeyboardHookMode", 0));

            var extended = (IMsRdpExtendedSettings)client;
            object yes = true;
            extended.put_Property("ConnectToChildSession", ref yes);
            // Without this, a macro that places its mouse pointer could move the person's pointer too.
            TryPut(extended, "IgnoreServerGeneratedMouseMoves", true);
            // Macros that look for pictures on the screen need 100% scaling, whatever this PC uses.
            TryPut(extended, "DesktopScaleFactor", 100u);
            TryPut(extended, "DeviceScaleFactor", 100u);

            // Stays enabled until the sign-in is over, in case Windows needs the person for that.
            Log.Write("Opening a " + settings.Width + " x " + settings.Height + " second desktop");
            client.GetType().InvokeMember("Connect", BindingFlags.InvokeMethod, null, client, null);
        }

        public void Disconnect() => Disconnect(_control);

        private static void Disconnect(RemoteDesktopControl control)
        {
            try
            {
                object client = control?.GetOcx();
                client?.GetType().InvokeMember("Disconnect", BindingFlags.InvokeMethod, null, client, null);
            }
            catch (Exception ex) when (IsComProblem(ex))
            {
                // It wasn't connected.
            }
        }

        public void Dispose() => Drop();

        /// <summary>
        /// Windows normally stops drawing a remote desktop while its window is minimized, which leaves
        /// a macro looking at a frozen screen. This tells it not to, for this Windows user.
        /// </summary>
        public static void KeepDrawingWhenMinimized(bool keep)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(ClientKey))
            {
                if (keep) key.SetValue(MinimizedValue, 2, RegistryValueKind.DWord);
                else key.DeleteValue(MinimizedValue, false);
            }
        }

        private void OnDisconnected(int reason)
        {
            string problem = Describe(reason);
            Log.Write("Disconnected: reason " + reason + (problem == null ? "" : ", " + problem));
            // The control is still in the middle of its own call here, so let that finish first.
            _host.BeginInvoke((Action)(() =>
            {
                Drop();
                Lost?.Invoke(problem);
            }));
        }

        private string Describe(int reason)
        {
            // 1 to 3 are plain disconnects: by this app, by the person, or because the session ended.
            if (reason >= 1 && reason <= 3) return null;
            try
            {
                object client = _control.GetOcx();
                object more = Get(client, "ExtendedDisconnectReason");
                var text = client.GetType().InvokeMember("GetErrorDescription", BindingFlags.InvokeMethod, null, client,
                    new object[] { (uint)reason, Convert.ToUInt32(more) }) as string;
                if (!string.IsNullOrWhiteSpace(text)) return text.Trim() + " (code " + reason + ")";
            }
            catch (Exception ex) when (IsComProblem(ex))
            {
                Log.Write("No description for reason " + reason + ": " + ex.Message);
            }
            return "Windows closed the connection (code " + reason + ").";
        }

        private void Drop()
        {
            if (_control == null) return;
            RemoteDesktopControl old = _control;
            _control = null;
            old.Disconnected -= OnDisconnected;
            if (!HasConnection(old))
            {
                Remove(old);
                return;
            }
            // Taking the control away in the middle of a connection can bring the app down with it.
            // Let it hang up first, out of sight.
            old.Disconnected += reason => _host.BeginInvoke((Action)(() => Remove(old)));
            old.Visible = false;
            Disconnect(old);
        }

        private void Remove(RemoteDesktopControl control)
        {
            _host.Controls.Remove(control);
            control.Dispose();
        }

        // The control's plain settings are reached by name, so one that an older or newer Windows
        // doesn't have can be skipped instead of breaking everything.
        private static object Get(object target, string name) =>
            target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);

        private static void Set(object target, string name, object value) =>
            target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new[] { value });

        private static void TrySet(object target, string name, object value) =>
            TryDo(name, () => Set(target, name, value));

        private static void TryPut(IMsRdpExtendedSettings settings, string name, object value) =>
            TryDo(name, () => settings.put_Property(name, ref value));

        private static void TryDo(string name, Action change)
        {
            try
            {
                change();
            }
            catch (Exception ex) when (IsComProblem(ex))
            {
                Log.Write("Setting " + name + " was skipped: " + (ex.InnerException ?? ex).Message);
            }
        }

        private static bool IsComProblem(Exception ex) =>
            ex is COMException || ex is TargetInvocationException || ex is ArgumentException ||
            ex is MissingMemberException || ex is InvalidCastException || ex is NotImplementedException;
    }

    /// <summary>
    /// Stands in for the second desktop with a drawing (--preview), for working on the window on a PC
    /// that can't open one. Programs then start on the normal desktop.
    /// </summary>
    internal sealed class PreviewView : IDesktopView
    {
        private readonly Control _host;
        private readonly List<Action> _undo = new List<Action>();
        private bool _takesInput;

        public PreviewView(Control host) => _host = host;

        public event Action SignedIn;
        public event Action<string> Lost;

        public bool TakesInput
        {
            get => _takesInput;
            set => _takesInput = value;
        }

        public bool HasFocus => _takesInput && Form.ActiveForm != null;
        public bool IsConnected => _undo.Count > 0;
        public bool IsUp => IsConnected;

        public void Open(Settings settings)
        {
            var picture = new Panel { Dock = DockStyle.Fill, Enabled = false };
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(picture, true, null);
            picture.Paint += Draw;
            picture.Resize += (s, e) => picture.Invalidate();
            _host.Controls.Add(picture);

            var timer = new Timer { Interval = 1200 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                SignedIn?.Invoke();
            };
            timer.Start();
            _undo.Add(() =>
            {
                timer.Dispose();
                _host.Controls.Remove(picture);
                picture.Dispose();
            });
        }

        public void Disconnect() => _host.BeginInvoke((Action)(() =>
        {
            Dispose();
            Lost?.Invoke(null);
        }));

        public void Dispose()
        {
            _undo.ForEach(undo => undo());
            _undo.Clear();
        }

        private static void Draw(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle area = ((Control)sender).ClientRectangle;
            float unit = area.Height / 100f;
            using (var wall = new SolidBrush(Color.FromArgb(0x5B, 0x7C, 0x8D))) g.FillRectangle(wall, area);
            using (var bar = new SolidBrush(Color.FromArgb(0x24, 0x32, 0x3A))) g.FillRectangle(bar, 0, area.Height - 5 * unit, area.Width, 5 * unit);
            DrawWindow(g, new RectangleF(area.Width * 0.05f, 8 * unit, area.Width * 0.62f, 76 * unit), unit, "The game", Color.FromArgb(0x8F, 0xB0, 0x9A));
            DrawWindow(g, new RectangleF(area.Width * 0.70f, 20 * unit, area.Width * 0.25f, 44 * unit), unit, "The macro", Color.FromArgb(0xE9, 0xED, 0xEE));
        }

        private static void DrawWindow(Graphics g, RectangleF r, float unit, string title, Color fill)
        {
            using (var body = new SolidBrush(fill)) g.FillRectangle(body, r);
            using (var bar = new SolidBrush(Color.FromArgb(0x33, 0x44, 0x4D))) g.FillRectangle(bar, r.X, r.Y, r.Width, 5 * unit);
            using (var font = new Font("Segoe UI", Math.Max(4f, 2.4f * unit), GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, title, font, Point.Round(new PointF(r.X + unit, r.Y + 0.9f * unit)), Color.White);
        }
    }
}
