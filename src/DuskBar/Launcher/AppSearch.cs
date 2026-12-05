namespace DuskBar.Launcher;

/// <summary>
/// Ranks names against what the user typed. Pure, so it's unit tested.
/// Order: exact, prefix, word prefix ("code" → "Visual Studio Code"), initials ("vsc"), substring.
/// Keywords match one step below the name, and a trailing "settings" is optional ("display settings").
/// </summary>
public static class AppSearch
{
    public static IReadOnlyList<T> Rank<T>(IEnumerable<T> items, Func<T, string> name, string query) =>
        Rank(items, name, _ => [], query);

    public static IReadOnlyList<T> Rank<T>(IEnumerable<T> items, Func<T, string> name, Func<T, IReadOnlyList<string>> keywords, string query)
    {
        query = query.Trim();
        if (query.Length == 0)
        {
            return items.ToList();
        }

        string[] queries = WithoutSettingsWord(query) is { } bare ? [query, bare] : [query];
        int Best(T item)
        {
            int best = int.MaxValue;
            foreach (string q in queries)
            {
                best = Math.Min(best, Score(name(item), q));
                foreach (string keyword in keywords(item))
                {
                    int score = Score(keyword, q);
                    if (score < int.MaxValue)
                    {
                        best = Math.Min(best, score + 1);
                    }
                }
            }

            return best;
        }

        return items
            .Select(item => (item, name: name(item), score: Best(item)))
            .Where(x => x.score < int.MaxValue)
            .OrderBy(x => x.score)
            .ThenBy(x => x.name.Length)
            .ThenBy(x => x.name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.item)
            .ToList();
    }

    // "display settings" also searches "display"; "settings" alone stays as typed.
    private static string? WithoutSettingsWord(string query)
    {
        foreach (string word in (string[])[" settings", " setting"])
        {
            if (query.EndsWith(word, StringComparison.CurrentCultureIgnoreCase) && query.Length > word.Length)
            {
                return query[..^word.Length].Trim();
            }
        }

        return null;
    }

    internal static int Score(string name, string query)
    {
        const StringComparison ic = StringComparison.CurrentCultureIgnoreCase;

        if (name.Equals(query, ic))
        {
            return 0;
        }

        if (name.StartsWith(query, ic))
        {
            return 1;
        }

        string[] words = name.Split([' ', '-', '_', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(w => w.StartsWith(query, ic)))
        {
            return 2;
        }

        if (query.Length > 1 && string.Concat(words.Select(w => w[0])).StartsWith(query, ic))
        {
            return 3;
        }

        return name.Contains(query, ic) ? 4 : int.MaxValue;
    }
}
