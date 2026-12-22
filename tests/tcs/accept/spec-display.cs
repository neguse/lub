// Chapters 7.3, 7.4, 14 and 19: keys, order, text, and methods that are added to a type.
namespace Scores;

enum Rank { Bronze, Silver, Gold }

record struct Entry(string Name, int Points, float Time, bool IsNew = false);

static class Table
{
    static List<Entry> Best(List<Entry> entries, int count) =>
        entries.Where(entry => entry.Points > 0).OrderBy(entry => entry.Time).OrderByDescending(entry => entry.Points).Take(count);

    static string Line(this Entry entry, int place) => $"{place:D2} {entry.Name} {entry.Points} {entry.Time:F2} {entry.Points:X4}";

    static string Ranked(this Dictionary<string, Rank> ranks, string name) => $"{name}: {ranks.GetOrNull(name) ?? Rank.Bronze}";

    static T Last<T>(this List<T> list) => list[list.Count - 1];

    static void Show(List<Entry> entries, Dictionary<string, Rank> ranks)
    {
        HashSet<Entry> seen = [];
        var place = 1;
        foreach (var entry in Best(entries, 3))
        {
            if (seen.Contains(entry)) continue;
            seen.Add(entry);
            Console.WriteLine($"{entry.Line(place)} {ranks.Ranked(entry.Name)}{(entry.IsNew ? " new" : "")}");
            place++;
        }
        Console.WriteLine($"{entries.Last()} {ranks.Pairs().Count} {1.5} {true}");
    }
}
