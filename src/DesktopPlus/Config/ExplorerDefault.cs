using Microsoft.Win32;

namespace DesktopPlus.Config;

/// <summary>Makes Explorer+ the app that opens folders and drives, by overriding the open verb for the current user only. Windows' own explorer.exe is never touched.</summary>
internal static class ExplorerDefault
{
    public const string Switch = "--explore";
    private static readonly string[] Classes = [@"Software\Classes\Directory\shell", @"Software\Classes\Drive\shell"];

    public static void Apply(bool enabled)
    {
        try
        {
            foreach (string shell in Classes)
            {
                if (enabled)
                {
                    using RegistryKey k = Registry.CurrentUser.CreateSubKey(shell);
                    // Windows ships these with the default verb "none", which skips the open verb entirely.
                    k.SetValue("", "open");
                    using RegistryKey command = k.CreateSubKey(@"open\command");
                    command.SetValue("", $"\"{Environment.ProcessPath}\" {Switch} \"%1\"");
                }
                else
                {
                    // Only our own open verb and default are removed: other tools keep their entries under the same key.
                    using RegistryKey? k = Registry.CurrentUser.OpenSubKey(shell, true);
                    using RegistryKey? command = k?.OpenSubKey(@"open\command");
                    if (command?.GetValue("") is string text && text.Contains(Switch, StringComparison.Ordinal))
                    {
                        k!.DeleteSubKeyTree("open", false);
                        k.DeleteValue("", false);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not update the folder handler", ex);
        }
    }

    public static string? PathFrom(string[] args) => args.Length == 2 && args[0] == Switch ? args[1] : null;
}
