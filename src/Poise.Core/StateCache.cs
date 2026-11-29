namespace Poise;

// Marks an adapter whose Read() uses nothing owned by the UI thread, so the background reader may call it.
// Prepare, Write and Restore are never called from there.
public interface IBackgroundRead { }

// The last observed state of the switches that are slow to read (audio devices, window and display enumeration),
// so the flyout and `status` do not query Windows on the UI thread once a second.
//
// Ownership. The Coordinator, the journal, preferences and every adapter's Prepare, Write and Restore belong to
// the UI thread, as before. Refresh() is the one thing that runs elsewhere: it calls only Read() on adapters
// marked IBackgroundRead and publishes the results here. It never writes to the PC and never touches the journal.
// Anything that decides what to change (Coordinator.Set, restoration, the direction of a toggle) still reads
// live on the UI thread; this cache is for display only.
public sealed class StateCache(IEnumerable<ISwitchAdapter> adapters)
{
    readonly ISwitchAdapter[] readable = [.. adapters.Where(a => a is IBackgroundRead)];
    readonly object gate = new();
    readonly Dictionary<string, (Result<Snapshot> State, long Stamp)> states = [];
    long clock;
    public IEnumerable<string> Ids => readable.Select(a => a.Id);
    public bool Covers(string id) => readable.Any(a => a.Id == id);
    // Null for a switch that is not cached (read it live; it is cheap) or has not been read yet.
    public Result<Snapshot>? Get(string id) { lock (gate) return states.TryGetValue(id, out var found) ? found.State : null; }
    // A live read made on the UI thread. It is newer than any background pass already under way.
    public void Put(string id, Result<Snapshot> state) { if (!Covers(id)) return; lock (gate) states[id] = (state, ++clock); }
    // One background pass. Returns whether anything now reads differently.
    public bool Refresh()
    {
        long started; lock (gate) started = ++clock;
        bool changed = false;
        foreach (var adapter in readable)
        {
            Result<Snapshot> state;
            try { state = adapter.Read(); }
            catch (Exception ex) { Log.Write($"background read of {adapter.Id}: {ex}"); state = Result<Snapshot>.Fail(FailureKind.Native, ex.Message); }
            lock (gate)
            {
                // A value put after this pass began is newer than what was just read.
                if (states.TryGetValue(adapter.Id, out var current) && current.Stamp > started) continue;
                changed |= !states.ContainsKey(adapter.Id) || current.State != state;
                states[adapter.Id] = (state, started);
            }
        }
        return changed;
    }
}
