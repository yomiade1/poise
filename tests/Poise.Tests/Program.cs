using Poise;
using System.Text.Json;

int passed = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); passed++; }
string root = Path.Combine(Path.GetTempPath(), "poise-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    (Coordinator Coordinator, Fake Adapter, FileStore Store) Create(string name)
    {
        var store = new FileStore(Path.Combine(root, name)); var a = new Fake(store); var p = new Preferences { Recording = ["keepAwake"], Countdown = false }; return (new Coordinator(store, p, [a]), a, store);
    }
    var (c, a, store) = Create("normal");
    Check(c.Set("keepAwake", true, minutes: 5) == null && a.State.On, "apply");
    Check(a.SawPreparedBeforeWrite, "write-before-mutation invariant");
    Check(c.Journal.Entries.Count == 1, "journal owns applied change");
    Check(c.Set("keepAwake", false) == null && !a.State.On && c.Journal.Entries.Count == 0, "restore baseline");
    a.State = new("fake", "1", true);
    Check(c.Set("keepAwake", false) == null && !a.State.On, "explicit off from preexisting on");
    Check(c.Set("keepAwake", false) == null && !a.State.On, "repeated off preserves requested off");
    Check(c.Set("keepAwake", true) == null && a.State.On && c.Journal.Entries.Count == 0, "on restores originally on baseline");
    a.State = new("fake", "1", true); Check(c.StartRecording() == null, "already on start");
    Check(c.Journal.Entries.Count == 0, "no ownership of preexisting state"); c.StopRecording(); Check(a.State.On, "preexisting preserved");
    a.State = new("fake", "0", false); c.StartRecording(); c.Set("keepAwake", true, "manual", 5); c.StopRecording(); Check(a.State.On && c.Journal.Entries.Single().Owner == "manual", "manual takeover survives recording stop"); c.RestoreAll();
    c.Set("keepAwake", true); a.State = new("fake", "external", true); c.RestoreAll(); Check(a.State.Value == "external" && c.Journal.Entries.Count == 0, "external state preserved");
    a.State = new("fake", "0", false); c.Set("keepAwake", true); a.FailWrite = true; Check(c.RestoreAll() != null && c.Journal.Entries.Count == 1, "failed cleanup retains ownership"); a.FailWrite = false; Check(c.RestoreAll() == null && c.Journal.Entries.Count == 0, "cleanup retry");
    c.Set("keepAwake", true); a.State = a.State with { Identity = "different" }; Check(c.RestoreAll() != null && c.Journal.Entries.Count == 1, "identity ambiguity retained"); a.State = a.State with { Identity = "fake" }; c.RestoreAll();
    c.Set("keepAwake", true, minutes: 1); c.Tick(DateTimeOffset.UtcNow.AddMinutes(2)); Check(!a.State.On && c.Journal.Entries.Count == 0, "timer expiry");
    c.Set("keepAwake", true); var reloaded = new Coordinator(store, c.Preferences, [a]); Check(reloaded.Journal.Entries.Count == 1, "crash journal reload"); reloaded.RestoreAll(); Check(!a.State.On, "restart restoration");
    var (partial, pa, ps) = Create("partial"); pa.MutateThenFail = true;
    Check(partial.Set("keepAwake", true) != null && pa.State.On && partial.Journal.Entries.Single().Phase == "prepared", "ambiguous mutation retains prepared entry");
    pa.MutateThenFail = false; var recovery = new Coordinator(ps, partial.Preferences, [pa]); recovery.RestoreAll(); Check(!pa.State.On && recovery.Journal.Entries.Count == 0, "prepared-state recovery");
    var (readback, ra, _) = Create("readback"); ra.IgnoreWrite = true; Check(readback.Set("keepAwake", true) != null && readback.Journal.Entries.Count == 1, "false success detected"); readback.RestoreAll(); Check(readback.Journal.Entries.Count == 0, "no change cleanup");
    var (adjusted, aa, _) = Create("adjusted"); aa.AdjustWrite = true;
    Check(adjusted.Set("keepAwake", true) != null && adjusted.Journal.Entries.Single().After.Value == "adjusted", "actual applied state owns canonical readback");
    aa.AdjustWrite = false; adjusted.RestoreAll(); Check(!aa.State.On && adjusted.Journal.Entries.Count == 0, "adjusted mutation can restore");
    var (ambiguous, am, ast) = Create("ambiguous"); am.MutateThenFail = true; ambiguous.Set("keepAwake", true); am.State = new("fake", "unknown-partial", true); am.MutateThenFail = false;
    Check(ambiguous.RestoreAll() != null && ambiguous.Journal.Entries.Count == 1, "unknown prepared outcome remains owned");
    var (timedRecording, tr, _) = Create("recording-timer"); timedRecording.StartRecording(1); timedRecording.Tick(DateTimeOffset.UtcNow.AddMinutes(2)); Check(!tr.State.On && !timedRecording.Journal.Recording && timedRecording.Journal.Entries.Count == 0, "recording deadline reverses its plan");
    var (disk, da, ds) = Create("durability"); Directory.CreateDirectory(Path.Combine(ds.Root, "journal.json.new"));
    try { disk.Set("keepAwake", true); throw new Exception("Expected journal failure"); } catch (UnauthorizedAccessException) { Check(!da.State.On, "storage failure cannot mutate target"); }
    var corrupt = new FileStore(Path.Combine(root, "corrupt")); File.WriteAllText(Path.Combine(corrupt.Root, "journal.json"), "{bad");
    try { _ = new Coordinator(corrupt, new Preferences(), [a]); throw new Exception("Expected malformed data refusal"); } catch (JsonException) { Check(File.ReadAllText(Path.Combine(corrupt.Root, "journal.json")) == "{bad", "corrupt journal preserved"); }
    string previous = Path.Combine(root, "previous"), target = Path.Combine(root, "poise"); Directory.CreateDirectory(previous);
    File.WriteAllText(Path.Combine(previous, "preferences.json"), "{\"Layout\":\"Tiles\"}");
    const string previousJournal = "{ \"Version\": 1, \"Recording\": false, \"Entries\": [] }";
    File.WriteAllText(Path.Combine(previous, "journal.json"), previousJournal);
    Check(DataMigration.ImportIfMissing(previous, target).Value, "data import succeeds into a new location");
    Check(File.ReadAllText(Path.Combine(target, "preferences.json")) == File.ReadAllText(Path.Combine(previous, "preferences.json")), "preferences preserved byte for byte");
    Check(File.ReadAllText(Path.Combine(target, "journal.json")) == previousJournal && File.Exists(Path.Combine(previous, "journal.json")), "restoration evidence and previous data retained");
    File.WriteAllText(Path.Combine(target, "preferences.json"), "new choice");
    Check(!DataMigration.ImportIfMissing(previous, target).Value && File.ReadAllText(Path.Combine(target, "preferences.json")) == "new choice", "import never overwrites existing Poise settings");
    File.WriteAllText(Path.Combine(previous, "journal.json"), "{\"Version\":1,\"Recording\":true,\"Entries\":[]}");
    string blocked = target + "-blocked";
    Check(!DataMigration.ImportIfMissing(previous, blocked).Ok && !Directory.Exists(blocked), "pending changes must be restored before migration");
    File.WriteAllText(Path.Combine(previous, "journal.json"), "{malformed}");
    Check(!DataMigration.ImportIfMissing(previous, blocked).Ok && File.ReadAllText(Path.Combine(previous, "journal.json")) == "{malformed}", "malformed previous journal is preserved and import refused");

    // A target that provably no longer exists (Explorer restarted, a window closed) needs no restoration,
    // while a target whose identity merely differs stays pending until the user forgets it.
    var (gone, ga, gs) = Create("gone"); var icons = new TargetFake(); var goneCoordinator = new Coordinator(gs, gone.Preferences, [ga, icons]);
    Check(goneCoordinator.Set("desktopIcons", true) == null && goneCoordinator.Journal.Entries.Count == 1, "targeted change applied");
    icons.Gone = true; icons.State = icons.State with { Identity = "new-explorer" };
    Check(goneCoordinator.RestoreAll() == null && goneCoordinator.Journal.Entries.Count == 0, "provably gone target resolves instead of sticking");
    icons.Gone = false; icons.State = new("explorer-1", "0", false); goneCoordinator.Set("desktopIcons", true); icons.State = icons.State with { Identity = "explorer-2" };
    Check(goneCoordinator.RestoreAll() != null && goneCoordinator.Journal.Entries.Count == 1, "unexplained identity change stays pending");
    Check(goneCoordinator.Set("desktopIcons", true) != null && goneCoordinator.Journal.Entries.Count == 1, "stuck change blocks new changes to that switch");
    Check(goneCoordinator.Forget("desktopIcons") == null && goneCoordinator.Journal.Entries.Count == 0 && icons.State.On, "forget drops only the record and changes nothing");
    Check(goneCoordinator.Forget("desktopIcons") != null, "forget reports when nothing is pending");
    // A journal written by another version names a switch this build does not have.
    var (unknown, _, us) = Create("unknown-switch"); unknown.Journal.Entries.Add(new JournalEntry { Switch = "retiredSwitch", Phase = "applied" });
    Check(unknown.RestoreAll() != null && unknown.Journal.Entries.Single().Error != null, "unknown switch is retained without crashing");
    Check(unknown.Forget("retiredSwitch") == null && unknown.Journal.Entries.Count == 0, "unknown switch can be forgotten");
    // Failed timer restorations are retried, but not on every tick.
    var (retry, rta, _) = Create("retry"); var start = DateTimeOffset.UtcNow;
    retry.Set("keepAwake", true, minutes: 1); rta.FailWrite = true;
    Check(retry.Tick(start.AddMinutes(2)) != null && retry.Journal.Entries.Single().Error != null, "failed expiry recorded");
    rta.FailWrite = false;
    Check(retry.Tick(start.AddMinutes(2).AddSeconds(10)) == null && retry.Journal.Entries.Count == 1, "failed expiry is not retried immediately");
    Check(retry.Tick(start.AddMinutes(4)) == null && retry.Journal.Entries.Count == 0 && !rta.State.On, "failed expiry is retried later");
    // Timers change only when a change ends, never its direction, and an open-ended change stays open-ended.
    var (timing, ta, _) = Create("timing"); ta.State = new("fake", "1", true);
    timing.Set("keepAwake", false);
    Check(timing.SetDeadline("keepAwake", 5) == null && !ta.State.On && timing.Journal.Entries.Single().Deadline != null, "choosing a timer keeps an owned off change off");
    timing.SetDeadline("keepAwake", 0);
    Check(timing.Extend("keepAwake", 15) != null && timing.Journal.Entries.Single().Deadline == null, "extending a change with no end does not add one");
    timing.SetDeadline("keepAwake", 5); var before = timing.Journal.Entries.Single().Deadline!.Value;
    Check(timing.Extend("keepAwake", 15) == null && timing.Journal.Entries.Single().Deadline == before.AddMinutes(15), "extend adds to a running timer");
    timing.RestoreAll(); Check(ta.State.On, "off change restores the original on state");
    // Preferences are not safety-critical: a malformed file falls back to its backup, then defaults, and is kept.
    var prefsStore = new FileStore(Path.Combine(root, "prefs"));
    prefsStore.Save("preferences.json", new Preferences { Layout = "Tiles" }); prefsStore.Save("preferences.json", new Preferences { Layout = "Compact" });
    File.WriteAllText(Path.Combine(prefsStore.Root, "preferences.json"), "{bad");
    var loaded = prefsStore.LoadOrRecover("preferences.json", () => new Preferences(), out string? notice);
    Check(loaded.Layout == "Tiles" && notice != null && Directory.GetFiles(prefsStore.Root, "preferences.json.unreadable-*").Length == 1, "malformed preferences recover from backup and keep the bad copy");
    File.WriteAllText(Path.Combine(prefsStore.Root, "preferences.json"), "{bad"); File.WriteAllText(Path.Combine(prefsStore.Root, "preferences.json.bak"), "{worse");
    Check(prefsStore.LoadOrRecover("preferences.json", () => new Preferences(), out _).Layout == "List", "unrecoverable preferences fall back to defaults");
    var nulls = JsonSerializer.Deserialize<Preferences>("{\"Recording\":null,\"Hotkeys\":null,\"Order\":[null,\"darkMode\"]}", FileStore.Json)!.Normalize();
    Check(nulls.Recording.Count > 0 && nulls.Hotkeys.Count > 0 && nulls.Order.SequenceEqual(["darkMode"]), "null preference members are normalized");
    // poise:// links can be opened by any web page, so they are limited to safe, visible actions.
    Check(Commands.FromUri("poise://on/keepAwake?minutes=30").Value!.SequenceEqual(["--command", "on", "keepAwake", "--minutes", "30"]), "link with timer parses");
    Check(Commands.FromUri("poise://on/microphone").Ok, "link can mute the microphone");
    Check(!Commands.FromUri("poise://off/microphone").Ok && !Commands.FromUri("poise://toggle/microphone").Ok, "link cannot unmute the microphone");
    Check(!Commands.FromUri("poise://on/keyboardLock").Ok, "link cannot lock the keyboard");
    Check(!Commands.FromUri("poise://quit").Ok && !Commands.FromUri("poise://forget/dock").Ok, "link cannot quit or forget changes");
    Check(!Commands.FromUri("https://on/keepAwake").Ok && !Commands.FromUri("poise://on/unknown").Ok && !Commands.FromUri("poise://on/keepAwake?minutes=99999").Ok, "invalid links are refused");
    Check(Commands.FromUri("poise://on/taskbar").Value![2] == "taskbar" && Commands.ResolveSwitch("DARKMODE") == "darkMode", "plain-name aliases resolve to stored identifiers");
    Check(Commands.IsUriLaunch(["--uri", "poise://show"], out var ok) && ok == null, "plain link launch accepted");
    Check(Commands.IsUriLaunch(["--uri", "poise://show", "--output", "C:\\x"], out var injected) && injected != null, "link launch with smuggled options refused");
    Check(Commands.TryHotkey("Ctrl+Alt+R", out uint mods, out uint key) && mods == 3 && key == 'R' && !Commands.TryHotkey("R", out _, out _) && Commands.TryHotkey("Ctrl+F1", out _, out uint f1) && f1 == 0x70, "hotkey parsing");

    // --- 0.2.1 ---
    // B2. A change the user undid outside Poise must not block turning the switch on again.
    var (stale, sa, _) = Create("stale");
    stale.Set("keepAwake", true); int writes = sa.Writes;
    Check(stale.Set("keepAwake", true) == null && sa.Writes == writes && stale.Journal.Entries.Count == 1, "turning on an intact change again writes nothing and keeps one record");
    sa.State = new("fake", "0", false);
    Check(stale.Set("keepAwake", true) == null && sa.State.On && stale.Journal.Entries.Single().Phase == "applied", "a change undone outside Poise can be turned on again");
    Check(stale.Set("keepAwake", false) == null && !sa.State.On && stale.Journal.Entries.Count == 0, "the re-applied change restores normally");
    stale.Set("keepAwake", true); sa.State = new("fake", "other-off", false);
    Check(stale.Set("keepAwake", true) == null && sa.State.On && stale.Journal.Entries.Single().Before.Value == "other-off", "a state changed outside Poise becomes the new baseline when turning on");
    Check(stale.Set("keepAwake", false) == null && sa.State.Value == "other-off" && stale.Journal.Entries.Count == 0, "the new baseline is what gets restored");
    stale.Set("keepAwake", true); sa.State = new("fake", "external", true);
    Check(stale.Set("keepAwake", true) == null && sa.State.Value == "external" && stale.Journal.Entries.Count == 0, "an externally chosen on state is left alone and no longer owned");
    sa.State = new("fake", "0", false); sa.FailWrite = true;
    Check(stale.Set("keepAwake", true) != null && stale.Journal.Entries.Count == 1, "a failed attempt is recorded");
    sa.FailWrite = false;
    Check(stale.Set("keepAwake", true) == null && sa.State.On && stale.Journal.Entries.Single().Error == null, "a failed attempt that changed nothing can be tried again");
    stale.RestoreAll();
    // Adjacent behaviour that must not change: anything Poise cannot explain still blocks, and nothing is written.
    Check(ambiguous.Set("keepAwake", true) != null && ambiguous.Journal.Entries.Count == 1 && am.State.Value == "unknown-partial", "an ambiguous interrupted change still blocks turning on");
    var (moved, _, ms) = Create("moved"); var movedIcons = new TargetFake(); var movedCoordinator = new Coordinator(ms, moved.Preferences, [movedIcons]);
    movedCoordinator.Set("desktopIcons", true); movedIcons.State = new("explorer-2", "0", false);
    Check(movedCoordinator.Set("desktopIcons", true) != null && !movedIcons.State.On && movedCoordinator.Journal.Entries.Count == 1, "an unexplained identity change still blocks turning on and changes nothing");
    movedIcons.Gone = true;
    Check(movedCoordinator.Set("desktopIcons", true) == null && movedIcons.State.On && movedCoordinator.Journal.Entries.Single().Before.Identity == "explorer-2", "a provably gone target no longer blocks turning on");
    // A composite change (windows) that is only partly undone still owns what is left.
    var (comp, _, cs) = Create("composite"); var windows = new CompositeFake(); var compCoordinator = new Coordinator(cs, comp.Preferences, [windows]);
    compCoordinator.Set("otherApps", true); windows.State = new("set", "partly", true);
    Check(compCoordinator.Set("otherApps", true) != null && compCoordinator.Journal.Entries.Count == 1 && windows.Restores == 0, "a partly undone composite change is not dropped");
    windows.State = new("set", "0", false);
    Check(compCoordinator.Set("otherApps", true) == null && windows.State.On && compCoordinator.Journal.Entries.Count == 1, "a fully undone composite change can be turned on again");

    // B3. Forget works for anything in the journal, including ids that are not switches in this version.
    var (res, _, rs) = Create("resolution"); var display = new Fake(rs, "recordingResolution"); var keep = new Fake(rs);
    res.Preferences.RecordingResolution = "1280 × 720"; var resCoordinator = new Coordinator(rs, res.Preferences, [keep, display]);
    Check(resCoordinator.StartRecording() == null && display.State.On && keep.State.On, "recording applies the resolution");
    display.State = display.State with { Identity = "other-monitor" };
    Check(resCoordinator.StopRecording() != null && resCoordinator.Journal.Entries.Single().Switch == "recordingResolution" && !keep.State.On, "a resolution that cannot be restored stays pending");
    Check(resCoordinator.StartRecording() != null && !resCoordinator.Journal.Recording && resCoordinator.Journal.Entries.Count == 1, "the stuck resolution blocks the next recording");
    Check(Commands.ResolveSwitch("recordingResolution") == null && Commands.ResolvePending("RECORDINGRESOLUTION", resCoordinator.Journal.Entries) == "recordingResolution", "forget resolves an id that exists only in the journal");
    Check(Commands.ResolvePending("taskbar", resCoordinator.Journal.Entries) == "taskbar" && Commands.ResolvePending("nonsense", resCoordinator.Journal.Entries) == null && Commands.ResolvePending(null, resCoordinator.Journal.Entries) == null, "forget still resolves aliases and refuses unknown names");
    Check(resCoordinator.Retry("recordingResolution") != null && resCoordinator.Journal.Entries.Count == 1, "retry reports a change that still cannot be restored");
    Check(resCoordinator.Forget(Commands.ResolvePending("recordingResolution", resCoordinator.Journal.Entries)!) == null && resCoordinator.Journal.Entries.Count == 0 && display.State.On, "the stuck resolution can be forgotten and nothing is changed");
    Check(resCoordinator.StartRecording() == null && resCoordinator.Journal.Recording, "recording works again after forgetting"); display.State = display.State with { Identity = "fake" }; resCoordinator.RestoreAll();
    resCoordinator.Set("keepAwake", true); resCoordinator.Journal.Entries.Add(new JournalEntry { Switch = "retiredSwitch", Phase = "applied" });
    Check(Commands.ResolvePending("retiredswitch", resCoordinator.Journal.Entries) == "retiredSwitch", "an id from another version resolves from the journal");
    Check(resCoordinator.Retry("keepAwake") == null && !keep.State.On && resCoordinator.Journal.Entries.Single().Switch == "retiredSwitch", "retry restores only the named change");
    Check(resCoordinator.Retry("keepAwake") != null, "retry reports when nothing is pending"); resCoordinator.Forget("retiredSwitch");

    // B5. The caption says why a switch is unavailable; every other caption is unchanged.
    var captionNow = DateTimeOffset.UtcNow; var on = Result<Snapshot>.Success(new("x", "1", true)); var off = Result<Snapshot>.Success(new("x", "0", false));
    Check(SwitchCaption.For(Result<Snapshot>.Fail(FailureKind.Unavailable, "Use Windows notification settings."), null, captionNow) == "Use Windows notification settings.", "an unavailable switch shows its reason");
    Check(SwitchCaption.For(on, new JournalEntry { Error = "x" }, captionNow) == "Needs restoration" && SwitchCaption.For(on, new JournalEntry { Deadline = captionNow.AddMinutes(5) }, captionNow) == "Off in 5 min", "pending captions are unchanged");
    Check(SwitchCaption.For(on, null, captionNow) == "On" && SwitchCaption.For(off, null, captionNow) == "" && SwitchCaption.For(on, new JournalEntry { Deadline = captionNow.AddMinutes(-3) }, captionNow) == "Off in 0 min", "on and off captions are unchanged");

    // B12. Only failures known to be harmless keep the app running.
    Exception? launch = null; try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(root, "no-such-program.exe")) { UseShellExecute = false }); } catch (Exception ex) { launch = ex; }
    Check(launch != null && Failures.IsBenign(launch) && Failures.IsBenign(new OperationCanceledException()) && Failures.IsBenign(new System.Runtime.InteropServices.COMException("busy", unchecked((int)0x800401D0))), "a failed launch, a cancellation and a busy clipboard are benign");
    Check(!Failures.IsBenign(new InvalidOperationException("Specified element is already the logical child of another element.")) && !Failures.IsBenign(new IOException("disk full")) && !Failures.IsBenign(new UnauthorizedAccessException()) && !Failures.IsBenign(new NullReferenceException()) && !Failures.IsBenign(new System.ComponentModel.Win32Exception(5)), "programming errors and storage failures are not benign");
    var (prefsFail, _, pfs) = Create("prefs-fail"); Directory.CreateDirectory(Path.Combine(pfs.Root, "preferences.json.new"));
    Exception? prefsError = null; try { prefsFail.SavePreferences(); } catch (Exception ex) { prefsError = ex; }
    Check(prefsError is SettingsSaveException && Failures.IsBenign(prefsError), "a settings file that cannot be written is reported as benign");
    Directory.CreateDirectory(Path.Combine(pfs.Root, "journal.json.new"));
    Exception? journalError = null; try { prefsFail.Set("keepAwake", true); } catch (Exception ex) { journalError = ex; }
    Check(journalError != null && !Failures.IsBenign(journalError), "a journal that cannot be written is never benign");

    // S1. A command that came from a poise:// link never unmutes the microphone or unlocks the keyboard.
    (Coordinator C, Fake Mic, Fake Keys, Fake Awake) Guarded(string name)
    {
        var gstore = new FileStore(Path.Combine(root, name)); var mic = new Fake(gstore, "microphone"); var keys = new Fake(gstore, "keyboardLock"); var awake = new Fake(gstore);
        return (new Coordinator(gstore, new Preferences { Recording = ["microphone", "keepAwake"], Countdown = false }, [mic, keys, awake]), mic, keys, awake);
    }
    var g = Guarded("link-restore");
    g.C.Set("microphone", true); g.C.Set("keyboardLock", true); g.C.Set("keepAwake", true);
    Check(g.C.RestoreAll(fromLink: true) != null && g.Mic.State.On && g.Keys.State.On && !g.Awake.State.On && g.C.Journal.Entries.Count == 2, "a link restore leaves the microphone muted and the keyboard locked, and restores the rest");
    Check(g.C.RestoreAll() == null && !g.Mic.State.On && !g.Keys.State.On && g.C.Journal.Entries.Count == 0, "the user's own restore still unmutes and unlocks");
    g = Guarded("link-stop");
    g.C.StartRecording();
    Check(g.Mic.State.On && g.Awake.State.On && g.C.StopRecording(fromLink: true) != null && g.Mic.State.On && !g.Awake.State.On && !g.C.Journal.Recording, "a link recording-stop leaves the microphone muted");
    Check(g.C.Journal.Entries.Single() is { Switch: "microphone", Owner: "manual", Deadline: null }, "the kept mute becomes an ordinary manual change");
    Check(g.C.StartRecording() == null && g.C.StopRecording() == null && g.Mic.State.On, "the kept mute does not block the next recording and survives its stop");
    Check(g.C.Set("microphone", false) == null && !g.Mic.State.On && g.C.Journal.Entries.Count == 0, "the user can still unmute");
    g.C.StartRecording();
    Check(g.C.StopRecording() == null && !g.Mic.State.On && g.C.Journal.Entries.Count == 0, "the user's own recording stop still unmutes");
    g = Guarded("link-deadline");
    g.C.Set("microphone", true);
    Check(g.C.Set("microphone", true, minutes: 1, fromLink: true) == null && g.C.Journal.Entries.Single().Deadline == null, "a link cannot add a deadline to an existing mute");
    g.C.Tick(DateTimeOffset.UtcNow.AddMinutes(5)); Check(g.Mic.State.On, "the microphone is still muted after the link's deadline would have passed");
    g.C.SetDeadline("microphone", 60); var micEnd = g.C.Journal.Entries.Single().Deadline;
    Check(g.C.Set("microphone", true, minutes: 1, fromLink: true) == null && g.C.Journal.Entries.Single().Deadline == micEnd && g.C.Set("microphone", true, fromLink: true) == null && g.C.Journal.Entries.Single().Deadline == micEnd, "a link cannot shorten or clear an existing deadline");
    Check(g.C.Set("microphone", false, fromLink: true) != null && g.C.Set("keyboardLock", false, fromLink: true) != null && g.Mic.State.On, "a link cannot unmute or unlock directly");
    g.C.StartRecording(); g.C.StopRecording(fromLink: true);
    Check(g.C.Journal.Entries.Single() is { Switch: "microphone", Owner: "manual" } && g.C.Journal.Entries.Single().Deadline == micEnd, "a link recording-stop leaves a user-owned mute and its timer untouched");
    Check(g.C.Set("microphone", true, minutes: 30) == null && g.C.Journal.Entries.Single().Deadline > micEnd!.Value.AddMinutes(-31) && g.C.Journal.Entries.Single().Deadline < micEnd, "the user can still change the timer of an existing mute");
    g.C.RestoreAll();
    // Adjacent behaviour that must not change: a link can still mute, with or without a timer, and manage other switches.
    Check(g.C.Set("microphone", true, minutes: 10, fromLink: true) == null && g.Mic.State.On && g.C.Journal.Entries.Single().Deadline != null, "a link can still mute the microphone with a timer");
    g.C.Tick(DateTimeOffset.UtcNow.AddMinutes(11)); Check(!g.Mic.State.On && g.C.Journal.Entries.Count == 0, "a mute the link itself made ends with its own timer");
    g.C.Set("keepAwake", true);
    Check(g.C.Set("keepAwake", true, minutes: 5, fromLink: true) == null && g.C.Journal.Entries.Single().Deadline != null && g.C.Set("keepAwake", false, fromLink: true) == null && !g.Awake.State.On, "a link can still time and turn off other switches");
    g.C.Set("keepAwake", true);
    Check(g.C.RestoreAll(fromLink: true) == null && !g.Awake.State.On && g.C.Journal.Entries.Count == 0, "a link restore with nothing guarded succeeds quietly");

    // --- 0.3.0 ---
    // Decision 4 and R5. Files written by 0.1.2, 0.2.0 and 0.2.1 load; the five renamed identifiers are migrated in
    // settings and in pending journal entries; the files as they were are kept beside the rewritten ones.
    string fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures"); string[] oldNames = [.. Schema.Renamed.Keys];
    bool Quoted(string text, IEnumerable<string> names) => names.Any(n => text.Contains("\"" + n + "\""));
    foreach (var (version, layout, pendingCount) in new[] { ("0.1.2", "List", 3), ("0.2.0", "Compact", 2), ("0.2.1", "List", 3) })
    {
        var fs = new FileStore(Path.Combine(root, "fixture-" + version));
        foreach (string file in new[] { "preferences.json", "journal.json" }) File.Copy(Path.Combine(fixtures, version, file), fs.PathOf(file));
        string prefsBefore = File.ReadAllText(fs.PathOf("preferences.json")), journalBefore = File.ReadAllText(fs.PathOf("journal.json"));
        Check(Quoted(prefsBefore, ["dock", "menuBar", "nightShift", "trueTone", "airPods"]) && Quoted(journalBefore, ["dock"]), version + " fixture really uses the old identifiers");
        var fp = Schema.LoadPreferences(fs, out string? fixtureNotice);
        Check(fixtureNotice == null && fp.Version == Schema.Current && !fp.Order.Concat(fp.Recording).Concat(fp.Shelves.Keys).Concat(fp.Uses.Keys).Concat(fp.Minutes.Keys).Concat(fp.Hotkeys.Keys).Any(oldNames.Contains), version + " settings load with no old identifiers left");
        Check(fp.Order.Count == 16 && fp.Order.IndexOf("taskbar") == 5 && fp.Order.All(id => Catalog.Find(id) != null) && fp.Recording.SequenceEqual(["desktopIcons", "backdrop", "keepAwake", "alertSounds", "taskbar"]), version + " order and Recording Mode keep their places under the new names");
        Check(fp.Shelves["headphones"] == "Hidden" && fp.Shelves["nightLight"] == "Under Show all" && fp.Shelves["taskbar"] == "Shown" && fp.Uses["taskbar"] == 4 && fp.Uses["adaptiveColor"] == 1 && fp.Minutes["taskbar"] == 30 && fp.Hotkeys["taskbar"] == "Ctrl+Alt+T", version + " shelves, use counts, timers and shortcuts follow the rename");
        Check(fp.Layout == layout && fp.UsageOrder && fp.RecordingMinutes == 45 && fp.Color == "#264C7E" && fp.Look == "Gradient" && fp.WelcomeDone && fp.Minutes["keepAwake"] == 120 && fp.Hotkeys["microphone"] == "Ctrl+Alt+M" && fp.KeptApps.Count == 5, version + " settings that were not renamed are unchanged");
        string[] prefsKept = Directory.GetFiles(fs.Root, "preferences.json.v1-*");
        Check(prefsKept.Length == 1 && File.ReadAllText(prefsKept[0]) == prefsBefore && !Quoted(File.ReadAllText(fs.PathOf("preferences.json")), oldNames), version + " settings are backed up as they were before being rewritten");
        var bar = new Fake(fs, "taskbar") { State = new("windows-taskbar-state", "3", true) };
        var fc = new Coordinator(fs, fp, [bar]);
        using (var was = JsonDocument.Parse(journalBefore))
        {
            var tokens = was.RootElement.GetProperty("Entries").EnumerateArray().Select(e => e.GetProperty("Token").GetGuid()).ToArray();
            Check(fc.Journal.Entries.Count == pendingCount && fc.Journal.Entries.Select(e => e.Token).SequenceEqual(tokens) && fc.Journal.Recording == was.RootElement.GetProperty("Recording").GetBoolean(), version + " journal keeps every pending entry, in order");
        }
        Check(fc.Owns("taskbar") && !fc.Journal.Entries.Any(e => oldNames.Contains(e.Switch)) && fc.Pending("taskbar") is { Phase: "applied", Before.Value: "2", After.Value: "3" }, version + " pending taskbar change is now under its new name");
        string[] journalKept = Directory.GetFiles(fs.Root, "journal.json.v1-*");
        Check(journalKept.Length == 1 && File.ReadAllText(journalKept[0]) == journalBefore, version + " journal is backed up as it was before being rewritten");
        using (var now = JsonDocument.Parse(File.ReadAllText(fs.PathOf("journal.json"))))
            Check(now.RootElement.GetProperty("Version").GetInt32() == 1 && now.RootElement.GetProperty("Identifiers").GetInt32() == Schema.Current && !Quoted(File.ReadAllText(fs.PathOf("journal.json")), oldNames), version + " rewritten journal keeps the structure version earlier releases accept");
        Check(Commands.ResolvePending("dock", fc.Journal.Entries) == "taskbar" && bar.Writes == 0, version + " old name still reaches the pending change, and loading wrote nothing to the PC");
        Check(fc.Retry("taskbar") == null && bar.State == new Snapshot("windows-taskbar-state", "2", false) && fc.Journal.Entries.Count == pendingCount - 1, version + " migrated pending change restores to its recorded original");
        var again = new Coordinator(fs, Schema.LoadPreferences(fs, out _), [bar]);
        Check(again.Journal.Entries.Count == pendingCount - 1 && Directory.GetFiles(fs.Root, "*.v1-*").Length == 2, version + " second start migrates nothing and makes no further backups");
        if (version == "0.1.2") Check(fc.Journal.Entries.Single(e => e.Switch == "microphone") is { Owner: "manual", Deadline: not null, Before.Value: "0" } && fc.Journal.Entries.Count(e => e.Owner == "recording") == 1, "0.1.2 entries without a creation time load with their owner and deadline");
        if (version == "0.2.0") Check(fc.Journal.Entries.Single(e => e.Switch == "microphone") is { Error: not null, After.Value: "11" } mic && mic.Created == DateTimeOffset.Parse("2026-11-18T06:56:02.0000000+00:00") && mic.Before.Identity.Split('|').Length == 2, "0.2.0 two-device microphone entry keeps its error and creation time");
        if (version == "0.2.1") Check(fc.Journal.Entries.Any(e => e is { Switch: "recordingResolution", Phase: "restoring", Error: not null }) && fc.Journal.Entries.Any(e => e.Switch == "retiredSwitch"), "0.2.1 failed resolution change and unknown identifier stay pending");
    }
    // The rename runs again if an older version wrote the files back, and never when nothing needs it.
    var roundTrip = new FileStore(Path.Combine(root, "round-trip"));
    roundTrip.Save("journal.json", new Journal { Entries = [new JournalEntry { Switch = "headphones", Phase = "applied" }, new JournalEntry { Switch = "airPods", Phase = "applied" }] });
    string currentJournal = File.ReadAllText(roundTrip.PathOf("journal.json")); var stamp = File.GetLastWriteTimeUtc(roundTrip.PathOf("journal.json"));
    Check(new Coordinator(roundTrip, new Preferences(), []).Journal.Entries.All(e => e.Switch == "headphones") && Directory.GetFiles(roundTrip.Root, "journal.json.v*").Length == 1, "an old name in a current journal is still renamed, and the file is kept first");
    File.WriteAllText(roundTrip.PathOf("journal.json"), currentJournal.Replace("\"Identifiers\": 2,", "").Replace("airPods", "headphones"));
    Check(new Coordinator(roundTrip, new Preferences(), []).Journal.Identifiers == Schema.Current && Directory.GetFiles(roundTrip.Root, "journal.json.v1-*").Length >= 1, "a journal an older version wrote back is marked again");
    var steady = new FileStore(Path.Combine(root, "steady")); steady.Save("journal.json", new Journal { Entries = [new JournalEntry { Switch = "taskbar", Phase = "applied" }] }); steady.Save("preferences.json", new Preferences());
    string steadyJournal = File.ReadAllText(steady.PathOf("journal.json")), steadyPrefs = File.ReadAllText(steady.PathOf("preferences.json"));
    _ = new Coordinator(steady, Schema.LoadPreferences(steady, out string? steadyNotice), []);
    Check(steadyNotice == null && File.ReadAllText(steady.PathOf("journal.json")) == steadyJournal && File.ReadAllText(steady.PathOf("preferences.json")) == steadyPrefs && Directory.GetFiles(steady.Root, "*.v*").Length == 0, "current files are loaded without being rewritten or backed up");
    var fresh = new FileStore(Path.Combine(root, "fresh"));
    Check(Schema.LoadPreferences(fresh, out _).Order.Count == 16 && new Coordinator(fresh, new Preferences(), []).Journal.Entries.Count == 0 && Directory.GetFiles(fresh.Root).Length == 0, "a first start creates no files just by loading");
    // Old names stay accepted on the command line and in links; the catalog and defaults use only the new ones.
    Check(Commands.ResolveSwitch("dock") == "taskbar" && Commands.ResolveSwitch("MENUBAR") == "trayIcons" && Commands.ResolveSwitch("nightShift") == "nightLight" && Commands.ResolveSwitch("truetone") == "adaptiveColor" && Commands.ResolveSwitch("airPods") == "headphones", "the five old identifiers are aliases for the new ones");
    Check(Commands.FromUri("poise://on/dock?minutes=5").Value!.SequenceEqual(["--command", "on", "taskbar", "--minutes", "5"]) && Commands.ResolveSwitch("trayIcons") == "trayIcons" && Commands.ResolveSwitch("Headphones") == "headphones", "links accept old and new names");
    Check(Catalog.All.Length == 16 && !Catalog.All.Any(d => oldNames.Contains(d.Id)) && new Preferences().Order.Count == 16 && new Preferences().Order.All(id => Catalog.Find(id) != null) && Catalog.Get("taskbar").Name == "Hide Taskbar" && Catalog.Get("headphones").Name == "Headphones", "the catalog and default order use the new identifiers, with names unchanged");
    Check(Coordinator.LinkGuarded.All(id => Catalog.Find(id) != null), "link-guarded switches are still catalog identifiers");
    // R5. Settings: a file with no version, values out of range, both an old and a new name, and a newer version.
    var checks = new FileStore(Path.Combine(root, "prefs-checks"));
    File.WriteAllText(checks.PathOf("preferences.json"), "{\"Layout\":\"Tiles\",\"Order\":[\"dock\",\"darkMode\"],\"Uses\":{\"dock\":2,\"taskbar\":3},\"Shelves\":{\"dock\":\"Hidden\",\"taskbar\":\"Shown\"}}");
    var legacy = Schema.LoadPreferences(checks, out _);
    Check(legacy.Layout == "List" && legacy.Order.SequenceEqual(["taskbar", "darkMode"]) && legacy.Uses["taskbar"] == 5 && legacy.Shelves["taskbar"] == "Shown" && legacy.Shelves.Count == 1 && Directory.GetFiles(checks.Root, "preferences.json.v1-*").Length == 1, "a settings file with no version is treated as the first scheme, and a new name wins over a leftover old one");
    File.WriteAllText(checks.PathOf("preferences.json"), "{\"Version\":2,\"Layout\":\"Sideways\",\"Theme\":null,\"Look\":\"Plaid\",\"RecordingMinutes\":-5,\"Dim\":7,\"SpotlightSize\":1,\"Minutes\":{\"keepAwake\":999999},\"Uses\":{\"darkMode\":-4},\"Shelves\":{\"taskbar\":\"Nowhere\",\"microphone\":\"Hidden\"},\"Hotkeys\":{\"panel\":null,\"recording\":\"Ctrl+Alt+R\"}}");
    var ranged = Schema.LoadPreferences(checks, out string? rangedNotice);
    Check(rangedNotice == null && ranged.Layout == "List" && ranged.Theme == "Dark" && ranged.Look == "Mesh" && ranged.RecordingMinutes == 0 && ranged.Dim == 0.95 && ranged.SpotlightSize == 40 && ranged.Minutes["keepAwake"] == Commands.MaxMinutes && ranged.Uses["darkMode"] == 0, "out-of-range settings are put back in range");
    Check(ranged.Shelves.Count == 1 && ranged.Shelves["microphone"] == "Hidden" && !ranged.Hotkeys.ContainsKey("panel") && ranged.Hotkeys["recording"] == "Ctrl+Alt+R" && Directory.GetFiles(checks.Root, "preferences.json.v2-*").Length == 0, "unknown shelf names and null shortcuts are dropped without rewriting a current file");
    const string newerPrefs = "{\"Version\":3,\"Layout\":\"Compact\",\"FutureSetting\":true}"; File.WriteAllText(checks.PathOf("preferences.json"), newerPrefs);
    var newer = Schema.LoadPreferences(checks, out string? newerNotice); string[] newerKept = Directory.GetFiles(checks.Root, "preferences.json.v3-*");
    Check(newer.Layout == "Compact" && newerNotice != null && newerKept.Length == 1 && File.ReadAllText(newerKept[0]) == newerPrefs && newerNotice.Contains(Path.GetFileName(newerKept[0])), "settings from a newer version load, are reported, and are kept as they were");
    // R5. Journal: damaged records do not stop startup, are never acted on, and can be forgotten.
    var damaged = new FileStore(Path.Combine(root, "damaged")); var da2 = new Fake(damaged);
    File.WriteAllText(damaged.PathOf("journal.json"), "{\"Version\":1,\"Identifiers\":2,\"Entries\":[null,{\"Switch\":\"keepAwake\",\"Before\":null,\"After\":null,\"Phase\":\"applied\"},{\"Switch\":\"keepAwake\",\"Before\":{\"Identity\":null,\"Value\":\"0\",\"On\":false},\"After\":{\"Identity\":\"fake\",\"Value\":\"1\",\"On\":true},\"Phase\":null,\"Owner\":null},{\"Before\":{\"Identity\":\"fake\",\"Value\":\"0\",\"On\":false},\"After\":{\"Identity\":\"fake\",\"Value\":\"1\",\"On\":true}}]}");
    da2.State = new("fake", "1", true); var dc = new Coordinator(damaged, new Preferences(), [da2]);
    Check(dc.Journal.Entries.Count == 3 && dc.Journal.Entries.Count(e => e.Error == Journal.Incomplete) == 2 && dc.Journal.Entries[2] is { Switch: "unknown", Owner: "manual", Error: null }, "a journal with null entries and null states loads, with incomplete records marked");
    Check(dc.RestoreAll() != null && da2.Writes == 0 && da2.State.On && dc.Journal.Entries.Count == 3, "incomplete records are never written to the PC and stay pending");
    Check(dc.Set("keepAwake", true) != null && da2.Writes == 0, "an incomplete record still blocks a new change to its switch until it is forgotten");
    Check(dc.Forget("keepAwake") == null && dc.Forget("unknown") == null && dc.Journal.Entries.Count == 0 && dc.Set("keepAwake", false) == null && !da2.State.On, "incomplete records can be forgotten, after which the switch works");
    dc.RestoreAll();
    var nullEntries = new FileStore(Path.Combine(root, "null-entries")); File.WriteAllText(nullEntries.PathOf("journal.json"), "{\"Version\":1,\"Entries\":null}");
    Check(new Coordinator(nullEntries, new Preferences(), []).Journal.Entries.Count == 0, "a journal with no entry list loads as empty");
    // Adjacent behaviour that must not change: an unknown structure version is refused with the file untouched.
    var future = new FileStore(Path.Combine(root, "future-journal")); const string futureJournal = "{\"Version\":2,\"Entries\":[]}"; File.WriteAllText(future.PathOf("journal.json"), futureJournal);
    Exception? futureError = null; try { _ = new Coordinator(future, new Preferences(), []); } catch (Exception ex) { futureError = ex; }
    Check(futureError is InvalidDataException && File.ReadAllText(future.PathOf("journal.json")) == futureJournal && Directory.GetFiles(future.Root).Length == 1, "a journal with an unknown structure version is refused and left exactly as it was");
    var laterScheme = new FileStore(Path.Combine(root, "later-scheme")); File.WriteAllText(laterScheme.PathOf("journal.json"), "{\"Version\":1,\"Identifiers\":3,\"Entries\":[{\"Switch\":\"dock\",\"Phase\":\"applied\"}]}");
    var later = new Coordinator(laterScheme, new Preferences(), []);
    Check(later.Journal.Identifiers == 3 && later.Journal.Entries.Single().Switch == "taskbar" && later.RestoreAll() != null && later.Journal.Entries.Count == 1, "a journal from a later identifier scheme loads and keeps what it cannot name");

    // Decision 6. The default microphone changed after Poise muted one: a later mute request mutes the new default
    // as well, Poise remembers both, they are unmuted together, and a mute request never unmutes anything.
    (Coordinator C, MicFake Mic, Fake Awake) Mics(string name, params string[] recording)
    {
        var mstore = new FileStore(Path.Combine(root, name)); var mic = new MicFake(); var awake = new Fake(mstore);
        return (new Coordinator(mstore, new Preferences { Recording = [.. recording], Countdown = false }, [mic, awake]), mic, awake);
    }
    var m = Mics("mic-moved");
    m.C.Set("microphone", true); m.Mic.Defaults = ["B"];
    Check(m.C.Read("microphone").Value!.On == false && m.C.Set("microphone", true) == null && m.Mic.Muted["A"] && m.Mic.Muted["B"] && m.C.Journal.Entries.Count == 2, "a mute request after the default changed mutes the new default and remembers both");
    Check(m.C.Journal.Entries.Select(e => e.Before.Identity).SequenceEqual(["A", "B"]) && m.Mic.Unmutes == 0 && m.C.Read("microphone").Value!.On, "each device is recorded once and nothing was unmuted on the way");
    Check(m.C.Set("microphone", true) == null && m.C.Journal.Entries.Count == 2 && m.Mic.Writes == 2, "asking again while both are muted records and writes nothing more");
    Check(m.C.Set("microphone", false) == null && !m.Mic.Muted["A"] && !m.Mic.Muted["B"] && m.C.Journal.Entries.Count == 0, "turning the switch off unmutes both together");
    m.Mic.Defaults = ["A"]; m.C.Set("microphone", true); m.Mic.Defaults = ["A", "C"];
    Check(m.C.Set("microphone", true) == null && m.Mic.Muted["C"] && m.C.Journal.Entries.Last().Before.Identity == "C" && m.C.Journal.Entries.Count == 2, "when only one of two defaults is new, only the new one is added");
    m.Mic.Defaults = ["B"]; m.C.Set("microphone", true);
    Check(m.C.Journal.Entries.Count == 3 && m.Mic.Muted.Values.All(v => v) && m.C.RestoreAll() == null && m.Mic.Muted.Values.All(v => !v) && m.C.Journal.Entries.Count == 0 && m.Mic.Unmutes == 5, "a second move adds a third device, and Restore Everything unmutes all of them");
    m = Mics("mic-timer"); var micStart = DateTimeOffset.UtcNow;
    m.C.Set("microphone", true, minutes: 5); m.Mic.Defaults = ["B"]; m.C.Set("microphone", true, minutes: 30);
    Check(m.C.Journal.Entries.Count == 2 && m.C.Journal.Entries[0].Deadline == m.C.Journal.Entries[1].Deadline && m.C.Journal.Entries[0].Deadline > micStart.AddMinutes(29), "the user's new request sets one timer for both devices");
    m.C.Tick(micStart.AddMinutes(6)); Check(m.Mic.Muted["A"] && m.Mic.Muted["B"], "the first device does not unmute on its old timer");
    m.C.Tick(micStart.AddMinutes(31)); Check(!m.Mic.Muted["A"] && !m.Mic.Muted["B"] && m.C.Journal.Entries.Count == 0, "the timer unmutes both together");
    m = Mics("mic-own-mute"); m.C.Set("microphone", true); m.Mic.Muted["B"] = true; m.Mic.Defaults = ["B"];
    Check(m.C.Set("microphone", true) == null && m.C.Journal.Entries.Count == 1 && m.C.RestoreAll() == null && !m.Mic.Muted["A"] && m.Mic.Muted["B"], "a new default the user muted themselves is not taken over and stays muted after restore");
    m = Mics("mic-unplugged"); m.C.Set("microphone", true); m.Mic.Unplugged.Add("A"); m.Mic.Defaults = ["B"];
    Check(m.C.Set("microphone", true) == null && m.Mic.Muted["B"] && m.C.Journal.Entries.Count == 2, "an unplugged first microphone does not stop the new default from being muted");
    Check(m.C.Set("microphone", false) != null && !m.Mic.Muted["B"] && m.Mic.Muted["A"] && m.C.Journal.Entries.Single().Before.Identity == "A", "turning off unmutes what it can reach and keeps the unplugged device pending");
    m.Mic.Unplugged.Clear(); Check(m.C.RestoreAll() == null && !m.Mic.Muted["A"], "the unplugged device is unmuted once it is back");
    // Links: a link may add the new default, but cannot bring the end of an existing mute forward or unmute anything.
    m = Mics("mic-link"); m.C.Set("microphone", true); m.Mic.Defaults = ["B"];
    Check(m.C.Set("microphone", true, minutes: 1, fromLink: true) == null && m.Mic.Muted["B"] && m.C.Journal.Entries.Count == 2 && m.C.Journal.Entries.All(e => e.Deadline == null && e.Owner == "manual"), "a link can mute the new default but it joins the existing mute, which has no end");
    m.C.Tick(DateTimeOffset.UtcNow.AddMinutes(5)); Check(m.Mic.Muted["A"] && m.Mic.Muted["B"], "both stay muted after the link's minutes have passed");
    Check(m.C.RestoreAll(fromLink: true) != null && m.Mic.Muted["A"] && m.Mic.Muted["B"] && m.C.Set("microphone", false, fromLink: true) != null && m.Mic.Unmutes == 0, "a link still cannot unmute either device");
    m.C.RestoreAll();
    // Recording Mode: both devices follow one owner, whichever came first.
    m = Mics("mic-recording", "microphone"); m.C.StartRecording(); m.Mic.Defaults = ["B"];
    Check(m.C.Set("microphone", true) == null && m.C.Journal.Entries.All(e => e.Owner == "manual") && m.C.StopRecording() == null && m.Mic.Muted["A"] && m.Mic.Muted["B"], "the user's own request takes both devices out of Recording Mode's hands");
    m.C.RestoreAll(); m.Mic.Defaults = ["A"]; m.C.StartRecording(); m.Mic.Defaults = ["B"]; m.C.StopRecording(fromLink: true);
    Check(m.Mic.Muted["A"] && m.C.Journal.Entries.Single().Owner == "manual", "a mute kept by a link's recording-stop is manual");
    m.C.StartRecording();
    Check(m.Mic.Muted["B"] && m.C.Journal.Entries.Count == 2 && m.C.Journal.Entries.All(e => e.Owner == "manual") && m.C.StopRecording() == null && m.Mic.Muted["A"] && m.Mic.Muted["B"], "Recording Mode adds the new default to a manual mute without taking it over, so its stop unmutes neither");
    Check(m.C.Set("microphone", false) == null && !m.Mic.Muted["A"] && !m.Mic.Muted["B"] && m.Mic.Mutes == m.Mic.Unmutes, "the user's off then unmutes both");
    m.C.StartRecording(); m.Mic.Defaults = ["C"]; m.C.Set("microphone", true, "recording");
    Check(m.C.Journal.Entries.Count(e => e.Owner == "recording") == 2 && m.C.StopRecording() == null && m.Mic.Muted.Values.All(v => !v) && m.C.Journal.Entries.Count == 0, "two devices muted for Recording Mode are unmuted together when it stops");
    // Adjacent behaviour that must not change: an interrupted change still blocks, and nothing is written.
    m = Mics("mic-ambiguous"); m.C.Set("microphone", true); m.C.Journal.Entries.Single().Phase = "prepared"; m.Mic.Defaults = ["B"]; int micWrites = m.Mic.Writes;
    Check(m.C.Set("microphone", true) != null && !m.Mic.Muted["B"] && m.Mic.Writes == micWrites && m.C.Journal.Entries.Count == 1, "an interrupted microphone change still blocks a new mute");
    m = Mics("mic-undone"); m.C.Set("microphone", true); m.Mic.Muted["A"] = false; m.Mic.Defaults = ["B"];
    Check(m.C.Set("microphone", true) == null && m.Mic.Muted["B"] && !m.Mic.Muted["A"] && m.C.Journal.Entries.Single().Before.Identity == "B", "a first mute the user undid is dropped, not re-applied, when the new default is muted");
    m.C.RestoreAll();

    // B4. "Until" a clock time ends the current change only; the switch's usual duration is left alone.
    var (until, ua, _) = Create("until"); until.Preferences.Minutes["keepAwake"] = 120; var untilNow = DateTimeOffset.UtcNow;
    until.Set("keepAwake", true, minutes: until.Preferences.Minutes["keepAwake"]); var tomorrow = new DateTimeOffset(untilNow.AddHours(15).Ticks, TimeSpan.Zero);
    Check(until.SetDeadlineUntil("keepAwake", tomorrow) == null && until.Journal.Entries.Single().Deadline == tomorrow && until.Preferences.Minutes["keepAwake"] == 120, "an until time is applied to the change that is on and the usual duration stays 120 minutes");
    until.Tick(untilNow.AddHours(3)); Check(ua.State.On, "the change outlives its usual duration when an until time was chosen");
    until.Tick(untilNow.AddHours(16)); Check(!ua.State.On && until.Journal.Entries.Count == 0, "the change ends at the until time");
    until.Set("keepAwake", true, minutes: until.Preferences.Minutes["keepAwake"]);
    Check(until.Journal.Entries.Single().Deadline < untilNow.AddMinutes(125), "the next time the switch is turned on it runs for its usual duration again");
    Check(until.SetDeadlineUntil("keepAwake", untilNow.AddMinutes(-1)) != null && until.Journal.Entries.Single().Deadline > untilNow, "an until time in the past is refused and the timer is unchanged");
    until.RestoreAll();
    Check(until.SetDeadlineUntil("keepAwake", tomorrow) != null && until.Journal.Entries.Count == 0 && !ua.State.On, "an until time for a switch that is off changes nothing");
    var local = new DateTimeOffset(2030, 1, 1, 9, 0, 0, TimeSpan.FromHours(5.5));
    Check(until.Set("keepAwake", true, minutes: 120, until: local) == null && until.Journal.Entries.Single().Deadline == local && until.Journal.Entries.Single().Deadline!.Value.Offset == TimeSpan.Zero, "a change can be started with an until time, stored in UTC, which wins over the duration");
    Check(until.Set("keepAwake", true, minutes: 5) == null && until.Journal.Entries.Single().Deadline < untilNow.AddMinutes(10) && until.SetDeadline("keepAwake", 0) == null && until.Journal.Entries.Single().Deadline == null, "relative presets still replace the timer afterwards");
    until.RestoreAll();

    // B8. A global shortcut needs Ctrl, Alt or Win, and may use a function key.
    Check(!Commands.TryHotkey("Shift+A", out _, out _) && !Commands.TryHotkey("A", out _, out _) && !Commands.TryHotkey("F5", out _, out _) && !Commands.TryHotkey("Shift+F5", out _, out _), "Shift or no modifier at all is refused, also for function keys");
    Check(Commands.TryHotkey("Win+F24", out uint winMods, out uint f24) && winMods == 8 && f24 == 0x87 && Commands.TryHotkey("ctrl+shift+f12", out uint csMods, out uint f12) && csMods == 6 && f12 == 0x7B && Commands.TryHotkey("Alt+Shift+F4", out _, out uint f4) && f4 == 0x73, "F1 to F24 map to their virtual keys with any accepted modifier");
    Check(!Commands.TryHotkey("Ctrl+F25", out _, out _) && !Commands.TryHotkey("Ctrl+F0", out _, out _) && !Commands.TryHotkey("Ctrl+FX", out _, out _) && !Commands.TryHotkey("Ctrl+F1+F2", out _, out _) && !Commands.TryHotkey("Ctrl+A+B", out _, out _) && !Commands.TryHotkey("Ctrl+", out _, out _) && !Commands.TryHotkey("", out _, out _), "keys outside the supported set and two keys are refused");
    Check(Commands.TryHotkey("Ctrl+Alt+L", out uint lMods, out uint l) && lMods == 3 && l == 'L' && Commands.TryHotkey("Alt+Shift+7", out uint aMods, out uint seven) && aMods == 5 && seven == '7' && Commands.TryHotkey("Ctrl+Shift+F", out _, out uint letterF) && letterF == 'F', "letter and digit shortcuts, including the defaults, parse as before");
    Check(Commands.HotkeyProblem("Ctrl+Alt+R") == null && Commands.HotkeyProblem("Shift+A")!.Contains("Ctrl or Win") && Commands.HotkeyProblem("Ctrl+Home")!.Contains("F1 to F24") && Commands.HotkeyProblem("Shift+A") != Commands.HotkeyProblem("Ctrl+Home"), "a refused shortcut says what is wrong with it");
    Check(Commands.HotkeyAction("recording") == "Record scene" && Commands.HotkeyAction("panel") == "Open Poise" && Commands.HotkeyAction("dock") == "Hide Taskbar" && Commands.HotkeyAction("gone") == "gone" && new Preferences().Hotkeys.Values.All(v => Commands.HotkeyProblem(v) == null), "shortcut messages name the action, and the default shortcuts are valid");

    // B8, tightened in 0.4.0. Alt with a single key belongs to menus, and Shift with one is typing: a shortcut
    // needs Ctrl or Win, or Alt together with another modifier.
    Check(!Commands.TryHotkey("Alt+A", out _, out _) && !Commands.TryHotkey("Alt+7", out _, out _) && !Commands.TryHotkey("Alt+F4", out _, out _) && !Commands.TryHotkey("alt+r", out _, out _), "Alt with a single key is refused, also for digits and function keys");
    Check(Commands.TryHotkey("Alt+Shift+A", out uint asMods, out _) && asMods == 5 && Commands.TryHotkey("Ctrl+Alt+A", out uint caMods, out _) && caMods == 3 && Commands.TryHotkey("Alt+Win+A", out uint awMods, out _) && awMods == 9, "Alt together with another modifier is accepted");
    Check(Commands.TryHotkey("Ctrl+A", out uint cMods, out _) && cMods == 2 && Commands.TryHotkey("Win+A", out uint wMods, out _) && wMods == 8 && Commands.TryHotkey("Ctrl+Shift+A", out _, out _) && Commands.TryHotkey("Win+Shift+F3", out _, out _), "Ctrl or Win is enough by itself");
    Check(Commands.HotkeyProblem("Alt+A")!.Contains("menus") && Commands.HotkeyProblem("Alt+A") != Commands.HotkeyProblem("Shift+A") && Commands.HotkeyProblem("Alt+A") != Commands.HotkeyProblem("Ctrl+Home") && Commands.HotkeyProblem("Shift+A")!.Contains("typ"), "plain Alt and plain Shift each say why they are refused");

    // R4. Notices have a kind and a lifetime, and problems raised while the flyout is closed are shown outside it.
    var board = new NoticeBoard(); var t0 = new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    Check(!board.Post(NoticeKind.Success, "Everything restored.", t0, true) && board.Current(t0.AddSeconds(7), true)?.Text == "Everything restored." && board.Current(t0.AddSeconds(9), true) == null, "a success message is shown, then goes away by itself");
    Check(!board.Post(NoticeKind.Success, "Everything restored.", t0, false) && board.Current(t0.AddHours(3), true) == null, "a success message posted while the flyout was closed is not waiting there hours later");
    Check(board.Post(NoticeKind.Error, "The microphone could not be restored.", t0, false) && board.Current(t0.AddHours(3), false) is { Kind: NoticeKind.Error }, "an error raised while the flyout is closed is shown outside it and kept");
    Check(board.Current(t0.AddHours(3), true)?.Text == "The microphone could not be restored." && board.Current(t0.AddHours(3).AddSeconds(44), true) != null && board.Current(t0.AddHours(3).AddSeconds(46), true) == null, "an unseen error is still there when the flyout opens, then expires after it has been seen");
    Check(!board.Post(NoticeKind.Error, "Disk full.", t0, true) && board.Current(t0.AddSeconds(44), true) != null && board.Current(t0.AddSeconds(46), true) == null, "an error raised while the flyout is open is not repeated outside it, and expires");
    board = new NoticeBoard();
    Check(board.Post(NoticeKind.Error, "Timer restore failed.", t0, false) && !board.Post(NoticeKind.Error, "Timer restore failed.", t0.AddMinutes(1), false) && !board.Post(NoticeKind.Error, "Timer restore failed.", t0.AddMinutes(9), false) && board.Post(NoticeKind.Error, "Timer restore failed.", t0.AddMinutes(11), false), "the same problem is shown outside the flyout once, then again only after ten minutes");
    Check(!board.Post(NoticeKind.Warning, "A link was refused: 1", t0.AddMinutes(11).AddSeconds(1), false) && board.Post(NoticeKind.Warning, "A link was refused: 2", t0.AddMinutes(11).AddSeconds(6), false) && board.Current(t0.AddMinutes(12), false)?.Text == "A link was refused: 2", "different problems in quick succession are shown outside the flyout at most once every few seconds");
    Check(!board.Post(NoticeKind.Info, "Timer set to 5 minutes.", t0.AddMinutes(12), false) && board.Current(t0.AddMinutes(12).AddSeconds(1), true)?.Kind == NoticeKind.Info && board.Current(t0.AddMinutes(12).AddSeconds(9), true)?.Text == "A link was refused: 2", "a brief message posted while the flyout is closed does not erase an unseen problem");
    Check(!board.Post(NoticeKind.Info, "No end selected.", t0.AddMinutes(13), true) && board.Current(t0.AddMinutes(13).AddSeconds(9), true) == null, "while the flyout is open the newest message replaces the previous one");
    board.Post(NoticeKind.Error, "Needs attention.", t0, true); board.Post(NoticeKind.Success, "", t0, true);
    Check(board.Current(t0, true) == null, "an empty message clears what the user is looking at");
    board.Post(NoticeKind.Error, "Needs attention.", t0, false); board.Post(NoticeKind.Success, null, t0, false);
    Check(board.Current(t0, false)?.Text == "Needs attention.", "an empty message does not clear a problem nobody has seen");
    board.Dismiss(); Check(board.Current(t0, true) == null && !board.Post(NoticeKind.Info, "Display configuration changed.", t0, false) && !board.Post(NoticeKind.Success, "Restored.", t0, false), "a notice can be dismissed, and brief kinds are never shown outside the flyout");

    // R1. Slow switches are read by a background pass into a cache; the pass only ever reads.
    var slowA = new ReadFake("microphone"); var slowB = new ReadFake("alertSounds"); var uiOwned = new Fake(store);
    var cache = new StateCache([slowA, uiOwned, slowB]);
    Check(cache.Get("microphone") == null && cache.Covers("microphone") && !cache.Covers("keepAwake") && cache.Ids.SequenceEqual(["microphone", "alertSounds"]), "only adapters marked for background reading are cached");
    Check(cache.Refresh() && cache.Get("microphone")!.Value!.On == false && cache.Get("alertSounds") != null && cache.Get("keepAwake") == null, "a pass publishes what it read, and leaves UI-owned switches to be read live");
    Check(!cache.Refresh() && slowA.Reads == 2 && slowA.Others == 0 && slowB.Others == 0 && uiOwned.Writes == 0, "a pass with nothing new reports no change, and never prepares or writes");
    slowA.State = new("mic", "1", true);
    Check(cache.Get("microphone")!.Value!.On == false && cache.Refresh() && cache.Get("microphone")!.Value!.On, "the cache keeps the last value until a pass sees the change");
    // The UI thread changed a switch while a pass was reading it: the pass must not put the older value back.
    slowA.DuringRead = () => { slowA.DuringRead = null; cache.Put("microphone", Result<Snapshot>.Success(new("mic", "live", false))); };
    cache.Refresh();
    Check(cache.Get("microphone")!.Value!.Value == "live", "a live read made during a pass is not overwritten by that pass");
    Check(cache.Refresh() && cache.Get("microphone")!.Value!.Value == "1", "the next pass replaces it as usual");
    cache.Put("keepAwake", Result<Snapshot>.Success(new("x", "1", true)));
    Check(cache.Get("keepAwake") == null, "a UI-owned switch is never cached, so it cannot go stale");
    slowA.Throw = true;
    Check(cache.Refresh() && cache.Get("microphone")!.Error != null && cache.Get("alertSounds")!.Ok && slowB.Reads == slowA.Reads, "a read that throws becomes a failed state and does not stop the rest of the pass");
    var (events, _, _) = Create("journal-event"); int journalWrites = 0, anyChange = 0; events.JournalChanged += () => journalWrites++; events.Changed += () => anyChange++;
    events.SavePreferences(); Check(journalWrites == 0 && anyChange == 1, "saving settings does not report a journal write");
    events.Set("keepAwake", true); Check(journalWrites > 0 && anyChange == journalWrites + 1, "every journal write is reported, alongside the existing change event"); events.RestoreAll();

    // R2. An adapter can say what it left out (windows running as administrator). That is a note, not an error.
    var noteStore = new FileStore(Path.Combine(root, "notes")); var apps = new NoteFake("otherApps") { Note = "2 windows running as administrator were left as they are." }; var plain = new Fake(noteStore);
    var noted = new Coordinator(noteStore, new Preferences { Recording = ["otherApps", "keepAwake"], Countdown = false }, [apps, plain]);
    Check(noted.TakeNote() == null && noted.Set("otherApps", true) == null && apps.State.On && noted.TakeNote() == apps.Note && noted.TakeNote() == null, "a successful change passes its note on once, and still reports success");
    noted.RestoreAll(); apps.FailWrite = true;
    Check(noted.Set("otherApps", true) != null && noted.TakeNote() == null, "a failed change reports its error, not the note");
    apps.FailWrite = false; noted.RestoreAll(); apps.NothingToDo = true;
    Check(noted.Set("otherApps", true) == null && noted.Journal.Entries.Count == 0 && noted.TakeNote() == apps.Note, "when everything was left out, nothing is recorded and the note explains why nothing happened");
    apps.NothingToDo = false;
    Check(noted.StartRecording() == null && noted.TakeNote() == apps.Note && plain.State.On, "Recording Mode passes on notes from its switches and reports success");
    Check(noted.StopRecording() == null && noted.TakeNote() == null && !apps.State.On, "restoring adds no note"); apps.Note = null;
    Check(noted.Set("otherApps", true) == null && noted.TakeNote() == null, "no note when nothing was left out"); noted.RestoreAll();

    // B7. The flyout is placed with the scale of the monitor it is going to, in that monitor's pixels.
    Check(Placement.Flyout(new(0, 0, 1920, 1040), 1.0) == (new PixelRect(1478, 298, 430, 730), 730.0), "at 100% the flyout sits where it always did: 12 units in from the bottom-right of the work area");
    Check(Placement.Flyout(new(2560, 0, 3840, 2100), 1.5) == (new PixelRect(5737, 987, 645, 1095), 730.0), "on a 150% monitor to the right it is the same size in units and larger in pixels");
    Check(Placement.Flyout(new(-1920, 200, 1920, 1040), 1.0).Bounds == new PixelRect(-442, 498, 430, 730) && Placement.Flyout(new(0, 0, 3840, 2100), 2.0).Bounds == new PixelRect(2956, 616, 860, 1460), "monitors left of the primary one and at 200% are handled");
    var small = Placement.Flyout(new(0, 0, 1366, 720), 1.25);
    Check(small.Height == 552 && small.Bounds == new PixelRect(813, 15, 538, 690), "on a small screen the flyout is as tall as the work area allows, with its margin");
    var tiny = Placement.Flyout(new(0, 0, 400, 300), 1.0);
    Check(tiny.Bounds == new PixelRect(0, 0, 400, 300) && tiny.Height == 300 && Placement.Flyout(new(0, 0, 1920, 1040), 0).Bounds == Placement.Flyout(new(0, 0, 1920, 1040), 1).Bounds, "a work area smaller than the flyout, or an unknown scale, still gives a rectangle inside it");
    // B6. Settings opens no larger than the work area, and a window is never left outside it.
    Check(Placement.Fit(840, 700, new(0, 0, 1366, 720), 1.25) == (840.0, 544.0) && Placement.Fit(840, 700, new(0, 0, 1920, 1040), 1.0) == (840.0, 700.0) && Placement.Fit(840, 700, new(0, 0, 1024, 728), 1.5) is { Width: < 683, Height: < 486 }, "Settings fits 1366x768 at 125%, keeps its size where there is room, and shrinks both ways when it must");
    Check(Placement.Into(new(-100, -40, 840, 700), new(0, 0, 1366, 720)) == new PixelRect(0, 0, 840, 700) && Placement.Into(new(900, 300, 1050, 875), new(0, 0, 1366, 720)) == new PixelRect(316, 0, 1050, 720) && Placement.Into(new(100, 100, 400, 300), new(0, 0, 1366, 720)) == new PixelRect(100, 100, 400, 300), "a window outside the work area is brought inside, and one already inside is not moved");

    // R6. While anything is waiting to be restored, Poise is set to start once at the next sign-in.
    var written = new List<string?>(); bool refuse = false; string recoverCommand = SignInRecovery.Command(@"C:\Program Files\Poise\Poise.exe");
    var (rec, _, _) = Create("sign-in"); var signIn = new SignInRecovery(value => { if (refuse) return false; written.Add(value); return true; }, recoverCommand);
    rec.JournalChanged += () => signIn.Update(rec.Journal);
    signIn.Update(rec.Journal);
    Check(recoverCommand == "\"C:\\Program Files\\Poise\\Poise.exe\" --background" && written.SequenceEqual([null]), "at startup with nothing pending, an entry left by an earlier run is removed");
    rec.Set("keepAwake", true);
    Check(written.SequenceEqual([null, recoverCommand]), "the entry is written before the first change is applied, and only once however often the journal is saved");
    rec.SetDeadline("keepAwake", 5); rec.Extend("keepAwake", 15);
    Check(written.Count == 2, "later journal writes with a change still pending do not touch the entry");
    rec.Set("keepAwake", false);
    Check(written.SequenceEqual([null, recoverCommand, null]), "the entry is removed once everything is restored");
    rec.Preferences.Recording = []; rec.StartRecording();
    Check(written.Last() == recoverCommand && rec.Journal.Entries.Count == 0, "Recording Mode with no changes yet still counts as something to recover");
    rec.StopRecording(); refuse = true; rec.Set("keepAwake", true); int beforeRetry = written.Count; refuse = false; rec.SetDeadline("keepAwake", 5);
    Check(written.Count == beforeRetry + 1 && written.Last() == recoverCommand, "an entry Windows refused is tried again at the next journal write");
    rec.RestoreAll(); Check(written.Last() == null, "and removed again after restore");
    // 0.4.0. The flyout's caption always says something: the reason, the state and its owner or end, or what the switch does.
    var capOn = Result<Snapshot>.Success(new("x", "1", true)); var capOff = Result<Snapshot>.Success(new("x", "0", false)); var capNow = new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    Check(SwitchCaption.Describe(Result<Snapshot>.Fail(FailureKind.Native, "No microphone is connected."), new JournalEntry { Error = "x" }, capNow, "hint") == "No microphone is connected." && SwitchCaption.Describe(capOn, new JournalEntry { Error = "x" }, capNow, "hint") == "Needs restoring" && SwitchCaption.Describe(capOff, new JournalEntry { Error = "x" }, capNow, "hint") == "Needs restoring", "the new caption puts the reason first, then a change that needs restoring");
    Check(SwitchCaption.Describe(capOn, null, capNow, "hint") == "On" && SwitchCaption.Describe(capOff, null, capNow, "Files stay where they are") == "Files stay where they are" && SwitchCaption.Describe(capOff, null, capNow) == "", "on says On, and off says what the switch does");
    Check(SwitchCaption.Describe(capOn, new JournalEntry { Owner = "recording" }, capNow) == "On · Record scene" && SwitchCaption.Describe(capOn, new JournalEntry { Owner = "manual" }, capNow) == "On" && SwitchCaption.Describe(capOn, new JournalEntry { Owner = "recording", Deadline = capNow.AddMinutes(30) }, capNow) == "On · off in 30 min", "a switch that is on says who turned it on, or when it ends");
    Check(SwitchCaption.Describe(capOn, new JournalEntry { Deadline = capNow.AddHours(2) }, capNow) == "On · off in 2 h" && SwitchCaption.Describe(capOn, new JournalEntry { Deadline = capNow.AddMinutes(95) }, capNow) == "On · off in 1 h 35 min" && SwitchCaption.Describe(capOn, new JournalEntry { Deadline = capNow.AddSeconds(20) }, capNow) == "On · off in 1 min" && SwitchCaption.Describe(capOn, new JournalEntry { Deadline = capNow.AddMinutes(-3) }, capNow) == "On · off in 0 min", "time left reads in hours and minutes and never rounds a running timer down to nothing");
    Check(SwitchCaption.Span(TimeSpan.FromMinutes(59)) == "59 min" && SwitchCaption.Span(TimeSpan.FromMinutes(60)) == "1 h" && SwitchCaption.Span(TimeSpan.FromMinutes(240)) == "4 h" && SwitchCaption.Span(TimeSpan.FromMinutes(61)) == "1 h 1 min", "spans of time");

    // 0.4.0. Theme colours meet WCAG 2.2 AA: 4.5:1 for text, 3:1 for control boundaries, state fills and focus rings.
    Check(Math.Abs(Contrast.Ratio("#000000", "#FFFFFF") - 21) < 0.001 && Math.Abs(Contrast.Ratio("#FFFFFF", "#000000") - 21) < 0.001 && Contrast.Ratio("#777777", "#777777") == 1 && Math.Abs(Contrast.Ratio("#767676", "#FFFFFF") - 4.54) < 0.01 && Math.Abs(Contrast.Ratio("#FF0000FF", "#FFFFFF") - 8.59) < 0.01, "contrast ratios match the WCAG formula");
    var passing = Contrast.Tokens.ToDictionary(t => t, t => t is "Bg" or "Surface" or "Raised" or "Accent" or "WarnBg" ? "#000000" : "#FFFFFF"); passing["OnAccent"] = "#000000"; passing["Accent"] = "#FFFFFF";
    Check(Contrast.Problems("t", passing).Count == 0, "a theme whose pairs all have enough contrast passes");
    var failing = new Dictionary<string, string>(passing) { ["Muted"] = "#555555" }; failing.Remove("Focus"); failing["Extra"] = "#123456";
    var found = Contrast.Problems("t", failing);
    Check(found.Count(p => p.Contains("Muted")) == 3 && found.Any(p => p.Contains("no colour for Focus")) && found.Any(p => p.Contains("Extra")) && found.Count == 5, "low contrast, a missing token and an unknown token are each reported");
    string repo = AppContext.BaseDirectory; while (repo != null && !File.Exists(Path.Combine(repo, "Poise.slnx"))) repo = Path.GetDirectoryName(repo)!;
    Check(repo != null, "the token files are found from the test's folder");
    foreach (string theme in new[] { "Dark", "Light" })
    {
        string xaml = File.ReadAllText(Path.Combine(repo!, "src", "Poise.Desktop", "Presentation", $"Tokens.{theme}.xaml"));
        var colours = System.Text.RegularExpressions.Regex.Matches(xaml, "<SolidColorBrush x:Key=\"(\\w+)\" Color=\"(#[0-9A-Fa-f]{6})\"/>").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var problems = Contrast.Problems(theme, colours);
        Check(problems.Count == 0 && colours.Count == Contrast.Tokens.Length && System.Text.RegularExpressions.Regex.Matches(xaml, "x:Key=").Count == colours.Count, theme + " theme colours: " + (problems.Count == 0 ? "every token is defined once as an opaque colour" : string.Join("; ", problems)));
    }
    // 0.4.0. Files written by 0.3.0 are read as they are: nothing is rewritten, nothing is backed up, nothing is lost.
    // The new shell lists five of these switches as Windows-managed shortcuts and tightens shortcuts, but what is on disk stays.
    var f3 = new FileStore(Path.Combine(root, "fixture-0.3.0"));
    foreach (string file in new[] { "preferences.json", "journal.json" }) File.Copy(Path.Combine(fixtures, "0.3.0", file), f3.PathOf(file));
    byte[] p3 = File.ReadAllBytes(f3.PathOf("preferences.json")), j3 = File.ReadAllBytes(f3.PathOf("journal.json"));
    var pref3 = Schema.LoadPreferences(f3, out string? notice3);
    Check(notice3 == null && File.ReadAllBytes(f3.PathOf("preferences.json")).SequenceEqual(p3) && Directory.GetFiles(f3.Root).Length == 2, "0.3.0 settings load without being rewritten or backed up");
    Check(pref3.Version == Schema.Current && pref3.Layout == "List" && pref3.Theme == "System" && pref3.UsageOrder && !pref3.Countdown && pref3.RecordingMinutes == 90 && pref3.WelcomeDone && pref3.Look == "Gradient" && pref3.Color == "#264C7E" && pref3.Color2 == "#6EC9EF" && pref3.SpotlightShape == "Band" && pref3.SpotlightSize == 220 && pref3.Dim == 0.5 && pref3.Blur == 20 && pref3.Angle == 135 && pref3.RecordingResolution == "1920 × 1080", "0.3.0 settings keep every value");
    Check(pref3.Order.Count == 16 && pref3.Order[0] == "keepAwake" && pref3.Order.Contains("trayIcons") && pref3.Recording.SequenceEqual(["desktopIcons", "backdrop", "keepAwake", "microphone", "doNotDisturb"]) && pref3.KeptApps.SequenceEqual(["obs64", "Teams", "POWERPNT"]) && pref3.Uses["keepAwake"] == 12 && pref3.Minutes["microphone"] == 30, "0.3.0 order, Recording Mode members, kept apps, use counts and durations are kept, including entries for what Windows manages");
    Check(pref3.Shelves["keyboardLock"] == "Under Show all" && pref3.Shelves["spotlight"] == "Hidden" && pref3.Shelves["nightLight"] == "Hidden" && pref3.Shelves.Count == 4 && Preferences.ShelfNames.SequenceEqual(["Shown", "Under Show all", "Hidden"]), "0.3.0 shelves keep their stored names; only what the screen calls them changed");
    Check(pref3.Hotkeys.Count == 5 && pref3.Hotkeys["taskbar"] == "Alt+T" && pref3.Hotkeys["trayIcons"] == "Ctrl+Alt+I" && Commands.HotkeyProblem(pref3.Hotkeys["taskbar"])!.Contains("menus") && Commands.HotkeyProblem(pref3.Hotkeys["microphone"]) == null && Commands.HotkeyAction("taskbar") == "Hide Taskbar", "a 0.3.0 shortcut the new rule refuses stays in the file and is reported by name, not dropped");
    var journal3 = Schema.LoadJournal(f3);
    Check(File.ReadAllBytes(f3.PathOf("journal.json")).SequenceEqual(j3) && Directory.GetFiles(f3.Root).Length == 2 && journal3.Recording && journal3.Entries.Count == 2 && journal3.Entries[0].Switch == "taskbar" && journal3.Entries[0].Owner == "recording" && journal3.Entries[1].Error == "A microphone Poise muted is disconnected." && journal3.Entries[1].Deadline == new DateTimeOffset(2026, 11, 29, 8, 30, 0, TimeSpan.Zero) && journal3.Entries[1].Before.Identity.Contains('|'), "a 0.3.0 journal with pending changes loads without being rewritten");
    var rows3 = journal3.Entries.Select(e => SwitchCaption.Describe(Result<Snapshot>.Success(e.After), e, new DateTimeOffset(2026, 11, 29, 8, 10, 0, TimeSpan.Zero))).ToArray();
    Check(rows3.SequenceEqual(["On · Record scene", "Needs restoring"]), "and its pending changes read correctly in the new captions");

    // --- 0.5.0: scenes ---
    // Recording Mode becomes the Record scene. Its settings stay in the members Recording Mode used, so files from
    // every earlier version are the Record scene exactly, without being rewritten, and the journal of a session
    // that was interrupted under an earlier version is still restored.
    var store4 = new FileStore(Path.Combine(root, "fixture-0.4.0"));
    foreach (string file in new[] { "preferences.json", "journal.json" }) File.Copy(Path.Combine(fixtures, "0.4.0", file), store4.PathOf(file));
    byte[] p4 = File.ReadAllBytes(store4.PathOf("preferences.json")), j4 = File.ReadAllBytes(store4.PathOf("journal.json"));
    var pref4 = Schema.LoadPreferences(store4, out string? notice4);
    Check(notice4 == null && File.ReadAllBytes(store4.PathOf("preferences.json")).SequenceEqual(p4) && Directory.GetFiles(store4.Root).Length == 2, "0.4.0 settings load without being rewritten or backed up");
    Check(pref4.Record is { Id: "record", Name: "Record", Countdown: false, Minutes: 25, Resolution: "1280 × 720" } && pref4.Record.Switches.SequenceEqual(["desktopIcons", "keepAwake", "microphone", "spotlight", "nightLight"]) && pref4.Hotkeys[pref4.Record.Owner] == "Ctrl+Shift+F8", "0.4.0 Recording Mode is the Record scene exactly: switches, countdown, time limit, resolution and shortcut");
    Check(pref4.AllScenes().Select(x => x.Id).SequenceEqual(["record", "present", "focus"]) && pref4.FindScene("present")!.Switches.SequenceEqual(Scene.Default("present").Switches) && pref4.FindScene("FOCUS")!.Switches.SequenceEqual(["otherApps", "taskbar", "alertSounds"]) && pref4.SelectedScene().Id == "record", "a file from before scenes gets Present and Focus as they come, and Record stays selected");
    Check(pref4.Layout == "Compact" && pref4.Theme == "Light" && pref4.UsageOrder && pref4.WelcomeDone && pref4.KeptApps.SequenceEqual(["obs64", "POWERPNT", "Code"]) && pref4.Shelves["spotlight"] == "Under Show all" && pref4.Minutes["microphone"] == 30 && pref4.Hotkeys["microphone"] == "Ctrl+Alt+M" && pref4.Look == "Color" && pref4.SpotlightShape == "Square" && pref4.Confirmations && pref4.TrayStatus && pref4.BackdropDisplay == "All" && pref4.SpotlightDisplay == "All", "0.4.0 settings that have nothing to do with scenes are unchanged, and the new ones start at their defaults");
    Fake[] Interrupted(FileStore s) => [.. new[] { "darkMode", "recordingResolution", "desktopIcons", "keepAwake", "microphone", "spotlight" }.Select(id => new Fake(s, id) { State = new("fake-" + id, "1", true) })];
    var fakes4 = Interrupted(store4); var c4 = new Coordinator(store4, pref4, fakes4);
    Check(File.ReadAllBytes(store4.PathOf("journal.json")).SequenceEqual(j4) && c4.Journal.Recording && c4.Journal.Scene == null && c4.Journal.RunningScene == "record" && c4.RunningScene == pref4.Record && c4.RunningSceneName == "Record" && c4.Journal.Entries.Count == 6 && c4.Journal.Entries.Count(e => e.Owner == "recording") == 5, "a 0.4.0 journal with Recording Mode on loads untouched, as the Record scene running");
    Check(c4.Journal.Entries.All(e => Scene.IsOwner(e.Owner) == (e.Owner == "recording")) && pref4.SceneName("recording") == "Record" && SwitchCaption.Describe(Result<Snapshot>.Success(fakes4[3].State), c4.Pending("keepAwake"), DateTimeOffset.UtcNow, "", pref4.SceneName(c4.Pending("keepAwake")!.Owner)) == "On · Record scene", "entries owned by Recording Mode read as owned by the Record scene");
    Check(c4.RestoreAll() == null && fakes4.All(f => !f.State.On) && c4.Journal.Entries.Count == 0 && !c4.Journal.Recording && c4.Journal.RunningScene == null, "the interrupted 0.4.0 session is restored at the next start: every pending change, whoever owned it");
    var store4b = new FileStore(Path.Combine(root, "fixture-0.4.0-stop"));
    foreach (string file in new[] { "preferences.json", "journal.json" }) File.Copy(Path.Combine(fixtures, "0.4.0", file), store4b.PathOf(file));
    var fakes4b = Interrupted(store4b); var c4b = new Coordinator(store4b, Schema.LoadPreferences(store4b, out _), fakes4b);
    Check(c4b.StopScene() == null && fakes4b.Skip(1).All(f => !f.State.On) && fakes4b[0].State.On && c4b.Journal.Entries.Single() is { Switch: "darkMode", Owner: "manual", Deadline: not null }, "stopping the Record scene puts back what Recording Mode turned on and leaves the user's own change and its timer");
    using (var wrote = JsonDocument.Parse(File.ReadAllText(store4b.PathOf("journal.json"))))
        Check(wrote.RootElement.GetProperty("Version").GetInt32() == 1 && wrote.RootElement.GetProperty("Identifiers").GetInt32() == 2 && !wrote.RootElement.GetProperty("Recording").GetBoolean() && wrote.RootElement.GetProperty("Scene").ValueKind == JsonValueKind.Null, "the journal this version writes keeps the structure and identifier scheme earlier versions accept");
    // Every earlier release: the Record scene is what the file's own members say, under the current names.
    foreach (string version in new[] { "0.1.2", "0.2.0", "0.2.1", "0.3.0", "0.4.0" })
    {
        var fs = new FileStore(Path.Combine(root, "scene-fixture-" + version));
        foreach (string file in new[] { "preferences.json", "journal.json" }) File.Copy(Path.Combine(fixtures, version, file), fs.PathOf(file));
        using var raw = JsonDocument.Parse(File.ReadAllText(fs.PathOf("preferences.json"))); var r = raw.RootElement;
        using var rawJournal = JsonDocument.Parse(File.ReadAllText(fs.PathOf("journal.json")));
        var fp = Schema.LoadPreferences(fs, out _); var fc = new Coordinator(fs, fp, []);
        string[] members = [.. r.GetProperty("Recording").EnumerateArray().Select(e => Schema.Id(e.GetString()!))];
        Check(fp.Record.Switches.SequenceEqual(members) && fp.Record.Countdown == r.GetProperty("Countdown").GetBoolean() && fp.Record.Minutes == r.GetProperty("RecordingMinutes").GetInt32() && fp.Record.Resolution == (r.TryGetProperty("RecordingResolution", out var resEl) ? resEl.GetString() : "As it is") && fp.Hotkeys["recording"] == r.GetProperty("Hotkeys").GetProperty("recording").GetString(), version + " Recording Mode settings become the Record scene, exactly");
        Check(fp.Scenes.Select(x => x.Id).SequenceEqual(["present", "focus"]) && fc.Journal.RunningScene == (rawJournal.RootElement.GetProperty("Recording").GetBoolean() ? "record" : null) && fc.Journal.Entries.Where(e => e.Owner == "recording").All(e => fp.SceneName(e.Owner) == "Record"), version + " files get the built-in scenes, and a recording in its journal is the Record scene");
    }
    // What this version writes: Record in the members earlier versions read, everything else under Scenes.
    var sceneStore = new FileStore(Path.Combine(root, "scenes-wrote")); var sp = new Preferences();
    sp.Record.Switches = ["keepAwake", "microphone"]; sp.Record.Countdown = false; sp.Record.Minutes = 20; sp.Record.Resolution = "1920 × 1080";
    var made = sp.AddScene("  Deep work "); Check(made.Ok && made.Value is { Name: "Deep work", IsBuiltIn: false, Countdown: false } && made.Value.Id.StartsWith("scene-") && made.Value.Owner == "scene:" + made.Value.Id && sp.AllScenes().Count == 4, "a new scene is added after the built-in ones, with its own identifier and owner");
    made.Value!.Switches = ["otherApps", "keepAwake"]; made.Value.Minutes = 50; sp.Hotkeys[made.Value.Owner] = "Ctrl+Alt+D"; sp.FindScene("present")!.Switches = ["spotlight"]; sp.CurrentScene = made.Value.Id;
    sceneStore.Save("preferences.json", sp);
    using (var saved = JsonDocument.Parse(File.ReadAllText(sceneStore.PathOf("preferences.json"))))
    {
        var r = saved.RootElement;
        Check(r.GetProperty("Version").GetInt32() == 2 && r.GetProperty("Recording").EnumerateArray().Select(e => e.GetString()).SequenceEqual(["keepAwake", "microphone"]) && !r.GetProperty("Countdown").GetBoolean() && r.GetProperty("RecordingMinutes").GetInt32() == 20 && r.GetProperty("RecordingResolution").GetString() == "1920 × 1080" && !r.TryGetProperty("Record", out _), "the Record scene is saved in the members every earlier version reads as Recording Mode");
        Check(r.GetProperty("Scenes").EnumerateArray().Select(e => e.GetProperty("Id").GetString()).SequenceEqual(["present", "focus", made.Value.Id]) && r.GetProperty("CurrentScene").GetString() == made.Value.Id, "the other scenes are saved under a member earlier versions ignore");
    }
    var sp2 = Schema.LoadPreferences(sceneStore, out string? sceneNotice);
    Check(sceneNotice == null && Directory.GetFiles(sceneStore.Root).Length == 1 && sp2.Record.Switches.SequenceEqual(["keepAwake", "microphone"]) && sp2.Record is { Countdown: false, Minutes: 20, Resolution: "1920 × 1080" } && sp2.FindScene("deep WORK") is { Minutes: 50 } back && back.Switches.SequenceEqual(["otherApps", "keepAwake"]) && sp2.FindScene("present")!.Switches.SequenceEqual(["spotlight"]) && sp2.SelectedScene() == back && sp2.Hotkeys[back.Owner] == "Ctrl+Alt+D", "scenes are read back as they were saved, without another rewrite");
    // An earlier version that saves this file drops what it does not know. Record survives; the rest start again.
    var downgraded = new FileStore(Path.Combine(root, "scenes-downgraded")); string withScenes = File.ReadAllText(sceneStore.PathOf("preferences.json"));
    using (var whole = JsonDocument.Parse(withScenes))
        File.WriteAllText(downgraded.PathOf("preferences.json"), JsonSerializer.Serialize(whole.RootElement.EnumerateObject().Where(m => m.Name is not ("Scenes" or "CurrentScene" or "Confirmations" or "TrayStatus" or "BackdropDisplay" or "BackdropDisplayName" or "SpotlightDisplay" or "SpotlightDisplayName")).ToDictionary(m => m.Name, m => m.Value), FileStore.Json));
    var sp3 = Schema.LoadPreferences(downgraded, out _);
    Check(sp3.Record.Switches.SequenceEqual(["keepAwake", "microphone"]) && sp3.Record.Minutes == 20 && sp3.Scenes.Select(x => x.Id).SequenceEqual(["present", "focus"]) && sp3.FindScene("present")!.Switches.SequenceEqual(Scene.Default("present").Switches) && sp3.SelectedScene().Id == "record" && sp3.Hotkeys.ContainsKey("scene:" + made.Value.Id), "a file an earlier version wrote back still has the Record scene; the others return to how they come");
    // A damaged or hand-edited list of scenes is made whole without losing what can be kept.
    var odd = new FileStore(Path.Combine(root, "scenes-damaged"));
    File.WriteAllText(odd.PathOf("preferences.json"), "{\"Version\":2,\"Recording\":[\"dock\"],\"CurrentScene\":\"gone\",\"BackdropDisplay\":\"Sideways\",\"SpotlightDisplay\":null,\"BackdropDisplayName\":null,\"Scenes\":[null,{\"Id\":\"record\",\"Name\":\"Mine\",\"Switches\":[\"microphone\"]},{\"Id\":\"present\",\"Name\":\"Renamed\",\"Switches\":null,\"Minutes\":-5,\"Resolution\":null},{\"Id\":\"x1\",\"Name\":\"Present\",\"Switches\":[\"menuBar\",\"keepAwake\",\"keepAwake\",null]},{\"Id\":\"x1\",\"Name\":\"Twin\"},{\"Id\":\"\",\"Name\":\"Nameless\"},{\"Id\":\"x2\",\"Name\":null,\"Minutes\":99999999}]}");
    var op = Schema.LoadPreferences(odd, out _);
    Check(op.AllScenes().Select(x => x.Id).SequenceEqual(["record", "present", "focus", "x1", "x2"]) && op.Record.Switches.SequenceEqual(["taskbar"]) && op.Record.Name == "Record", "nothing in the list can take Record's place, a missing built-in scene is put back, and duplicates and empty entries are dropped");
    Check(op.FindScene("present") is { Name: "Present", Minutes: 0, Resolution: "As it is", Switches.Count: 0 } && op.Scenes[2] is { Name: "Present 2" } x1 && x1.Switches.SequenceEqual(["trayIcons", "keepAwake"]) && op.Scenes[3] is { Name: "x2", Minutes: Commands.MaxMinutes } && op.CurrentScene == "record" && op.BackdropDisplay == "All" && op.SpotlightDisplay == "All" && op.BackdropDisplayName == "", "built-in scenes keep their names, a name used twice is numbered, old switch names are renamed, and values are put in range");

    // Scene rules: one at a time, each owning what it turned on.
    (Coordinator C, Dictionary<string, Fake> A, Preferences P) Stage(string name, params string[] ids)
    {
        var st = new FileStore(Path.Combine(root, name)); var prefs = new Preferences { Recording = ["keepAwake"], Countdown = false };
        var map = ids.ToDictionary(id => id, id => new Fake(st, id));
        return (new Coordinator(st, prefs, map.Values), map, prefs);
    }
    var sc = Stage("scene-rules", "keepAwake", "spotlight", "microphone", "otherApps", "taskbar", "recordingResolution");
    sc.P.FindScene("present")!.Switches = ["spotlight", "microphone"]; sc.P.FindScene("focus")!.Switches = ["otherApps", "taskbar"];
    Check(sc.C.StartScene("Present") == null && sc.C.Journal is { Recording: true, Scene: "present", RunningScene: "present" } && sc.C.RunningSceneName == "Present" && sc.A["spotlight"].State.On && sc.A["microphone"].State.On && !sc.A["keepAwake"].State.On && sc.C.Journal.Entries.Count == 2 && sc.C.Journal.Entries.All(e => e.Owner == "scene:present"), "a scene turns on its own switches and owns them under its own name");
    Check(SwitchCaption.Describe(Result<Snapshot>.Success(sc.A["spotlight"].State), sc.C.Pending("spotlight"), DateTimeOffset.UtcNow) == "On · Present scene" && SwitchCaption.Describe(capOn, new JournalEntry { Owner = "scene:scene-1a2b" }, capNow, "", "Deep work") == "On · Deep work scene" && SwitchCaption.Describe(capOn, new JournalEntry { Owner = "scene:scene-1a2b" }, capNow) == "On · a scene" && SwitchCaption.Describe(capOn, new JournalEntry { Owner = "scene:" }, capNow) == "On", "a switch a scene turned on names that scene");
    string? second = sc.C.StartScene("focus");
    Check(second != null && second.Contains("Present") && second.Contains("Focus") && second.Contains("Stop it") && sc.C.Journal.RunningScene == "present" && sc.A["spotlight"].State.On && sc.A["microphone"].State.On && !sc.A["otherApps"].State.On && !sc.A["taskbar"].State.On && sc.C.Journal.Entries.Count == 2, "starting a second scene is refused with a message naming both, and the first is not stopped");
    Check(sc.C.StartRecording() is string viaOld && viaOld.Contains("Present") && !sc.A["keepAwake"].State.On && sc.C.Journal.RunningScene == "present", "recording-start is the Record scene, so it is refused the same way while another scene runs");
    Check(sc.C.StopRecording() is string notRecord && notRecord.Contains("Present") && notRecord.Contains("scene-stop") && sc.C.Journal.RunningScene == "present" && sc.A["spotlight"].State.On, "recording-stop stops the Record scene only, and says which scene is running instead");
    Check(sc.C.StartScene("PRESENT") == null && sc.C.Journal.Entries.Count == 2 && sc.A["spotlight"].Writes == 1, "starting the scene that is already running changes nothing");
    Check(sc.C.Set("spotlight", true, "manual", 5) == null && sc.C.StopScene() == null && sc.C.Journal is { Recording: false, Scene: null, RunningScene: null } && sc.A["spotlight"].State.On && !sc.A["microphone"].State.On && sc.C.Journal.Entries.Single() is { Switch: "spotlight", Owner: "manual" }, "stopping a scene puts back what it owns and leaves what the user took over"); sc.C.RestoreAll();
    Check(sc.C.StartScene("focus") == null && sc.A["otherApps"].State.On && sc.C.StartScene("record") != null && sc.C.StopScene() == null && sc.C.StartScene("record") == null && sc.A["keepAwake"].State.On && sc.C.Journal.Entries.Single().Owner == "recording" && sc.C.StopRecording() == null && !sc.A["keepAwake"].State.On, "once a scene is stopped another can start, and recording-stop stops Record");
    Check(sc.C.StartScene("nowhere") is string noScene && noScene.Contains("nowhere") && !sc.C.Journal.Recording && sc.C.StartScene("") != null && sc.C.Journal.Entries.Count == 0, "an unknown scene is refused by name and nothing changes");
    sc.P.FindScene("focus")!.Minutes = 30; sc.C.StartScene("focus");
    var focusEnd = sc.C.Journal.RecordingEnd ?? default;
    Check(focusEnd > DateTimeOffset.UtcNow.AddMinutes(29) && focusEnd < DateTimeOffset.UtcNow.AddMinutes(31) && sc.C.Tick(DateTimeOffset.UtcNow.AddMinutes(10)) == null && sc.C.Journal.Recording, "a scene uses its own time limit");
    sc.C.ExtendScene(15);
    Check(sc.C.Journal.RecordingEnd > focusEnd.AddMinutes(14) && sc.C.Tick(DateTimeOffset.UtcNow.AddMinutes(50)) == null && !sc.C.Journal.Recording && sc.C.Journal.Scene == null && !sc.A["otherApps"].State.On && sc.C.Journal.Entries.Count == 0, "more time can be added, and the scene stops and restores when its limit passes");
    Check(sc.C.StartScene("present", 0) == null && sc.C.Journal.RecordingEnd == null && sc.C.StartScene("focus", 5) != null && sc.C.Journal.RecordingEnd == null, "a time given with the command replaces the scene's own, and a refused start changes no timer"); sc.C.StopScene();
    sc.P.FindScene("present")!.Resolution = "1280 × 720";
    Check(sc.C.SceneChanges(sc.P.FindScene("present")!) == 3 && sc.C.SceneChanges(new Scene { Switches = ["keepAwake", "keepAwake", "nightLight"] }) == 1 && sc.C.StartScene("present") == null && sc.A["recordingResolution"].State.On && sc.C.Pending("recordingResolution")!.Owner == "scene:present" && sc.C.StopScene() == null && !sc.A["recordingResolution"].State.On, "a scene applies and restores its own display resolution, and counts what it would change");
    // A change a scene could not put back still belongs to it, and blocks the next scene until it is dealt with.
    sc.P.FindScene("present")!.Resolution = "As it is"; sc.C.StartScene("present"); sc.A["microphone"].FailWrite = true;
    Check(sc.C.StopScene() != null && sc.C.Journal.Entries.Single() is { Switch: "microphone", Owner: "scene:present", Error: not null } && !sc.C.Journal.Recording, "a change a scene could not restore stays pending under that scene");
    Check(sc.C.StartScene("focus") is string blockedBy && blockedBy.Contains("Present") && !sc.C.Journal.Recording && !sc.A["otherApps"].State.On && sc.C.StartRecording() != null, "and blocks every scene, with a message that names the scene it came from");
    sc.A["microphone"].FailWrite = false;
    Check(sc.C.Retry("microphone") == null && sc.C.StartScene("focus") == null && sc.C.StopScene() == null, "until it is restored (or forgotten)");
    // The running scene can outlive its settings (another version saved the file): it is still named and still stops.
    sc.C.StartScene("present"); sc.P.Scenes.RemoveAll(x => x.Id == "present");
    Check(sc.C.RunningScene == null && sc.C.RunningSceneName == "Present" && sc.C.StopScene() == null && !sc.A["spotlight"].State.On && sc.C.Journal.Entries.Count == 0, "a running scene that settings no longer list is still named and still stops");
    sc.P.Normalize();
    // Creating, renaming, deleting and resetting.
    var rules = new Preferences();
    Check(rules.SceneNameProblem("") != null && rules.SceneNameProblem("   ") != null && rules.SceneNameProblem(new string('x', Scene.MaxName + 1)) != null && rules.SceneNameProblem("record") != null && rules.SceneNameProblem("FOCUS") != null && rules.SceneNameProblem("-quiet") != null && rules.SceneNameProblem("a/b") != null && rules.SceneNameProblem("Call") == null, "a scene needs a name of its own that the command line can take");
    var call = rules.AddScene("Call").Value!;
    Check(!rules.AddScene("call").Ok && !rules.AddScene(call.Id).Ok && rules.RenameScene(call.Id, "Present") != null && rules.RenameScene(call.Id, "call") == null && rules.RenameScene(call.Id, "Calls") == null && rules.FindScene("calls") == call && rules.FindScene(call.Id.ToUpperInvariant()) == call && rules.FindScene("call") == null, "a scene the user made can be renamed, but not to another scene's name");
    Check(rules.RenameScene("record", "Screencast") != null && rules.RenameScene("focus", "Quiet") != null && rules.DeleteScene("record") != null && rules.DeleteScene("present") != null && rules.AllScenes().Count == 4 && rules.Record.Name == "Record" && rules.RenameScene("nothing", "x") != null && rules.DeleteScene("nothing") != null, "built-in scenes cannot be renamed or deleted");
    rules.Record.Switches = ["microphone"]; rules.Record.Countdown = false; rules.Record.Minutes = 5; rules.Record.Resolution = "800 × 600"; rules.Hotkeys["recording"] = "Ctrl+Alt+9"; rules.FindScene("focus")!.Switches = []; call.Switches = ["keepAwake"];
    Check(rules.ResetScene("record") == null && rules.Recording.SequenceEqual(new Preferences().Recording) && rules.Countdown && rules.RecordingMinutes == 0 && rules.RecordingResolution == "As it is" && rules.Hotkeys["recording"] == "Ctrl+Alt+9" && rules.ResetScene("focus") == null && rules.FindScene("focus")!.Switches.SequenceEqual(["otherApps", "taskbar", "alertSounds"]) && rules.ResetScene(call.Id) != null && call.Switches.Count == 1, "a built-in scene can be reset to how it comes, keeping its shortcut; a scene the user made cannot");
    rules.Hotkeys[call.Owner] = "Ctrl+Alt+C"; rules.CurrentScene = call.Id;
    Check(rules.SelectedScene() == call && rules.DeleteScene(call.Id) == null && rules.AllScenes().Count == 3 && !rules.Hotkeys.ContainsKey(call.Owner) && rules.SelectedScene().Id == "record" && rules.FindScene("Calls") == null, "deleting a scene removes it and its shortcut, and the picker goes back to Record");
    for (int i = 0; rules.AddScene("Scene " + i).Ok; i++) { }
    Check(rules.AllScenes().Count == Scene.MaxScenes + 1 && rules.AddScene("One more").Error!.Message.Contains("Delete one"), "there is a limit to how many scenes are kept");
    Check(Commands.HotkeyAction("scene:present") == "Present scene" && Commands.HotkeyAction("scene:" + call.Id) == "A deleted scene" && Commands.HotkeyAction(rules.Scenes[^1].Owner, rules) == rules.Scenes[^1].Name + " scene" && Commands.HotkeyAction("recording", rules) == "Record scene", "a scene's shortcut is described by the scene's name");

    // Links and scenes (S1 unchanged): a link can start and stop a scene, and stopping one never unmutes the
    // microphone or unlocks the keyboard.
    var lk = Stage("scene-links", "keepAwake", "microphone", "keyboardLock", "spotlight");
    lk.P.FindScene("present")!.Switches = ["microphone", "keyboardLock", "keepAwake"];
    lk.C.StartScene("present");
    string? linkStop = lk.C.StopScene(fromLink: true);
    Check(linkStop != null && linkStop.Contains("stayed on") && lk.A["microphone"].State.On && lk.A["keyboardLock"].State.On && !lk.A["keepAwake"].State.On && !lk.C.Journal.Recording && lk.C.Journal.Entries.Count == 2 && lk.C.Journal.Entries.All(e => e.Owner == "manual"), "a link's scene-stop leaves the microphone muted and the keyboard locked, as the user's own changes, and says so");
    Check(lk.C.StartScene("present") == null && lk.C.Journal.Entries.Count(e => e.Owner == "manual") == 2 && lk.C.RestoreAll(fromLink: true) != null && lk.A["microphone"].State.On && lk.A["keyboardLock"].State.On && !lk.A["keepAwake"].State.On && !lk.C.Journal.Recording, "the kept mute and lock do not block the next scene, and a link's restore leaves them too");
    Check(lk.C.RestoreAll() == null && !lk.A["microphone"].State.On && !lk.A["keyboardLock"].State.On, "the user's own restore still unmutes and unlocks");
    lk.C.StartScene("present");
    Check(lk.C.Set("microphone", true, minutes: 1, fromLink: true) == null && lk.C.Pending("microphone") is { Owner: "scene:present", Deadline: null } && lk.C.Set("microphone", false, fromLink: true) != null && lk.A["microphone"].State.On, "a link cannot put a timer on, take over or turn off a mute that a scene owns");
    Check(lk.C.StartScene("focus") != null && lk.C.Journal.RunningScene == "present" && lk.A["microphone"].State.On, "a second scene asked for by anything, a link included, does not stop the first");
    Check(lk.C.StopScene() == null && !lk.A["microphone"].State.On && !lk.A["keyboardLock"].State.On && lk.C.Journal.Entries.Count == 0, "the user's own scene stop restores everything the scene turned on");
    Check(Commands.FromUri("poise://scene-start/present").Value!.SequenceEqual(["--command", "scene-start", "present"]) && Commands.FromUri("poise://scene-start/Deep%20work?minutes=30").Value!.SequenceEqual(["--command", "scene-start", "Deep work", "--minutes", "30"]) && Commands.FromUri("poise://scene-stop").Value!.SequenceEqual(["--command", "scene-stop"]) && Commands.FromUri("poise://scenes").Value!.SequenceEqual(["--command", "scenes"]), "links can list, start and stop scenes");
    Check(!Commands.FromUri("poise://scene-start").Ok && !Commands.FromUri("poise://scene-start/").Ok && !Commands.FromUri("poise://scene-start/--once").Ok && !Commands.FromUri("poise://scene-start/-x").Ok && !Commands.FromUri("poise://scene-start/a/b").Ok && !Commands.FromUri("poise://scene-start/present?minutes=99999999").Ok && !Commands.FromUri("poise://scene-stop/present").Ok && !Commands.FromUri("poise://scene-stop?minutes=5").Ok && !Commands.FromUri("poise://scenes/x").Ok && !Commands.FromUri("poise://scene-delete/present").Ok, "a scene link cannot carry an option, a path it should not have, or minutes out of range");
    Check(Commands.FromUri("poise://recording-start?minutes=5").Value!.SequenceEqual(["--command", "recording-start", "--minutes", "5"]) && Commands.FromUri("poise://recording-stop").Ok && Commands.Known.Contains("recording-start") && Commands.Known.Contains("scene-start"), "recording-start and recording-stop links are still accepted");

    // Displays: an overlay always lands on a display that exists.
    DisplayInfo d1 = new(@"\\.\DISPLAY1", true, new(0, 0, 1920, 1080)), d2 = new(@"\\.\DISPLAY2", false, new(1920, 0, 2560, 1440)), d3 = new(@"\\.\DISPLAY3", false, new(-1280, 0, 1280, 1024));
    DisplayInfo[] three = [d1, d2, d3];
    Check(Displays.Choose("All", "", three, 5, 5, out bool fell) .SequenceEqual(three) && !fell && Displays.Choose("Primary", "", three, 3000, 5, out fell).SequenceEqual([d1]) && !fell, "all displays, or the primary one");
    Check(Displays.Choose("Pointer", "", three, 2000, 700, out fell).SequenceEqual([d2]) && !fell && Displays.Choose("Pointer", "", three, -1, 1023, out fell).SequenceEqual([d3]) && !fell && Displays.Choose("Pointer", "", three, 1919, 1079, out fell).SequenceEqual([d1]) && !fell, "the display with the pointer, to its last pixel");
    Check(Displays.Choose("Pointer", "", three, 100, 5000, out fell).SequenceEqual([d1]) && fell, "a pointer that is on no display gives the primary display");
    Check(Displays.Choose("Chosen", @"\\.\display2", three, 5, 5, out fell).SequenceEqual([d2]) && !fell, "a chosen display, by its device name in any letter case");
    Check(Displays.Choose("Chosen", @"\\.\DISPLAY2", [d1, d3], 5, 5, out fell).SequenceEqual([d1]) && fell && Displays.Choose("Chosen", "", three, 5, 5, out fell).SequenceEqual([d1]) && fell && Displays.Choose("Chosen", null, three, 5, 5, out fell).SequenceEqual([d1]) && fell, "a chosen display that is gone, or was never chosen, falls back to the primary display and says so");
    Check(Displays.Choose("Chosen", "gone", [d2, d3], 5, 5, out fell).SequenceEqual([d2]) && fell && Displays.Choose("Primary", "", [d3, d2], 5, 5, out fell).SequenceEqual([d3]) && Displays.Choose("Chosen", "x", [], 5, 5, out fell).Count == 0 && !fell && Displays.Choose("Everywhere", "", three, 5, 5, out fell).Count == 3 && Displays.Choose(null, null, three, 5, 5, out fell).Count == 3, "with no primary display the first one is used; with no display nothing; a target this version does not know means all");
    Check(Displays.Label(d1, three) == "Display 2 (1920 × 1080, primary)" && Displays.Label(d3, three) == "Display 1 (1280 × 1024)" && Displays.Label(d2, three) == "Display 3 (2560 × 1440)" && Preferences.DisplayTargets.SequenceEqual(["All", "Primary", "Pointer", "Chosen"]), "displays are numbered from left to right");

    // On-screen feedback: what it says.
    Check(Confirmations.Switch("microphone", true, "Ctrl+Alt+M") == new Confirmation("Microphone muted", "Ctrl+Alt+M to unmute", "microphone", true) && Confirmations.Switch("microphone", false, "Ctrl+Alt+M") is { Title: "Microphone unmuted", Detail: "Ctrl+Alt+M to mute", On: false } && Confirmations.Switch("keepAwake", true, "Ctrl+Alt+K") is { Title: "Keep Awake on", Detail: "Ctrl+Alt+K to turn it off" } && Confirmations.Switch("keyboardLock", true, "") is { Title: "Keyboard locked", Detail: "" }, "a confirmation says what happened and how to undo it with the same shortcut");
    Check(Confirmations.Switch("taskbar", true, null, "Requested by a link.") is { Title: "Taskbar hidden", Detail: "Requested by a link." } && Confirmations.Switch("retired", false) is { Title: "retired off", Detail: "" } && Catalog.All.Where(d => d.Id is not ("screenSaver")).All(d => Confirmations.Title(d.Id, true) != Confirmations.Title(d.Id, false) && !Confirmations.Title(d.Id, true).Contains(d.Id)), "every switch has words for on and off, and a change from a link says so");
    Check(Confirmations.TimerEnded([]) == null && Confirmations.TimerEnded(["keepAwake"]) is { Title: "Keep Awake off", Detail: "Its timer ended.", On: false } && Confirmations.TimerEnded(["microphone", "microphone"]) is { Title: "Microphone unmuted" } && Confirmations.TimerEnded(["microphone", "keepAwake", "taskbar"]) is { Title: "3 changes put back", Detail: "Their timers ended." }, "a timer that ends is confirmed, one change or several");
    Check(Confirmations.SceneStarted("Record", 4) is { Title: "Record scene started", Detail: "4 changes applied." } && Confirmations.SceneStarted("Focus", 1).Detail == "1 change applied." && Confirmations.SceneStopped("Present") is { Title: "Present scene stopped", Detail: "Everything it changed is back as it was." } && Confirmations.SceneStopped("Present", timeLimit: true).Detail.StartsWith("Its time limit ended.") && Confirmations.Restored(3) is { Title: "Everything restored", Detail: "3 changes put back." }, "scenes starting, stopping and running out of time are confirmed");
    Check(Confirmations.CountdownTitle("Record") == "Record scene starts" && Confirmations.CountdownDetail(4, "Ctrl+Alt+R") == "4 changes will be applied. Ctrl+Alt+R cancels." && Confirmations.CountdownDetail(1, "") == "1 change will be applied.", "the countdown says what is about to start and how to cancel it without the mouse");
    Check(Confirmations.EscProgress(0) == "Press Esc 5 times to unlock" && Confirmations.EscProgress(2) == "Press Esc 3 more times" && Confirmations.EscProgress(4) == "Press Esc 1 more time" && Confirmations.EscProgress(5) == "Unlocking…" && Confirmations.EscProgress(9) == "Unlocking…" && Confirmations.EscProgressName(2) == "2 of 5 Esc presses" && Confirmations.EscProgressName(-1) == "0 of 5 Esc presses", "the keyboard lock says how many presses of Esc are left");
    Check(Confirmations.Clock(TimeSpan.FromSeconds(760)) == "12:40" && Confirmations.Clock(TimeSpan.FromSeconds(5)) == "0:05" && Confirmations.Clock(TimeSpan.FromSeconds(3909)) == "1:05:09" && Confirmations.Clock(TimeSpan.FromSeconds(-4)) == "0:00", "elapsed and remaining time read as a clock");
    var clockNow = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
    Check(Confirmations.SceneClock(new Journal(), clockNow) == "" && Confirmations.SceneClock(new Journal { Recording = true, RecordingStart = clockNow.AddSeconds(-760) }, clockNow) == "12:40" && Confirmations.SceneClock(new Journal { Recording = true, RecordingStart = clockNow.AddMinutes(-5), RecordingEnd = clockNow.AddSeconds(90) }, clockNow) == "1:30 left", "a running scene shows the time left when it has a limit, otherwise how long it has run");

    // Raw system errors never reach a caption.
    Check(SystemErrors.Plain("alertSounds", unchecked((int)0x80070490), "Element not found. (0x80070490)") == ("No audio output device is available.", "Element not found. (0x80070490)") && SystemErrors.Plain("microphone", unchecked((int)0x80070490), "Element not found. (Exception from HRESULT: 0x80070490)").Message == "No microphone is available." && SystemErrors.Plain("taskbar", unchecked((int)0x80070490), "Element not found.") == ("Windows could not find what this switch changes.", "Element not found. (0x80070490)"), "\"Element not found\" becomes a sentence about the switch, and the code is kept as detail");
    Check(SystemErrors.Plain("microphone", unchecked((int)0x88890004), "x").Message == "The audio device was disconnected." && SystemErrors.Plain("alertSounds", unchecked((int)0x800706BA), "The RPC server is unavailable.").Message == "The Windows audio service is not running." && SystemErrors.Plain("darkMode", unchecked((int)0x80070005), "Access is denied.").Message == "Windows did not allow this change." && SystemErrors.Plain("microphone", unchecked((int)0x80004002), "No such interface supported").Message.Contains("mute control"), "known failures are mapped to plain sentences");
    Check(SystemErrors.Plain("alertSounds", unchecked((int)0x8889000F), "Exception from HRESULT: 0x8889000F") is { Message: "Windows reported a problem with the audio device.", Detail: "Exception from HRESULT: 0x8889000F" } && SystemErrors.Plain("taskbar", null, "Unspecified error (0x80004005)").Message == "Windows reported a problem with this setting." && SystemErrors.LooksRaw("Element not found. (0x80070490)") && !SystemErrors.LooksRaw("No microphone is connected."), "an unknown failure that reads like a system error gets a plain sentence too");
    Check(SystemErrors.Plain("taskbar", null, "The Windows taskbar is unavailable in this desktop session.") == ("The Windows taskbar is unavailable in this desktop session.", null) && SystemErrors.Plain("keepAwake", 5, "Access is denied.") == ("Access is denied.", null) && SystemErrors.Plain("x", null, null).Message.Length > 0 && Result<Snapshot>.Fail(FailureKind.Native, "a", "b").Error is { Message: "a", Detail: "b" } && Result<Snapshot>.Fail(FailureKind.Native, "a").Error!.Detail == null, "a message that is already a sentence is shown as it is");

    // The tray icon and its menu.
    var tj = new Journal();
    Check(TrayState.Of(tj) == TrayKind.Idle && TrayState.Text(tj, null, clockNow) == "Poise", "nothing going on: the plain icon");
    tj.Recording = true; tj.Scene = "present"; tj.RecordingStart = clockNow.AddSeconds(-65); tj.Entries.Add(new JournalEntry { Switch = "keepAwake", Phase = "applied", Owner = "scene:present" });
    Check(TrayState.Of(tj) == TrayKind.Scene && TrayState.Text(tj, "Present", clockNow) == "Poise · Present scene is on, 1:05" && TrayState.Of(tj, showStatus: false) == TrayKind.Idle, "a running scene shows on the icon and in its tooltip, unless the setting is off");
    tj.Entries.Add(new JournalEntry { Switch = "microphone", Phase = "applied", Owner = "scene:present" });
    Check(TrayState.Of(tj) == TrayKind.Muted && TrayState.Text(tj, "Present", clockNow).EndsWith("· Microphone muted"), "a microphone Poise muted comes before the scene");
    tj.Entries.Add(new JournalEntry { Switch = "taskbar", Phase = "applied", Error = "Explorer is restarting." });
    Check(TrayState.Of(tj) == TrayKind.Attention && TrayState.Text(tj, "Present", clockNow).StartsWith("Poise · 1 change needs restoring · ") && TrayState.Text(tj, new string('n', 200), clockNow).Length <= 127, "a change that needs restoring comes first, and the tooltip fits what Windows allows");
    var quiet = new Journal { Entries = [new JournalEntry { Switch = "microphone", Phase = "prepared" }, new JournalEntry { Switch = "keepAwake", Phase = "applied" }] };
    Check(TrayState.Of(quiet) == TrayKind.Idle && TrayState.Text(quiet, null, clockNow) == "Poise · 2 changes active", "a mute that was never applied is not shown as muted");
    var menu = TrayState.Menu(tj, "Present", "Record", false, clockNow);
    Check(menu.Select(m => m.Text).SequenceEqual(["Open Poise", "Stop Present scene", "Restore everything", "Settings", "Quit Poise"]) && menu[1].Note == "1:05" && menu[2] is { Note: "3 changes", Enabled: true }, "the tray menu says which scene it would stop, how long it has run, and how much there is to restore");
    var idleMenu = TrayState.Menu(new Journal(), null, "Focus", false, clockNow);
    Check(idleMenu[1] is { Id: "scene", Text: "Start Focus scene", Note: "" } && idleMenu[2] is { Note: "", Enabled: false } && TrayState.Menu(new Journal(), null, "Focus", true, clockNow)[1].Text == "Cancel starting Focus" && TrayState.Menu(new Journal { Recording = true, RecordingEnd = clockNow.AddMinutes(2) }, "Record", "Focus", false, clockNow)[1] is { Text: "Stop Record scene", Note: "2:00 left" }, "with nothing running it offers the selected scene, and Restore is unavailable when there is nothing to restore");

    // The recovery centre's lines, for anything in the journal.
    var pendingPrefs = new Preferences(); var deep = pendingPrefs.AddScene("Deep work").Value!;
    Check(PendingText.Name("recordingResolution") == "Display resolution" && PendingText.Name("microphone") == "Mute Microphone" && PendingText.Name("retiredSwitch") == "retiredSwitch", "a pending change is named, whatever it is");
    Check(PendingText.Owner(new JournalEntry { Owner = "recording" }, pendingPrefs) == "Record scene" && PendingText.Owner(new JournalEntry { Owner = deep.Owner }, pendingPrefs) == "Deep work scene" && PendingText.Owner(new JournalEntry { Owner = "scene:gone" }, pendingPrefs) == "A deleted scene" && PendingText.Owner(new JournalEntry(), pendingPrefs) == "Turned on by you" && PendingText.Owner(new JournalEntry { Owner = "installer" }, pendingPrefs) == "installer", "and says who turned it on");
    Check(PendingText.When(new JournalEntry { Created = clockNow.AddSeconds(-20) }, clockNow) == "Changed just now" && PendingText.When(new JournalEntry { Created = clockNow.AddMinutes(-95) }, clockNow) == "Changed 1 h 35 min ago" && PendingText.When(new JournalEntry { Created = clockNow.AddDays(-3) }, clockNow).StartsWith("Changed on ") && PendingText.When(new JournalEntry { Created = null }, clockNow) == "Changed by an earlier version", "and when");
    Check(PendingText.Line(new JournalEntry { Owner = "recording", Created = clockNow.AddMinutes(-5), Deadline = clockNow.AddMinutes(30), Error = "x" }, pendingPrefs, clockNow) == "Record scene · Changed 5 min ago · Ends in 30 min · Needs restoring" && PendingText.Line(new JournalEntry { Created = clockNow, Deadline = clockNow.AddMinutes(-1) }, pendingPrefs, clockNow) == "Turned on by you · Changed just now · Its timer has ended", "all on one line");

    // Where on-screen feedback goes: on the given monitor, inside its work area.
    var hud = Placement.Hud(new(0, 0, 1920, 1040), 1, 320, 60);
    Check(hud == new PixelRect(800, 908, 320, 60) && Placement.Hud(new(1920, 0, 2560, 1400), 1.5, 320, 60) is { Left: 2960, Width: 480, Height: 90 } scaled && scaled.Bottom == 1400 - 108, "feedback is centred near the bottom of the monitor it is shown on, at that monitor's scale");
    Check(Placement.Hud(new(0, 0, 1920, 1040), 1, 360, 150, corner: true) == new PixelRect(1536, 866, 360, 150) && Placement.Hud(new(-1280, 0, 1280, 984), 1, 360, 150, corner: true) is { Left: -384, Top: 810 }, "a card that needs a decision goes to the corner above the notification area");
    Check(Placement.Hud(new(0, 0, 300, 200), 2, 360, 150) is { Left: 0, Top: 0, Width: 300, Height: 200 } && Placement.Hud(new(100, 100, 800, 600), 0, 200, 50) is { Left: 400, Width: 200 }, "it never leaves the work area, however small that is");

    // Kept apps are still stored by process name; the name each is shown by is kept beside the list.
    var appStore = new FileStore(Path.Combine(root, "app-names")); var appPrefs = new Preferences();
    appPrefs.KeptApps.Add("POWERPNT"); appPrefs.AppNames["POWERPNT"] = "PowerPoint"; appStore.Save("preferences.json", appPrefs);
    var appBack = Schema.LoadPreferences(appStore, out _);
    Check(appBack.KeptApps.SequenceEqual(["obs64", "ms-teams", "Teams", "Zoom", "ScreenClippingHost", "POWERPNT"]) && appBack.AppNames.Single() is { Key: "POWERPNT", Value: "PowerPoint" } && new Preferences().AppNames.Count == 0, "kept apps are saved by process name, with the name they are shown by beside them");
    Check(JsonSerializer.Deserialize<Preferences>("{\"AppNames\":null}", FileStore.Json)!.Normalize().AppNames.Count == 0 && JsonSerializer.Deserialize<Preferences>("{\"AppNames\":{\"obs64\":\"OBS Studio\",\"x\":\"\",\"y\":null}}", FileStore.Json)!.Normalize().AppNames.Single().Value == "OBS Studio" && pref4.AppNames.Count == 0 && pref4.KeptApps.Count == 3, "a file without the names, or with empty ones, loads; the list of process names is untouched");

    // Decision 8: the Tiles layout is gone. Settings that chose it, from any earlier version, load as List,
    // without an error, without a notice and with everything else as it was.
    var tiles = new FileStore(Path.Combine(root, "fixture-0.4.0-tiles")); File.Copy(Path.Combine(fixtures, "0.4.0-tiles", "preferences.json"), tiles.PathOf("preferences.json"));
    byte[] tilesBefore = File.ReadAllBytes(tiles.PathOf("preferences.json"));
    var tp = Schema.LoadPreferences(tiles, out string? tilesNotice);
    Check(System.Text.Encoding.UTF8.GetString(tilesBefore).Contains("\"Layout\": \"Tiles\"") && tp.Layout == "List" && tilesNotice == null && Preferences.Layouts.SequenceEqual(["List", "Compact"]), "settings saved by 0.4.0 with the Tiles layout load as List, without an error or a notice");
    Check(tp.Theme == "System" && tp.UsageOrder && !tp.Countdown && tp.RecordingMinutes == 15 && tp.WelcomeDone && tp.Look == "Gradient" && tp.Color == "#8E5AA7" && tp.Dim == 0.5 && tp.KeptApps.SequenceEqual(["obs64", "Zoom"]) && tp.Shelves["taskbar"] == "Hidden" && tp.Hotkeys["keepAwake"] == "Ctrl+Alt+K" && tp.Minutes["keepAwake"] == 45 && tp.Uses["keepAwake"] == 3 && tp.Record.Minutes == 15, "and every other setting in that file is as it was");
    Check(File.ReadAllBytes(tiles.PathOf("preferences.json")).SequenceEqual(tilesBefore) && Directory.GetFiles(tiles.Root).Length == 1, "the file itself is left alone until settings are next saved");
    tiles.Save("preferences.json", tp);
    Check(Schema.LoadPreferences(tiles, out _).Layout == "List" && File.ReadAllText(tiles.PathOf("preferences.json")).Contains("\"Layout\": \"List\""), "the next save writes List");
    Check(JsonSerializer.Deserialize<Preferences>("{\"Layout\":\"Compact\"}", FileStore.Json)!.Normalize().Layout == "Compact" && JsonSerializer.Deserialize<Preferences>("{\"Layout\":\"tiles\"}", FileStore.Json)!.Normalize().Layout == "List", "Compact is kept, and any other spelling of a layout that is not offered is List");


    // --- 0.6.0 ---
    // Files written by 0.5.0's own code (fixtures/0.5.0) load as they are: nothing rewritten, nothing backed up,
    // nothing lost, and links ask, because the file has no opinion about them.
    var store5 = new FileStore(Path.Combine(root, "fixture-0.5.0"));
    foreach (string file in new[] { "preferences.json", "journal.json" }) File.Copy(Path.Combine(fixtures, "0.5.0", file), store5.PathOf(file));
    byte[] p5 = File.ReadAllBytes(store5.PathOf("preferences.json")), j5 = File.ReadAllBytes(store5.PathOf("journal.json"));
    var pref5 = Schema.LoadPreferences(store5, out string? notice5);
    Check(notice5 == null && File.ReadAllBytes(store5.PathOf("preferences.json")).SequenceEqual(p5) && Directory.GetFiles(store5.Root).Length == 2, "0.5.0 settings load without being rewritten or backed up");
    Check(!System.Text.Encoding.UTF8.GetString(p5).Contains("LinkMode") && pref5.LinkMode == "Ask" && pref5.LinkAllowed.Count == 0, "settings from before 0.6.0 get: links ask, and nothing is always allowed");
    Check(pref5 is { Theme: "Light", Layout: "Compact", UsageOrder: true, WelcomeDone: true, Confirmations: false, TrayStatus: false, CurrentScene: "focus", BackdropDisplay: "Chosen", BackdropDisplayName: @"\\.\DISPLAY2", SpotlightDisplay: "Pointer", Look: "Picture", Dim: 0.4 } && pref5.Picture.EndsWith("studio.jpg") && pref5.KeptApps.SequenceEqual(["obs64", "Zoom"]) && pref5.AppNames["obs64"] == "OBS Studio" && pref5.Shelves["spotlight"] == "Under Show all" && pref5.Minutes["keepAwake"] == 30, "0.5.0 settings load with every value");
    Check(pref5.Record is { Countdown: false, Minutes: 40, Resolution: "1920 × 1080" } && pref5.Record.Switches.SequenceEqual(["desktopIcons", "keepAwake", "alertSounds"]) && pref5.Hotkeys["recording"] == "Ctrl+Shift+F9" && pref5.FindScene("present") is { Minutes: 60 } present5 && present5.Switches.SequenceEqual(["spotlight", "keepAwake", "microphone"]), "0.5.0's Record and Present scenes are as the user left them");
    Check(pref5.AllScenes().Count == 4 && pref5.FindScene("deep WORK") is { Id: "scene-5d0e7a11", Minutes: 90, Resolution: "1280 × 720", IsBuiltIn: false } deep5 && deep5.Switches.SequenceEqual(["otherApps", "keyboardLock", "keepAwake"]) && pref5.Hotkeys[deep5.Owner] == "Ctrl+Alt+D", "a scene the user made in 0.5.0 is there, with its shortcut");
    var fakes5 = new[] { "otherApps", "keyboardLock", "keepAwake", "darkMode", "recordingResolution" }.ToDictionary(id => id, id => new Fake(store5, id));
    foreach (var f in fakes5.Values) f.State = new(f.Id, "1", true);
    fakes5["recordingResolution"].State = new(@"\\.\DISPLAY1", "1280x720@60", true);
    var c5 = new Coordinator(store5, pref5, fakes5.Values);
    Check(File.ReadAllBytes(store5.PathOf("journal.json")).SequenceEqual(j5) && c5.Journal is { Recording: true, RunningScene: "scene-5d0e7a11" } && c5.RunningSceneName == "Deep work" && c5.Journal.Entries.Count == 5 && c5.Journal.Entries.Count(e => e.Owner == "scene:scene-5d0e7a11") == 4 && c5.Pending("darkMode") is { Owner: "manual", Deadline: not null }, "a 0.5.0 journal with a scene interrupted loads untouched, as that scene running");
    Check(c5.RestoreAll() == null && c5.Journal.Entries.Count == 0 && !c5.Journal.Recording && fakes5.Values.All(f => !f.State.On) && fakes5["recordingResolution"].State.Value == "2560x1440@60", "and everything 0.5.0 left behind is restored");
    var back5 = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(new Preferences { LinkMode = "Allow", LinkAllowed = ["restore"] }, FileStore.Json), FileStore.Json)!.Normalize();
    Check(back5 is { LinkMode: "Allow" } && back5.LinkAllowed.SequenceEqual(["restore"]) && new Preferences { LinkMode = "sometimes", LinkAllowed = null! }.Normalize() is { LinkMode: "Ask", LinkAllowed.Count: 0 } && new Preferences { LinkMode = "off" }.Normalize().LinkMode == "Off", "the link setting is saved and loaded, and a value that is not a mode means ask");

    // S2. Link consent: what needs asking.
    var ln = Stage("link-consent", "keepAwake", "microphone", "keyboardLock", "spotlight", "darkMode", "recordingResolution");
    string[] Link(string text) => Commands.FromUri(text).Value!;
    foreach (string readOnly in new[] { "poise://status", "poise://list", "poise://scenes", "poise://show", "poise://settings" })
        Check(LinkConsent.Describe(Link(readOnly), ln.C) == null, readOnly + " does not ask");
    Check(LinkConsent.ReadOnly.SetEquals(["show", "settings", "status", "list", "scenes"]), "the links that never ask are exactly the ones that change nothing");
    var askOn = LinkConsent.Describe(Link("poise://on/keepAwake?minutes=90"), ln.C)!;
    Check(askOn is { Key: "on/keepAwake", Title: "A link wants to keep this PC awake" } && askOn.Detail == "It turns off by itself after 1 h 30 min. You can undo it with Restore in Poise." && askOn.Args.SequenceEqual(["--command", "on", "keepAwake", "--minutes", "90"]), "turning a switch on is asked about in plain words, with its timer: " + askOn.Title + " / " + askOn.Detail);
    var askToggle = LinkConsent.Describe(Link("poise://toggle/darkMode"), ln.C)!;
    Check(askToggle is { Key: "on/darkMode", Title: "A link wants to switch Windows to dark mode" } && askToggle.Args.SequenceEqual(["--command", "on", "darkMode"]), "a toggle is asked about as what it would do now, and that is what runs");
    ln.A["darkMode"].State = new("fake", "1", true);
    var askToggleOff = LinkConsent.Describe(Link("poise://toggle/darkMode"), ln.C)!;
    Check(askToggleOff is { Key: "off/darkMode", Title: "A link wants to switch Windows out of dark mode" } && askToggleOff.Args.SequenceEqual(["--command", "off", "darkMode"]), "and the other way when the switch is on");
    ln.A["darkMode"].State = new("fake", "0", false);
    Check(LinkConsent.Describe(Link("poise://off/keepAwake"), ln.C) == null && LinkConsent.Describe(Link("poise://on/trayIcons"), ln.C) == null, "turning off what is already off, or a switch that cannot be read, changes nothing and is not asked about");
    Check(LinkConsent.Describe(Link("poise://on/microphone"), ln.C) is { Key: "on/microphone", Title: "A link wants to mute the microphone" }, "muting the microphone is asked about");
    Check(LinkConsent.Describe(Link("poise://restore"), ln.C) == null && LinkConsent.Describe(Link("poise://scene-stop"), ln.C) == null && LinkConsent.Describe(Link("poise://recording-stop"), ln.C) == null, "restore and scene-stop with nothing to put back are not asked about");
    ln.P.FindScene("present")!.Switches = ["spotlight", "keepAwake", "microphone", "keyboardLock", "nightLight"]; ln.P.FindScene("present")!.Resolution = "1280 × 720";
    var askScene = LinkConsent.Describe(Link("poise://scene-start/PRESENT?minutes=45"), ln.C)!;
    Check(askScene.Title == "A link wants to start the Present scene" && askScene.Detail == "It turns on pointer spotlight, keep awake and mute microphone. It sets the display to 1280 × 720. It stops by itself after 45 min. Lock Keyboard is left out: a link can never lock the keyboard." && askScene.Args.SequenceEqual(["--command", "scene-start", "PRESENT", "--minutes", "45"]), "a scene is named, with what it turns on, its display change, its limit, and what a link leaves out: " + askScene.Detail);
    Check(askScene.Key == LinkConsent.SceneKey(ln.P.FindScene("present")!) && askScene.Key.StartsWith("scene-start/present=") && LinkConsent.Describe(Link("poise://scene-start/nowhere"), ln.C) == null, "a scene's question is keyed by the scene and what it turns on; an unknown scene is not asked about");
    var askRecord = LinkConsent.Describe(Link("poise://recording-start"), ln.C)!;
    Check(askRecord.Title == "A link wants to start the Record scene" && askRecord.Detail == "It turns on keep awake." && askRecord.Key == LinkConsent.SceneKey(ln.P.Record), "recording-start is asked about as the Record scene");
    // A link that starts a scene never locks the keyboard (S1), in any mode; the user's own start still does.
    ln.P.FindScene("present")!.Switches.Remove("nightLight");
    Check(ln.C.StartScene("present", fromLink: true) == null && !ln.A["keyboardLock"].State.On && ln.A["microphone"].State.On && ln.A["spotlight"].State.On && (ln.C.TakeNote() ?? "").Contains("Lock Keyboard was left out"), "a scene started by a link leaves the keyboard unlocked and says so");
    Check(ln.C.Set("keyboardLock", true, fromLink: true) == "Links cannot lock the keyboard." && !ln.A["keyboardLock"].State.On, "a link cannot lock the keyboard through the coordinator either");
    var askStop = LinkConsent.Describe(Link("poise://scene-stop"), ln.C)!;
    Check(askStop is { Key: "scene-stop", Title: "A link wants to stop the Present scene" } && askStop.Detail == "Everything the scene changed is put back. A muted microphone or a locked keyboard stays as it is." && LinkConsent.Describe(Link("poise://scene-start/focus"), ln.C) == null && LinkConsent.Describe(Link("poise://recording-stop"), ln.C) == null, "stopping a running scene is asked about; a start or a Record stop that will be refused is not");
    var askRestore = LinkConsent.Describe(Link("poise://restore"), ln.C)!;
    Check(askRestore is { Key: "restore", Title: "A link wants to restore everything Poise changed" } && askRestore.Detail == "The Present scene stops. 3 changes are put back. A muted microphone or a locked keyboard stays as it is.", "restore says what it puts back: " + askRestore.Detail);
    ln.C.RestoreAll(); Check(ln.C.StartScene("present") == null && ln.A["keyboardLock"].State.On, "the user's own start of the same scene still locks the keyboard"); ln.C.RestoreAll(); ln.C.TakeNote();

    // S2. The gate: modes, remembered allowances, one question at a time, the delay before Allow, the timeout.
    var gate = new LinkGate(); var g0 = new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    Check(gate.Admit("Ask", null, [], g0) == (LinkVerdict.Run, null) && gate.Pending == null, "a link with nothing to ask runs");
    Check(gate.Admit("Off", null, [], g0) is (LinkVerdict.Refuse, "poise:// links are turned off in Settings.") && gate.Admit("Off", askOn, ["on/keepAwake"], g0).Verdict == LinkVerdict.Refuse && gate.Admit("Off", null, [], g0, offByPolicy: true).Reason == LinkText.TurnedOffByPolicy, "with links off every link is refused, read-only and always-allowed ones too");
    Check(gate.Admit("Allow", askOn, [], g0).Verdict == LinkVerdict.Run && gate.Pending == null, "allow without asking runs it");
    Check(gate.Admit("Ask", askOn, ["on/keepAwake"], g0).Verdict == LinkVerdict.Run && gate.Admit("Ask", askScene, ["on/keepAwake", "scene-stop"], g0, canAsk: false) is (LinkVerdict.Refuse, "Nobody is there to ask, so it was not allowed.") && gate.Pending == null, "an action the user always allows runs; with nobody to ask, anything else is refused");
    Check(gate.Admit("Ask", askOn, [], g0).Verdict == LinkVerdict.Ask && gate.Pending == askOn, "in ask mode a change is asked about");
    Check(gate.Admit("Ask", askScene, [], g0.AddSeconds(1)) is (LinkVerdict.Refuse, "Another link is waiting for your answer.") && gate.Pending == askOn && gate.Admit("Ask", null, [], g0.AddSeconds(1)).Verdict == LinkVerdict.Run, "one question at a time: a second link that needs asking is refused, a read-only one still runs");
    Check(!gate.CanAllow(g0.AddMilliseconds(1400)) && gate.Answer(true, g0.AddMilliseconds(1400), out var early) == LinkAnswer.TooSoon && early == null && gate.Pending == askOn, "Allow pressed before the card has been up a moment is ignored, and the question stays");
    Check(gate.CanAllow(g0 + LinkGate.AllowDelay) && gate.Answer(true, g0.AddSeconds(2), out var allowed) == LinkAnswer.Allowed && allowed == askOn && gate.Pending == null && gate.Answer(true, g0.AddSeconds(3), out _) == LinkAnswer.Nothing, "after the delay Allow is taken, once");
    Check(gate.Admit("Ask", askOn, [], g0.AddSeconds(3)).Verdict == LinkVerdict.Ask && gate.Answer(false, g0.AddSeconds(3), out var refusedAsk) == LinkAnswer.Refused && refusedAsk == askOn && gate.Pending == null, "Don't allow is taken at once");
    Check(gate.Admit("Ask", askOn, [], g0.AddSeconds(4)).Verdict == LinkVerdict.Ask && gate.Expire(g0.AddSeconds(33)) == null && gate.Expire(g0.AddSeconds(34)) == askOn && gate.Pending == null && gate.Expire(g0.AddSeconds(35)) == null, "a question nobody answers ends after thirty seconds");
    Check(gate.Admit("Ask", askOn, [], g0.AddSeconds(40)).Verdict == LinkVerdict.Ask && gate.Answer(true, g0.AddSeconds(71), out var late) == LinkAnswer.Nothing && late == null && gate.Pending == null, "an answer after the timeout allows nothing");
    Check(gate.Admit("Ask", askOn, [], g0.AddSeconds(80)).Verdict == LinkVerdict.Ask && gate.Admit("Ask", askScene, [], g0.AddSeconds(111)).Verdict == LinkVerdict.Ask && gate.Pending == askScene, "a question that has timed out does not block the next one");
    // The rate limit.
    var flood = new LinkGate(); bool firstFive = true; for (int i = 0; i < LinkGate.MaxInWindow; i++) firstFive &= flood.Count(g0.AddSeconds(i));
    Check(firstFive && !flood.Count(g0.AddSeconds(5)) && !flood.Count(g0.AddSeconds(9)), "five links in ten seconds are listened to, and no more");
    bool anyThrough = false; for (int i = 10; i <= 40; i++) anyThrough |= flood.Count(g0.AddSeconds(i));
    Check(!anyThrough, "links that keep coming stay refused: refused ones count too");
    Check(flood.Count(g0.AddSeconds(51)) && flood.Count(g0.AddSeconds(52)), "after a quiet ten seconds links are listened to again");
    // Remembered allowances.
    var remember = new Preferences(); remember.AllowLink("on/keepAwake"); remember.AllowLink("on/keepAwake"); remember.AllowLink(" "); remember.AllowLink(askScene.Key);
    Check(remember.LinkAllowed.SequenceEqual(["on/keepAwake", askScene.Key]) && remember.ForgetLink("on/keepAwake") && !remember.ForgetLink("on/keepAwake") && remember.LinkAllowed.Count == 1, "an allowance is remembered once and can be forgotten");
    string keyBefore = LinkConsent.SceneKey(ln.P.FindScene("focus")!); ln.P.FindScene("focus")!.Switches.Add("microphone");
    Check(keyBefore != LinkConsent.SceneKey(ln.P.FindScene("focus")!) && gate.Admit("Ask", LinkConsent.Describe(Link("poise://scene-start/focus"), ln.C), [keyBefore], g0.AddSeconds(200)).Verdict == LinkVerdict.Ask, "an allowance given for a scene does not cover the scene once it turns on something else");
    var mineScene = ln.P.AddScene("Calls").Value!; ln.P.AllowLink(LinkConsent.SceneKey(mineScene)); ln.P.AllowLink("restore");
    Check(ln.P.DeleteScene(mineScene.Id) == null && ln.P.LinkAllowed.SequenceEqual(["restore"]), "deleting a scene forgets the allowance given for it");
    for (int i = 0; i < 80; i++) remember.AllowLink("on/x" + i);
    Check(remember.LinkAllowed.Count == Preferences.MaxLinkAllowed && remember.LinkAllowed[^1] == "on/x79", "the list of allowances is bounded, newest kept");
    Check(LinkText.Remembered("on/keepAwake", ln.P) == "Keep this PC awake" && LinkText.Remembered("off/taskbar", ln.P) == "Show the taskbar" && LinkText.Remembered(LinkConsent.SceneKey(ln.P.Record), ln.P) == "Start the Record scene" && LinkText.Remembered("scene-stop", ln.P) == "Stop the scene that is running" && LinkText.Remembered("restore", ln.P) == "Restore everything Poise changed", "a remembered allowance is listed in words");
    // S1 is untouched by any of this: what a link may never do never reaches the gate, and no mode or allowance brings it back.
    foreach (string never in new[] { "poise://off/microphone", "poise://toggle/microphone", "poise://on/keyboardLock", "poise://off/keyboardLock", "poise://toggle/keyboardLock", "poise://quit", "poise://forget/microphone" })
        Check(!Commands.FromUri(never).Ok, never + " is refused before any mode or allowance is looked at");
    ln.C.Set("microphone", true); ln.C.Set("keyboardLock", true);
    Check(ln.C.RestoreAll(fromLink: true) != null && ln.A["microphone"].State.On && ln.A["keyboardLock"].State.On && ln.C.Set("microphone", false, fromLink: true) != null, "an allowed link's restore still leaves the microphone muted and the keyboard locked");
    ln.C.RestoreAll();

    // S4. Policy, read through a source that is not the registry.
    PolicySettings Policy(params (bool Machine, string Name, object Value)[] values) => PolicySettings.Load(new FakePolicy(values));
    Check(PolicySettings.Load(new NoPolicy()) == PolicySettings.None && !PolicySettings.None.Any && Policy() == PolicySettings.None && !PolicySettings.None.InForce().Any(), "with nothing set, nothing is restricted");
    Check(PolicySettings.Values.Select(v => v.Name).SequenceEqual(["DisableLinks", "LinkMode", "DisableKeyboardLock", "DisableAutomation", "DisableResolutionChange", "LockSettings", "DisableUpdateCheck"]), "the policy values are the documented seven");
    foreach (var value in PolicySettings.Values.Where(v => v.Type == "REG_DWORD"))
    {
        bool Is(PolicySettings s) => (bool)typeof(PolicySettings).GetProperty(value.Name)!.GetValue(s)!;
        Check(Is(Policy((true, value.Name, 1))) && Is(Policy((false, value.Name, 1))) && !Is(Policy((true, value.Name, 0))) && Policy((true, value.Name, 1)).InForce().Single() == value.Name && Policy((true, value.Name, 1)).Any, value.Name + " is read from either hive, and 0 is off");
        Check(!Is(Policy((true, value.Name, 0), (false, value.Name, 1))) && Is(Policy((true, value.Name, 1), (false, value.Name, 0))), value.Name + ": the machine's value wins over the user's");
        Check(Is(Policy((true, value.Name, "1"))) && Is(Policy((true, value.Name, "yes"))) && !Is(Policy((true, value.Name, "0"))) && Is(Policy((true, value.Name, new byte[] { 1 }))), value.Name + ": a value of the wrong type restricts rather than being ignored");
    }
    var userAllow = new Preferences { LinkMode = "Allow" };
    Check(PolicySettings.None.EffectiveLinkMode(userAllow) == "Allow" && !PolicySettings.None.LinksManaged && PolicySettings.None.EffectiveLinkMode(new Preferences { LinkMode = "bogus" }) == "Ask", "without policy the user's link mode stands");
    Check(Policy((true, "DisableLinks", 1)).EffectiveLinkMode(userAllow) == "Off" && Policy((true, "DisableLinks", 1)).LinksManaged && Policy((true, "DisableLinks", 1), (true, "LinkMode", "Allow")).EffectiveLinkMode(userAllow) == "Off", "DisableLinks turns links off whatever the user or LinkMode says");
    Check(Policy((true, "LinkMode", "ask")).EffectiveLinkMode(userAllow) == "Ask" && Policy((false, "LinkMode", "OFF")).EffectiveLinkMode(userAllow) == "Off" && Policy((true, "LinkMode", "Allow")).EffectiveLinkMode(new Preferences()) == "Allow" && Policy((true, "LinkMode", "Ask"), (false, "LinkMode", "Allow")).LinkMode == "Ask" && Policy((true, "LinkMode", "Ask")).LinksManaged, "LinkMode forces the mode, in any letter case, machine over user");
    Check(Policy((true, "LinkMode", "whatever")).LinkMode == "Off" && Policy((true, "LinkMode", 7)).LinkMode == "Off" && Policy((true, "LinkMode", 0)).LinkMode == "Ask" && Policy((true, "LinkMode", "")).LinkMode == null, "a forced mode that cannot be read is the most restrictive one; an empty one is not set");
    Check(gate.Admit(Policy((true, "LinkMode", "Ask")).EffectiveLinkMode(userAllow), askStop, [], g0.AddSeconds(300)).Verdict == LinkVerdict.Ask && gate.Answer(false, g0.AddSeconds(301), out _) == LinkAnswer.Refused, "a forced ask mode asks even though the user chose allow");
    var automation = Policy((true, "DisableAutomation", 1));
    Check(Commands.Known.Split(", ").Where(c => automation.CommandRefusal(c) == null).SequenceEqual(["show", "settings", "quit"]) && automation.CommandRefusal("status") == PolicySettings.AutomationOff && Commands.Known.Split(", ").All(c => PolicySettings.None.CommandRefusal(c) == null), "DisableAutomation refuses every command except show, settings and quit");
    // Keyboard lock and resolution, also inside scenes.
    var pl = Stage("policy", "keepAwake", "keyboardLock", "recordingResolution", "microphone");
    pl.P.Recording = ["keepAwake", "keyboardLock"]; pl.P.RecordingResolution = "1280 × 720";
    Check(pl.C.SceneChanges(pl.P.Record) == 3, "before policy a scene counts its lock and its resolution");
    pl.C.Policy = Policy((true, "DisableKeyboardLock", 1), (false, "DisableResolutionChange", 1));
    Check(pl.C.Set("keyboardLock", true) == PolicySettings.KeyboardLockOff && !pl.A["keyboardLock"].State.On && pl.C.Journal.Entries.Count == 0 && pl.C.Read("keyboardLock") is { Ok: false, Error: { Kind: FailureKind.Permission, Message: "Lock Keyboard is turned off by your organization." } }, "with DisableKeyboardLock the lock cannot be turned on and reads as unavailable, with the reason");
    Check(pl.C.SceneChanges(pl.P.Record) == 1 && pl.C.StartScene("record") == null && pl.A["keepAwake"].State.On && !pl.A["keyboardLock"].State.On && !pl.A["recordingResolution"].State.On && pl.C.Journal.Entries.Count == 1, "a scene leaves out the lock and the resolution that policy turned off, and still starts");
    string policyNote = pl.C.TakeNote() ?? "";
    Check(policyNote.Contains("Lock Keyboard was left out. " + PolicySettings.KeyboardLockOff) && policyNote.Contains("The display resolution was left as it is. " + PolicySettings.ResolutionOff), "and says what it left out and why: " + policyNote);
    Check(pl.C.StopScene() == null && pl.C.Set("recordingResolution", true) == PolicySettings.ResolutionOff && pl.C.Read("keepAwake").Ok, "the resolution cannot be changed directly either; other switches are untouched");
    // A lock that was already on when the policy arrived can still be seen and turned off.
    pl.C.Policy = PolicySettings.None; pl.C.Set("keyboardLock", true); pl.C.Policy = Policy((true, "DisableKeyboardLock", 1));
    Check(pl.C.Read("keyboardLock") is { Ok: true, Value.On: true } && pl.C.Set("keyboardLock", false) == null && !pl.A["keyboardLock"].State.On && !pl.C.Read("keyboardLock").Ok, "policy never stops Poise putting back what it already holds");
    Check(Policy((true, "LockSettings", 1)).LockSettings && Policy((true, "DisableUpdateCheck", 1)).DisableUpdateCheck && Policy((true, "LockSettings", 1), (true, "DisableLinks", 1)).InForce().SequenceEqual(["DisableLinks", "LockSettings"]), "LockSettings and DisableUpdateCheck are read, and what is in force can be listed");
    // The template and the documentation name exactly these values.
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    string admxPath = Path.Combine(repoRoot, "packaging", "policy", "Poise.admx");
    if (File.Exists(admxPath))
    {
        string admx = File.ReadAllText(admxPath), adml = File.ReadAllText(Path.Combine(repoRoot, "packaging", "policy", "en-US", "Poise.adml")), page = File.ReadAllText(Path.Combine(repoRoot, "docs", "POLICY.md"));
        foreach (var value in PolicySettings.Values)
            Check(admx.Contains($"valueName=\"{value.Name}\"") && admx.Contains(@"key=""Software\Policies\Poise""") && adml.Contains($"id=\"{value.Name}\"") && page.Contains($"`{value.Name}`"), value.Name + " is in the ADMX template, its strings and the policy page");
    }
    else Check(false, "the ADMX template is at packaging/policy/Poise.admx");

    // Localization. Every sentence comes from Strings/en.json by key; another language is one more file.
    Check(T.Language == "en" && T.Languages.Contains("en") && T.S("Link.AllowOnce") == "Allow once" && T.F("Link.Keys", "Ctrl+Alt+L") == "To answer from the keyboard, press Ctrl+Alt+L." && T.Missing.Count == 0, "English strings are read by key");
    Check(T.N("Link.Restore.PutBack", 1) == "1 change is put back." && T.N("Link.Restore.PutBack", 3) == "3 changes are put back." && T.N("Link.Restore.PutBack", 0) == "0 changes are put back.", "a sentence with a number picks its singular or plural form");
    Check(T.List([]) == "" && T.List(["a"]) == "a" && T.List(["a", "b"]) == "a and b" && T.List(["a", "b", "c"]) == "a, b and c" && T.List(["a", "b", "c", "d"]) == "a, b, c and d", "a list is written out in words");
    Check(new[] { 1, 21, 101 }.All(n => T.Plural("ru", n) == "one") && new[] { 2, 3, 4, 22 }.All(n => T.Plural("ru", n) == "few") && new[] { 0, 5, 11, 12, 14, 25 }.All(n => T.Plural("ru", n) == "many"), "Russian has three plural forms, chosen by the last digits");
    Check(T.Plural("pl", 1) == "one" && T.Plural("pl", 22) == "few" && T.Plural("pl", 12) == "many" && T.Plural("pl", 21) == "many" && T.Plural("cs", 3) == "few" && T.Plural("cs", 5) == "other", "Polish and Czech differ from Russian");
    Check(T.Plural("fr", 0) == "one" && T.Plural("fr", 1) == "one" && T.Plural("fr", 2) == "other" && T.Plural("pt-BR", 0) == "one" && T.Plural("pt-PT", 0) == "other" && T.Plural("de", 0) == "other" && T.Plural("de", 1) == "one", "French counts zero as singular; German and English do not");
    Check(new[] { 0, 1, 2, 5, 100 }.All(n => T.Plural("ja", n) == "other") && T.Plural("ar", 0) == "zero" && T.Plural("ar", 1) == "one" && T.Plural("ar", 2) == "two" && T.Plural("ar", 7) == "few" && T.Plural("ar", 11) == "many" && T.Plural("ar", 100) == "other" && T.Plural("he", 2) == "two", "Japanese has one form, Arabic six");
    string pseudo = T.Pseudolocalize("Restore {0} changes by {1:d}");
    Check(pseudo.StartsWith(T.PseudoOpen) && pseudo.EndsWith(T.PseudoClose) && pseudo.Contains("{0}") && pseudo.Contains("{1:d}") && !pseudo.Contains("Restore") && pseudo.Length >= "Restore {0} changes by {1:d}".Length * 1.3 && T.LooksPseudo(pseudo) && !T.LooksPseudo("Restore"), "pseudo-localized text is accented, longer, bracketed, and keeps its places for values: " + pseudo);
    Check(T.Pseudolocalize("0:05") == "0:05" && T.Pseudolocalize("→") == "→" && T.Pseudolocalize("") == "" && T.LooksPseudo(T.Pseudolocalize("On")) && T.Pseudolocalize("On").Length >= 6, "text with no letters is left alone, and a short word still grows");
    T.Pseudo = true;
    string pseudoOne = T.N("Link.Restore.PutBack", 1), pseudoList = T.List(["a", "b", "c"]);
    Check(T.LooksPseudo(T.S("Link.AllowOnce")) && pseudoOne.Contains('1') && T.LooksPseudo(pseudoOne) && T.LooksPseudo(T.F("Link.Keys", "Ctrl+Alt+L")) && T.F("Link.Keys", "Ctrl+Alt+L").Contains("Ctrl+Alt+L") && pseudoList.Contains('a') && pseudoList.Contains('c'), "with the pseudo-locale on, every string that comes by key is pseudo-localized and values still go in");
    T.Pseudo = false;
    Check(T.Use(System.Globalization.CultureInfo.GetCultureInfo("en-GB")) == "en" && T.Use(System.Globalization.CultureInfo.GetCultureInfo("fi-FI")) == "en" && T.Use(System.Globalization.CultureInfo.InvariantCulture) == "en" && !T.RightToLeft && T.S("Link.Refuse") == "Don't allow", "a regional English uses English, and a language Poise does not have falls back to English");
    var german = System.Globalization.CultureInfo.GetCultureInfo("de-DE"); var cultureBefore = T.Culture; T.Culture = german;
    Check(T.F("Span.Minutes", 1500) == "1500 min" && string.Format(T.Culture, "{0:N1}", 1234.5) == 1234.5.ToString("N1", german) && T.F("List.Two", new DateTime(2026, 3, 9).ToString("d", T.Culture), "x").StartsWith(new DateTime(2026, 3, 9).ToString("d", german)), "values are formatted with the user's culture, not the language of the text");
    T.Culture = cultureBefore;
    // What the code asks for and what en.json holds are the same set of keys.
    var english = T.File("en"); var asked = new HashSet<string>(); var counted = new HashSet<string>();
    // Keys made from an identifier or a stored value at run time.
    string[] families = ["Switch.", "Choice.", "Link.Wants.On.", "Link.Wants.Off.", "Link.Remembered.On.", "Link.Remembered.Off."];
    foreach (string file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src"), "*.*", SearchOption.AllDirectories).Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
    {
        string text = File.ReadAllText(file);
        foreach (System.Text.RegularExpressions.Match hit in System.Text.RegularExpressions.Regex.Matches(text, @"\bT\.(S|F|N|Has)\(""([^""{}]+)""")) (hit.Groups[1].Value == "N" ? counted : asked).Add(hit.Groups[2].Value);
        foreach (System.Text.RegularExpressions.Match hit in System.Text.RegularExpressions.Regex.Matches(text, @"\{p:Str ([A-Za-z0-9_.]+)\}")) asked.Add(hit.Groups[1].Value);
        // A key chosen between two in one call, T.F(on ? "A.On" : "A.Off", …), is a string that is a key.
        foreach (System.Text.RegularExpressions.Match hit in System.Text.RegularExpressions.Regex.Matches(text, @"""([A-Z][A-Za-z0-9]*(?:\.[A-Za-z0-9]+)+)""")) if (english.ContainsKey(hit.Groups[1].Value)) asked.Add(hit.Groups[1].Value);
    }
    string[] forms = [".zero", ".one", ".two", ".few", ".many", ".other"];
    var notThere = asked.Where(k => !english.ContainsKey(k)).Concat(counted.Where(k => !english.ContainsKey(k + ".other") || !english.ContainsKey(k + ".one")).Select(k => k + ".one/.other")).Order().ToList();
    Check(notThere.Count == 0, "every string the code asks for is in Strings/en.json: " + string.Join(", ", notThere.Take(12)));
    var unused = english.Keys.Where(k => !asked.Contains(k) && !families.Any(k.StartsWith) && !(forms.FirstOrDefault(k.EndsWith) is string form && counted.Contains(k[..^form.Length]))).Order().ToList();
    Check(unused.Count == 0, "every string in Strings/en.json is used: " + string.Join(", ", unused.Take(12)));
    Check(english.Count > 100 && english.All(p => p.Value.Length > 0 && p.Key.Trim() == p.Key && !p.Key.Contains(' ')), "the English file has its strings, none empty");
    // Another language may leave strings out (English is used) but may not invent keys or change the places for values.
    static string[] Places(string text) => [.. System.Text.RegularExpressions.Regex.Matches(text, @"\{(\d+)[^}]*\}").Select(place => place.Groups[1].Value).Distinct().Order()];
    foreach (string other in T.Languages.Where(l => l != "en"))
    {
        var translated = T.File(other);
        var strange = translated.Keys.Where(k => !english.ContainsKey(k) && !(forms.FirstOrDefault(k.EndsWith) is string form && english.ContainsKey(k[..^form.Length] + ".other"))).ToList();
        Check(strange.Count == 0, $"{other}.json has no keys English does not have: " + string.Join(", ", strange.Take(8)));
        var changed = translated.Where(p => english.TryGetValue(p.Key, out string? source) && !Places(p.Value).SequenceEqual(Places(source))).Select(p => p.Key).ToList();
        Check(changed.Count == 0, $"{other}.json keeps the places for values of every string: " + string.Join(", ", changed.Take(8)));
    }

    // The update check is scaffolding: off, hidden, refused by policy, one request, verified, never a download.
    var asksNobody = new FakeUpdates(null); var manifestUri = new Uri("https://example.invalid/poise/version.json");
    Check(!new Preferences().UpdateCheck && !UpdateCheck.Allowed(new Preferences(), PolicySettings.None) && !UpdateCheck.Offered(PolicySettings.None) && !UpdateCheck.Offered(Policy((true, "DisableUpdateCheck", 1))) && !pref5.UpdateCheck, "the update check is off by default, for new and existing users, and the setting is not offered");
    Check((await UpdateCheck.Run(new Preferences(), PolicySettings.None, manifestUri, "0.6.0", asksNobody, new FakeVerifier(true))).Outcome == UpdateOutcome.Off && asksNobody.Requests == 0, "while it is off nothing is requested");
    var wantsUpdates = new Preferences { UpdateCheck = true };
    Check(!UpdateCheck.Allowed(wantsUpdates, Policy((true, "DisableUpdateCheck", 1))) && UpdateCheck.Allowed(wantsUpdates, PolicySettings.None) && (await UpdateCheck.Run(wantsUpdates, Policy((false, "DisableUpdateCheck", 1)), manifestUri, "0.6.0", asksNobody, new FakeVerifier(true))).Outcome == UpdateOutcome.ManagedOff && asksNobody.Requests == 0, "policy turns it off whatever the user chose, and nothing is requested");
    Check((await UpdateCheck.Run(wantsUpdates, PolicySettings.None, new Uri("http://example.invalid/version.json"), "0.6.0", asksNobody, new FakeVerifier(true))).Outcome == UpdateOutcome.Invalid && asksNobody.Requests == 0, "anything but https is refused before a request is made");
    var newerManifest = new FakeUpdates("{\"version\":\"0.7.0\",\"page\":\"https://example.invalid/poise/releases\",\"download\":\"https://example.invalid/setup.exe\"}");
    var foundUpdate = await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", newerManifest, new FakeVerifier(true));
    Check(foundUpdate is { Outcome: UpdateOutcome.Available, Version: "0.7.0" } && foundUpdate.Page?.Host == "example.invalid" && newerManifest.Requests == 1 && newerManifest.Asked.Single() == manifestUri, "turned on and verified, one request finds a newerManifest version and where to read about it, and that is all it does");
    Check((await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", newerManifest, new NoVerifier())).Outcome == UpdateOutcome.Unverified && (await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", newerManifest, new FakeVerifier(false))).Outcome == UpdateOutcome.Unverified, "a manifest that does not verify is not used; with no verifier shipped, none does");
    Check((await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.7.0", newerManifest, new FakeVerifier(true))).Outcome == UpdateOutcome.UpToDate && (await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "1.0.0", newerManifest, new FakeVerifier(true))).Outcome == UpdateOutcome.UpToDate, "the same or an older version is not news");
    Check((await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", asksNobody, new FakeVerifier(true))).Outcome == UpdateOutcome.Unreachable && (await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", new FakeUpdates("not json"), new FakeVerifier(true))).Outcome == UpdateOutcome.Invalid && (await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", new FakeUpdates("{\"version\":7}"), new FakeVerifier(true))).Outcome == UpdateOutcome.Invalid && (await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", new FakeUpdates(new string(' ', UpdateCheck.MaxManifestBytes + 1)), new FakeVerifier(true))).Outcome == UpdateOutcome.Invalid && (await UpdateCheck.Run(wantsUpdates, PolicySettings.None, manifestUri, "0.6.0", new FakeUpdates("{\"version\":\"0.9.0\",\"page\":\"http://example.invalid\"}"), new FakeVerifier(true))) is { Outcome: UpdateOutcome.Available, Page: null }, "no answer, a manifest that is not one, one that is too large, and a page that is not https are each handled");
    Check(new[] { "Core", "Desktop", "Setup" }.SelectMany(part => Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "Poise." + part), "*.cs", SearchOption.AllDirectories)).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")).All(f => !System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\b(HttpClient|WebClient|HttpWebRequest|TcpClient|UdpClient|Socket|Dns\.|WebRequest|ClientWebSocket)\b")), "no source file in the app, the core or the installer uses a network API");
    Console.WriteLine($"PASS: {passed} checks covering transactions, timers, partial mutation, cleanup, identities, restart, storage failures, recovery, reconciliation, forget, captions, failure handling, link safety, data migration and validation, a changed default microphone, until times, shortcuts, notices, the state cache, placement, sign-in recovery, flyout captions, theme contrast, scenes and their migration, links with scenes, display choice, on-screen feedback, plain error sentences, the tray, the recovery centre, 0.5.0 data, link consent, policy, localization and the update-check rules.");
}
finally { Directory.Delete(root, true); }

