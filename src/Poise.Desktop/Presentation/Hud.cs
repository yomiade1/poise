using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Poise.Windows;

namespace Poise;

// One piece of on-screen feedback. Which of the three it is decides what it shows and how it behaves: the
// confirmation is a layered window that lets clicks through; the countdown and the problem card are ordinary
// windows with buttons. All are topmost, stay out of Alt+Tab and never become the active window.
public partial class HudWindow : Window
{
    public enum Kind { Confirmation, Countdown, Problem, Consent }
    public Kind What { get; }
    public HudWindow(Kind what)
    {
        What = what; InitializeComponent();
        // A window with per-pixel transparency can be any shape and can pass clicks through. Only the
        // confirmation needs either, so only it pays for being layered.
        if (what == Kind.Confirmation) { AllowsTransparency = true; Background = Brushes.Transparent; }
        (what switch { Kind.Confirmation => Pill, Kind.Countdown => Count, Kind.Consent => Consent, _ => Problem }).Visibility = Visibility.Visible;
        SourceInitialized += (_, _) => { Hud.NeverActive(this, clickThrough: what == Kind.Confirmation); if (what != Kind.Confirmation) Chrome.Refresh(this); };
    }
    internal FrameworkElement Body => Root;
    internal bool ClickThrough => new WindowInteropHelper(this).Handle is nint handle && handle != 0 && (Native.GetWindowLongPtr(handle, -20) & 0x20) != 0;
    internal bool NoActivate => new WindowInteropHelper(this).Handle is nint handle && handle != 0 && (Native.GetWindowLongPtr(handle, -20) & 0x08000000) != 0;
}

// On-screen feedback for what happens while the flyout is closed. Owned by the UI thread.
public sealed class Hud(DesktopApp app)
{
    HudWindow? pill, count, problem, consent;
    readonly DispatcherTimer pillTimer = new() { Interval = TimeSpan.FromSeconds(2.8) }, problemTimer = new();
    bool wired;
    Action? cancelCountdown, retry, details;
    Action<bool, bool>? answer;
    readonly DispatcherTimer allowTimer = new();
    // The last thing said to assistive technology, for the smoke walk.
    internal static string LastAnnounced { get; private set; } = "";
    internal HudWindow? Confirmation => pill is { IsVisible: true } ? pill : null;
    internal HudWindow? CountdownCard => count is { IsVisible: true } ? count : null;
    internal HudWindow? ProblemCard => problem is { IsVisible: true } ? problem : null;
    // Windows' own "animation effects" setting decides whether anything fades. Nothing moves in an unattended run.
    bool Motion => SystemParameters.ClientAreaAnimation && !app.Unattended;

