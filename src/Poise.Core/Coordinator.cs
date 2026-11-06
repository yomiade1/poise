namespace Poise;

// All calls belong to the UI host thread; adapters and persistence have one owner.
public sealed class Coordinator
{
    readonly Dictionary<string, ISwitchAdapter> adapters;
    readonly FileStore store;
    public Journal Journal { get; }
    public Preferences Preferences { get; }
    public event Action? Changed;
    public Coordinator(FileStore store, Preferences preferences, IEnumerable<ISwitchAdapter> adapters)
    {
        this.store = store; Preferences = preferences; this.adapters = adapters.ToDictionary(a => a.Id);
        Journal = store.Load("journal.json", () => new Journal());
        if (Journal.Version != 1) throw new InvalidDataException("Unknown restoration journal version. Existing data was preserved.");
    }
    public Result<Snapshot> Read(string id) => adapters.TryGetValue(id, out var a) ? a.Read() : Result<Snapshot>.Fail(FailureKind.Unavailable, "Not available on this Windows build.");
    public void SavePreferences() { store.Save("preferences.json", Preferences); Changed?.Invoke(); }
    void Save() { store.Save("journal.json", Journal); Changed?.Invoke(); }
    public string? Set(string id, bool on, string owner = "manual", int minutes = 0)
    {
        if (!adapters.TryGetValue(id, out var adapter)) return "Unknown switch.";
        var existing = Journal.Entries.Where(e => e.Switch == id).ToArray();
        if (existing.Length > 0)
        {
            if (existing.All(e => e.Phase == "applied" && e.After.On == on) && Read(id).Value == existing.Last().After)
            {
                // An explicit manual request takes ownership without losing the original restore state.
                if (owner == "manual") foreach (var e in existing) { e.Owner = owner; e.Deadline = minutes > 0 ? DateTimeOffset.UtcNow.AddMinutes(minutes) : null; }
                Save(); return null;
            }
            if (!on || existing.All(e => e.Before.On == on)) return RestoreEntries(existing.Reverse());
            return "A previous change needs restoration first. Use Restore Everything.";
        }
        var prepared = adapter.Prepare(on);
        if (!prepared.Ok) return prepared.Error!.Message;
        var change = prepared.Value!;
        if (change.Before == change.After) return null;
        var entry = new JournalEntry { Switch = id, Owner = owner, Before = change.Before, After = change.After, Deadline = minutes > 0 ? DateTimeOffset.UtcNow.AddMinutes(minutes) : null };
        Journal.Entries.Add(entry);
        Save(); // Never mutate before a durable intent exists.
        var applied = adapter.Write(entry.After);
        if (!applied.Ok) { entry.Error = applied.Error!.Message; Save(); return entry.Error; }
        if (applied.Value != entry.After)
        {
            if (applied.Value!.Identity == entry.Before.Identity) { entry.After = applied.Value; entry.Phase = "applied"; }
            entry.Error = "Windows did not confirm the requested state. Restore is still available."; Save(); return entry.Error;
        }
        entry.Phase = "applied"; entry.Error = null;
        Preferences.Uses[id] = Preferences.Uses.GetValueOrDefault(id) + 1;
        store.Save("preferences.json", Preferences); Save(); return null;
    }
    string? RestoreEntries(IEnumerable<JournalEntry> entries)
    {
        var errors = new List<string>();
        foreach (var entry in entries.ToArray())
        {
            var adapter = adapters[entry.Switch];
            if (adapter is ICompositeRestore composite)
            {
                entry.Phase = "restoring"; Save();
                var outcome = composite.Restore(new(entry.Before, entry.After));
                if (outcome.Ok && outcome.Value) Journal.Entries.Remove(entry);
                else { entry.Error = outcome.Error?.Message ?? "Some targets still need restoration."; errors.Add(entry.Error); }
                Save(); continue;
            }
            var current = adapter.Read();
            if (!current.Ok) { entry.Error = current.Error!.Message; errors.Add($"{entry.Switch}: {entry.Error}"); Save(); continue; }
            if (current.Value!.Identity != entry.Before.Identity)
            { entry.Error = "Target identity changed; restoration retained for review."; errors.Add($"{entry.Switch}: {entry.Error}"); Save(); continue; }
            if (current.Value == entry.Before) { Journal.Entries.Remove(entry); Save(); continue; }
            if (current.Value != entry.After)
            {
                if (entry.Phase is "prepared" or "restoring") { entry.Error = "The interrupted change has an ambiguous result. Restoration remains pending."; errors.Add(entry.Error); Save(); continue; }
                // A known value changed outside this operation. Preserve that user's choice.
                Journal.Entries.Remove(entry); Save(); continue;
            }
            entry.Phase = "restoring"; Save();
            var restored = adapter.Write(entry.Before);
            if (restored.Ok && restored.Value == entry.Before) Journal.Entries.Remove(entry);
            else { entry.Error = restored.Error?.Message ?? "Restoration readback did not match."; errors.Add($"{entry.Switch}: {entry.Error}"); }
            Save();
        }
        return errors.Count == 0 ? null : string.Join("\n", errors);
    }
    public string? StartRecording(int? minutes = null)
    {
        if (Journal.Recording) return null;
        if (Journal.Entries.Any(e => e.Owner == "recording")) return "Restore the interrupted recording before starting another.";
        Journal.Recording = true; Journal.RecordingStart = DateTimeOffset.UtcNow;
        int duration = minutes ?? Preferences.RecordingMinutes;
        Journal.RecordingEnd = duration > 0 ? DateTimeOffset.UtcNow.AddMinutes(duration) : null; Save();
        var failures = new List<string>();
        if (Preferences.RecordingResolution != "As it is")
        {
            string? resolutionError = Set("recordingResolution", true, "recording");
            if (resolutionError != null) failures.Add("Resolution: " + resolutionError);
        }
        foreach (string id in Preferences.Recording.Distinct())
        {
            string? error = Set(id, true, "recording");
            if (error is not null) failures.Add($"{Catalog.All.FirstOrDefault(d => d.Id == id)?.Name ?? id}: {error}");
        }
        return failures.Count == 0 ? null : string.Join("\n", failures);
    }
    public string? StopRecording()
    {
        Journal.Recording = false; Journal.RecordingEnd = null; Journal.RecordingStart = null; Save();
        return RestoreEntries(Journal.Entries.Where(e => e.Owner == "recording").Reverse());
    }
    public void ExtendRecording(int minutes)
    {
        if (!Journal.Recording) return;
        Journal.RecordingEnd = (Journal.RecordingEnd ?? DateTimeOffset.UtcNow).AddMinutes(minutes); Save();
    }
    public void Extend(string id, int minutes)
    {
        foreach (var e in Journal.Entries.Where(e => e.Switch == id)) e.Deadline = (e.Deadline ?? DateTimeOffset.UtcNow).AddMinutes(minutes);
        Save();
    }
    public string? Tick(DateTimeOffset now)
    {
        var errors = new List<string>();
        if (Journal.Recording && Journal.RecordingEnd <= now) { var error = StopRecording(); if (error != null) errors.Add(error); }
        var due = Journal.Entries.Where(e => e.Deadline <= now && e.Error == null).Reverse().ToArray();
        if (due.Length > 0) { var error = RestoreEntries(due); if (error != null) errors.Add(error); }
        return errors.Count == 0 ? null : string.Join("\n", errors);
    }
    public string? RestoreAll()
    {
        Journal.Recording = false; Journal.RecordingEnd = null; Journal.RecordingStart = null; Save();
        return RestoreEntries(Journal.Entries.AsEnumerable().Reverse());
    }
    public bool Owns(string id) => Journal.Entries.Any(e => e.Switch == id);
}
