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
        Keywords();

        var cases = Examples.OfStandard(root);
        Clauses(ofStandard, cases);

        var examples = new Examples(root);
        Example[] accepted = [.. Examples.Accepted(root), .. cases.Where(one => !one.IsRefused)];
        Problems.AddRange(examples.Complaints(accepted));
        var used = examples.UsersOf(accepted);
        var refused = examples.UsersOf([.. Examples.Refused(root), .. cases.Where(one => one.IsRefused)]);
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
            // A link that is named by a number leads to the chapter with that number.
            else if (ChapterLabel.Match(label) is { Success: true } number && heading.Split(' ')[0].TrimEnd('.') != number.Groups[1].Value) Report(document, line, $"{target} is not chapter {label}");
        }
    }

    // The sections of the standard that language.md names. A chapter of its own stands in a link, so that a reader can tell the two apart.
    void Sections()
    {
        var numbers = headings.Select(heading => heading.Split(' ')[0]).ToHashSet();
        var withSections = language.Rows().Where(row => row["規格"] != null).Select(row => row.Line).ToHashSet();
        foreach (var row in language.Rows())
            foreach (Match match in SectionNumber.Matches(row["規格"] ?? "")) Named(row.Line, match.Value);
        foreach (var (line, text) in language.Lines)
        {
            var prose = Markdown.WithoutLinks(Markdown.WithoutCode(text));
            foreach (Match match in NamedSection.Matches(prose)) Named(line, match.Groups[1].Value);
            if (text.StartsWith('#')) continue;
            foreach (Match match in OwnChapter.Matches(prose)) Report(language, line, $"{match.Value} is a chapter of this document and needs a link");
            if (withSections.Contains(line)) continue;
            foreach (Match match in SectionNumber.Matches(NamedSection.Replace(prose, "")))
                if (language.Headings.Any(heading => heading.Text.StartsWith($"{match.Value} "))) Report(language, line, $"{match.Value} needs ( ) as a section of the standard, or a link as a chapter of this document");
        }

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

    // Each keyword of C# stands either in the table of the words that TinyC# uses or in the sentence with the others. What begins with __ is no keyword of the standard.
    void Keywords()
    {
        var used = language.Rows().SelectMany(row => Markdown.CodeIn(row["使うもの"] ?? "")).ToHashSet();
        var (line, text) = language.Lines.FirstOrDefault(line => line.Text.StartsWith("C# の keyword のうち"));
        string[] others = [.. Markdown.CodeIn(text ?? "")];
        foreach (var word in SyntaxFacts.GetReservedKeywordKinds().Select(SyntaxFacts.GetText).Where(word => !word.StartsWith("__")))
            if (used.Contains(word) == others.Contains(word)) Report(language, line, used.Contains(word) ? $"{word} is named as used and as not used" : $"the keyword {word} is missing");
        foreach (var word in others.Where(word => !SyntaxFacts.IsReservedKeyword(SyntaxFacts.GetKeywordKind(word)))) Report(language, line, $"{word} is no keyword of C#");
    }

    static bool IsIn(Row row) => row["印"] is In or Partly;

    // The mark of a clause sums up the cases that name it, of which each is taken or refused, and the marks of the clauses below it.
    void Clauses(Dictionary<string, Row> items, Example[] cases)
    {
        var rows = items.Where(item => Number.IsMatch(NumberOf(item.Key))).ToDictionary(item => NumberOf(item.Key), item => item.Value);
        var below = rows.Keys.Where(number => number.Contains('.')).ToLookup(number => number[..number.LastIndexOf('.')]);
        var shown = cases.SelectMany(one => NumbersOf(one).Select(number => (Number: number, one.IsRefused))).ToLookup(one => one.Number, one => one.IsRefused);
        foreach (var one in cases)
            foreach (var number in NumbersOf(one).Where(number => !rows.ContainsKey(number))) Problems.Add($"{one.Name}: the standard has no clause {number}");
        foreach (var (number, row) in rows)
        {
            var marks = below[number].Select(other => rows[other]["印"]!).Where(mark => mark != Beside).Concat(shown[number].Select(isRefused => isRefused ? Out : In)).ToHashSet();
            var sum = marks.Count switch { 0 => Beside, 1 => marks.Single(), _ => Partly };
            if (row["印"] == sum) continue;
            var by = below[number].Any() ? "with the clauses below it, " : "";
            Report(standard, row.Line, $"{number} is marked {row["印"]}, but {by}{shown[number].Count(isRefused => !isRefused)} cases of tests/tcs/standard that are taken and {shown[number].Count(isRefused => isRefused)} that are refused make it {sum}");
        }

        static string NumberOf(string heading) => heading.Split(' ')[0];
        static string[] NumbersOf(Example one) => one.Title.Split(':')[0].Split(", ");
    }

    // The marks of the lists of the compiler against what the examples use.
    void Truth(Dictionary<string, Row> items, Dictionary<string, string> accepted, Dictionary<string, string> refused)
    {
        foreach (var (item, row) in items)
        {
            var mark = row["印"];
            if (IsIn(row) && !accepted.ContainsKey(item)) Report(roslyn, row.Line, $"{item} is marked {mark}, but no example that is taken uses it");
            if (mark is Out or Beside && accepted.TryGetValue(item, out var by)) Report(roslyn, row.Line, $"{item} is marked {mark}, but {by} uses it and is taken");
            if (mark == Out && !refused.ContainsKey(item)) Report(roslyn, row.Line, $"{item} is marked {mark}, but no example that is refused uses it");
            if (mark == Beside && refused.TryGetValue(item, out by)) Report(roslyn, row.Line, $"{item} is marked {mark}, but {by} uses it");
        }
    }

    [GeneratedRegex(@"^\d+(\.\d+)*$")] private static partial Regex Number { get; }
    [GeneratedRegex(@"^(\d+(?:\.\d+)*)(?: 章)?$")] private static partial Regex ChapterLabel { get; }
    [GeneratedRegex(@"\d+ 章")] private static partial Regex OwnChapter { get; }
    [GeneratedRegex(@"\d+(\.\d+)+")] private static partial Regex SectionNumber { get; }
    [GeneratedRegex(@"(?:規格の? |\(|、)([1-9]\d?(?:\.\d\d?)+)(?=[)、 ])")] private static partial Regex NamedSection { get; }
}
