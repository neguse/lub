using System.Collections.Concurrent;
using System.Text;
using Bind;
using Common;
using Il;
using Layers;
using Parse;

namespace TcsTests;

// tcs, as the tests use it: a file is a program together with the library. With goesOn, a program is read by a Binder that has read another one, as
// after an edit: with a large library that is most of the work of a program.
sealed class Tcs(IEnumerable<SourceText> library, bool goesOn = false)
{
    // The library is read once. The file that a test is about comes behind it.
    readonly Parsed[] system = library.Select((file, number) => Parser.Parse(number, new SourceFile(file.Path, file.Text, file.IsLibrary))).ToArray();

    // With the most files that a program of it has had.
    readonly ConcurrentBag<(Binder Binder, int Count)> binders = [];

    public static bool IsLibrary(string path) => path.EndsWith(".ref.cs");

    public static Parsed Read(string text, bool isLibrary, int number = 0) => Parser.Parse(number, new SourceFile("", text, isLibrary));

    // What Parse says about the text alone.
    public static IReadOnlyList<Mistake> Misread(Parsed parsed)
    {
        var mistakes = new List<Mistake>();
        foreach (var error in parsed.Errors) mistakes.Add(Of(parsed, error));
        return mistakes;
    }

    // How many files of the library stand in front of a program.
    public int Count => system.Length;

    // The files as one program.
    public TinySystem.List<Parsed> With(params IEnumerable<SourceText> files) =>
        [.. system, .. files.Select((file, number) => Parser.Parse(system.Length + number, new SourceFile(file.Path, file.Text, file.IsLibrary)))];

    public IReadOnlyList<Mistake> Check(string text, bool isLibrary) => Check(With(new SourceText("", text, isLibrary)));

    // What tcs says about the program. What it takes has to be sound as well.
    public IReadOnlyList<Mistake> Check(TinySystem.List<Parsed> files) => Check(files, new Binder { });

    // Gives `look` what the program means, or says what is wrong with it.
    public IReadOnlyList<Mistake> Look(TinySystem.List<Parsed> files, Action<Steps> look)
    {
        var (binder, count) = binders.TryTake(out var other) ? other : (new Binder { IsTold = true }, 0);
        // To a Binder, a file that is gone is an empty one.
        while (files.Count < count) files.Add(Parser.Parse(files.Count, new SourceFile("", "", false)));
        var mistakes = Check(files, binder);
        if (mistakes.Count == 0) look(binder.Kept!);
        if (goesOn) binders.Add((binder, files.Count));
        return mistakes;
    }

    IReadOnlyList<Mistake> Check(TinySystem.List<Parsed> files, Binder binder)
    {
        var mistakes = new List<Mistake>();
        switch (binder.Bind(files))
        {
            case Refused refused:
                foreach (var error in refused.Errors)
                {
                    var file = files[error.At.File];
                    var mistake = Of(file, error);
                    mistakes.Add(error.At.File >= Count ? mistake : new(0, $"{file.File.Path}:{mistake.Line}: {error.Text}"));
                }
                break;
            case Il.Program program:
                foreach (var wrong in Sound.Check(program)) mistakes.Add(new(0, $"the IL is not sound: {wrong}"));
                break;
        }
        return mistakes;
    }

    static Mistake Of(Parsed parsed, Error error) => new(Lines.At(parsed.File.LineStarts, error.At.Start) + 1, error.Text, parsed.File.Path, new(error.At.Start, error.At.End));

    // Where the tokens of the text stand.
    public static IReadOnlyList<Span> TokensOf(string text)
    {
        var tokens = new List<Span>();
        foreach (var token in Lexer.Read(text).Tokens)
            if (token.End > token.Start) tokens.Add(new(token.Start, token.End));
        return tokens;
    }

    // What does not stand in the text, of the tokens and of the errors about it, or null.
    public static string? Outside(string text, bool isLibrary)
    {
        var count = Encoding.UTF8.GetByteCount(text);
        var at = 0;
        foreach (var token in Lexer.Read(text).Tokens)
        {
            if (token.Start < at || token.End < token.Start) return $"the token {token.Kind} at {token.Start}-{token.End} comes behind one that ends at {at}";
            at = token.End;
        }
        if (at != count) return $"the last token ends at {at}, and the text at {count}";
        foreach (var error in Read(text, isLibrary).Errors)
            if (error.At.Start < 0 || error.At.End < error.At.Start || error.At.End > count) return $"an error speaks of {error.At.Start}-{error.At.End}, and the text ends at {count}: {error.Text}";
        return null;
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

// What tcs says about line Line, counted from 1, and about the bytes At in it. Line 0 is in the library.
readonly record struct Mistake(int Line, string Text, string Path = "", Span At = default);
