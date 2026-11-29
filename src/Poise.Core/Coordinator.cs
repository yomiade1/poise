namespace Poise;

// All calls belong to the UI host thread; adapters and persistence have one owner. The one exception is
// StateCache.Refresh, which only reads adapters marked IBackgroundRead and never comes through here.
public sealed class Coordinator
{
    readonly Dictionary<string, ISwitchAdapter> adapters;
    readonly FileStore store;
    // Failed entries are retried by Tick, but no more often than this, so a persistent failure
    // does not hammer Windows or replace the user's notice every second.
    public static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(1);
    readonly Dictionary<Guid, DateTimeOffset> lastRetry = [];
    public Journal Journal { get; }
    public Preferences Preferences { get; }
    public event Action? Changed;
    // Raised whenever the journal was written, which is every time Poise may have changed something on the PC.
    public event Action? JournalChanged;
    public Coordinator(FileStore store, Preferences preferences, IEnumerable<ISwitchAdapter> adapters)
    {
        this.store = store; Preferences = preferences; this.adapters = adapters.ToDictionary(a => a.Id);
        Journal = Schema.LoadJournal(store);
    }
    // What an administrator has restricted (S4). Set once at startup; nothing here changes it.
    public PolicySettings Policy { get; set; } = PolicySettings.None;
    // A switch that policy has turned off reads as unavailable, with the reason, unless Poise is still holding a
    // change for it, which must stay visible until it is restored.
    public Result<Snapshot> Read(string id) => Policy.SwitchRefusal(id) is string refused && !Owns(id) ? Result<Snapshot>.Fail(FailureKind.Permission, refused) : Raw(id);
    Result<Snapshot> Raw(string id) => adapters.TryGetValue(id, out var a) ? a.Read() : Result<Snapshot>.Fail(FailureKind.Unavailable, "Not available on this Windows build.");
    public void SavePreferences()
    {
        // Settings are not what lets Poise undo its changes, so a failed write is reported, not treated as fatal.
        try { store.Save("preferences.json", Preferences); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new SettingsSaveException(ex); }
        Changed?.Invoke();
    }
    // Switches a poise:// link may turn on but must never turn off, directly or as a side effect.
    public static readonly IReadOnlySet<string> LinkGuarded = new HashSet<string> { "microphone", "keyboardLock" };
    const string LinkRefusal = "Links cannot unmute the microphone or unlock the keyboard. Use the Poise window.";
    void Save() { store.Save("journal.json", Journal); JournalChanged?.Invoke(); Changed?.Invoke(); }
    static DateTimeOffset? DeadlineFor(int minutes) => minutes > 0 ? DateTimeOffset.UtcNow.AddMinutes(minutes) : null;
    // minutes is a duration from now (0: no end). until, when given, is an absolute end for this change only.
    public string? Set(string id, bool on, string owner = "manual", int minutes = 0, bool fromLink = false, DateTimeOffset? until = null)
    {
        if (!adapters.TryGetValue(id, out var adapter)) return "Unknown switch.";
        bool guarded = fromLink && LinkGuarded.Contains(id);
        if (guarded && !on) return LinkRefusal;
        if (on && fromLink && LinkConsent.NeverOn.Contains(id)) return "Links cannot lock the keyboard.";
        // Policy refuses turning on, never turning off: what is already held can always be put back.
        if (on && Policy.SwitchRefusal(id) is string refused) return refused;
        var deadline = until?.ToUniversalTime() ?? DeadlineFor(minutes);
        var existing = Journal.Entries.Where(e => e.Switch == id).ToArray();
        IMovingTarget? moved = null;
        if (existing.Length > 0)
        {
            bool sameWay = existing.All(e => e.Phase == "applied" && e.After.On == on);
            // For a switch whose target can move, "already on" is asked of what it points at now.
            if (sameWay && (adapter is IMovingTarget ? Raw(id).Value?.On == on : Raw(id).Value == existing.Last().After))
            {
                // An explicit manual request takes ownership without losing the original restore state.
                // A link must not do this to the microphone or keyboard lock: replacing the timer would end the change early.
                if (owner == "manual" && !guarded) foreach (var e in existing) { e.Owner = owner; e.Deadline = deadline; }
                Save(); return null;
            }
            if (!on || existing.All(e => e.Before.On == on)) return RestoreEntries(existing.Reverse());
            // The user may have undone the change outside Poise. Drop records the PC no longer matches, then carry on.
            Reconcile(existing);
            existing = Journal.Entries.Where(e => e.Switch == id).ToArray();
            // The default microphone changed after Poise muted one. Mute the new one as well and remember both.
            // Nothing already held is written to, so a mute request can never unmute anything. Records Poise
            // cannot explain (an interrupted change) still block.
            if (existing.Length > 0 && adapter is IMovingTarget moving && existing.All(e => e.Phase == "applied" && e.After.On == on)) moved = moving;
            else if (existing.Length > 0) return "A previous change needs restoration first. Use Restore Everything, or Forget it in the switch's options.";
        }
        var prepared = moved != null ? moved.PrepareAdditional(existing.Select(e => e.After).ToArray()) : adapter.Prepare(on);
        if (!prepared.Ok) return prepared.Error!.Message;
        var change = prepared.Value!;
        string? note = (adapter as IChangeNote)?.Note;
        if (change.Before == change.After) { if (note != null) notes.Add(note); return null; }
        // Everything held for one switch ends together: by default the added record joins the owner and timer
        // already in place. Only the user's own request replaces them, as it does for a single record.
        bool takeOver = owner == "manual" && !guarded;
        var entry = new JournalEntry { Switch = id, Owner = owner, Before = change.Before, After = change.After, Deadline = deadline };
        if (moved != null && !takeOver) { entry.Owner = existing[0].Owner; entry.Deadline = existing[0].Deadline; }
        Journal.Entries.Add(entry);
        Save(); // Never mutate before a durable intent exists.
        var applied = adapter.Write(entry.After);
        if (!applied.Ok) { entry.Error = applied.Error!.Message; Save(); return entry.Error; }
        if (applied.Value != entry.After)
        {
            if (applied.Value!.Identity == entry.Before.Identity) { entry.After = applied.Value; entry.Phase = "applied"; }
            entry.Error = "Windows did not confirm the requested state. Restore is still available."; Save(); return entry.Error;
        }
        if (moved != null && takeOver) foreach (var e in existing) { e.Owner = entry.Owner; e.Deadline = entry.Deadline; }
        entry.Phase = "applied"; entry.Error = null;
        Preferences.Uses[id] = Preferences.Uses.GetValueOrDefault(id) + 1;
        if (note != null) notes.Add(note);
        store.Save("preferences.json", Preferences); Save(); return null;
    }
    // What adapters had to say about changes that succeeded since this was last asked. Not errors.
    readonly List<string> notes = [];
    public string? TakeNote() { if (notes.Count == 0) return null; string all = string.Join("\n", notes.Distinct()); notes.Clear(); return all; }
    // Reads the exact target an entry changed. Adapters without a targeted read report the current target,
    // and an identity mismatch then stays pending because Poise cannot tell what happened to the original.
    Result<Snapshot> ReadOriginal(ISwitchAdapter adapter, JournalEntry entry) => adapter is ITargetedRead targeted ? targeted.ReadTarget(entry.Before) : adapter.Read();
    // Drops the records of changes that are no longer in effect, without writing anything to the PC:
    // the target is provably gone, the user put the original value back, or (for a completed change to a
    // single value) the user chose a different value. Anything Poise cannot explain stays pending.
    void Reconcile(IEnumerable<JournalEntry> entries)
    {
        bool dropped = false;
        foreach (var entry in entries.ToArray())
        {
            if (!adapters.TryGetValue(entry.Switch, out var adapter)) continue;
            var current = ReadOriginal(adapter, entry);
            if (!current.Ok) { if (current.Error!.Kind == FailureKind.Gone) { Remove(entry); dropped = true; } continue; }
            if (current.Value!.Identity != entry.Before.Identity) continue;
            bool undone = current.Value == entry.Before;
            // A composite change (a set of windows) that is partly undone still owns the rest.
            bool replaced = current.Value != entry.After && entry.Phase == "applied" && adapter is not ICompositeRestore;
            if (undone || replaced) { Remove(entry); dropped = true; }
        }
        if (dropped) Save();
    }
    // What a link asked to restore, minus the microphone and keyboard lock. Those stay as they are, become
    // ordinary manual changes, and the returned note tells the user.
    string? RestoreForLink(IEnumerable<JournalEntry> entries)
    {
        var all = entries.ToArray(); var kept = all.Where(e => LinkGuarded.Contains(e.Switch)).ToArray();
        string? error = RestoreEntries(all.Except(kept));
        if (kept.Length == 0) return error;
        foreach (var e in kept) e.Owner = "manual";
        Save();
        string names = string.Join(" and ", kept.Select(e => Catalog.All.FirstOrDefault(d => d.Id == e.Switch)?.Name ?? e.Switch).Distinct());
        string note = $"{names} stayed on. {LinkRefusal}";
        return error == null ? note : error + "\n" + note;
    }
    // Tries again to restore one switch's pending changes. Works for any identifier in the journal.
    public string? Retry(string id)
    {
        var entries = Journal.Entries.Where(e => e.Switch == id).Reverse().ToArray();
        return entries.Length == 0 ? "Poise has no pending change for this switch." : RestoreEntries(entries);
    }
    string? RestoreEntries(IEnumerable<JournalEntry> entries)
    {
        var errors = new List<string>();
        foreach (var entry in entries.ToArray())
        {
            if (!adapters.TryGetValue(entry.Switch, out var adapter))
            {
                // Written by a different version; keep the record rather than guess how to undo it.
                entry.Error = "This version of Poise cannot restore this change. Forget it once you have checked the setting."; errors.Add($"{entry.Switch}: {entry.Error}"); Save(); continue;
            }
            // A record with no target (see Journal.Validate) is never acted on.
            if (entry.Before.Identity.Length == 0 && entry.After.Identity.Length == 0) { entry.Error = Journal.Incomplete; errors.Add($"{entry.Switch}: {entry.Error}"); Save(); continue; }
            if (adapter is ICompositeRestore composite)
            {
                entry.Phase = "restoring"; Save();
                var outcome = composite.Restore(new(entry.Before, entry.After));
                if (outcome.Ok && outcome.Value) Remove(entry);
                else { entry.Error = outcome.Error?.Message ?? "Some targets still need restoration."; errors.Add(entry.Error); }
                Save(); continue;
            }
            var current = ReadOriginal(adapter, entry);
            if (!current.Ok && current.Error!.Kind == FailureKind.Gone) { Remove(entry); Save(); continue; }
            if (!current.Ok) { entry.Error = current.Error!.Message; errors.Add($"{entry.Switch}: {entry.Error}"); Save(); continue; }
            if (current.Value!.Identity != entry.Before.Identity)
            { entry.Error = "Target identity changed; restoration retained for review."; errors.Add($"{entry.Switch}: {entry.Error}"); Save(); continue; }
            if (current.Value == entry.Before) { Remove(entry); Save(); continue; }
            if (current.Value != entry.After)
            {
                if (entry.Phase is "prepared" or "restoring") { entry.Error = "The interrupted change has an ambiguous result. Restoration remains pending."; errors.Add(entry.Error); Save(); continue; }
                // A known value changed outside this operation. Preserve that user's choice.
                Remove(entry); Save(); continue;
            }
            entry.Phase = "restoring"; Save();
            var restored = adapter.Write(entry.Before);
            if (restored.Ok && restored.Value == entry.Before) Remove(entry);
            else { entry.Error = restored.Error?.Message ?? "Restoration readback did not match."; errors.Add($"{entry.Switch}: {entry.Error}"); }
            Save();
        }
        return errors.Count == 0 ? null : string.Join("\n", errors);
    }
    void Remove(JournalEntry entry) { Journal.Entries.Remove(entry); lastRetry.Remove(entry.Token); }
    // The user has checked the setting and no longer wants Poise to restore it. Nothing on the PC is changed.
    public string? Forget(string id)
    {
        var entries = Journal.Entries.Where(e => e.Switch == id).ToArray();
        if (entries.Length == 0) return "Poise has no pending change for this switch.";
        foreach (var e in entries) Remove(e);
        Save(); return null;
    }
    // --- Scenes ---
    // One scene runs at a time. What it turned on is owned by it in the journal and is put back when it stops.
    public Scene? RunningScene => Journal.RunningScene is string id ? Preferences.AllScenes().FirstOrDefault(s => s.Id == id) : null;
    // The running scene's name, also when settings no longer list it (deleted in another version, say).
    public string? RunningSceneName => Journal.RunningScene is string id ? RunningScene?.Name ?? Scene.BuiltInName(id) ?? id : null;
    // What a scene would change if it were started now: each of its switches, and its display resolution.
    public int SceneChanges(Scene scene) => scene.Switches.Distinct().Count(s => adapters.ContainsKey(s) && Policy.SwitchRefusal(s) == null) + (scene.Resolution != "As it is" && Policy.SwitchRefusal("recordingResolution") == null ? 1 : 0);
    // From a link, a scene never locks the keyboard (S1), and whatever policy has turned off is left out of a
    // scene however it is started. Both are said in a note; neither is a failure.
    public string? StartScene(string id, int? minutes = null, bool fromLink = false)
    {
        var scene = Preferences.FindScene(id);
        if (scene == null) return $"Poise has no scene called '{id}'.";
        // Starting the scene that is already running changes nothing. Starting another is refused: stopping the
        // first one silently would put back things the user is in the middle of using.
        if (Journal.RunningScene is string running) return running == scene.Id ? null : $"The {RunningSceneName} scene is running. Stop it before starting {scene.Name}.";
        if (Journal.Entries.FirstOrDefault(e => Scene.IsOwner(e.Owner)) is { } left)
            return $"Changes from an interrupted {Preferences.SceneName(left.Owner) ?? "earlier"} scene are still waiting. Restore them, or forget them in Settings, before starting a scene.";
        Journal.Recording = true; Journal.Scene = scene.Id; Journal.RecordingStart = DateTimeOffset.UtcNow;
        int duration = minutes ?? scene.Minutes;
        Journal.RecordingEnd = DeadlineFor(duration); Save();
        var failures = new List<string>();
        if (scene.Resolution != "As it is")
        {
            if (Policy.SwitchRefusal("recordingResolution") is string managed) notes.Add("The display resolution was left as it is. " + managed);
            else
            {
                string? resolutionError = Set("recordingResolution", true, scene.Owner);
                if (resolutionError != null) failures.Add("Resolution: " + resolutionError);
            }
        }
        foreach (string member in scene.Switches.Distinct().ToArray())
        {
            string memberName = Catalog.All.FirstOrDefault(d => d.Id == member)?.Name ?? member;
            if (Policy.SwitchRefusal(member) is string off) { notes.Add($"{memberName} was left out. {off}"); continue; }
            if (fromLink && LinkConsent.NeverOn.Contains(member)) { notes.Add($"{memberName} was left out. Links cannot lock the keyboard."); continue; }
            string? error = Set(member, true, scene.Owner);
            if (error is not null) failures.Add($"{Catalog.All.FirstOrDefault(d => d.Id == member)?.Name ?? member}: {error}");
        }
        return failures.Count == 0 ? null : string.Join("\n", failures);
    }
    // Stops whichever scene is running and puts back what scenes turned on, including anything a scene that was
    // interrupted left behind. From a link, the microphone and the keyboard lock stay as they are.
    public string? StopScene(bool fromLink = false)
    {
        Journal.Recording = false; Journal.Scene = null; Journal.RecordingEnd = null; Journal.RecordingStart = null; Save();
        var owned = Journal.Entries.Where(e => Scene.IsOwner(e.Owner)).Reverse();
        return fromLink ? RestoreForLink(owned) : RestoreEntries(owned);
    }
    public void ExtendScene(int minutes)
    {
        if (!Journal.Recording) return;
        Journal.RecordingEnd = (Journal.RecordingEnd ?? DateTimeOffset.UtcNow).AddMinutes(minutes); Save();
    }
    // Recording Mode is the Record scene. These are what `recording-start`, `recording-stop` and older callers use.
    public string? StartRecording(int? minutes = null, bool fromLink = false) => StartScene(Scene.RecordId, minutes, fromLink);
    public string? StopRecording(bool fromLink = false) =>
        Journal.RunningScene is string running && running != Scene.RecordId ? $"The {RunningSceneName} scene is running, not Record. Use scene-stop to stop it." : StopScene(fromLink);
    public void ExtendRecording(int minutes) => ExtendScene(minutes);
    // Adds time to a running timer. A change with no end keeps no end.
    public string? Extend(string id, int minutes)
    {
        var timed = Journal.Entries.Where(e => e.Switch == id && e.Deadline != null).ToArray();
        if (timed.Length == 0) return Owns(id) ? "This switch has no timer. Choose a duration to add one." : "This switch is not on a timer.";
        foreach (var e in timed) e.Deadline = e.Deadline!.Value.AddMinutes(minutes);
        Save(); return null;
    }
    // Changes when an owned change ends, keeping its direction. 0 means no end.
    public string? SetDeadline(string id, int minutes)
    {
        var entries = Journal.Entries.Where(e => e.Switch == id).ToArray();
        if (entries.Length == 0) return null;
        foreach (var e in entries) { e.Owner = "manual"; e.Deadline = DeadlineFor(minutes); }
        Save(); return null;
    }
    // Ends an owned change at a clock time. This applies to the change that is on now and to nothing else:
    // the switch's usual duration (Preferences.Minutes) is a separate setting and is not touched.
    public string? SetDeadlineUntil(string id, DateTimeOffset end)
    {
        var entries = Journal.Entries.Where(e => e.Switch == id).ToArray();
        if (entries.Length == 0) return "This switch has nothing to end. Turn it on first.";
        if (end <= DateTimeOffset.UtcNow) return "Choose a time that has not passed yet.";
        foreach (var e in entries) { e.Owner = "manual"; e.Deadline = end.ToUniversalTime(); }
        Save(); return null;
    }
    public string? Tick(DateTimeOffset now)
    {
        var errors = new List<string>();
        if (Journal.Recording && Journal.RecordingEnd <= now) { var error = StopScene(); if (error != null) errors.Add(error); }
        var due = Journal.Entries.Where(e => e.Deadline <= now && (e.Error == null || !lastRetry.TryGetValue(e.Token, out var last) || now - last >= RetryInterval)).Reverse().ToArray();
        if (due.Length > 0)
        {
            var error = RestoreEntries(due);
            foreach (var e in due) if (e.Error != null) lastRetry[e.Token] = now;
            if (error != null) errors.Add(error);
        }
        return errors.Count == 0 ? null : string.Join("\n", errors);
    }
    public string? RestoreAll(bool fromLink = false)
    {
        Journal.Recording = false; Journal.Scene = null; Journal.RecordingEnd = null; Journal.RecordingStart = null; Save();
        var all = Journal.Entries.AsEnumerable().Reverse();
        return fromLink ? RestoreForLink(all) : RestoreEntries(all);
    }
    public bool Owns(string id) => Journal.Entries.Any(e => e.Switch == id);
    public JournalEntry? Pending(string id) => Journal.Entries.LastOrDefault(e => e.Switch == id);
}
