using System.Data;
using System.Data.OleDb;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using DesktopPlus.Tasks;
using ManagedShell.ShellFolders;

namespace DesktopPlus.Launcher;

public enum SearchCategory { All, Folders, Images, Apps, Others }

public sealed record SearchHit(string Name, string Detail, string Glyph, Action Open, Action? Reveal = null, ShellItem? Item = null, Action? Admin = null, SearchCategory Kind = SearchCategory.Others)
{
    public ImageSource? Icon => Item?.LargeIcon;
}

internal static partial class SearchSources
{
    private const int MaxApps = 6;
    private const int MaxFiles = 8;

    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".heic", ".tif", ".tiff", ".svg", ".ico", ".avif"];

    public static bool Fits(SearchHit hit, SearchCategory category) => category == SearchCategory.All || hit.Kind == category;

    public static IReadOnlyList<SearchHit> Instant(string query, SearchCategory category) =>
        Instant(query).Where(h => Fits(h, category)).ToList();

    private static IReadOnlyList<SearchHit> Instant(string query)
    {
        string text = query.Trim();
        if (text.StartsWith(Commands.Prefix))
        {
            return Commands.Search(text[1..]);
        }

        if (text.StartsWith('/'))
        {
            string terms = text[1..].Trim();
            return terms.Length == 0 ? [] : [Web(terms)];
        }

        if (text.StartsWith('=') || text.EndsWith('='))
        {
            string? answer = Calculate(text.Trim('=', ' '));
            return answer == null ? [] :
                [new SearchHit("= " + answer, "Enter copies the answer", "", () => Clipboard.SetText(answer))];
        }

        var hits = AppIndex.Search(text).Take(MaxApps).Select(FromApp).ToList();
        if (text.Length >= 2 && Apps.Arke() is { } arke)
        {
            hits.Add(InArke(arke, text));
        }

        return hits;
    }

    // Arke keeps its own index of every file name on the local drives, so it finds what Windows Search hasn't indexed.
    private static SearchHit InArke(string arke, string terms) =>
        new($"Search “{terms}” in Arke", "File names on all local drives", "",
            () => Apps.Launch(arke, $"--search \"{terms.Replace("\"", "")}\""));

    public static bool WantsFiles(string query, SearchCategory category)
    {
        string text = query.Trim();
        return category != SearchCategory.Apps && text.Length >= 2 && !text.StartsWith('/') && !text.StartsWith(Commands.Prefix) && !text.StartsWith('=') && !text.EndsWith('=');
    }

    public static List<(string Path, string Name, bool Folder)> Files(string query, SearchCategory category)
    {
        var found = new List<(string, string, bool)>();
        string? sql = FileQuery(query, category);
        if (sql == null)
        {
            return found;
        }

        try
        {
            using var connection = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            connection.Open();
            using var command = new OleDbCommand(sql, connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (reader[0] is string path && reader[1] is string name)
                {
                    found.Add((path, name, reader[2] as string == "Directory"));
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Windows Search query failed", ex);
        }

        return found;
    }

    public static SearchHit FromFile(string path, string name, bool folder)
    {
        ShellItem? item = null;
        try
        {
            item = new ShellItem(path);
        }
        catch (Exception ex)
        {
            Log.Error($"No shell item for {path}", ex);
        }

        SearchCategory kind = folder ? SearchCategory.Folders
            : ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) ? SearchCategory.Images
            : SearchCategory.Others;
        return new SearchHit(name, Path.GetDirectoryName(path) ?? path, folder ? "" : "",
            () => Apps.Launch(path), () => Apps.OpenFileLocation(path), item, Kind: kind);
    }

    internal static string? FileQuery(string query, SearchCategory category = SearchCategory.All)
    {
        var words = Words().Matches(query).Select(m => m.Value).Take(6).ToList();
        if (words.Count == 0)
        {
            return null;
        }

        var where = new StringBuilder("SCOPE='file:' AND System.FileExtension <> '.lnk'");
        foreach (string word in words)
        {
            where.Append(" AND CONTAINS(System.FileName, '\"").Append(word).Append("*\"')");
        }

        string images = string.Join(" OR ", ImageExtensions.Select(e => $"System.FileExtension = '{e}'"));
        where.Append(category switch
        {
            SearchCategory.Folders => " AND System.ItemType = 'Directory'",
            SearchCategory.Images => $" AND ({images})",
            SearchCategory.Others => $" AND System.ItemType <> 'Directory' AND NOT ({images})",
            _ => "",
        });

        return $"SELECT TOP {MaxFiles} System.ItemPathDisplay, System.ItemNameDisplay, System.ItemType FROM SystemIndex WHERE {where} ORDER BY System.Search.Rank DESC";
    }

    internal static string? Calculate(string expression)
    {
        if (expression.Length == 0 || !Arithmetic().IsMatch(expression))
        {
            return null;
        }

        try
        {
            object value = new DataTable { Locale = CultureInfo.InvariantCulture }.Compute(expression.Replace(',', '.'), "");
            double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            return double.IsFinite(number) ? Math.Round(number, 10).ToString("G15", CultureInfo.InvariantCulture) : null;
        }
        catch (Exception ex) when (ex is EvaluateException or SyntaxErrorException or InvalidCastException or OverflowException or DivideByZeroException)
        {
            return null;
        }
    }

    private static SearchHit Web(string terms) =>
        new(terms, "Search the web", "",
            () => Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(terms)) { UseShellExecute = true }));

    private static SearchHit FromApp(LauncherApp app) =>
        new(app.Name, app.IsSetting ? "Settings" : "App", "",
            () => AppIndex.Launch(app, asAdmin: false),
            app.IsSetting ? null : () => Apps.OpenFileLocation(app.LaunchPath),
            app.Item,
            app.IsSetting ? null : () => AppIndex.Launch(app, asAdmin: true),
            app.IsSetting ? SearchCategory.Others : SearchCategory.Apps);

    [GeneratedRegex(@"[\p{L}\p{N}._-]+")]
    private static partial Regex Words();

    [GeneratedRegex(@"^[0-9.,+\-*/%() ]+$")]
    private static partial Regex Arithmetic();
}
