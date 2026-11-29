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
    Check(Commands.TryHotkey("Ctrl+Alt+R", out uint mods, out uint key) && mods == 3 && key == 'R' && !Commands.TryHotkey("R", out _, out _) && !Commands.TryHotkey("Ctrl+F1", out _, out _), "hotkey parsing");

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
    foreach (var (version, layout, pendingCount) in new[] { ("0.1.2", "Tiles", 3), ("0.2.0", "Compact", 2), ("0.2.1", "List", 3) })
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
    Check(legacy.Layout == "Tiles" && legacy.Order.SequenceEqual(["taskbar", "darkMode"]) && legacy.Uses["taskbar"] == 5 && legacy.Shelves["taskbar"] == "Shown" && legacy.Shelves.Count == 1 && Directory.GetFiles(checks.Root, "preferences.json.v1-*").Length == 1, "a settings file with no version is treated as the first scheme, and a new name wins over a leftover old one");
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
    Console.WriteLine($"PASS: {passed} checks covering transactions, timers, partial mutation, cleanup, identities, restart, storage failures, recovery, reconciliation, forget, captions, failure handling and link safety.");
}
finally { Directory.Delete(root, true); }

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
