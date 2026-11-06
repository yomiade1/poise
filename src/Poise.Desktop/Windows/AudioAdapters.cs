namespace Poise.Windows;
internal sealed class MicrophoneAdapter() : Adapter("microphone")
{
    protected override Snapshot Observe() => Audio.Microphone();
    protected override void Apply(Snapshot target) => Audio.Microphone(target.On, target.Identity);
}
internal sealed class AlertsAdapter() : Adapter("alertSounds")
{
    protected override Snapshot Observe() => Audio.Alerts();
    protected override void Apply(Snapshot target) => Audio.Alerts(target.On, target.Identity);
}
