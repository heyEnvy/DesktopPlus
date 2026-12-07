namespace DesktopPlus;

internal static class AppPaths
{
    private static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    // The app was called DuskBar before; its folder moves over on the first start.
    public static string OldDataDir { get; } = Path.Combine(Roaming, "DuskBar");

    public static bool MovedFromOldName { get; private set; }

    public static string DataDir { get; } = OpenDataDir();

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    public static string UserThemesDir => Directory.CreateDirectory(Path.Combine(DataDir, "Themes")).FullName;

    public static string IconsDir => Directory.CreateDirectory(Path.Combine(DataDir, "Icons")).FullName;

    public static string LogFile => Path.Combine(DataDir, "desktopplus.log");

    public static string ExePath => Environment.ProcessPath!;

    private static string OpenDataDir()
    {
        string dir = Path.Combine(Roaming, "DesktopPlus");
        if (!Directory.Exists(dir) && Directory.Exists(OldDataDir))
        {
            try
            {
                Directory.Move(OldDataDir, dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                CopyAll(OldDataDir, dir);
            }

            MovedFromOldName = true;
        }

        return Directory.CreateDirectory(dir).FullName;
    }

    private static void CopyAll(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from))
        {
            try
            {
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), false);
            }
            catch (IOException)
            {
            }
        }

        foreach (string sub in Directory.EnumerateDirectories(from))
        {
            CopyAll(sub, Path.Combine(to, Path.GetFileName(sub)));
        }
    }
}
