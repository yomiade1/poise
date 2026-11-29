using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;

namespace Poise.Setup;

// The installer's window. It shows what Program does and never does anything itself: Install and Uninstall
// are the same code a silent run uses.
public partial class SetupWindow : Window
{
    public enum Stage { Ready, Running, Working, Done, Failed }
    readonly Options options;
    bool wasRunning, busy;
    public Stage Showing { get; private set; }
    internal SetupWindow(Options options)
    {
        this.options = options; InitializeComponent();
        bool remove = options.Remove;
        Title = remove ? SetupText.UninstallTitle : SetupText.InstallTitle; Heading.Text = Title; Mark.Text = "";
        Lead.Text = remove ? SetupText.UninstallLead : SetupText.InstallLead;
        Facts.Text = remove ? SetupText.UninstallFacts : SetupText.Facts(Program.AppVersion, Program.Architecture);
        TargetLabel.Text = remove ? SetupText.RemovesFrom : SetupText.InstallsTo; TargetText.Text = options.Target;
        Go.Content = remove ? SetupText.Uninstall : SetupText.Install; Cancel.Content = SetupText.Cancel;
        RunningTitle.Text = SetupText.RunningTitle; RunningText.Text = remove ? SetupText.RunningUninstall : SetupText.RunningInstall;
        CloseApp.Content = SetupText.CloseAndContinue; NotNow.Content = SetupText.Cancel;
        Retry.Content = SetupText.TryAgain; GiveUp.Content = SetupText.Close; Open.Content = SetupText.OpenPoise; Finish.Content = SetupText.Close;
        Foot.Text = SetupText.Foot; AutomationProperties.SetName(Bar, SetupText.ProgressName);
        Go.Click += (_, _) => Begin(); Retry.Click += (_, _) => Begin();
        CloseApp.Click += (_, _) => Work(closeFirst: true);
        Cancel.Click += (_, _) => Close(); NotNow.Click += (_, _) => Show(Stage.Ready); GiveUp.Click += (_, _) => Close(); Finish.Click += (_, _) => Close();
        Open.Click += (_, _) => { Program.Launch(options, background: false); Close(); };
        SourceInitialized += (_, _) => Chrome.Refresh(this);
        // Closing the window while files are being copied would leave the copy running with nobody to tell.
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        Show(Stage.Ready);
    }
    internal void Show(Stage stage)
    {
        Showing = stage;
        ReadyPanel.Visibility = stage == Stage.Ready ? Visibility.Visible : Visibility.Collapsed;
        RunningPanel.Visibility = stage == Stage.Running ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanel.Visibility = stage == Stage.Working ? Visibility.Visible : Visibility.Collapsed;
        DonePanel.Visibility = stage == Stage.Done ? Visibility.Visible : Visibility.Collapsed;
        FailedPanel.Visibility = stage == Stage.Failed ? Visibility.Visible : Visibility.Collapsed;
        UpdateLayout();
        // The keyboard goes to the first thing that can be done now; never to a button that changes the PC
        // while a question is being asked.
        (stage switch { Stage.Ready => Go, Stage.Running => NotNow, Stage.Done => options.Remove || wasRunning ? Finish : Open, Stage.Failed => Retry, _ => null })?.Focus();
    }
    void Announce(UIElement element, string text)
    {
        try { (UIElementAutomationPeer.FromElement(element) ?? UIElementAutomationPeer.CreatePeerForElement(element))?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, text, "PoiseSetup"); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or NotSupportedException) { }
    }
    // Install or Uninstall was pressed. If Poise is running from this folder, ask before anything else.
    void Begin()
    {
        try { if (Program.Running(options.Target)) { Show(Stage.Running); Announce(RunningTitle, SetupText.Announce(RunningTitle.Text, RunningText.Text)); return; } }
        catch (Exception ex) { Fail(ex); return; }
        Work(closeFirst: false);
    }
    async void Work(bool closeFirst)
    {
        if (busy) return;
        busy = true; Bar.Value = 0; StatusText.Text = closeFirst ? SetupText.Closing : SetupText.Checking; Show(Stage.Working);
        var progress = new Progress<Step>(step => { Bar.Value = step.Fraction; StatusText.Text = step.Text; });
        try
        {
            // Copying the payload takes a few seconds. Keep the window responsive while it runs.
            wasRunning = await Program.RunSta(() => Program.Perform(options, closeFirst, progress)) || wasRunning;
            busy = false; Bar.Value = 1;
            DoneText.Text = options.Remove ? SetupText.Removed : wasRunning ? SetupText.InstalledAndRestarted : SetupText.Installed;
            Open.Visibility = options.Remove || wasRunning ? Visibility.Collapsed : Visibility.Visible;
            Show(Stage.Done); Announce(DoneText, DoneText.Text);
        }
        catch (Exception ex) { busy = false; Fail(ex); }
    }
    internal void Fail(Exception ex)
    {
        Program.WriteError(options, ex);
        FailedTitle.Text = options.Remove ? SetupText.UninstallFailed : SetupText.InstallFailed; FailedText.Text = ex.Message;
        Show(Stage.Failed); Announce(FailedTitle, SetupText.Announce(FailedTitle.Text, ex.Message));
    }
    // For the installer's own smoke check: each stage as a user would meet it, without touching the PC.
    internal void Stage_(Stage stage, double progress = 0, string text = "")
    {
        if (stage == Stage.Working) { Bar.Value = progress; StatusText.Text = text; }
        if (stage == Stage.Done) { DoneText.Text = text; Open.Visibility = options.Remove ? Visibility.Collapsed : Visibility.Visible; }
        if (stage == Stage.Failed) { FailedTitle.Text = options.Remove ? SetupText.UninstallFailed : SetupText.InstallFailed; FailedText.Text = text; }
        Show(stage);
    }
    internal FrameworkElement Body => Root;
}
