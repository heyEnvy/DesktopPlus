using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DesktopPlus.Wallpaper;

public sealed record EngineVideo(string Title, string Path)
{
    public override string ToString() => Title;
}

/// <summary>Finds the video wallpapers Wallpaper Engine has installed from the Steam workshop. Read only.</summary>
internal static partial class WallpaperEngine
{
    private const string AppId = "431960";

    public static List<EngineVideo> Installed()
    {
        var videos = new List<EngineVideo>();
        try
        {
            // Steam's own path ("c:/program files…") and libraryfolders.vdf ("C:\\Program Files…") name the same library, so compare normalised.
            foreach (string library in SteamLibraries().Select(p => System.IO.Path.GetFullPath(p).TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string workshop = System.IO.Path.Combine(library, "steamapps", "workshop", "content", AppId);
                if (!Directory.Exists(workshop))
                {
                    continue;
                }

                foreach (string folder in Directory.GetDirectories(workshop))
                {
                    if (ReadVideo(folder) is { } video)
                    {
                        videos.Add(video);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Wallpaper Engine scan failed", ex);
        }

        return videos.OrderBy(v => v.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    internal static EngineVideo? ReadVideo(string folder)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(folder, "project.json")));
            var root = json.RootElement;
            if (root.GetProperty("type").GetString()?.ToLowerInvariant() != "video" || root.GetProperty("file").GetString() is not { Length: > 0 } file)
            {
                return null;
            }

            string path = System.IO.Path.Combine(folder, file);
            string title = root.TryGetProperty("title", out var t) && t.GetString() is { Length: > 0 } name ? name : System.IO.Path.GetFileName(folder);
            return File.Exists(path) ? new EngineVideo(title, path) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private static IEnumerable<string> SteamLibraries()
    {
        string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam == null)
        {
            yield break;
        }

        yield return steam;
        string vdf = System.IO.Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            foreach (Match m in LibraryPath().Matches(File.ReadAllText(vdf)))
            {
                yield return m.Groups[1].Value.Replace(@"\\", @"\");
            }
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();
}