sealed class FakeUpdates(string? manifest) : IUpdateSource
{
    public int Requests; public List<Uri> Asked = [];
    public Task<byte[]?> Fetch(Uri uri, CancellationToken cancel) { Requests++; Asked.Add(uri); return Task.FromResult(manifest == null ? null : System.Text.Encoding.UTF8.GetBytes(manifest)); }
}
sealed class FakeVerifier(bool answer) : IManifestVerifier { public bool Verify(byte[] manifest) => answer; }
sealed class FakePolicy((bool Machine, string Name, object Value)[] values) : IPolicySource
{
    public object? Read(bool machine, string name) => values.Where(v => v.Machine == machine && v.Name == name).Select(v => v.Value).FirstOrDefault();
}
sealed class Fake(FileStore store, string id = "keepAwake") : ISwitchAdapter
{
    public string Id => id;
    public int Writes;
    public Snapshot State = new("fake", "0", false);
    public bool FailWrite, MutateThenFail, IgnoreWrite, AdjustWrite, SawPreparedBeforeWrite;
    public Result<Snapshot> Read() => Result<Snapshot>.Success(State);
    public Result<Change> Prepare(bool on) => Result<Change>.Success(new(State, State.On == on ? State : new(State.Identity, on ? "1" : "0", on)));
    public Result<Snapshot> Write(Snapshot state)
    {
        var journal = store.Load("journal.json", () => new Journal()); SawPreparedBeforeWrite |= journal.Entries.Any(e => e.Phase == "prepared");
        Writes++;
        if (FailWrite) return Result<Snapshot>.Fail(FailureKind.Native, "cleanup failed");
        if (!IgnoreWrite) State = AdjustWrite ? state with { Value = "adjusted" } : state;
        if (MutateThenFail) return Result<Snapshot>.Fail(FailureKind.Native, "ambiguous outcome");
        return Read();
    }
}

