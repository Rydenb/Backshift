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

    public static void Share_links_open_the_private_server()
    {
        const string opens = "roblox://navigation/share_links?code=0123abcd&type=Server";
        Same(opens, RobloxLink.From("https://www.roblox.com/share?code=0123abcd&type=Server"));
        Same(opens, RobloxLink.From("https://www.roblox.com/share-links?type=Server&code=0123abcd"));
        Same(null, RobloxLink.From("https://www.roblox.com/share?code=0123abcd&type=Profile"));
        Same(null, RobloxLink.From("https://www.roblox.com/share?type=Server"));
        Same(null, RobloxLink.From("https://example.com/share?code=0123abcd&type=Server"));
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

    public static void Odd_values_do_no_harm()
    {
        Settings settings = Json.Read<Settings>("{\"afterStop\":9,\"startupExtras\":[null,\"\",\"Tool\"],\"startupExceptions\":[null]," +
            "\"schedule\":{\"on\":true,\"start\":5000,\"stop\":60},\"programs\":[{\"target\":\"a.bat\",\"watch\":\" macro.EXE \"}]}");
        Same(AfterStop.Nothing, settings.AfterStop);
        Same("Tool", string.Join(",", settings.StartupExtras));
        Same(0, settings.StartupExceptions.Count);
        Same(false, settings.Schedule.On);
        Same(23 * 60, settings.Schedule.Start);
        Same(7 * 60, settings.Schedule.Stop);
        Same("macro", settings.Programs[0].Watch);
        Same(AfterStop.ShutDown, Json.Read<Settings>("{\"afterStop\":2}").AfterStop);
    }

    public static void Setup_in_use_joins_the_presets_when_its_name_is_unknown()
    {
        Settings settings = Json.Read<Settings>("{\"preset\":\"Gone\",\"width\":1280,\"height\":720,\"programs\":[{\"target\":\"mine.exe\"}]," +
            "\"presets\":[{\"name\":\"Night\",\"width\":1920,\"height\":1080,\"programs\":[{\"target\":\"night.exe\"}]}]}");
        Same("Gone", settings.CurrentPreset);
        Same("mine.exe", settings.Programs[0].Target);
        settings.SwitchTo("Night");
        Same("night.exe", settings.Programs[0].Target);
        settings.SwitchTo("Gone");
        Same("mine.exe", settings.Programs[0].Target);
        Same(1280, settings.Width);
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

    // ---- Start keys and restarts ----

    public static void Start_key_is_pressed_once_after_its_wait()
    {
        var fake = new FakeStarter { AppearsLate = true };
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", StartKey = "F1", StartKeyDelaySeconds = 10 }, fake);
        runner.StartAt(T0);
        runner.Tick(T0);
        runner.Tick(T0.AddSeconds(30));
        Same(0, fake.Keys.Count);
        fake.Last.IsRunning = true;
        runner.Tick(T0.AddSeconds(31));
        runner.Tick(T0.AddSeconds(40));
        Same(0, fake.Keys.Count);
        for (int second = 41; second < 100; second++) runner.Tick(T0.AddSeconds(second));
        Same("F1", string.Join(",", fake.Keys));
    }

    public static void Start_key_is_pressed_again_after_a_reopen()
    {
        var fake = new FakeStarter();
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", StartKey = "F1", StartKeyDelaySeconds = 0, KeepOpen = true }, fake);
        runner.StartAt(T0);
        for (int second = 0; second < 5; second++) runner.Tick(T0.AddSeconds(second));
        fake.Last.IsRunning = false;
        for (int second = 200; second < 210; second++) runner.Tick(T0.AddSeconds(second));
        Same(2, fake.Starts);
        Same(2, fake.Keys.Count);
    }

    public static void Start_key_is_not_pressed_for_a_closed_program()
    {
        var fake = new FakeStarter();
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", StartKey = "F1" }, fake);
        runner.StartAt(T0);
        runner.Tick(T0);
        runner.Tick(T0.AddSeconds(1));
        runner.Close(T0.AddSeconds(2));
        for (int second = 3; second < 60; second++) runner.Tick(T0.AddSeconds(second));
        Same(ProgramState.Off, runner.Status.State);
        Same(0, fake.Keys.Count);
    }

    public static void Start_key_works_without_a_process_to_follow()
    {
        var fake = new FakeStarter { NoProcess = true };
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.lnk", StartKey = "F1", StartKeyDelaySeconds = 5 }, fake);
        runner.StartAt(T0);
        for (int second = 0; second < 20; second++) runner.Tick(T0.AddSeconds(second));
        Same(1, fake.Keys.Count);
    }

    public static void Key_names_have_codes()
    {
        Same((ushort)0x70, StartKey.CodeOf("F1"));
        Same((ushort)0x7B, StartKey.CodeOf("f12"));
        Same((ushort)0, StartKey.CodeOf("F13"));
        Same((ushort)0, StartKey.CodeOf(null));
        Same(true, StartKey.Names.All(n => StartKey.CodeOf(n) != 0));
        Same(false, StartKey.IsExtended(StartKey.CodeOf("F1")));
        Same(true, StartKey.IsExtended(StartKey.CodeOf("Home")));
    }

    public static void Macro_restarts_after_the_game_was_reopened()
    {
        FakeStarter gameStarter = new FakeStarter(), macroStarter = new FakeStarter();
        List<ProgramRunner> both = GameAndMacro(gameStarter, macroStarter);
        gameStarter.Last.IsRunning = false;
        for (int second = 300; second < 319; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        Same(1, gameStarter.Starts);
        FakeProgram oldMacro = macroStarter.Last;
        Same(false, oldMacro.Asked);
        for (int second = 319; second < 335; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        Same(2, gameStarter.Starts);
        Same(true, oldMacro.Asked);
        Same(1, macroStarter.Starts);
        for (int second = 335; second < 400; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        Same(2, macroStarter.Starts);
        Same(ProgramState.Running, both[1].Status.State);
        Same(2, gameStarter.Starts);
    }

    public static void A_game_the_macro_reopened_itself_is_left_alone()
    {
        FakeStarter gameStarter = new FakeStarter(), macroStarter = new FakeStarter();
        List<ProgramRunner> both = GameAndMacro(gameStarter, macroStarter);
        gameStarter.Last.IsRunning = false;
        for (int second = 300; second < 310; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        gameStarter.Last.IsRunning = true;
        for (int second = 310; second < 400; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        Same(1, gameStarter.Starts);
        Same(1, macroStarter.Starts);
        Same(0, both[0].Status.Reopened);
        Same(ProgramState.Running, both[0].Status.State);
    }

    public static void Stopping_cancels_a_restart()
    {
        FakeStarter gameStarter = new FakeStarter(), macroStarter = new FakeStarter();
        List<ProgramRunner> both = GameAndMacro(gameStarter, macroStarter);
        gameStarter.Last.IsRunning = false;
        int second = 300;
        for (; !both[1].IsClosing; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        foreach (ProgramRunner runner in both) runner.Close(T0.AddSeconds(second));
        for (int end = second + 200; second < end; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        Same(1, macroStarter.Starts);
        Same(ProgramState.Off, both[1].Status.State);
    }

    public static void Start_key_waits_for_the_window()
    {
        var fake = new FakeStarter { NoWindow = true };
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", StartKey = "F1", StartKeyDelaySeconds = 10 }, fake);
        runner.StartAt(T0);
        for (int second = 0; second < 30; second++) runner.Tick(T0.AddSeconds(second));
        fake.Last.HasWindow = true;
        for (int second = 30; second < 40; second++) runner.Tick(T0.AddSeconds(second));
        Same(0, fake.Keys.Count);
        runner.Tick(T0.AddSeconds(40));
        Same(1, fake.Keys.Count);

        // One that never shows a window still gets its key.
        fake = new FakeStarter { NoWindow = true };
        runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", StartKey = "F1", StartKeyDelaySeconds = 10 }, fake);
        runner.StartAt(T0);
        for (int second = 0; second < 70; second++) runner.Tick(T0.AddSeconds(second));
        Same(0, fake.Keys.Count);
        runner.Tick(T0.AddSeconds(70));
        Same(1, fake.Keys.Count);
    }

    // ---- Revolution Macro ----

    public static void Revolution_is_recognized()
    {
        foreach (string yes in new[] { @"C:\RevolutionMacro\RevolutionMacro.exe", @"D:\a\Revolution Macro (1).exe", "\"C:\\x\\revolutionmacro.exe\"" })
            Same(true, Revolution.IsIt(yes));
        foreach (string no in new[] { @"C:\RevolutionMacro\other.exe", @"C:\x\RevolutionUpdater-0.9d.exe", @"C:\x\START.bat", "roblox://placeId=1", "", null })
            Same(false, Revolution.IsIt(no));
        Same("RevolutionMacro", Revolution.ProcessName(@"C:\x\RevolutionMacro.exe"));
        Same(true, Revolution.IsBadPlace(@"C:\Users\me\downloads\RevolutionMacro.exe"));
        Same(true, Revolution.IsBadPlace(@"C:\Users\me\AppData\Local\Temp\x.zip\RevolutionMacro.exe"));
        Same(false, Revolution.IsBadPlace(@"C:\RevolutionMacro\RevolutionMacro.exe"));
    }

    public static void Revolution_problems_are_found_and_fixed()
    {
        var settings = new Settings { Width = 1280, Height = 720 };
        Same(0, Revolution.Problems(settings).Count);
        settings.Programs.Add(RevolutionEntry());
        Same(2, Revolution.Problems(settings).Count);
        Revolution.Fix(settings);
        Same(0, Revolution.Problems(settings).Count);
        Same(true, settings.Programs[0].IsOff);
        Same(false, settings.Programs[1].IsOff);
        Same(1080, settings.Height);

        settings.Width = 1366;
        settings.Height = 768;
        Same(0, Revolution.Problems(settings).Count);
        settings.Programs[0].IsOff = false;
        settings.Programs[1].IsOff = true;
        Same(0, Revolution.Problems(settings).Count);
    }

    public static void Revolution_that_updates_itself_is_not_opened_twice()
    {
        var fake = new FakeStarter();
        var runner = new ProgramRunner(RevolutionEntry(), fake);
        runner.StartAt(T0);
        for (int second = 0; second < 300; second++) runner.Tick(T0.AddSeconds(second));
        Same(1, fake.Keys.Count);
        fake.Last.IsRunning = false;
        for (int second = 300; second < 315; second++) runner.Tick(T0.AddSeconds(second));
        fake.Last.IsRunning = true;
        for (int second = 315; second < 400; second++) runner.Tick(T0.AddSeconds(second));
        Same(1, fake.Starts);
        // The new version waits for its key like the first one did.
        Same("F1,F1", string.Join(",", fake.Keys));
    }

    private static ProgramEntry RevolutionEntry()
    {
        var entry = new ProgramEntry { Name = Revolution.Name, Target = @"C:\RevolutionMacro\RevolutionMacro.exe" };
        Revolution.SetUp(entry);
        return entry;
    }

    // ---- Schedule ----

    public static void Shift_can_run_past_midnight()
    {
        // January 1, 2026 is a Thursday.
        var schedule = new Schedule { On = true, Start = 23 * 60, Stop = 7 * 60, Days = 1 << (int)DayOfWeek.Thursday };
        DateTime start = new DateTime(2026, 1, 1, 23, 0, 0);
        Same(null, schedule.ShiftAt(start.AddSeconds(-1)));
        Same(start, schedule.ShiftAt(start));
        Same(start, schedule.ShiftAt(start.AddHours(7.9)));
        Same(null, schedule.ShiftAt(start.AddHours(8)));
        Same(null, schedule.ShiftAt(start.AddDays(1)));
        Same(start.AddDays(7), schedule.NextStart(start));
        Same(start, schedule.NextStart(start.AddHours(-1)));
    }

    public static void Schedule_that_makes_no_sense_never_starts()
    {
        DateTime now = new DateTime(2026, 1, 1, 23, 30, 0);
        foreach (var schedule in new[] { new Schedule(), new Schedule { On = true, Days = 0 }, new Schedule { On = true, Start = 60, Stop = 60 } })
        {
            Same(null, schedule.ShiftAt(now));
            Same(null, schedule.NextStart(now));
        }
    }

    public static void Schedule_starts_and_stops_once()
    {
        var schedule = new Schedule { On = true };
        var keeper = new ShiftKeeper();
        DateTime evening = new DateTime(2026, 1, 1, 22, 0, 0);
        bool isOff = true;
        var orders = new List<string>();
        for (int minute = 0; minute < 24 * 60; minute++)
        {
            DateTime now = evening.AddMinutes(minute);
            Order order = keeper.Decide(now, schedule, isOff);
            if (order == Order.None) continue;
            isOff = order == Order.Stop;
            orders.Add(order + " " + now.ToString("HH:mm"));
        }
        Same("Start 23:00, Stop 07:00", string.Join(", ", orders));
    }

    public static void Stopped_shift_stays_stopped_and_failed_one_is_retried()
    {
        var schedule = new Schedule { On = true };
        DateTime start = new DateTime(2026, 1, 1, 23, 0, 0);

        var stopped = new ShiftKeeper();
        Same(Order.Start, stopped.Decide(start, schedule, true));
        stopped.Settle(start.AddMinutes(30), schedule);
        for (int minute = 30; minute < 24 * 60; minute++) Same(Order.None, stopped.Decide(start.AddMinutes(minute), schedule, true));
        Same(Order.Start, stopped.Decide(start.AddDays(1), schedule, true));

        var failing = new ShiftKeeper();
        int starts = 0;
        for (int minute = 0; minute < 8 * 60; minute++)
            if (failing.Decide(start.AddMinutes(minute), schedule, true) == Order.Start) starts++;
        Same(4, starts);
    }

    public static void Switching_the_schedule_off_leaves_things_running()
    {
        var schedule = new Schedule { On = true };
        var keeper = new ShiftKeeper();
        DateTime start = new DateTime(2026, 1, 1, 23, 0, 0);
        keeper.Decide(start, schedule, true);
        schedule.On = false;
        Same(Order.None, keeper.Decide(start.AddHours(1), schedule, false));
        Same(Order.None, keeper.Decide(start.AddHours(9), schedule, false));
    }

    public static void Repeated_hour_starts_and_stops_once()
    {
        // At 2:00 the clock goes back to 1:00, just after a shift from 23:00 to 1:30.
        var schedule = new Schedule { On = true, Stop = 90 };
        var keeper = new ShiftKeeper();
        DateTime midnight = new DateTime(2026, 11, 1);
        bool isOff = true;
        int starts = 0, stops = 0;
        for (int minute = -120; minute < 240; minute++)
        {
            Order order = keeper.Decide(midnight.AddMinutes(minute < 120 ? minute : minute - 60), schedule, isOff);
            if (order == Order.Start) starts++;
            if (order == Order.Stop) stops++;
            if (order != Order.None) isOff = order == Order.Stop;
        }
        Same(1, starts);
        Same(1, stops);
    }

    public static void Changing_the_hours_does_not_stop_a_run()
    {
        var schedule = new Schedule { On = true };
        var keeper = new ShiftKeeper();
        DateTime start = new DateTime(2026, 1, 1, 23, 0, 0);
        Same(Order.Start, keeper.Decide(start, schedule, true));
        schedule.Start = 12 * 60;
        schedule.Stop = 14 * 60;
        for (int minute = 1; minute < 12 * 60; minute++) Same(Order.None, keeper.Decide(start.AddMinutes(minute), schedule, false));

        // A new end still counts.
        schedule = new Schedule { On = true };
        keeper = new ShiftKeeper();
        keeper.Decide(start, schedule, true);
        schedule.Stop = 60;
        Same(Order.None, keeper.Decide(start.AddMinutes(119), schedule, false));
        Same(Order.Stop, keeper.Decide(start.AddMinutes(120), schedule, false));
    }

    public static void Stopping_just_before_a_shift_does_not_skip_it()
    {
        var schedule = new Schedule { On = true };
        var keeper = new ShiftKeeper();
        DateTime start = new DateTime(2026, 1, 1, 23, 0, 0);
        keeper.Settle(start.AddSeconds(-5), schedule);
        Same(Order.None, keeper.Decide(start.AddSeconds(1), schedule, false));
        Same(Order.Start, keeper.Decide(start.AddSeconds(5), schedule, true));
    }

    // ---- Presets, alerts and colors ----

    public static void Presets_keep_their_own_setup()
    {
        var settings = new Settings();
        settings.AddPreset("Night");
        Same("Everyday,Night", string.Join(",", settings.Presets.Select(p => p.Name)));
        Same("Night", settings.CurrentPreset);
        settings.Width = 1280;
        settings.Height = 720;
        settings.Programs.Add(new ProgramEntry { Name = "Macro", Target = "a.exe" });
        settings.SwitchTo("Everyday");
        Same(1920, settings.Width);
        Same(1, settings.Programs.Count);

        settings.SwitchTo("Night");
        settings.StorePreset();
        settings = Json.Read<Settings>(Json.Write(settings));
        Same("Night", settings.CurrentPreset);
        Same(2, settings.Programs.Count);
        // Edits after loading have to reach the preset, too.
        settings.Programs.Clear();
        settings.SwitchTo("Everyday");
        settings.SwitchTo("Night");
        Same(0, settings.Programs.Count);
        Same(1280, settings.Width);
    }

    public static void Renaming_and_removing_presets_updates_the_schedule()
    {
        var settings = new Settings();
        settings.AddPreset("Everyday");
        Same(2, settings.Presets.Select(p => p.Name).Distinct().Count());
        settings.Schedule.Preset = "Everyday";
        settings.RenamePreset("Night");
        Same("Night", settings.Schedule.Preset);
        settings.RemovePreset();
        Same("", settings.Schedule.Preset);
        Same("Before", settings.CurrentPreset);
        settings.RemovePreset();
        Same(1, settings.Presets.Count);
        Same(false, settings.SwitchTo("Night"));
    }

    public static void Settings_from_the_first_version_still_load()
    {
        Settings settings = Json.Read<Settings>("{\"width\":1280,\"height\":720,\"programs\":[{\"target\":\"a.exe\"}]}");
        Same(true, settings.Alerts);
        Same(true, settings.Updates);
        Same(true, settings.BlockStartup);
        Same(0, settings.StartupExceptions.Count);
        Same("XRiteColorAssistant", string.Join(",", settings.StartupExtras));
        Same(false, settings.Schedule.On);
        Same(0, settings.Presets.Count);
        Same(0, settings.StopAfterMinutes);
        Same("", settings.Programs[0].StartKey);
        Same(10, settings.Programs[0].StartKeyDelaySeconds);
        Same(false, settings.Programs[0].IsOff);
        Same(Schedule.EveryDay, Json.Read<Settings>("{\"schedule\":{\"on\":true}}").Schedule.Days);
    }

    // ---- Startup apps ----

    public static void Startup_commands_give_their_file()
    {
        Same(@"C:\A b\Update.exe", StartupApp.FileIn("\"C:\\A b\\Update.exe\" --processStart Discord.exe"));
        Same(@"C:\Program Files (x86)\Steam\steam.exe", StartupApp.FileIn(@"C:\Program Files (x86)\Steam\steam.exe -silent"));
        Same(@"%LOCALAPPDATA%\x.exe", StartupApp.FileIn(@"%LOCALAPPDATA%\x.exe"));
        Same("rundll32", StartupApp.FileIn("rundll32 a.dll,Start"));
        Same("", StartupApp.FileIn(null));
    }

    public static void Startup_apps_own_what_they_start()
    {
        string[] shared = { @"C:\Users\me\Downloads", @"C:\Program Files\" };
        var discord = new StartupApp { Path = @"C:\Users\me\AppData\Local\Discord\Update.exe" };
        Same(true, discord.Owns(@"c:\users\me\appdata\local\discord\app-1.0\Discord.exe", shared));
        Same(false, discord.Owns(@"C:\Users\me\AppData\Local\DiscordPTB\Discord.exe", shared));
        var loose = new StartupApp { Path = @"C:\Users\me\Downloads\tool.exe" };
        Same(true, loose.Owns(@"C:\Users\me\Downloads\TOOL.exe", shared));
        Same(false, loose.Owns(@"C:\Users\me\Downloads\RevolutionMacro.exe", shared));
        Same(false, new StartupApp { Path = @"C:\tool.exe" }.Owns(@"C:\Games\game.exe", shared));
        Same(false, new StartupApp { Path = @"C:\Program Files\tool.exe" }.Owns(@"C:\Program Files\Other\app.exe", shared));
        var script = new StartupApp { Path = @"C:\Program Files\AutoHotkey\v2\AutoHotkey64.exe" };
        Same(false, script.Owns(script.Path, shared));
        Same(false, new StartupApp().Owns(@"C:\Games\game.exe", shared));
    }

    public static void Store_apps_are_found_by_package()
    {
        var spotify = new StartupApp { Package = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0" };
        Same(true, spotify.Owns(@"C:\Program Files\WindowsApps\SpotifyAB.SpotifyMusic_1.2.3.0_x64__zpdnekdrzrea0\Spotify.exe", new string[0]));
        Same(false, spotify.Owns(@"C:\Program Files\WindowsApps\SpotifyAB.Other_1.2.3.0_x64__zpdnekdrzrea0\Spotify.exe", new string[0]));
    }

    public static void Others_in_the_second_desktop_can_be_picked()
    {
        var xrite = new StartupApp { Process = "XRiteColorAssistant" };
        Same(true, xrite.Owns(@"C:\Program Files (x86)\X-Rite Color Assistant\xritecolorassistant.EXE", new string[0]));
        Same(false, xrite.Owns(@"C:\Program Files (x86)\X-Rite Color Assistant\Other.exe", new string[0]));
        var programs = new[] { new ProgramEntry { Target = @"C:\Rev\RevolutionMacro.exe", Watch = "RevolutionMacro" }, new ProgramEntry { Target = @"C:\a\Tool.exe" } };
        var known = new[] { new StartupApp { Path = @"C:\Discord\Discord.exe" } };
        Same("Xampp", string.Join(",", StartupApp.Others(new[] { "RevolutionMacro", "tool", "RobloxPlayerBeta", "Discord", "AutoHotkey64", "Xampp" }, programs, known)));
    }

    public static void Programs_on_the_list_are_never_kept_out()
    {
        var app = new StartupApp { Path = @"C:\Macro\Start.exe" };
        Same(true, app.IsNeeded(new[] { new ProgramEntry { Target = "\"c:\\macro\\start.exe\"" } }));
        Same(false, app.IsNeeded(new[] { new ProgramEntry { Target = "roblox://placeId=1" } }));
    }

    // ---- Updates ----

    private static string Release(string tag, string more = "", string name = "Backshift.exe", string digest = null, string host = "https://github.com/Rydenb/Backshift") =>
        "{\"tag_name\":\"" + tag + "\",\"prerelease\":true," + more + "\"assets\":[{\"name\":\"Backshift.exe.sha256\",\"size\":81},{\"name\":\"" + name +
        "\",\"digest\":\"" + (digest ?? "sha256:" + new string('A', 64)) + "\",\"browser_download_url\":\"" + host + "/releases/download/" + tag + "/" + name + "\"}]}";

    private static string Newest(params string[] releases) => AppUpdate.Newest("[" + string.Join(",", releases) + "]", new Version(0, 9, 0))?.Version.ToString();

    public static void The_newest_version_is_offered()
    {
        Same("0.10.0", Newest(Release("v0.9.1"), Release("v0.10.0"), Release("v0.8.0")));
        Same(null, Newest(Release("v0.9.0"), Release("v0.8.0")));
        AppUpdate update = AppUpdate.Newest("[" + Release("v1.0.0") + "]", new Version(0, 9, 0));
        Same(new string('a', 64), update.Sha256);
        Same("https://github.com/Rydenb/Backshift/releases/download/v1.0.0/Backshift.exe", update.Url);
    }

    public static void Releases_that_cannot_be_installed_are_skipped()
    {
        Same(null, Newest(Release("v1.0.0", "\"draft\":true,")));
        Same(null, Newest(Release("v1.0.0", name: "Source.zip")));
        Same(null, Newest(Release("v1.0.0", digest: "")));
        Same(null, Newest(Release("v1.0.0", host: "https://example.com/Rydenb/Backshift")));
        Same(null, Newest(Release("test")));
        Same(null, Newest("{\"tag_name\":\"v1.0.0\",\"assets\":null}"));
        Same(null, AppUpdate.Newest("{\"message\":\"Not Found\"}", new Version(0, 9, 0)));
        Same(null, AppUpdate.Newest("<html>", new Version(0, 9, 0)));
    }

    public static void Alerts_name_what_stopped_only_once()
    {
        var entries = new List<ProgramEntry> { new ProgramEntry { Id = "a", Name = "Game" }, new ProgramEntry { Id = "b", Name = "Macro" } };
        ProgramStatus[] running = { new ProgramStatus { Id = "a", State = ProgramState.Running }, new ProgramStatus { Id = "b", State = ProgramState.Running } };
        ProgramStatus[] trouble = { new ProgramStatus { Id = "a", State = ProgramState.Closed }, new ProgramStatus { Id = "b", State = ProgramState.Failed, Note = "File not found" } };
        ProgramStatus[] off = { new ProgramStatus { Id = "a", State = ProgramState.Off }, new ProgramStatus { Id = "b", State = ProgramState.Waiting } };
        Same("Game closed.\nMacro: File not found.", Alerts.About(entries, running, trouble));
        Same(null, Alerts.About(entries, trouble, trouble));
        Same(null, Alerts.About(entries, running, off));
    }

    public static void Every_palette_is_readable()
    {
        foreach (Palette p in Palette.All)
        {
            // Repainting looks colors up by value, so no two may be the same.
            Same(p.Colors.Length, p.Colors.Distinct().Count());
            foreach (int back in new[] { p.Stage, p.Side, p.Raised, p.Hover })
                foreach (int text in new[] { p.Text, p.Soft, p.Good, p.Bad }) Readable(p, text, back);
            foreach (int back in new[] { p.Accent, p.AccentHover }) Readable(p, p.OnAccent, back);
        }
    }

    private static void Readable(Palette palette, int text, int back)
    {
        double a = Brightness(text), b = Brightness(back);
        double contrast = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        if (contrast < 4.5) throw new Exception(palette.Name + ": " + text.ToString("X6") + " on " + back.ToString("X6") + " is " + contrast.ToString("0.00"));
    }

    private static double Brightness(int rgb)
    {
        double Part(int shift)
        {
            double c = ((rgb >> shift) & 0xFF) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Part(16) + 0.7152 * Part(8) + 0.0722 * Part(0);
    }

    public static void Programs_the_person_needs_are_never_closed()
    {
        var shared = new[] { @"C:\Program Files", @"C:\Users\me\Downloads" };
        var programs = new[]
        {
            new ProgramEntry { Target = @"C:\Macro\START.bat", Watch = "tool.exe" },
            new ProgramEntry { Target = @"C:\Users\me\Downloads\other.exe" }
        };
        bool Stays(string file, params ProgramEntry[] more) => StartupApp.MustStay(file, programs.Concat(more).ToArray(), shared);
        Same(true, Stays(@"C:\Macro\bin\helper.exe"));
        Same(true, Stays(@"D:\Tool.exe"));
        Same(true, Stays(@"C:\Users\me\Downloads\Other.exe"));
        Same(false, Stays(@"C:\Users\me\Downloads\third.exe"));
        Same(true, Stays(@"C:\Program Files\Roblox\RobloxPlayerBeta.exe"));
        Same(true, Stays(@"C:\Program Files\AutoHotkey\AutoHotkey64.exe"));
        const string browser = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
        var page = new ProgramEntry { Target = "https://example.com" };
        Same(false, Stays(browser));
        Same(true, Stays(browser, page));
        Same(true, new StartupApp { Path = browser }.IsNeeded(new[] { page }));
    }

    public static void Key_waits_while_the_person_is_in_the_window()
    {
        var fake = new FakeStarter();
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", StartKey = "F1", StartKeyDelaySeconds = 10, KeepOpen = true }, fake);
        runner.StartAt(T0);
        for (int second = 0; second < 5; second++) runner.Tick(T0.AddSeconds(second));
        Same(true, runner.Pause());
        for (int second = 5; second < 60; second++) runner.Tick(T0.AddSeconds(second));
        Same(0, fake.Keys.Count);
        runner.Resume();
        for (int second = 60; second < 90; second++) runner.Tick(T0.AddSeconds(second));
        Same(0, fake.Keys.Count);

        // Closed while paused: the new one starts as usual.
        runner.Pause();
        fake.Last.IsRunning = false;
        for (int second = 90; second < 150; second++) runner.Tick(T0.AddSeconds(second));
        Same(2, fake.Starts);
        Same(1, fake.Keys.Count);
    }

    public static void Paused_macro_is_not_restarted_along()
    {
        FakeStarter game = new FakeStarter(), macro = new FakeStarter();
        List<ProgramRunner> both = GameAndMacro(game, macro);
        both[1].Pause();
        game.Last.IsRunning = false;
        for (int second = 300; second < 400; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        Same(2, game.Starts);
        Same(1, macro.Starts);
    }

    public static void Macro_closed_by_hand_is_not_restarted_along()
    {
        FakeStarter game = new FakeStarter(), macro = new FakeStarter();
        List<ProgramRunner> both = GameAndMacro(game, macro);
        game.Last.IsRunning = false;
        bool closed = false;
        for (int second = 300; second < 400; second++)
        {
            // Pressed right before the game is back, so it's still busy closing then.
            if (!closed && both[0].Status.State == ProgramState.Starting)
            {
                both[1].Close(T0.AddSeconds(second));
                closed = true;
            }
            ProgramRunner.TickAll(both, T0.AddSeconds(second));
        }
        Same(true, closed);
        Same(1, macro.Starts);
        Same(ProgramState.Off, both[1].Status.State);
    }

    public static void Program_that_is_open_already_is_followed()
    {
        var fake = new FakeStarter();
        var runner = new ProgramRunner(new ProgramEntry { Target = "a.exe", StartKey = "F1", KeepOpen = true }, fake);
        Same(false, runner.Adopt(T0));
        var open = fake.AlreadyOpen = new FakeProgram { CanFollow = true, HasWindow = true, IsRunning = true };
        Same(true, runner.Adopt(T0));
        Same(false, runner.Adopt(T0));
        for (int second = 0; second < 200; second++) runner.Tick(T0.AddSeconds(second));
        Same(ProgramState.Running, runner.Status.State);
        Same(0, fake.Starts + fake.Keys.Count);
        open.IsRunning = false;
        for (int second = 200; second < 230; second++) runner.Tick(T0.AddSeconds(second));
        Same(1, fake.Starts);
    }

    // ---- Helpers ----

    /// <summary>A game and a macro that restarts along with it, both running for a while.</summary>
    private static List<ProgramRunner> GameAndMacro(FakeStarter gameStarter, FakeStarter macroStarter)
    {
        var both = new List<ProgramRunner>
        {
            new ProgramRunner(new ProgramEntry { Target = "roblox://placeId=1", KeepOpen = true }, gameStarter),
            new ProgramRunner(new ProgramEntry { Target = "a.exe", KeepOpen = true, RestartAlong = true, DelaySeconds = 20 }, macroStarter)
        };
        foreach (ProgramRunner runner in both) runner.StartAt(T0);
        for (int second = 0; second < 300; second++) ProgramRunner.TickAll(both, T0.AddSeconds(second));
        return both;
    }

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
        public bool DiesAtOnce, AppearsLate, NoProcess, NoWindow;
        public string Problem;
        public int Starts;
        public readonly List<string> Keys = new List<string>();
        public FakeProgram Last;

        public FakeProgram AlreadyOpen;
        public IStartedProgram Find(ProgramEntry entry) => AlreadyOpen;
        public void PressKey(string key) => Keys.Add(key);

        public IStartedProgram Start(ProgramEntry entry)
        {
            Starts++;
            if (Problem != null) throw new InvalidOperationException(Problem);
            Last = new FakeProgram { CanFollow = !NoProcess, IsRunning = !DiesAtOnce && !AppearsLate, DiesSoon = DiesAtOnce, HasWindow = !NoWindow };
            return Last;
        }
    }

    private sealed class FakeProgram : IStartedProgram
    {
        private int _looks;
        private bool _running;
        public bool Asked, Forced, DiesSoon;
        public bool CanFollow { get; set; }
        public bool HasWindow { get; set; }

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
