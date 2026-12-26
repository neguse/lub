using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

namespace TcsTests;

// tcs format beside `dotnet format whitespace`, whose work the Roslyn of the SDK does.
static class Whitespace
{
    static readonly AdhocWorkspace workspace = new();

    // A file keeps its own line ends. Roslyn takes those of the system that it runs on, if nobody says so.
    static string ByRoslyn(string text)
    {
        var options = workspace.Options.WithChangedOption(FormattingOptions.NewLine, LanguageNames.CSharp, text.Contains("\r\n") ? "\r\n" : "\n");
        return Formatter.Format(CSharp.Read(text).GetRoot(), workspace, options).ToFullString();
    }

    static string ByTcs(SourceText file) => Formatting.Formatter.Format(Tcs.Read(file.Text, file.IsLibrary));

    // Where a statement begins with a [ ], which no program means, the work of Roslyn depends on the rest of the file.
    public static bool IsClear(SourceText file) =>
        !CSharp.Read(file.Text).GetRoot().DescendantNodes().OfType<CollectionExpressionSyntax>().Any(list => list.GetFirstToken() == list.FirstAncestorOrSelf<StatementSyntax>()?.GetFirstToken());

    // Why tcs does not leave the text as it is, or null.
    public static string? Change(SourceText file)
    {
        var own = ByTcs(file);
        return own == file.Text ? null : $"tcs format changes it\n{Beside(file.Text, own, "it was", "tcs")}";
    }

    // Why the text does not come out as Roslyn writes it, or null. Then neither does the work of tcs, though Roslyn does not always leave its own work as it is: a line
    // that would have to begin in front of the first column begins there, and the ones that go with it move once more.
    public static string? Difference(SourceText file)
    {
        var own = ByTcs(file);
        if (Unlike(file, own) is { } difference) return difference;
        var once = file with { Text = own };
        return ByTcs(once) is var twice && twice == own ? null : Unlike(once, twice) is { } second ? $"when it was formatted already, {second}" : null;
    }

    static string? Unlike(SourceText file, string own)
    {
        if (!TokensOf(own).SequenceEqual(TokensOf(file.Text)) || Ink(own) != Ink(file.Text)) return "tcs format changes more than the white space";
        var wanted = ByRoslyn(file.Text);
        return own == wanted ? null : $"tcs format does not write what Roslyn writes\n{Beside(own, wanted, "tcs", "Roslyn")}";
    }

    static List<(Parse.TokenKind, string)> TokensOf(string text)
    {
        var tokens = new List<(Parse.TokenKind, string)>();
        foreach (var token in Parse.Lexer.Read(text).Tokens) tokens.Add((token.Kind, token.Text));
        return tokens;
    }