    // Makes a window one that can never become the active window: it is shown without activation, a click on
    // it does not activate it (WM_MOUSEACTIVATE answers MA_NOACTIVATE), and it stays out of Alt+Tab.
    internal static void NeverActive(Window window, bool clickThrough = false)
    {
        nint handle = new WindowInteropHelper(window).Handle; if (handle == 0) return;
        Native.SetWindowLongPtr(handle, -20, Native.GetWindowLongPtr(handle, -20) | 0x08000000 | 0x80 | (clickThrough ? 0x20 : 0));
        HwndSource.FromHwnd(handle)?.AddHook((nint _, int message, nint _, nint _, ref bool handled) => { if (message != 0x21) return 0; handled = true; return 3; });
    }
    // Shows a window sized to its content on the display the pointer is on: centred near the bottom, or in the
    // corner above the notification area. Position is set in that display's own pixels, as for the flyout.
    internal static void Place(Window window, bool corner = false)
    {
        var (work, scale) = Native.MonitorAtCursor();
        nint handle = new WindowInteropHelper(window).EnsureHandle();
        // Move first, so that the window takes on the scale of the display it is going to before it is measured.
        if (!window.IsVisible) Native.SetWindowPos(handle, 0, work.Left, work.Top, 0, 0, 0x1 | 0x4 | 0x10);
        if (!window.IsVisible) window.Show();
        window.UpdateLayout();
        var at = Placement.Hud(work, scale, window.ActualWidth, window.ActualHeight, corner);
        Native.SetWindowPos(handle, -1, at.Left, at.Top, 0, 0, 0x1 | 0x10);
    }
    // Tells assistive technology what a sighted user has just been shown. A notification event is spoken
    // whichever window has focus, which matters here because these windows never take it.
    internal static void Announce(UIElement element, string text, bool important = false)
    {
        LastAnnounced = text;
        try
        {
            var peer = UIElementAutomationPeer.FromElement(element) ?? UIElementAutomationPeer.CreatePeerForElement(element);
            peer?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, important ? AutomationNotificationProcessing.ImportantMostRecent : AutomationNotificationProcessing.MostRecent, text, "PoiseFeedback");
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or NotSupportedException) { Log.Write("announcement: " + ex.Message); }
    }
    void Wire()
    {
        if (wired) return; wired = true;
        pillTimer.Tick += (_, _) => { pillTimer.Stop(); Leave(pill); };
        problemTimer.Tick += (_, _) => DismissProblem();
    }
    void Arrive(HudWindow window)
    {
        window.Body.BeginAnimation(UIElement.OpacityProperty, Motion ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { FillBehavior = FillBehavior.Stop } : null);
        window.Body.Opacity = 1;
    }
    void Leave(HudWindow? window)
    {
        if (window is not { IsVisible: true }) return;
        if (!Motion) { window.Hide(); return; }
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop };
        fade.Completed += (_, _) => { if (window == pill && pillTimer.IsEnabled) return; window.Hide(); };
        window.Body.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // A brief confirmation. A newer one replaces the one that is showing.
    public void Confirm(Confirmation what)
    {
        Wire(); pill ??= new HudWindow(HudWindow.Kind.Confirmation);
        bool fresh = !pill.IsVisible;
        pill.PillTitle.Text = what.Title; pill.PillDetail.Text = what.Detail; pill.PillDetail.Visibility = what.Detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        pill.PillGlyph.Text = what.Switch.Length > 0 ? SwitchLook.Of(what.Switch).Glyph : Glyphs.Check;
        // Filled with the accent for something turned on, quiet for something turned off: the same rule as the flyout's tiles.
        pill.PillTile.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, what.On ? "Accent" : "Raised");
        pill.PillGlyph.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, what.On ? "OnAccent" : "Text");
        Place(pill); if (fresh) Arrive(pill); else { pill.Body.BeginAnimation(UIElement.OpacityProperty, null); pill.Body.Opacity = 1; }
        pillTimer.Stop(); pillTimer.Start();
        Announce(pill.PillTitle, what.Detail.Length > 0 ? T.F("Hud.Announce.Confirmation", what.Title, what.Detail) : what.Title);
        Log.Write("confirmed on screen: " + what.Title);
    }
    internal void EndConfirmation() { pillTimer.Stop(); pill?.Hide(); }

    // The countdown before a scene starts. Called once a second with the number to show.
    public void Countdown(string title, string detail, int left, Action cancel)
    {
        Wire();
        if (count == null) { count = new HudWindow(HudWindow.Kind.Countdown); count.CountCancel.Click += (_, _) => cancelCountdown?.Invoke(); }
        cancelCountdown = cancel; bool fresh = !count.IsVisible;
        count.CountTitle.Text = title; count.CountDetail.Text = detail; count.CountNumber.Text = left.ToString(T.Culture);
        Place(count); if (fresh) Arrive(count);
        Announce(count.CountTitle, fresh ? T.F("Hud.Announce.Countdown", title, left, detail) : left.ToString(T.Culture), important: fresh);
    }
    public void EndCountdown() { cancelCountdown = null; Leave(count); }

    // A problem. With retry, it is about changes that could not be restored and stays until they are, or until
    // it is dismissed; without, it goes away by itself after lifetime.
    public void Problem(string title, string text, Action? retry, Action details, TimeSpan? lifetime)
    {
        Wire();
        if (problem == null)
        {
            problem = new HudWindow(HudWindow.Kind.Problem);
            problem.ProblemClose.Click += (_, _) => DismissProblem();
            problem.ProblemRetry.Click += (_, _) => this.retry?.Invoke();
            problem.ProblemDetails.Click += (_, _) => { var open = this.details; DismissProblem(); open?.Invoke(); };
        }
        this.retry = retry; this.details = details; bool fresh = !problem.IsVisible;
        problem.ProblemTitle.Text = title; problem.ProblemText.Text = text;
        problem.ProblemRetry.Visibility = retry != null ? Visibility.Visible : Visibility.Collapsed;
        problem.ProblemDetails.Content = retry != null ? T.S("Hud.Problem.Details") : T.S("Hud.Problem.Open");
        AutomationProperties.SetName(problem.ProblemDetails, retry != null ? T.S("Hud.Problem.Details.Name") : T.S("Hud.Problem.Open"));
        Place(problem, corner: true); if (fresh) Arrive(problem);
        problemTimer.Stop(); if (lifetime is TimeSpan life) { problemTimer.Interval = life; problemTimer.Start(); }
        Announce(problem.ProblemTitle, T.F("Hud.Announce.Problem", title, text), important: true);
    }
    // Whether the card showing now is one that waits for a decision.
    internal bool ProblemWaits => problem is { IsVisible: true } && retry != null;
    public void DismissProblem() { problemTimer.Stop(); retry = null; details = null; Leave(problem); }
    internal void PressProblem(string which) { if (which == "retry") retry?.Invoke(); else if (which == "details") { var open = details; DismissProblem(); open?.Invoke(); } else DismissProblem(); }
    internal void PressCancel() => cancelCountdown?.Invoke();

    // A poise:// link asks to change something (S2). The card is shown like the others, without taking focus, so
    // whatever the user was typing goes where it was going and cannot answer it. It has no default and no
    // cancel button, and Allow is disabled until allowAfter has passed. answer is called with (allow, always).
    // The keyboard reaches it only on purpose: FocusConsent, which the shortcut that opens Poise calls.
    public void Consent(LinkAsk ask, bool canRemember, string? openShortcut, TimeSpan allowAfter, Action<bool, bool> answer)
    {
        Wire();
        if (consent == null)
        {
            consent = new HudWindow(HudWindow.Kind.Consent);
            consent.ConsentGlyph.Text = Glyphs.Link; consent.ConsentSource.Text = LinkText.Source;
            consent.ConsentAlways.Content = LinkText.Always; consent.ConsentRefuse.Content = LinkText.Refuse; consent.ConsentAllow.Content = LinkText.AllowOnce;
            AutomationProperties.SetName(consent, LinkText.CardName);
            consent.ConsentRefuse.Click += (_, _) => this.answer?.Invoke(false, false);
            consent.ConsentAllow.Click += (_, _) => this.answer?.Invoke(true, consent.ConsentAlways.IsChecked == true);
            // Esc, once the user has moved the keyboard here, is a no. Enter does nothing unless a button has focus.
            consent.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; this.answer?.Invoke(false, false); } };
            allowTimer.Tick += (_, _) => { allowTimer.Stop(); if (consent is { IsVisible: true }) consent.ConsentAllow.IsEnabled = true; };
        }
        this.answer = answer;
        consent.ConsentTitle.Text = ask.Title; consent.ConsentDetail.Text = ask.Detail;
        consent.ConsentAlways.IsChecked = false; consent.ConsentAlways.Visibility = canRemember ? Visibility.Visible : Visibility.Collapsed;
        consent.ConsentAllow.IsEnabled = false; allowTimer.Stop(); allowTimer.Interval = allowAfter; allowTimer.Start();
        consent.ConsentKeys.Text = string.IsNullOrWhiteSpace(openShortcut) ? "" : LinkText.Keys(openShortcut); consent.ConsentKeys.Visibility = consent.ConsentKeys.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // The confirmation sits in the same place; a question matters more.
        EndConfirmation();
        // If the keyboard was moved here for an earlier question, the card goes back to never taking focus.
        if (new WindowInteropHelper(consent).Handle is nint shown && shown != 0) Native.SetWindowLongPtr(shown, -20, Native.GetWindowLongPtr(shown, -20) | 0x08000000);
        Place(consent); Arrive(consent);
        Announce(consent.ConsentTitle, T.F("Hud.Announce.Consent", ask.Title, ask.Detail, LinkText.Source), important: true);
        Log.Write("asked on screen: " + ask.Title);
    }
    internal HudWindow? ConsentCard => consent is { IsVisible: true } ? consent : null;
    public void EndConsent() { allowTimer.Stop(); answer = null; if (consent is { IsVisible: true }) { consent.Hide(); } }
    // Moves the keyboard to the card, because the user asked to. Focus lands on Don't allow, never on Allow.
    public bool FocusConsent()
    {
        if (consent is not { IsVisible: true }) return false;
        nint handle = new WindowInteropHelper(consent).Handle;
        Native.SetWindowLongPtr(handle, -20, (nint)((long)Native.GetWindowLongPtr(handle, -20) & ~0x08000000L));
        consent.Activate(); consent.ConsentRefuse.Focus();
        return true;
    }
    internal void PressConsent(bool allow, bool always = false)
    {
        if (consent is not { IsVisible: true }) return;
        // As a click would: a disabled Allow does nothing.
        if (allow && !consent.ConsentAllow.IsEnabled) return;
        consent.ConsentAlways.IsChecked = always && consent.ConsentAlways.Visibility == Visibility.Visible;
        answer?.Invoke(allow, consent.ConsentAlways.IsChecked == true);
    }
    public void Close() { pillTimer.Stop(); problemTimer.Stop(); allowTimer.Stop(); foreach (var w in new[] { pill, count, problem, consent }) w?.Close(); pill = count = problem = consent = null; }
}
