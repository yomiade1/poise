using System.IO;

namespace Poise;

public sealed partial class DesktopApp
{
    // Filled in below this commit: the walk with pseudo-localized text and right to left.
    async Task LocaleWalk(string output)
    {
        Directory.CreateDirectory(output); await Task.Yield();
        Store.Save("locale-result.json", new { ok = true, pending = true }); Quit();
    }
}
