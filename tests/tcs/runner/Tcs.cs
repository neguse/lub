using System.Text;
using Common;
using Layers;
using Parse;

namespace TcsTests;

// tcs, as the tests use it.
static class Tcs
{
    public static bool IsLibrary(string path) => path.EndsWith(".ref.cs");

    public static Parsed Read(string text, bool isLibrary, string path = "") => Parser.Parse(0, new SourceFile(path, text, isLibrary));

    // The part of tcs that can refuse a program. Bind joins it here; until then a mistake that only Bind can see waits.
    public const bool HasBind = false;
    public static IReadOnlyList<Mistake> Check(string text, bool isLibrary)
    {
        var parsed = Read(text, isLibrary);
        var mistakes = new List<Mistake>();
        foreach (var error in parsed.Errors) mistakes.Add(new(Lines.At(parsed.File.LineStarts, error.At.Start) + 1, error.Text));
        return mistakes;
    }

    // Where the tokens of the text stand.
    public static IReadOnlyList<Span> TokensOf(string text)
    {
        var tokens = new List<Span>();
        foreach (var token in Lexer.Read(text).Tokens)
            if (token.End > token.Start) tokens.Add(new(token.Start, token.End));
        return tokens;
    }

    // Why the tree of tcs is not the one of the C# compiler, or null.
    public static string? Difference(string text, Parsed parsed, Microsoft.CodeAnalysis.SyntaxTree tree)
    {
        var ours = TcsOutline.Of(parsed.Syntax).Split('\n');
        var theirs = CSharpOutline.Of(text, tree.GetRoot()).Split('\n');
        for (var i = 0; i < Math.Max(ours.Length, theirs.Length); i++)
        {
            var (our, their) = (ours.ElementAtOrDefault(i) ?? "", theirs.ElementAtOrDefault(i) ?? "");
            if (our == their) continue;
            var before = string.Join("", ours.Take(i).TakeLast(4).Select(line => $"\n        {line}"));
            return $"{WhereOf(text, our, their)}the trees differ behind{before}\n      tcs {our}\n      C#  {their}";
        }
        return null;
    }

    static string WhereOf(string text, params string[] lines)
    {
        foreach (var line in lines)
        {
            var at = line.LastIndexOf('@');
            if (at < 0 || !int.TryParse(line[(at + 1)..].Split('-')[0], out var start)) continue;
            return $"line {Encoding.UTF8.GetBytes(text).Take(start).Count(b => b == '\n') + 1}: ";
        }
        return "";
    }
}

// What tcs says about line Line, counted from 1.
readonly record struct Mistake(int Line, string Text);
