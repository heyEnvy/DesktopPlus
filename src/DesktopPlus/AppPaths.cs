namespace DesktopPlus;

internal static class AppPaths
{
    private static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static string DataDir { get; } = Directory.CreateDirectory(Path.Combine(Roaming, "DesktopPlus")).FullName;

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    public static string UserThemesDir => Directory.CreateDirectory(Path.Combine(DataDir, "Themes")).FullName;

    public static string IconsDir => Directory.CreateDirectory(Path.Combine(DataDir, "Icons")).FullName;

    public static string LogFile => Path.Combine(DataDir, "desktopplus.log");

    public static string ExePath => Environment.ProcessPath!;
}
