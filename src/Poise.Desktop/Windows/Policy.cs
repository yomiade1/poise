using Microsoft.Win32;

namespace Poise.Windows;

// Reads policy from the registry (S4): HKLM\Software\Policies\Poise for the PC and the same key under HKCU for
// the user. Only ever reads. A key that cannot be opened is a value that is not set.
public sealed class RegistryPolicy : IPolicySource
{
    public object? Read(bool machine, string name)
    {
        try
        {
            // The 64-bit view, whichever way this process was built: that is where Group Policy writes.
            using var hive = RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = hive.OpenSubKey(PolicySettings.Key, writable: false);
            return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            Log.Write($"policy value {name} could not be read: {ex.Message}");
            return null;
        }
    }
}
