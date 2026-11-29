namespace Poise;

// A crash, a power cut or a forced sign-out can leave Poise's changes in place (a muted microphone, a hidden
// taskbar) with Poise not running. They are restored the next time Poise starts, but with "Open Poise at login"
// off that could be days later. While anything is waiting to be restored, this keeps a one-time "start Poise at
// the next sign-in" entry in place, and removes it as soon as nothing is waiting. Owned by the UI thread.
public sealed class SignInRecovery(Func<string?, bool> write, string command)
{
    bool? armed;
    public static string Command(string executable) => $"\"{executable}\" --background";
    // write(command) sets the entry and write(null) removes it; it returns false when Windows refused, and the
    // next journal change tries again. The first call always writes, which clears an entry left by a run that
    // has since been recovered.
    public void Update(Journal journal)
    {
        bool needed = journal.Recording || journal.Entries.Count > 0;
        if (armed == needed) return;
        if (write(needed ? command : null)) armed = needed;
    }
}
