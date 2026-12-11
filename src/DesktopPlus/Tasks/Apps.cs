using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Media;
using ManagedShell.Common.Helpers;
using ManagedShell.ShellFolders;
using ManagedShell.WindowsTasks;
using Microsoft.Win32;
using static ManagedShell.Interop.NativeMethods;

namespace DesktopPlus.Tasks;

internal static partial class Apps
{
    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    private static readonly Dictionary<string, AppIdentity> PinIdentityCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ShellItem> ItemCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConditionalWeakTable<ApplicationWindow, AppIdentity> WindowIdentityCache = new();

    private static readonly PROPERTYKEY AppUserModelIdKey = new() { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };

    public static AppIdentity IdentityOf(ApplicationWindow window) =>
        WindowIdentityCache.GetValue(window, w =>
        {
            string aumid = w.AppUserModelID;
            if (string.IsNullOrEmpty(aumid))
            {
                aumid = ShellHelper.GetAppUserModelIdForHandle(w.Handle);
            }

            return new AppIdentity(NullIfEmpty(aumid), NullIfEmpty(w.WinFileName));
        });

    public static AppIdentity IdentityOf(string launchPath)
    {
        if (PinIdentityCache.TryGetValue(launchPath, out AppIdentity? cached))
        {
            return cached;
        }

        AppIdentity identity;
        if (launchPath.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            identity = IdentityOfAppsFolderId(launchPath[AppsFolderPrefix.Length..]);
        }
        else if (launchPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            identity = new AppIdentity(NullIfEmpty(ReadLinkAumid(launchPath)), NullIfEmpty(ShellLinkHelper.GetLinkTarget(IntPtr.Zero, launchPath)));
        }
        else
        {
            identity = new AppIdentity(null, launchPath);
        }

        PinIdentityCache[launchPath] = identity;
        return identity;
    }

    public static string LaunchPathOf(ApplicationWindow window)
    {
        AppIdentity app = IdentityOf(window);
        bool packaged = window.IsUWP || (app.Aumid != null && app.Aumid.Contains('!'));
        return packaged ? AppsFolderPrefix + app.Aumid : window.WinFileName;
    }

    public static ShellItem ItemOf(string launchPath)
    {
        if (!ItemCache.TryGetValue(launchPath, out ShellItem? item))
        {
            item = new ShellItem(launchPath);
            ItemCache[launchPath] = item;
        }

        return item;
    }

    public static string DisplayNameOf(string launchPath)
    {
        string name = ItemOf(launchPath).DisplayName;
        return string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(launchPath) : name;
    }

    public static ImageSource? IconOf(string launchPath) => ItemOf(launchPath).LargeIcon;

    public static void Launch(string launchPath, string? arguments = null, bool asAdmin = false)
    {
        try
        {
            var info = new ProcessStartInfo(launchPath) { UseShellExecute = true };
            if (!string.IsNullOrEmpty(arguments))
            {
                info.Arguments = arguments;
            }

            if (asAdmin)
            {
                info.Verb = "runas";
            }

            Process.Start(info);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
        }
        catch (Exception ex)
        {
            Log.Error($"Launch failed: {launchPath}", ex);
        }
    }

    public static void OpenFileLocation(string launchPath)
    {
        string? target = launchPath.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase)
            ? IdentityOf(launchPath).ExePath
            : launchPath;

        if (target != null && (File.Exists(target) || Directory.Exists(target)))
        {
            Process.Start("explorer.exe", $"/select,\"{target}\"");
        }
    }

    /// <summary>Opens a folder the way Windows does, so it goes to the file manager set to open folders (like Arke) or else File Explorer.</summary>
    public static void OpenFolder(string path) => Launch(path);

    /// <summary>The Downloads folder, wherever it was moved to.</summary>
    public static string DownloadsFolder() =>
        SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out string folder) == 0
            ? folder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>Opens the file manager set to open folders, as it starts on its own; File Explorer when none is set.</summary>
    public static void OpenFileManager() => Launch(FolderHandler() ?? "explorer.exe");

    /// <summary>Arke, the file manager, when it is installed: from its folder handler, or else its default install folder.</summary>
    public static string? Arke()
    {
        if (FolderHandler() is { } handler && Path.GetFileName(handler).Equals("arke.exe", StringComparison.OrdinalIgnoreCase))
        {
            return handler;
        }

        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Arke", "arke.exe");
        return File.Exists(installed) ? installed : null;
    }

    // The exe of a per-user "open" verb for folders that isn't File Explorer itself, like the one Arke sets.
    private static string? FolderHandler()
    {
        using RegistryKey? command = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Folder\shell\open\command");
        if (command?.GetValue("") is not string text || text.Length == 0)
        {
            return null;
        }

        string exe = text.StartsWith('"') ? text[1..Math.Max(1, text.IndexOf('"', 1))] : text.Split(' ')[0];
        return File.Exists(exe) && !Path.GetFileName(exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) ? exe : null;
    }

    public static IEnumerable<string> WindowsTaskbarPins()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.lnk").OrderBy(f => f) : [];
    }

    [GeneratedRegex(@"^\{(?<guid>[0-9A-Fa-f-]{36})\}\\(?<rest>.+)$")]
    private static partial Regex KnownFolderPathRegex();

    private static AppIdentity IdentityOfAppsFolderId(string id)
    {
        Match match = KnownFolderPathRegex().Match(id);
        if (match.Success && SHGetKnownFolderPath(Guid.Parse(match.Groups["guid"].Value), 0, IntPtr.Zero, out string folder) == 0)
        {
            return new AppIdentity(null, Path.Combine(folder, match.Groups["rest"].Value));
        }

        if (Path.IsPathFullyQualified(id))
        {
            return new AppIdentity(null, id);
        }

        return new AppIdentity(id, null);
    }

    private static string? ReadLinkAumid(string linkPath)
    {
        try
        {
            Guid iid = typeof(IPropertyStore).GUID;
            SHGetPropertyStoreFromParsingName(linkPath, IntPtr.Zero, 0, ref iid, out IPropertyStore store);
            PROPERTYKEY key = AppUserModelIdKey;
            store.GetValue(ref key, out PropVariant value);
            string? aumid = value.Value?.ToString();
            value.Clear();
            Marshal.ReleaseComObject(store);
            return aumid;
        }
        catch
        {
            return null;
        }
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHGetPropertyStoreFromParsingName(string path, IntPtr bindContext, int flags, ref Guid riid, out IPropertyStore store);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);
}