sealed class TargetFake : ISwitchAdapter, ITargetedRead
{
    public string Id => "desktopIcons";
    public Snapshot State = new("explorer-1", "0", false);
    public bool Gone;
    public Result<Snapshot> Read() => Result<Snapshot>.Success(State);
    public Result<Snapshot> ReadTarget(Snapshot before) => Gone ? Result<Snapshot>.Fail(FailureKind.Gone, "gone") : Read();
    public Result<Change> Prepare(bool on) => Result<Change>.Success(new(State, State.On == on ? State : new(State.Identity, on ? "1" : "0", on)));
    public Result<Snapshot> Write(Snapshot state) { State = state; return Read(); }
}

sealed class CompositeFake : ISwitchAdapter, ICompositeRestore
{
    public string Id => "otherApps";
    public Snapshot State = new("set", "0", false);
    public int Restores;
    public Result<Snapshot> Read() => Result<Snapshot>.Success(State);
    public Result<Change> Prepare(bool on) => Result<Change>.Success(new(State, State.On == on ? State : new(State.Identity, on ? "1" : "0", on)));
    public Result<Snapshot> Write(Snapshot state) { State = state; return Read(); }
    public Result<bool> Restore(Change change) { Restores++; State = change.Before; return Result<bool>.Success(true); }
}

