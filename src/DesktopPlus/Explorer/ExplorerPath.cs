using System.Runtime.InteropServices;

namespace DesktopPlus.Explorer;

internal static class ExplorerPath
{
    /// <summary>The "This PC" page: the list of drives.</summary>
    public const string ThisPc = "";

    /// <summary>True for addresses only Windows Explorer can show (shell:, ::{CLSID}, URLs).</summary>
    public static bool IsShell(string input)
    {
        string text = input.Trim();
        return text.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("::") || text.Contains("://");
    }

    /// <summary>Turns typed text into an existing folder path, or null when it isn't one.</summary>
    public static string? Resolve(string input)
    {
        string text = Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
        if (text.Length == 0 || IsShell(text) || text.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return null;
        }

        if (text.Length == 2 && text[1] == ':')
        {
            text += '\\';
        }

        try
        {
            string full = Path.GetFullPath(text);
            return Directory.Exists(full) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>The folder above <paramref name="path"/>; a drive root goes up to This PC, This PC has no parent.</summary>
    public static string? Parent(string path)
    {
        if (path == ThisPc)
        {
            return null;
        }

        return Path.GetDirectoryName(path.TrimEnd('\\')) is { Length: > 0 } parent ? parent : ThisPc;
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        string[] units = ["KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = -1;
        do
        {
            value /= 1024;
            unit++;
        }
        while (value >= 1024 && unit < units.Length - 1);

        return value >= 100 || unit == 0 ? $"{Math.Round(value):0} {units[unit]}" : $"{value:0.#} {units[unit]}";
    }

    /// <summary>A name that doesn't exist yet in <paramref name="folder"/>: "New folder", "New folder (2)", ...</summary>
    public static string UniqueName(string folder, string baseName)
    {
        string name = baseName;
        for (int i = 2; Path.Exists(Path.Combine(folder, name)); i++)
        {
            name = $"{baseName} ({i})";
        }

        return name;
    }

    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");

    public static string Downloads()
    {
        try
        {
            if (SHGetKnownFolderPath(DownloadsId, 0, IntPtr.Zero, out string path) == 0)
            {
                return path;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] out string path);
}

/// <summary>Sorts names the way Explorer does: "file2" before "file10".</summary>
internal sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? x, string? y) => StrCmpLogicalW(x ?? "", y ?? "");

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string x, string y);
}
