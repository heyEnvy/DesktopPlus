using System.IO.Compression;
using System.Text.Json;

namespace DesktopPlus.Config;

internal static class Backup
{
    public const string Filter = "Desktop+ backup (*.desktopplus)|*.desktopplus;*.duskbar";
    private const string SettingsEntry = "settings.json", FolderEntry = "folder.txt";

    public static void Export(string file)
    {
        Settings.Instance.SaveNow();
        string tmp = file + ".tmp";
        using (ZipArchive zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(AppPaths.SettingsFile, SettingsEntry);
            using (var writer = new StreamWriter(zip.CreateEntry(FolderEntry).Open()))
            {
                writer.Write(AppPaths.DataDir);
            }

            foreach (string folder in (string[])[AppPaths.UserThemesDir, AppPaths.IconsDir])
            {
                foreach (string path in Directory.EnumerateFiles(folder))
                {
                    zip.CreateEntryFromFile(path, Path.GetFileName(folder) + "/" + Path.GetFileName(path));
                }
            }
        }

        File.Move(tmp, file, true);
    }

    public static void Import(string file)
    {
        using ZipArchive zip = ZipFile.OpenRead(file);
        ZipArchiveEntry settings = zip.GetEntry(SettingsEntry) ?? throw new InvalidDataException("No settings in this file.");
        string json;
        using (var reader = new StreamReader(settings.Open()))
        {
            json = reader.ReadToEnd();
        }

        if (zip.GetEntry(FolderEntry) is { } folder)
        {
            using var reader = new StreamReader(folder.Open());
            json = MovePaths(json, reader.ReadToEnd(), AppPaths.DataDir);
        }

        Settings restored = Settings.Parse(json) ?? throw new InvalidDataException("The settings in this file can't be read.");
        foreach (ZipArchiveEntry entry in zip.Entries.Where(e => e.FullName.StartsWith("Themes/") || e.FullName.StartsWith("Icons/")))
        {
            string name = Path.GetFileName(entry.FullName);
            if (name.Length == 0)
            {
                continue;
            }

            string target = entry.FullName.StartsWith("Themes/") ? AppPaths.UserThemesDir : AppPaths.IconsDir;
            entry.ExtractToFile(Path.Combine(target, name), true);
        }

        Settings.Instance.CopyFrom(restored);
        Settings.Instance.SaveNow();
    }

    public static string MovePaths(string json, string from, string to)
    {
        string Escaped(string path) => JsonSerializer.Serialize(path.TrimEnd('\\'))[1..^1];
        return from.Length == 0 ? json : json.Replace(Escaped(from), Escaped(to), StringComparison.OrdinalIgnoreCase);
    }
}