// Three microphones, any of which can be a default device, be muted outside Poise, or be unplugged.
sealed class MicFake : ISwitchAdapter, ITargetedRead, IMovingTarget
{
    public string Id => "microphone";
    public Dictionary<string, bool> Muted = new() { ["A"] = false, ["B"] = false, ["C"] = false };
    public HashSet<string> Unplugged = [];
    public string[] Defaults = ["A"];
    public int Writes, Mutes, Unmutes;
    Snapshot Of(string[] ids) { string value = string.Concat(ids.Select(i => Muted[i] ? '1' : '0')); return new(string.Join('|', ids), value, value.All(c => c == '1')); }
    public Result<Snapshot> Read() => Result<Snapshot>.Success(Of(Defaults));
    public Result<Snapshot> ReadTarget(Snapshot before) => before.Identity.Split('|').Any(Unplugged.Contains) ? Result<Snapshot>.Fail(FailureKind.Native, "A microphone Poise muted is disconnected.") : Result<Snapshot>.Success(Of(before.Identity.Split('|')));
    public Result<Change> Prepare(bool on) { var b = Of(Defaults); return Result<Change>.Success(new(b, b.On == on ? b : b with { Value = new string(on ? '1' : '0', b.Value.Length), On = on })); }
    public Result<Change> PrepareAdditional(IReadOnlyList<Snapshot> held)
    {
        var mine = held.SelectMany(h => h.Identity.Split('|')).ToHashSet(); string[] added = Defaults.Where(id => !mine.Contains(id)).ToArray();
        if (added.Length == 0) return Result<Change>.Success(new(Of(Defaults), Of(Defaults)));
        var b = Of(added); return Result<Change>.Success(new(b, b.On ? b : b with { Value = new string('1', b.Value.Length), On = true }));
    }
    public Result<Snapshot> Write(Snapshot target)
    {
        string[] ids = target.Identity.Split('|'); Writes++;
        if (ids.Any(Unplugged.Contains)) return Result<Snapshot>.Fail(FailureKind.Native, "A microphone Poise muted is disconnected.");
        for (int i = 0; i < ids.Length; i++) { bool mute = target.Value[i] == '1'; if (Muted[ids[i]] && !mute) Unmutes++; if (!Muted[ids[i]] && mute) Mutes++; Muted[ids[i]] = mute; }
        return Result<Snapshot>.Success(Of(ids));
    }
}

