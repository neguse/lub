using System.Text.RegularExpressions;

namespace TcsSpec;

// A row of a table, with the names of its columns.
record Row(int Line, string[] Header, string[] Cells)
{
    public string? this[string column] => Array.IndexOf(Header, column) is >= 0 and var i && i < Cells.Length ? Cells[i] : null;
}

record Link(int Line, string Label, string Target);

// A document, as far as the check reads it: headings, tables and links, without what stands in ``` blocks.
sealed partial class Markdown
{
    public string Path { get; }
    public List<(int Line, string Text)> Lines { get; } = [];

    public Markdown(string path)
    {
        Path = path;
        var isCode = false;
        foreach (var (index, text) in File.ReadAllLines(path).Index())
        {
            if (text.TrimStart().StartsWith("```")) isCode = !isCode;
            else if (!isCode) Lines.Add((index + 1, text));
        }
    }

    public IEnumerable<(int Line, string Text)> Headings =>
        from line in Lines let match = HeadingLine.Match(line.Text) where match.Success select (line.Line, match.Groups[1].Value);

    // The names that a link to a heading of the document uses, with the heading.
    public Dictionary<string, string> Anchors()
    {
        var anchors = new Dictionary<string, string>();
        foreach (var (_, heading) in Headings)
        {
            var name = NotInAnchor.Replace(heading.ToLowerInvariant(), "").Replace(' ', '-');
            var free = name;
            for (var i = 1; anchors.ContainsKey(free); i++) free = $"{name}-{i}";
            anchors.Add(free, heading);
        }
        return anchors;
    }

    public IEnumerable<Link> Links => from line in Lines from match in LinkText.Matches(WithoutCode(line.Text)) select new Link(line.Line, match.Groups[1].Value, match.Groups[2].Value);

    public IEnumerable<Row> Rows()
    {
        string[]? header = null;
        var before = 0;
        foreach (var (line, text) in Lines)
        {
            if (!text.StartsWith('|')) header = null;
            else if (header == null || line != before + 1) header = Cells(text);
            else if (!Rule.IsMatch(text)) yield return new Row(line, header, Cells(text));
            before = line;
        }
    }

    // What stands between ` and `.
    public static IEnumerable<string> CodeIn(string text) => Code.Matches(text).Select(match => match.Groups[1].Value);

    public static string WithoutCode(string text) => Code.Replace(text, "");

    public static string WithoutLinks(string text) => LinkText.Replace(text, "");

    static string[] Cells(string row) => [.. CellBorder.Split(row.Trim())[1..^1].Select(cell => cell.Trim().Replace("\\|", "|"))];

    [GeneratedRegex(@"^#+ +(.*?) *$")] private static partial Regex HeadingLine { get; }
    [GeneratedRegex(@"[^\p{L}\p{N}\p{M}_\- ]")] private static partial Regex NotInAnchor { get; }
    [GeneratedRegex(@"\[([^\]]*)\]\(([^)]+)\)")] private static partial Regex LinkText { get; }
    [GeneratedRegex(@"^\|[ \-:|]+\|$")] private static partial Regex Rule { get; }
    [GeneratedRegex(@"(?<!\\)\|")] private static partial Regex CellBorder { get; }
    [GeneratedRegex("`([^`]+)`")] private static partial Regex Code { get; }
}
