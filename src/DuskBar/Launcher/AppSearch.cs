namespace DuskBar.Launcher;

/// <summary>
/// Ranks app names against what the user typed. Pure, so it's unit tested.
/// Order: exact, prefix, word prefix ("code" → "Visual Studio Code"), initials ("vsc"), substring.
/// </summary>
public static class AppSearch
{
    public static IReadOnlyList<T> Rank<T>(IEnumerable<T> items, Func<T, string> name, string query)
    {
        query = query.Trim();
        if (query.Length == 0)
        {
            return items.ToList();
        }

        return items
            .Select(item => (item, name: name(item), score: Score(name(item), query)))
            .Where(x => x.score < int.MaxValue)
            .OrderBy(x => x.score)
            .ThenBy(x => x.name.Length)
            .ThenBy(x => x.name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.item)
            .ToList();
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
