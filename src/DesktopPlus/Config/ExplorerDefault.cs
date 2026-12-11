using Microsoft.Win32;

namespace DesktopPlus.Config;

/// <summary>
/// Desktop+ once had its own file explorer, which could take over opening folders and drives with a per-user open verb
/// pointing at "DesktopPlus.exe --explore". That explorer is gone: this takes the verb back out, so folders open in the
/// file manager Windows uses again. Only our own verb is removed; other tools keep their entries under the same keys.
/// </summary>
internal static class ExplorerDefault
{
    public const string Switch = "--explore";
    private static readonly string[] Classes = [@"Software\Classes\Directory\shell", @"Software\Classes\Drive\shell"];

    public static void Remove()
    {
        try
        {
            foreach (string shell in Classes)
            {
                using RegistryKey? k = Registry.CurrentUser.OpenSubKey(shell, true);
                using RegistryKey? command = k?.OpenSubKey(@"open\command");
                if (command?.GetValue("") is string text && text.Contains(Switch, StringComparison.Ordinal))
                {
                    k!.DeleteSubKeyTree("open", false);
                    k.DeleteValue("", false);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not remove the old folder handler", ex);
        }
    }
}
