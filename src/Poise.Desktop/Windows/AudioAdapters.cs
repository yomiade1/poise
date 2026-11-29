namespace Poise.Windows;
internal sealed class MicrophoneAdapter() : Adapter("microphone"), ITargetedRead, IMovingTarget, IBackgroundRead
{
    protected override Snapshot Observe() => Audio.Microphone();
    public override Result<Change> Prepare(bool on) => Guard(() =>
    {
        var before = Observe(); return new Change(before, before.On == on ? before : before with { Value = new string(on ? '1' : '0', before.Value.Length), On = on });
    });
    // Always addresses the devices recorded in the snapshot, never whichever device is the default now.
    protected override void Apply(Snapshot target) => Audio.Microphone(target.Identity, target.Value);
    protected override Snapshot Reread(Snapshot target) => Audio.Microphone(target.Identity);
    public Result<Snapshot> ReadTarget(Snapshot before) => Guard(() => Audio.Microphone(before.Identity));
    // The default devices Poise does not already hold a mute on. Used when the default changes after a mute:
    // only these are muted and recorded, and the devices already held are not read or written here.
    public Result<Change> PrepareAdditional(IReadOnlyList<Snapshot> held) => Guard(() =>
    {
        var mine = held.SelectMany(h => h.Identity.Split('|')).ToHashSet(StringComparer.Ordinal);
        var now = Observe();
        string[] added = now.Identity.Split('|').Where(id => !mine.Contains(id)).ToArray();
        if (added.Length == 0) return new Change(now, now);
        var before = Audio.Microphone(string.Join('|', added));
        return new Change(before, before.On ? before : before with { Value = new string('1', before.Value.Length), On = true });
    });
}
internal sealed class AlertsAdapter() : Adapter("alertSounds"), ITargetedRead, IBackgroundRead
{
    protected override Snapshot Observe() => Audio.Alerts();
    protected override void Apply(Snapshot target) => Audio.Alerts(target.Identity, target.On);
    protected override Snapshot Reread(Snapshot target) => Audio.Alerts(target.Identity, null);
    public Result<Snapshot> ReadTarget(Snapshot before) => Guard(() => Audio.Alerts(before.Identity, null));
}
