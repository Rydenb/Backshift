using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Backshift.Core;

internal static class Tests
{
    private static readonly DateTime T0 = new DateTime(2026, 1, 1, 20, 0, 0, DateTimeKind.Utc);

    private static int Main()
    {
        int failed = 0;
        MethodInfo[] tests = typeof(Tests).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly);
        foreach (MethodInfo test in tests)
        {
            try
            {
                test.Invoke(null, null);
                Console.WriteLine("ok    " + test.Name);
            }
            catch (TargetInvocationException ex)
            {
                failed++;
                Console.WriteLine("FAIL  " + test.Name + ": " + ex.InnerException.Message);
            }
        }
        Console.WriteLine(tests.Length - failed + " of " + tests.Length + " passed");
        return failed == 0 ? 0 : 1;
    }

    // ---- Links ----

    public static void Links_become_roblox_links()
    {
        Same("roblox://placeId=1537690962", RobloxLink.From("1537690962"));
        Same("roblox://placeId=1537690962", RobloxLink.From(" https://www.roblox.com/games/1537690962/Bee-Swarm-Simulator "));
        Same("roblox://placeId=1537690962", RobloxLink.From("https://www.roblox.com/id/games/1537690962/Bee-Swarm-Simulator"));
        Same("roblox://placeId=1537690962", RobloxLink.From("roblox.com/games/1537690962"));
        Same("roblox://placeId=5", RobloxLink.From("roblox://placeId=5"));
    }

    public static void Private_server_code_is_kept()
    {
        Same("roblox://placeId=1537690962&linkCode=0123_ab-Z",
            RobloxLink.From("https://www.roblox.com/games/1537690962/Bee-Swarm-Simulator?privateServerLinkCode=0123_ab-Z"));
    }

    public static void Other_text_is_not_a_roblox_link()
    {
        Same(null, RobloxLink.From(@"C:\Macros\START.bat"));
        Same(null, RobloxLink.From("https://example.com/roblox.com/games/1"));
        Same(null, RobloxLink.From(""));
        Same(null, RobloxLink.From(null));
    }

    public static void Bee_swarm_is_recognized()
    {
        Same(true, RobloxLink.IsBeeSwarm("roblox://placeId=1537690962&linkCode=1"));
        Same(false, RobloxLink.IsBeeSwarm("roblox://placeId=15376909620"));
    }

    // ---- Settings and messages ----

    public static void New_settings_start_with_the_game()
    {
        var settings = new Settings();
        Same(1, settings.Programs.Count);
        Same(1920, settings.Width);
        Same(true, settings.KeepAwake);
    }

    public static void Settings_survive_saving()
    {
        var settings = new Settings { Sound = true, Width = 1280, Height = 720 };
        settings.Programs.Add(new ProgramEntry { Name = "Macro \"one\"", Target = @"C:\Macros\é\run.exe", KeepOpen = true, DelaySeconds = 20 });
        Settings back = Json.Read<Settings>(Json.Write(settings, true));
        Same(true, back.Sound);
        Same(1280, back.Width);
        Same(2, back.Programs.Count);
        Same("Macro \"one\"", back.Programs[1].Name);
        Same(@"C:\Macros\é\run.exe", back.Programs[1].Target);
        Same(settings.Programs[1].Id, back.Programs[1].Id);
        Same(20, back.Programs[1].DelaySeconds);
    }

    public static void Missing_and_odd_settings_get_defaults()
    {
        Settings settings = Json.Read<Settings>("{\"width\":5,\"height\":5,\"programs\":[null,{\"name\":\"x\"},{\"target\":\"a.exe\",\"delay\":-4}]}");
        Same(1920, settings.Width);
        Same(true, settings.KeepAwake);
        Same(1, settings.Programs.Count);
        Same("", settings.Programs[0].Watch);
        Same(0, settings.Programs[0].DelaySeconds);
        Same(true, settings.Programs[0].Id.Length > 0);
        Same(0, Json.Read<Settings>("{}").Programs.Count);
    }

    public static void Broken_json_reads_as_nothing()
    {
        Same(null, Json.Read<Settings>("{\"width\":"));
        Same(null, Json.Read<LinkMessage>("hello"));
        Same(null, Json.Read<LinkMessage>(""));
    }

    public static void Messages_stay_on_one_line()
    {
        var message = new LinkMessage
        {
            Type = LinkMessage.StatusReport,
            Status = new List<ProgramStatus> { new ProgramStatus { Id = "a", State = ProgramState.Failed, Note = "line one\r\nline two" } }
        };
        string line = Json.Write(message);
        Same(false, line.Contains("\n") || line.Contains("\r"));
        LinkMessage back = Json.Read<LinkMessage>(line);
        Same(ProgramState.Failed, back.Status[0].State);
        Same("line one\r\nline two", back.Status[0].Note);
    }

    // ---- Starting and reopening programs ----

    public static void Program_starts_at_its_time_and_runs()
    {
        var fake = new FakeStarter();
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe" }, fake);
        runner.StartAt(T0.AddSeconds(10));
        runner.Tick(T0.AddSeconds(9));
        Same(0, fake.Starts);
        Same(ProgramState.Waiting, runner.Status.State);
        runner.Tick(T0.AddSeconds(10));
        Same(1, fake.Starts);
        runner.Tick(T0.AddSeconds(11));
        Same(ProgramState.Running, runner.Status.State);
        Same(Say.ToUnix(T0.AddSeconds(10)), runner.Status.At);
    }

    public static void Closed_program_stays_closed_unless_asked_to_reopen()
    {
        var fake = new FakeStarter();
        ProgramRunner runner = Started(fake, keepOpen: false);
        fake.Last.IsRunning = false;
        runner.Tick(T0.AddMinutes(5));
        Same(ProgramState.Closed, runner.Status.State);
        runner.Tick(T0.AddMinutes(50));
        Same(1, fake.Starts);
    }

    public static void Program_is_reopened_after_a_few_seconds()
    {
        var fake = new FakeStarter();
        ProgramRunner runner = Started(fake, keepOpen: true);
        fake.Last.IsRunning = false;
        runner.Tick(T0.AddMinutes(10));
        Same(ProgramState.Waiting, runner.Status.State);
        runner.Tick(T0.AddMinutes(10).AddSeconds(2));
        Same(1, fake.Starts);
        runner.Tick(T0.AddMinutes(10).AddSeconds(3));
        Same(2, fake.Starts);
        Same(1, runner.Status.Reopened);
    }

    public static void Program_that_keeps_closing_is_given_up_on()
    {
        var fake = new FakeStarter { DiesAtOnce = true };
        ProgramRunner runner = Started(fake, keepOpen: true);
        for (int second = 2; second < 3600; second++) runner.Tick(T0.AddSeconds(second));
        Same(ProgramState.Failed, runner.Status.State);
        Same(6, fake.Starts);
    }

    public static void A_long_run_resets_the_count_of_early_closes()
    {
        var fake = new FakeStarter();
        ProgramRunner runner = Started(fake, keepOpen: true);
        DateTime now = T0;
        for (int i = 0; i < 20; i++)
        {
            now = now.AddMinutes(5);
            runner.Tick(now);
            fake.Last.IsRunning = false;
            now = now.AddSeconds(1);
            runner.Tick(now);
            now = now.AddSeconds(3);
            runner.Tick(now);
        }
        Same(21, fake.Starts);
        Same(20, runner.Status.Reopened);
    }

    public static void Slow_program_gets_time_to_appear()
    {
        var fake = new FakeStarter { AppearsLate = true };
        var runner = new ProgramRunner(new ProgramEntry { Target = "roblox://placeId=1" }, fake);
        runner.StartAt(T0);
        runner.Tick(T0);
        runner.Tick(T0.AddSeconds(60));
        Same(ProgramState.Starting, runner.Status.State);
        fake.Last.IsRunning = true;
        runner.Tick(T0.AddSeconds(70));
        Same(ProgramState.Running, runner.Status.State);
    }

    public static void Program_that_never_appears_says_so()
    {
        var fake = new FakeStarter { AppearsLate = true };
        var runner = new ProgramRunner(new ProgramEntry { Target = "roblox://placeId=1" }, fake);
        runner.StartAt(T0);
        runner.Tick(T0);
        runner.Tick(T0.AddSeconds(90));
        Same(ProgramState.Closed, runner.Status.State);
        Same("Never appeared", runner.Status.Note);
    }

    public static void Failure_to_start_is_reported_and_not_retried()
    {
        var fake = new FakeStarter { Problem = "The file isn't there" };
        ProgramRunner runner = Started(fake, keepOpen: true);
        Same(ProgramState.Failed, runner.Status.State);
        Same("The file isn't there", runner.Status.Note);
        runner.Tick(T0.AddHours(1));
        Same(1, fake.Starts);
    }

    public static void Closing_asks_first_and_then_forces()
    {
        var fake = new FakeStarter();
        ProgramRunner runner = Started(fake, keepOpen: true);
        FakeProgram program = fake.Last;
        runner.Close(T0.AddMinutes(1));
        Same(true, program.Asked);
        runner.Tick(T0.AddMinutes(1).AddSeconds(3));
        Same(false, program.Forced);
        runner.Tick(T0.AddMinutes(1).AddSeconds(4));
        Same(true, program.Forced);
        Same(ProgramState.Off, runner.Status.State);
        runner.Tick(T0.AddHours(1));
        Same(1, fake.Starts);
    }

    public static void Closing_cancels_a_pending_start()
    {
        var fake = new FakeStarter();
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe" }, fake);
        runner.StartAt(T0.AddSeconds(30));
        runner.Close(T0);
        runner.Tick(T0.AddMinutes(5));
        Same(0, fake.Starts);
        Same(ProgramState.Off, runner.Status.State);
    }

    public static void Program_without_a_process_counts_as_opened()
    {
        var fake = new FakeStarter { NoProcess = true };
        ProgramRunner runner = Started(fake, keepOpen: true);
        Same(ProgramState.Opened, runner.Status.State);
        runner.Tick(T0.AddHours(1));
        Same(1, fake.Starts);
    }

    // ---- Words ----

    public static void Times_read_naturally()
    {
        Same("0 s", Say.Duration(TimeSpan.FromSeconds(-5)));
        Same("45 s", Say.Duration(TimeSpan.FromSeconds(45)));
        Same("12 min", Say.Duration(TimeSpan.FromSeconds(12 * 60 + 30)));
        Same("1 h 5 min", Say.Duration(TimeSpan.FromMinutes(65)));
        Same("2 d 3 h", Say.Duration(TimeSpan.FromHours(51)));
        Same("26:03:09", Say.Counter(new TimeSpan(26, 3, 9)));
    }

    public static void Status_text_matches_the_state()
    {
        Same("Not started", Say.Status(null, T0));
        Same("Starts in 20 s", Say.Status(new ProgramStatus { State = ProgramState.Waiting, At = Say.ToUnix(T0) + 20 }, T0));
        Same("Starting", Say.Status(new ProgramStatus { State = ProgramState.Waiting, At = Say.ToUnix(T0) }, T0));
        Same("Closed, reopens in 3 s", Say.Status(new ProgramStatus { State = ProgramState.Waiting, Reopened = 1, At = Say.ToUnix(T0) + 3 }, T0));
        Same("Reopened once", Say.Reopened(1));
        Same("Reopened 4 times", Say.Reopened(4));
    }

    // ---- Helpers ----

    private static ProgramRunner Started(FakeStarter fake, bool keepOpen)
    {
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", KeepOpen = keepOpen }, fake);
        runner.StartAt(T0);
        runner.Tick(T0);
        runner.Tick(T0.AddSeconds(1));
        return runner;
    }

    private static void Same<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception("expected <" + expected + "> but got <" + actual + ">");
    }

    private sealed class FakeStarter : IProgramStarter
    {
        public bool DiesAtOnce, AppearsLate, NoProcess;
        public string Problem;
        public int Starts;
        public FakeProgram Last;

        public IStartedProgram Start(ProgramEntry entry)
        {
            Starts++;
            if (Problem != null) throw new InvalidOperationException(Problem);
            Last = new FakeProgram { CanFollow = !NoProcess, IsRunning = !DiesAtOnce && !AppearsLate, DiesSoon = DiesAtOnce };
            return Last;
        }
    }

    private sealed class FakeProgram : IStartedProgram
    {
        private int _looks;
        private bool _running;
        public bool Asked, Forced, DiesSoon;
        public bool CanFollow { get; set; }

        // One that dies at once is still seen running a single time.
        public bool IsRunning
        {
            get => DiesSoon ? _looks++ == 0 : _running;
            set => _running = value;
        }

        public void AskToClose() => Asked = true;
        public void ForceClose() { Forced = true; _running = false; }
    }
}
