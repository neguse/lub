// Chapter 20.1: what stands there for the names of .NET.
namespace Names;

record struct Entry(string Name, int Points);

class Board
{
    public List<Entry> Entries = [];
    public Dictionary<string, int> Best = [];

    public void Tidy(List<Entry> others)
    {
        Entries = [.. Entries, .. others];
        Entries = Entries.Where(entry => entry.Points > 0);
        Entries = Entries.OrderBy(entry => entry.Name).OrderBy(entry => entry.Points);
        var few = Entries.Skip(1).Take(2);
        foreach (var entry in few)
        {
            if (!Best.ContainsKey(entry.Name)) Best[entry.Name] = entry.Points;
            if (Best.GetOrNull(entry.Name) is { } best && best < entry.Points) Best[entry.Name] = entry.Points;
        }
        foreach (var (name, points) in Best.Pairs()) Console.WriteLine($"{name} {points}");
    }

    public string Line()
    {
        var average = Entries.Count > 0 ? Entries.Sum(entry => entry.Points) / Entries.Count : 0;
        var first = Entries.FirstOrNull(entry => entry.Points > average);
        var most = Entries.MaxByOrNull(entry => entry.Points) is { } top ? top.Points : 0;
        var least = Entries.MinByOrNull(entry => entry.Points) is { } low ? low.Points : 0;
        var last = Entries[Entries.Count - 1];
        var at = Entries.IndexOrNull(entry => entry == last) ?? 0;
        return $"{(first is { } one ? one.Name : "")} {most} {least} {Entries[0].Name} {last.Name} {at} {Best.GetOrNull("a") ?? 0}";
    }

    public static string Table(List<string> names)
    {
        List<string> lines = [];
        for (var i = names.Count - 1; i >= 0; i--)
        {
            var spaces = Lists.Repeat(" ", Math.Max(0, 8 - names[i].Chars().Count)).Join("");
            lines.Add($"{spaces}{names[i].ToUpperAscii()}");
        }
        return names.Join(", ") == "" ? "" : lines.Join("\n");
    }

    public static float Angle(string text)
    {
        var x = Math.Clamp(text.Trim().ToFloatOrNull() ?? text.Slice(0, 1).ToIntOrNull() ?? 0, -1, 1);
        var sine = Math.Atan2(x, Math.Sqrt(1 - x * x));
        var cosine = Math.Atan2(Math.Sqrt(1 - x * x), x);
        return sine + cosine + Math.Atan2(x, 1) + Math.Log(8) / Math.Log(2) + (text.IndexOrNull("a") ?? text.LastIndexOrNull("b") ?? 0);
    }
}
