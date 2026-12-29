namespace TcsTests;

// A block of C# in a page of the manual. Behind `csharp` in its first line, where neither the site nor GitHub shows it, stands what it is a part of:
//   csharp              a file
//   csharp members      what stands in a class of a game
//   csharp statements   what stands in Frame of that class
//
// Written out as a file, it is formatted.
// A line that ends in `// error: text` gives one error with that text in it, and no other line gives any.
// A file with the class of a game begins a program, and a block knows the types of the files above it that belong to the same one.
record Block(string Title, SourceText[] Files, IReadOnlyList<Mistake> Expected, SourceText Whole)
{
    const string Fence = "```";
    const string Mark = "// error: ";
    const string Begin = "using Lub; using Lubx; class Piece {";

    static readonly Dictionary<string, (string Before, string After)> Around = new()
    {
        ["csharp"] = ("", ""),
        ["csharp members"] = (Begin, "}"),
        ["csharp statements"] = ($"{Begin} void Frame(float dt) {{", "} }"),
    };

    // The same with lines of its own for what stands around it.
    static readonly Dictionary<string, (string Before, string After, int Levels)> Outside = new()
    {
        ["csharp"] = ("", "", 0),
        ["csharp members"] = ("class Piece\n{\n", "}\n", 1),
        ["csharp statements"] = ("class Piece\n{\n    void Frame(float dt)\n    {\n", "    }\n}\n", 2),
    };

    // What its lines say about errors.
    public static Mistake[] ErrorsIn(SourceText file) =>
        file.Text.Split('\n').Index().Where(line => line.Item.Contains(Mark)).Select(line => new Mistake(line.Index + 1, line.Item.Split(Mark)[1].Trim())).ToArray();

    public static IEnumerable<Block> Split(SourceText page)
    {
        var lines = page.Text.Split('\n');
        var above = new List<SourceText>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].TrimStart().StartsWith(Fence)) continue;
            var (start, what) = (i, lines[i].Trim()[Fence.Length..]);
            do i++;
            while (lines[i].Trim() != Fence);
            // Whatever else begins with a c is a slip for csharp
            if (!what.StartsWith('c') || what == "css") continue;
            if (what == "csharp" && lines[(start + 1)..i].Any(line => line.EndsWith(" : IGame"))) above.Clear();
            if (!Around.TryGetValue(what, out var around)) throw new InvalidDataException($"line {start + 1}: {what} is none of {string.Join(", ", Around.Keys)}");
            // The lines keep the numbers that they have in the page.
            var own = Enumerable.Repeat("", start).Append(around.Before).Concat(lines[(start + 1)..i]).Append(around.After);
            var file = page with { Text = string.Join('\n', own) };
            var (before, after, levels) = Outside[what];
            var inside = lines[(start + 1)..i].Select(line => line == "" ? "\n" : $"{new string(' ', 4 * levels)}{line}\n");
            yield return new($"line {start + 1}", [.. above, file], ErrorsIn(file), page with { Text = $"{before}{string.Concat(inside)}{after}" });
            if (what == "csharp") above.Add(file);
        }
    }
}
