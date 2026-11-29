using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Poise.Windows;

namespace Poise;

public sealed partial class DesktopApp
{
    // The second walk (--smoke-locale DIR). It runs with the pseudo-locale on, so every string that comes from
    // Strings/en.json is accented, longer and bracketed, and visits every view twice more:
    //
    //   pseudo  fails on any text or accessible name that is not from the string resources (a sentence still
    //           written in code or XAML), and on any text that no longer fits now that it is a third longer;
    //   rtl     the same views laid out right to left, with the same fit checks.
    //
    // Each view is pictured (pseudo/…png, rtl/…png). Every problem is collected and written to
    // locale-problems.txt before the walk fails, so one run shows them all.
    async Task LocaleWalk(string output)
    {
        Directory.CreateDirectory(output);
        if (!T.Pseudo) throw new InvalidOperationException("The locale walk needs the pseudo-locale: start with --smoke-locale so it is on before any view is built.");
        var problems = new List<string>(); int views = 0;
        static Task Pause(int ms = 90) => Task.Delay(ms);
        Chrome.SolidOnly = true; Preferences.LinkMode = LinkModes.Ask;
        // What may be itself on screen: the product's name, names the user chose, key names, numbers and paths.
        string[] Data() =>
        [
            .. Preferences.AllScenes().Select(s => s.Name), .. Preferences.Hotkeys.Values.Where(v => !string.IsNullOrWhiteSpace(v)), .. Preferences.KeptApps, .. Preferences.AppNames.Values,
            .. Screens.All().Select(d => d.Name), .. Settings?.View.RunningApps.Select(r => r.Name) ?? [], Store.Root, ProductInfo.Version, "Ctrl", "Alt", "Shift", "Win", "Esc", "Poise.exe", "poise://", "Poise", "retiredSwitch", "recordingResolution",
        ];
        string WithoutData(string text)
        {
            foreach (string known in Data().Where(d => d.Length > 0).Distinct().OrderByDescending(d => d.Length)) text = text.Replace(known, " ", StringComparison.OrdinalIgnoreCase);
            // A colour (#5145AC), a function key or a single key cap (F9, K) is not a word.
            text = System.Text.RegularExpressions.Regex.Replace(text, @"#[0-9A-Fa-f]{6}\b|\bF\d{1,2}\b|(?<![\p{L}])[A-Z](?![\p{L}])", " ");
            return text;
        }
        async Task Check(string name, Window window, FrameworkElement? area, bool rtl)
        {
            window.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; window.UpdateLayout(); await Pause();
            string where = (rtl ? "rtl " : "pseudo ") + name; views++;
            if (!rtl) problems.AddRange(Inspect.Untranslated(window, WithoutData).Select(p => where + ": " + p));
            problems.AddRange(Inspect.Clipped(window, WithoutData).Select(p => where + ": " + p));
            if (area != null) problems.AddRange(Inspect.Overflow(area).Select(p => where + ": " + p));
            if (rtl && Inspect.Visuals(window).OfType<TextBlock>().FirstOrDefault(t => t.IsVisible && t is not Icon && t.FlowDirection != FlowDirection.RightToLeft && t.Text.Any(char.IsLetter) && T.LooksPseudo(t.Text)) is { } stray) problems.Add($"{where}: \"{stray.Text}\" is still laid out left to right");
            try { Inspect.Capture(window, Path.Combine(output, rtl ? "rtl" : "pseudo", name + ".png")); } catch (Exception ex) when (ex is IOException or InvalidOperationException) { problems.Add($"{where}: no picture ({ex.Message})"); }
        }
        // Something in the journal, so that the views that only appear then are there to be looked at.
        Coordinator.Journal.Entries.Add(new JournalEntry { Switch = "retiredSwitch", Phase = "applied", Error = Coordinator.Retry("nothing") });
        Coordinator.Journal.Entries.Add(new JournalEntry { Switch = "recordingResolution", Owner = "recording", Phase = "applied", Before = new(@"\\.\DISPLAY1", "1920x1080@60", false), After = new(@"\\.\DISPLAY1", "1280x720@60", true), Deadline = DateTimeOffset.UtcNow.AddHours(2) });
        foreach (bool rtl in new[] { false, true })
        {
            // The flyout: home in both layouts, every options page, a scene running, the countdown.
            foreach (string layout in Preferences.Layouts)
            {
                Preferences.Layout = layout; Flyout.ShowHome(); Flyout.ShowAtTray(); await Pause(250);
                await Check("flyout-" + layout.ToLowerInvariant(), Flyout, null, rtl);
            }
            Preferences.Layout = "List";
            foreach (var d in Catalog.All) { Flyout.ShowDetail(d.Id); await Pause(); await Check("options-" + d.Id, Flyout, null, rtl); }
            Flyout.ShowHome(); await Pause();
            if (Coordinator.Set("keepAwake", true, minutes: 90) == null) { Flyout.Refresh(); await Pause(); await Check("flyout-timer", Flyout, null, rtl); Coordinator.Set("keepAwake", false); }
            Coordinator.TakeNote(); DismissNotice();
            Say(NoticeKind.Error, T.F("Link.Keys", "Ctrl+Alt+L")); await Pause(); await Check("flyout-notice", Flyout, null, rtl); DismissNotice();
            // Settings: every page, wide and narrow, and with settings locked by policy.
            OpenSettings("General"); await Pause(250);
            foreach (double width in new[] { 900.0, 480.0 })
            {
                Settings!.Width = width; await Pause(200);
                foreach (string page in new[] { "General", "Shortcuts", "Switches", "Taskbar & Tray", "Scenes", "Links and automation", "About", "Welcome" })
                {
                    Settings.ShowPage(page); await Pause();
                    await Check($"settings-{page.ToLowerInvariant().Replace(" & ", "-").Replace(' ', '-')}-{width:0}", Settings, Settings.PageArea, rtl);
                }
            }
            Settings!.Width = 900; Preferences.AllowLink("off/keepAwake"); Preferences.AllowLink(LinkConsent.SceneKey(Preferences.Record));
            ApplyPolicy(new PolicySettings { LockSettings = true, DisableKeyboardLock = true, DisableResolutionChange = true, DisableAutomation = true, LinkMode = LinkModes.Ask });
            foreach (string page in new[] { "General", "Scenes", "Links and automation" }) { Settings.ShowPage(page); await Pause(); await Check("managed-" + page.ToLowerInvariant().Replace(' ', '-'), Settings, Settings.PageArea, rtl); }
            Flyout.ShowDetail("keyboardLock"); Flyout.ShowAtTray(); await Pause(); await Check("managed-options", Flyout, null, rtl);
            ApplyPolicy(PolicySettings.None); Preferences.LinkAllowed.Clear(); Flyout.ShowHome(); Flyout.Hide(); await Pause();
            // On-screen feedback.
            Hud.Confirm(Confirmations.Switch("microphone", true, "Ctrl+Alt+M")); await Pause(150); await Check("feedback-confirmation", Hud.Confirmation!, null, rtl);
            Hud.Confirm(Confirmations.SceneStopped("Present", timeLimit: true, by: null)); await Pause(150); await Check("feedback-confirmation-scene", Hud.Confirmation!, null, rtl); Hud.EndConfirmation();
            Hud.Countdown(Confirmations.CountdownTitle("Record"), Confirmations.CountdownDetail(4, "Ctrl+Alt+R"), 3, () => { }); await Pause(150); await Check("feedback-countdown", Hud.CountdownCard!, null, rtl); Hud.EndCountdown();
            Hud.Problem(T.F("Link.Keys", "Ctrl+Alt+L"), string.Join("\n", Enumerable.Repeat(T.S("Link.TooMany"), 2)), () => { }, () => { }, null); await Pause(150); await Check("feedback-problem", Hud.ProblemCard!, null, rtl);
            Hud.Problem(T.S("Link.CardName"), T.S("Link.Busy"), null, () => { }, null); await Pause(150); await Check("feedback-notice", Hud.ProblemCard!, null, rtl); Hud.DismissProblem();
            var present = Preferences.FindScene("present")!;
            if (LinkConsent.Describe(["--command", "scene-start", "present", "--minutes", "45"], Coordinator) is { } ask)
            {
                Hud.Consent(ask, true, "Ctrl+Alt+L", TimeSpan.FromMilliseconds(40), (_, _) => { }); await Pause(200); await Check("feedback-consent", Hud.ConsentCard!, null, rtl); Hud.EndConsent();
            }
            else problems.Add("the consent card for the Present scene could not be described");
            if (Coordinator.Set("keyboardLock", true) == null)
            {
                await Pause(150); var keyboard = resources.OfType<KeyboardLockAdapter>().Single();
                if (keyboard.Window is { } lockWindow) { keyboard.Pressed(27, true); keyboard.Pressed(27, false); await Pause(); await Check("keyboard-lock", lockWindow, null, rtl); }
                Coordinator.Set("keyboardLock", false); await Pause(150);
            }
            // The tray menu is a popup with a tree of its own.
            TrayMenu.Menu.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; TrayMenu.Open(); await Pause(300);
            if (TrayMenu.Menu.IsOpen)
            {
                views++; string where = (rtl ? "rtl " : "pseudo ") + "tray-menu";
                if (!rtl) problems.AddRange(Inspect.Untranslated(TrayMenu.Menu, WithoutData).Select(p => where + ": " + p));
                problems.AddRange(Inspect.Clipped(TrayMenu.Menu, WithoutData).Select(p => where + ": " + p));
                Inspect.CaptureElement(TrayMenu.Menu, Path.Combine(output, rtl ? "rtl" : "pseudo", "tray-menu.png"));
                TrayMenu.Menu.IsOpen = false; await Pause();
            }
            else problems.Add("the tray menu did not open");
            Settings!.FlowDirection = FlowDirection.LeftToRight; Flyout.FlowDirection = FlowDirection.LeftToRight;
        }
        if (T.Missing.Count > 0) problems.Add("strings asked for that no file has: " + string.Join(", ", T.Missing.Order().Take(20)));
        Coordinator.Journal.Entries.Clear(); Coordinator.RestoreAll();
        problems = [.. problems.Distinct()];
        File.WriteAllLines(Path.Combine(output, "locale-problems.txt"), problems);
        Log.Write($"locale walk: {views} views, {problems.Count} problems");
        if (failing) return;
        if (problems.Count > 0) throw new InvalidOperationException($"Locale walk: {problems.Count} problems (all are in locale-problems.txt). First: " + string.Join(" | ", problems.Take(6)));
        Store.Save("locale-result.json", new { ok = true, views, language = T.Language, pseudo = T.Pseudo, sample = T.S("Link.AllowOnce") }); Quit();
    }
}
