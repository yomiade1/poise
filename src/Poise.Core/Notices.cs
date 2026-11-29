namespace Poise;

public enum NoticeKind { Info, Success, Warning, Error }
public sealed record Notice(NoticeKind Kind, string Text, DateTimeOffset Posted);
// What Poise is currently telling the user. Still one line in the flyout, but each message has a kind and a
// lifetime instead of staying until something overwrites it:
//  - Info and Success are brief: they disappear a few seconds after they are posted, seen or not.
//  - Warning and Error need attention: they wait until the flyout has been open, then stay a while longer.
//    Posted while the flyout is closed, they are also worth showing outside it; Post says when.
// Owned by the UI thread, like everything else that reports to the user. Time is passed in so it can be tested.
public sealed class NoticeBoard
{
    public static readonly TimeSpan Brief = TimeSpan.FromSeconds(8), Attention = TimeSpan.FromSeconds(45);
    // The same text is not shown outside the flyout again within RepeatAfter (a failing timer retries every
    // minute), and no two messages are shown outside it within MinimumGap (a page can open links in a loop).
    public static readonly TimeSpan RepeatAfter = TimeSpan.FromMinutes(10), MinimumGap = TimeSpan.FromSeconds(5);
    Notice? brief, attention;
    DateTimeOffset? seen;
    DateTimeOffset? lastOutside;
    readonly Dictionary<string, DateTimeOffset> outside = [];
    // Returns true when the message should also be shown outside the flyout (it needs attention and the flyout is closed).
    public bool Post(NoticeKind kind, string? text, DateTimeOffset now, bool flyoutVisible)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            // "Nothing to report" clears what the user is looking at, but not an unseen problem.
            brief = null; if (flyoutVisible) { attention = null; seen = null; }
            return false;
        }
        var notice = new Notice(kind, text, now);
        if (kind is NoticeKind.Info or NoticeKind.Success)
        {
            brief = notice; if (flyoutVisible) { attention = null; seen = null; }
            return false;
        }
        attention = notice; brief = null; seen = flyoutVisible ? now : null;
        if (flyoutVisible) return false;
        foreach (string old in outside.Where(p => now - p.Value >= RepeatAfter).Select(p => p.Key).ToArray()) outside.Remove(old);
        if (outside.ContainsKey(text) || (lastOutside is { } last && now - last < MinimumGap)) return false;
        outside[text] = now; lastOutside = now; return true;
    }
    public Notice? Current(DateTimeOffset now, bool flyoutVisible)
    {
        if (brief != null && now - brief.Posted >= Brief) brief = null;
        if (attention != null)
        {
            if (flyoutVisible) seen ??= now;
            if (seen is { } since && now - since >= Attention) { attention = null; seen = null; }
        }
        return brief ?? attention;
    }
    public void Dismiss() { brief = null; attention = null; seen = null; }
}
