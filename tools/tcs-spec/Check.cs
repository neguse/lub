using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;

namespace TcsSpec;

// The documents of docs/tcs against the C# standard, the C# compiler and the examples of tests/tcs.
sealed partial class Check(string root)
{
    const string In = "入る";
    const string Partly = "一部";
    const string Out = "入らない";
    const string Beside = "対象外";
    static readonly string[] marks = [In, Partly, Out, Beside];

    readonly Markdown language = Document(root, "language.md");
    readonly Markdown standard = Document(root, "csharp-standard.md");
    readonly Markdown roslyn = Document(root, "roslyn.md");
    readonly string[] headings = [.. Directory.GetFiles(Path.Combine(root, "third_party", "csharpstandard", "standard"), "*.md")
        .SelectMany(path => new Markdown(path).Headings.Select(heading => heading.Text))];

    public List<string> Problems { get; } = [];

    static Markdown Document(string root, string name) => new(Path.Combine(root, "docs", "tcs", name));

    public string Run()
    {
        var ofStandard = Items(standard, "節", headings);
        var kinds = Items(roslyn, "SyntaxKind", Compiler.SyntaxKinds);
        var features = Items(roslyn, "機能", Compiler.Features.Keys);
        var conversions = Items(roslyn, "ConversionKind", Compiler.ConversionKinds);
        var bound = Items(roslyn, "BoundKind", Compiler.BoundKinds);
        Versions();
        foreach (var document in new[] { language, standard, roslyn }) Links(document);
        Sections();
        NamedKinds(kinds);

        var examples = new Examples(root);
        var accepted = Examples.Accepted(root);
        Problems.AddRange(examples.Complaints(accepted));
        var used = examples.UsesOf(accepted);
        var refused = examples.UsesOf(Examples.Refused(root));
        Truth(kinds, used.SyntaxKinds, refused.SyntaxKinds);
        Truth(features, used.Features, refused.Features);
        Truth(conversions, used.ConversionKinds, refused.ConversionKinds);
        Truth(bound, used.BoundKinds, refused.BoundKinds);

        var all = new[] { ofStandard, kinds, features, conversions, bound }.SelectMany(items => items.Values).ToArray();
        return $"{all.Length} items: {string.Join(", ", marks.Select(mark => $"{all.Count(row => row["印"] == mark)} {mark}"))}";
    }

    void Report(Markdown document, int line, string text) => Problems.Add($"{Path.GetRelativePath(root, document.Path).Replace('\\', '/')}({line}): {text}");

    // The rows of the tables with this first column: each item of the source once, with one of the marks and what the mark needs.
    Dictionary<string, Row> Items(Markdown document, string column, IEnumerable<string> source)
    {
        var known = source.ToHashSet();
        var items = new Dictionary<string, Row>();
        foreach (var row in document.Rows().Where(row => row.Header[0] == column))
        {
            var item = column == "節" ? row.Cells[0] : row.Cells[0].Trim('`');
            if (!known.Contains(item)) Report(document, row.Line, $"there is no {item} in the source");
            else if (!items.TryAdd(item, row)) Report(document, row.Line, $"{item} stands twice, first in line {items[item].Line}");
            var text = row["TinyC#"] ?? "";
            if (!marks.Contains(row["印"])) Report(document, row.Line, $"the mark of {item} is none of {string.Join(" ", marks)}");
            else if (text == "") Report(document, row.Line, $"{item} says nothing next to its mark");
            else if (row["印"] is In or Partly && !text.Contains("](language.md#")) Report(document, row.Line, $"{item} is {row["印"]}, but has no link to the chapter that says it");
        }
        foreach (var item in known.Where(item => !items.ContainsKey(item))) Report(document, 1, $"{item} is missing ({column})");
        return items;
    }

    void Versions()
    {
        foreach (var row in roslyn.Rows().Where(row => row.Header[0] == "機能"))
            if (Compiler.Features.TryGetValue(row.Cells[0].Trim('`'), out var version) && row["版"] != version.ToDisplayString())
                Report(roslyn, row.Line, $"{row.Cells[0]} came with C# {version.ToDisplayString()}");
    }

