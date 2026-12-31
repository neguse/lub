using Bind;
using Layers;
using Parse;

namespace Live;

// One program while somebody writes in it: its files are as they stand in the editor, whole or not. What runs is made by a Session, out of the files that have
// been saved, and has nothing to do with this.
class Draft
{
    public Files Files = new Files { };
    Finder? made = null;

    // The names that can stand where one begins at byte `at` of the file with this number, the likely ones first.
    public Candidates NamesAt(int file, int at)
    {
        var parsed = Files.All[file];
        if (Parser.ParseUpTo(parsed, at) is not { } cut) return new Candidates([], "", false, null);
        if (made is { } old && old.IsMostlyGone()) made = null;
        var finder = made ?? Finder.Make();
        made = finder;
        var found = finder.Find(Files.All, cut, at);
        return found with { Names = InOrder(found.Names, Lexer.Read(parsed.Text).Tokens, file, at) };
    }

    // More than there are tokens in a file.
    const int Far = 1 << 28;

    // Most names that are written stand somewhere in the file already, and mostly close by. So these are in front, and of them those that fit. What the file does
    // not have keeps its order behind them. Kind.Bat is not written yet when the file only declares it, but it is not far either.
    static List<Candidate> InOrder(List<Candidate> names, List<Token> tokens, int file, int at)
    {
        var steps = StepsTo(tokens, at);
        return names.OrderBy(name => (name.Fits ? 0 : Far) + (steps.GetOrNull(Written(name.Name)) ?? (name.At is { } declared && declared.File == file ? tokens.Count : 2 * Far)));
    }

    // How many tokens away each name stands, above the place or below it, where it is nearest. Bat of Kind.Bat stands there, and Kind.Bat does too.
    static Dictionary<string, int> StepsTo(List<Token> tokens, int at)
    {
        var here = tokens.IndexOrNull(token => token.Start >= at) ?? tokens.Count;
        Dictionary<string, int> steps = [];
        for (var i = 0; i < tokens.Count; i++)
        {
            if (!IsName(tokens[i]) || tokens[i].Start == at) continue;
            Come(steps, tokens[i].Text, Math.Abs(here - i));
            if (i > 1 && tokens[i - 1].Kind == TokenKind.Dot && IsName(tokens[i - 2])) Come(steps, $"{tokens[i - 2].Text}.{tokens[i].Text}", Math.Abs(here - i));
        }
        return steps;
    }

    static void Come(Dictionary<string, int> steps, string name, int distance)
    {
        if ((steps.GetOrNull(name) ?? Far) > distance) steps[name] = distance;
    }

    static bool IsName(Token token) => token.Kind == TokenKind.Name || TypeParser.IsBuiltIn(token.Kind);

    // Bat of new Bat, radius of radius:, and Leaf of Leaf<int>.
    static string Written(string name)
    {
        var start = name.StartsWith("new ") ? 4 : 0;
        var end = name.IndexOrNull("<") ?? name.ByteCount();
        return name.Slice(start, end - start - (name.EndsWith(":") ? 1 : 0));
    }
}
