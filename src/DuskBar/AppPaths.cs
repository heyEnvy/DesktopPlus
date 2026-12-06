namespace DuskBar;

internal static class AppPaths
{
    public static string DataDir { get; } = Directory.CreateDirectory(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DuskBar")).FullName;

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    public static string UserThemesDir => Directory.CreateDirectory(Path.Combine(DataDir, "Themes")).FullName;

    public static string IconsDir => Directory.CreateDirectory(Path.Combine(DataDir, "Icons")).FullName;

    public static string LogFile => Path.Combine(DataDir, "duskbar.log");

    public static string ExePath => Environment.ProcessPath!;
}
