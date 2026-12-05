using Microsoft.Win32;

namespace DuskBar.Config;

/// <summary>Keeps the "start when I sign in" registry entry in step with <see cref="Settings.RunAtStartup"/>.</summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DuskBar";

    public static void Apply(bool enabled)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                key.SetValue(ValueName, $"\"{AppPaths.ExePath}\"");
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not update startup entry", ex);
        }
    }
}