    static string Ink(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    // ---- The examples of format/, which show the rules

    // A case is what somebody wrote, `//-- becomes`, and what comes out. Where C# makes something else of it, that stands behind `//-- to C#`.
    public static IEnumerable<(string Title, SourceText Before, string After, string InCSharp)> Examples(SourceText file)
    {
        foreach (var one in file.Text.Split("//---- ").Skip(1))
        {
            var (title, text) = Cut(one, "\n");
            var (before, after) = Cut(text, "//-- becomes\n");
            var parts = after.Split("//-- to C#\n");
            yield return (title, file with { Text = before }, parts[0], parts[^1]);
        }

        static (string Before, string After) Cut(string text, string mark) => text.IndexOf(mark) is >= 0 and var at ? (text[..at], text[(at + mark.Length)..]) : throw new InvalidDataException($"no {mark.TrimEnd()} in {text}");
    }

    // Why the example is wrong, or null.
    public static string? Wrong(SourceText before, string after, string inCSharp)
    {
        if (Tcs.Read(before.Text, before.IsLibrary).Errors is [var error, ..]) return $"tcs does not read it: {error.Text} at byte {error.At.Start}";
        if (ByTcs(before) is var own && own != after) return $"tcs format does not write that\n{Beside(own, after, "tcs", "there")}";
        return ByRoslyn(before.Text) is var other && other != inCSharp ? $"Roslyn does not write that\n{Beside(other, inCSharp, "Roslyn", "there")}" : null;
    }

    // Both around the first place in which they differ.
    static string Beside(string one, string other, string name, string otherName)
    {
        var at = one.Zip(other).TakeWhile(pair => pair.First == pair.Second).Count();
        var from = Math.Max(0, at - 80);
        return $"    line {one[..at].Count(c => c == '\n') + 1}\n    {name}: {Around(one)}\n    {otherName}: {Around(other)}";

        string Around(string text) => $"{Show(text[from..at])}|{Show(text[at..Math.Min(text.Length, at + 80)])}";
    }

    public static string Show(string text) => text.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

    // ---- Texts whose white space is damaged

    // White space between two tokens or comments, which another one could stand for. IsInLine: no line break can stand there. EndsLine: one has to. IsBehindLines: the token
    // in front of it has more than one.
    record Gap(int Start, int End, bool IsInLine, bool EndsLine, bool IsBehindLines);

    static List<Gap> GapsOf(string text)
    {
        var gaps = new List<Gap>();
        var strings = 0;
        SyntaxToken before = default;
        foreach (var token in CSharp.Read(text).GetRoot().DescendantTokens())
        {
            // The white space beside the text in $"..." and beside a format belongs to it.
            var isText = before.IsKind(SyntaxKind.InterpolatedStringStartToken) || before.IsKind(SyntaxKind.InterpolatedStringTextToken) || token.IsKind(SyntaxKind.InterpolatedStringTextToken)
                || token.IsKind(SyntaxKind.InterpolatedStringEndToken) || before.Parent.IsKind(SyntaxKind.InterpolationFormatClause)
                || before.IsKind(SyntaxKind.CloseBraceToken) && before.Parent.IsKind(SyntaxKind.Interpolation);
            if (before.IsKind(SyntaxKind.InterpolatedStringStartToken)) strings++;
            if (token.IsKind(SyntaxKind.InterpolatedStringEndToken)) strings--;
            if (!isText) AddGaps(text, before.Span, token.SpanStart, strings > 0, gaps);
            before = token;
        }
        return gaps;
    }

    static void AddGaps(string text, TextSpan before, int to, bool isInLine, List<Gap> gaps)
    {
        var start = before.End;
        var endsLine = false;
        while (true)
        {
            var end = start;
            while (end < to && char.IsWhiteSpace(text[end])) end++;
            gaps.Add(new(start, end, isInLine, endsLine, start == before.End && text[before.Start..before.End].Contains('\n')));
            if (end == to) return;
            endsLine = text[end + 1] == '/';
            start = endsLine ? text.IndexOf('\n', end) : text.IndexOf("*/", end) + 2;
            if (endsLine && start < 0) return;
            if (endsLine && text[start - 1] == '\r') start--;
        }
    }

    // What stands in the gaps that are damaged, instead of what stood there.
    static Dictionary<int, string> Damages(string text, List<Gap> gaps, Random random)
    {
        var line = text.Contains("\r\n") ? "\r\n" : "\n";
        // Some texts have a few mistakes, and some have nothing else. In some of them there are comments, and in some the ends of the lines differ.
        var share = new[] { 0.02, 0.1, 0.3, 0.8 }[random.Next(4)];
        var hasComments = random.Next(3) == 0;
        var isMixed = random.Next(6) == 0;
        var made = new Dictionary<int, string>();
        for (var i = 0; i < gaps.Count; i++)
        {
            if (random.NextDouble() >= share) continue;
            var gap = gaps[i];
            string Space(bool endsLine)
            {
                var lines = text[gap.Start..gap.End].Count(c => c == '\n');
                if (!gap.IsInLine) lines = random.Next(10) switch { 0 => 0, 1 or 2 => 1, 3 => 2, _ => lines };
                if (endsLine) lines = Math.Max(1, lines);
                var spaces = text[gap.Start..gap.End].Split('\n')[^1];
                spaces = random.Next(8) switch { 0 => "", 1 => " ", 2 => "  ", 3 => spaces + "  ", 4 => spaces.Length > 1 ? spaces[1..] : " ", 5 => "\t", 6 => "      ", _ => spaces };
                return string.Concat(Enumerable.Range(0, lines).Select(_ => (random.Next(8) == 0 ? "  " : "") + (isMixed && random.Next(3) == 0 ? "\n" : line))) + spaces;
            }
            var other = Space(gap.EndsLine);
            if (hasComments && random.Next(6) == 0)
                other += (gap.IsInLine ? 0 : random.Next(8)) switch
                {
                    0 or 1 => "/* c */" + Space(false),
                    2 or 3 => "// c" + Space(true),
                    4 => "/// d" + Space(true),
                    5 => $"/* a{line}  b{line}{line}\tc */" + Space(false),
                    6 => $"/// d{line}   /// e" + Space(true),
                    _ => $"/** d{line} * e */ ",
                };
            // Here, and in the space behind the /** */ above, Roslyn does what the examples of format/roslyn.cs say.
            if (gap.IsInLine && other.Contains('/')) other = other.Replace('\t', ' ');
            if (gap.IsBehindLines && other.TrimStart(' ') is not ['\r' or '\n', ..]) other = " ";
            if (other == "" && gap.Start > 0 && gap.End < text.Length && Joins(text[gap.Start - 1], text[gap.End])) other = " ";
            if (other.StartsWith('/') && gap.Start > 0 && text[gap.Start - 1] == '/') other = " " + other;
            if (other != text[gap.Start..gap.End]) made[i] = other;
        }
        return made;
    }

    // Whether the two could become one token, or a comment.
    static bool Joins(char left, char right)
    {
        const string Signs = "+-*/%&|^!=<>?:.~";
        static bool IsWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '"' or '\'' or '$';
        return IsWord(left) && IsWord(right) || Signs.Contains(left) && Signs.Contains(right) || char.IsDigit(left) && right == '.' || left == '.' && char.IsDigit(right);
    }

    static string Damaged(string text, List<Gap> gaps, Dictionary<int, string> damages)
    {
        var made = new StringBuilder();
        var end = 0;
        foreach (var (number, instead) in damages.OrderBy(pair => pair.Key))
        {
            made.Append(text, end, gaps[number].Start - end).Append(instead);
            end = gaps[number].End;
        }
        return made.Append(text, end, text.Length - end).ToString();
    }

    // Why a text with the damages of this seed does not come out as Roslyn writes it, or null. Then as few damages as possible are left.
    public static string? Difference(SourceText file, int seed)
    {
        var random = new Random(seed);
        var whole = random.Next(4) == 0 ? file with { Text = file.Text.ReplaceLineEndings("\r\n") } : file;
        var gaps = GapsOf(whole.Text);
        var damages = Damages(whole.Text, gaps, random);
        string? Try(Dictionary<int, string> some)
        {
            var damaged = whole with { Text = Damaged(whole.Text, gaps, some) };
            return Tcs.Read(damaged.Text, damaged.IsLibrary).Errors.Count == 0 ? Difference(damaged) : null;
        }
        if (Tcs.Read(Damaged(whole.Text, gaps, damages), file.IsLibrary).Errors is [var error, ..]) return $"tcs does not read the damaged text: {error.Text} at byte {error.At.Start}";
        if (Try(damages) is not { } difference) return null;
        for (var size = damages.Count / 2; size > 0; size /= 2)
            foreach (var some in damages.Keys.Order().Chunk(size).ToArray())
            {
                var fewer = damages.Where(pair => !some.Contains(pair.Key)).ToDictionary();
                if (Try(fewer) is not { } still) continue;
                (damages, difference) = (fewer, still);
            }
        var told = damages.OrderBy(pair => pair.Key).Select(pair =>
        {
            var gap = gaps[pair.Key];
            return $"{Show(whole.Text[Math.Max(0, gap.Start - 20)..gap.Start])}<{Show(whole.Text[gap.Start..gap.End])} becomes {Show(pair.Value)}>{Show(whole.Text[gap.End..Math.Min(whole.Text.Length, gap.End + 20)])}";
        });
        return $"{difference}\n    where {string.Join("\n    and ", told.Take(5))}";
    }
}