// A switch that is slow to read and safe to read from another thread.
sealed class ReadFake(string id) : ISwitchAdapter, IBackgroundRead
{
    public string Id => id;
    public Snapshot State = new("mic", "0", false);
    public int Reads, Others;
    public bool Throw;
    public Action? DuringRead;
    public Result<Snapshot> Read() { Reads++; var seen = State; DuringRead?.Invoke(); if (Throw) throw new TimeoutException("the audio service did not answer"); return Result<Snapshot>.Success(seen); }
    public Result<Change> Prepare(bool on) { Others++; return Result<Change>.Success(new(State, State)); }
    public Result<Snapshot> Write(Snapshot state) { Others++; return Read(); }
}

sealed class NoteFake(string id) : ISwitchAdapter, IChangeNote
{
    public string Id => id;
    public string? Note { get; set; }
    public Snapshot State = new("set", "0", false);
    public bool FailWrite, NothingToDo;
    public Result<Snapshot> Read() => Result<Snapshot>.Success(State);
    public Result<Change> Prepare(bool on) => Result<Change>.Success(new(State, NothingToDo || State.On == on ? State : new(State.Identity, on ? "1" : "0", on)));
    public Result<Snapshot> Write(Snapshot state) { if (FailWrite) return Result<Snapshot>.Fail(FailureKind.Native, "failed"); State = state; return Read(); }
}
