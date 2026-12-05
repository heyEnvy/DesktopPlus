using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Media;
using ManagedShell.Common.Helpers;
using ManagedShell.ShellFolders;
using ManagedShell.WindowsTasks;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Tasks;

/// <summary>
/// Everything about apps as the shell sees them. An app is named by its launch path: a file
/// (.lnk / .exe) or "shell:AppsFolder\&lt;id&gt;", the same ids the Start menu uses.
/// Pins in settings store launch paths; this resolves them to identities, names, icons and launches.
/// </summary>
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
                // Packaged desktop apps (Terminal, etc.) carry their AUMID on the process, not the window.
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

    /// <summary>The launch path that starts a new instance of the app that owns this window.</summary>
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
            // The user cancelled the UAC prompt.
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

        if (target != null && File.Exists(target))
        {
            Process.Start("explorer.exe", $"/select,\"{target}\"");
        }
    }

    /// <summary>Taskbar pins Windows already had, so DuskBar starts with the same apps.</summary>
    public static IEnumerable<string> WindowsTaskbarPins()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.lnk").OrderBy(f => f) : [];
    }

    // Desktop apps without their own AUMID appear in AppsFolder as "{KnownFolderGuid}\relative\path.exe".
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