    void Links(Markdown document)
    {
        foreach (var (line, label, target) in document.Links.Where(link => !link.Target.Contains("://")))
        {
            var parts = target.Split('#');
            var path = parts[0] == "" ? document.Path : Path.Combine(Path.GetDirectoryName(document.Path)!, parts[0]);
            if (!File.Exists(path)) Report(document, line, $"there is no file {target}");
            else if (parts.Length < 2) continue;
            else if (!new Markdown(path).Anchors().TryGetValue(parts[1], out var heading)) Report(document, line, $"there is no heading {target}");
            // A link that is named by a number leads to the chapter with that number
            else if (Number.IsMatch(label) && heading.Split(' ')[0].TrimEnd('.') != label) Report(document, line, $"{target} is not chapter {label}");
        }
    }

    // The sections of the standard that language.md names.
    void Sections()
    {
        var numbers = headings.Select(heading => heading.Split(' ')[0]).ToHashSet();
        foreach (var row in language.Rows())
            foreach (Match match in SectionNumber.Matches(row["規格"] ?? "")) Named(row.Line, match.Value);
        foreach (var (line, text) in language.Lines)
            foreach (Match match in NamedSection.Matches(Markdown.WithoutCode(text))) Named(line, match.Groups[1].Value);

        void Named(int line, string number)
        {
            if (!numbers.Contains(number)) Report(language, line, $"the C# standard has no section {number}");
        }
    }

    // The kinds that language.md names are the ones that are marked as in.
    void NamedKinds(Dictionary<string, Row> kinds)
    {
        var named = new Dictionary<string, int>();
        var ofText = Enum.GetValues<SyntaxKind>().Where(kind => SyntaxFacts.GetText(kind) != "").ToLookup(SyntaxFacts.GetText, kind => kind.ToString());
        foreach (var row in language.Rows())
        {
            foreach (var kind in Markdown.CodeIn(row["SyntaxKind"] ?? "")) named.TryAdd(kind, row.Line);
            foreach (var word in Markdown.CodeIn(row["使うもの"] ?? ""))
            {
                if (!ofText[word].Any()) Report(language, row.Line, $"{word} is no word or sign of C#");
                foreach (var kind in ofText[word]) named.TryAdd(kind, row.Line);
            }
        }
        foreach (var (kind, line) in named)
            if (!Compiler.SyntaxKinds.Contains(kind)) Report(language, line, $"there is no SyntaxKind {kind}");
            else if (kinds.TryGetValue(kind, out var row) && !IsIn(row)) Report(language, line, $"{kind} is named here, but roslyn.md marks it {row["印"]}");
        foreach (var (kind, row) in kinds)
            if (IsIn(row) && !named.ContainsKey(kind)) Report(roslyn, row.Line, $"{kind} is marked {row["印"]}, but no table of language.md names it");
    }

    static bool IsIn(Row row) => row["印"] is In or Partly;

    // The marks against what the examples use.
    void Truth(Dictionary<string, Row> items, HashSet<string> accepted, HashSet<string> refused)
    {
        foreach (var (item, row) in items)
        {
            var mark = row["印"];
            if (IsIn(row) && !accepted.Contains(item)) Report(roslyn, row.Line, $"{item} is marked {mark}, but nothing in tests/tcs/accept uses it");
            if (mark is Out or Beside && accepted.Contains(item)) Report(roslyn, row.Line, $"{item} is marked {mark}, but tests/tcs/accept uses it");
            if (mark == Out && !refused.Contains(item)) Report(roslyn, row.Line, $"{item} is marked {mark}, but no case of tests/tcs/refuse uses it");
            if (mark == Beside && refused.Contains(item)) Report(roslyn, row.Line, $"{item} is marked {mark}, but a case of tests/tcs/refuse uses it");
        }
    }

    [GeneratedRegex(@"^\d+(\.\d+)*$")] private static partial Regex Number { get; }
    [GeneratedRegex(@"\d+(\.\d+)+")] private static partial Regex SectionNumber { get; }
    [GeneratedRegex(@"(?:規格の? |\(|、)([1-9]\d?(?:\.\d\d?)+)(?=[)、 ])")] private static partial Regex NamedSection { get; }
}
