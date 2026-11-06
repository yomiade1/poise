using Poise;
using System.Text.Json;

int passed = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); passed++; }
string root = Path.Combine(Path.GetTempPath(), "levers-tests-" + Guid.NewGuid().ToString("N"));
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
    Console.WriteLine($"PASS: {passed} checks covering transactions, timers, partial mutation, cleanup, identities, restart and storage failures.");
}
finally { Directory.Delete(root, true); }

sealed class Fake(FileStore store) : ISwitchAdapter
{
    public string Id => "keepAwake";
    public Snapshot State = new("fake", "0", false);
    public bool FailWrite, MutateThenFail, IgnoreWrite, AdjustWrite, SawPreparedBeforeWrite;
    public Result<Snapshot> Read() => Result<Snapshot>.Success(State);
    public Result<Change> Prepare(bool on) => Result<Change>.Success(new(State, State.On == on ? State : new(State.Identity, on ? "1" : "0", on)));
    public Result<Snapshot> Write(Snapshot state)
    {
        var journal = store.Load("journal.json", () => new Journal()); SawPreparedBeforeWrite |= journal.Entries.Any(e => e.Phase == "prepared");
        if (FailWrite) return Result<Snapshot>.Fail(FailureKind.Native, "cleanup failed");
        if (!IgnoreWrite) State = AdjustWrite ? state with { Value = "adjusted" } : state;
        if (MutateThenFail) return Result<Snapshot>.Fail(FailureKind.Native, "ambiguous outcome");
        return Read();
    }
}
