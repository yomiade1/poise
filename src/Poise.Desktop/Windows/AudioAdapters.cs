namespace Poise.Windows;
internal sealed class MicrophoneAdapter() : Adapter("microphone"), ITargetedRead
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
}
internal sealed class AlertsAdapter() : Adapter("alertSounds"), ITargetedRead
{
    protected override Snapshot Observe() => Audio.Alerts();
    protected override void Apply(Snapshot target) => Audio.Alerts(target.Identity, target.On);
    protected override Snapshot Reread(Snapshot target) => Audio.Alerts(target.Identity, null);
    public Result<Snapshot> ReadTarget(Snapshot before) => Guard(() => Audio.Alerts(before.Identity, null));
}
