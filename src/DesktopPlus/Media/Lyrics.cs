using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DesktopPlus.Media;

/// <summary>Finds lyrics on lrclib.net (free, no key). Only the artist, title and length of the playing track are sent.</summary>
internal static partial class Lyrics
{
    public sealed record Line(TimeSpan Time, string Text);

    /// <summary>Synced is empty when the song only has plain lyrics.</summary>
    public sealed record Result(IReadOnlyList<Line> Synced, string Plain);

    private static readonly HttpClient Http = CreateClient();
    private static readonly Dictionary<string, Result?> Cache = [];

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Desktop+");
        return http;
    }

    public static async Task<Result?> Find(string artist, string title, double seconds)
    {
        string key = $"{artist}\n{title}";
        if (Cache.TryGetValue(key, out Result? cached))
        {
            return cached;
        }

        Result? result = null;
        try
        {
            string query = $"artist_name={Uri.EscapeDataString(artist)}&track_name={Uri.EscapeDataString(title)}";
            if (seconds > 0)
            {
                query += $"&duration={(int)seconds}";
            }

            using HttpResponseMessage response = await Http.GetAsync($"https://lrclib.net/api/get?{query}");
            if (response.IsSuccessStatusCode)
            {
                result = Parse(JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
            }
            else if ((int)response.StatusCode == 404)
            {
                // Titles like "Song - Remastered 2011" miss the exact match, so take the search's first hit.
                string found = await Http.GetStringAsync($"https://lrclib.net/api/search?q={Uri.EscapeDataString($"{artist} {title}")}");
                JsonElement list = JsonDocument.Parse(found).RootElement;
                result = list.GetArrayLength() > 0 ? Parse(list[0]) : null;
            }
            else
            {
                return null; // network or server trouble: don't cache, try again next time
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Error("Lyrics lookup failed", ex);
            return null;
        }

        Cache[key] = result;
        return result;
    }

    private static Result? Parse(JsonElement item)
    {
        string plain = Text(item, "plainLyrics");
        IReadOnlyList<Line> synced = ParseSynced(Text(item, "syncedLyrics"));
        return plain.Length == 0 && synced.Count == 0 ? null : new Result(synced, plain);
    }

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    internal static IReadOnlyList<Line> ParseSynced(string lrc)
    {
        var lines = new List<Line>();
        foreach (string raw in lrc.Split('\n'))
        {
            MatchCollection stamps = Stamp().Matches(raw);
            if (stamps.Count == 0)
            {
                continue;
            }

            string text = Stamp().Replace(raw, "").Trim();
            foreach (Match stamp in stamps)
            {
                double seconds = int.Parse(stamp.Groups[1].Value) * 60 + double.Parse(stamp.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                lines.Add(new Line(TimeSpan.FromSeconds(seconds), text));
            }
        }

        return [.. lines.OrderBy(l => l.Time)];
    }

    [GeneratedRegex(@"\[(\d+):(\d+(?:\.\d+)?)\]")]
    private static partial Regex Stamp();
}
