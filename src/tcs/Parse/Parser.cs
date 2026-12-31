using Common;
using Layers;
using Syntax;

namespace Parse;

// From the text of one file to its tree (docs/tcs/language.md, chapters 2, 3 and 18).
static class Parser
{
    public static Parsed Parse(int file, SourceFile source)
    {
        var text = source.Text ?? "";
        var lexed = Braces.Mend(Lexer.Read(text));
        var tokens = Tokens.Begin(file, source.IsLibrary, lexed);
        var syntax = DeclarationParser.ReadFile(tokens);
        var info = new FileInfo { Path = source.Path, LineStarts = lexed.LineStarts };
        List<Error> errors = source.Text == null ? [new Error(new Place(file, 0, 0), "this file is not UTF-8")] : tokens.Errors();
        return new Parsed(info, source.IsLibrary, text, syntax, errors);
    }

    // The file as far as the name that begins at byte `at`, for an editor that asks which names can stand there. In the tree the name is one letter, whatever it
    // is in the text, and nothing comes behind it. null where no name can begin: in a comment, a text, a number or another name.
    public static FileSyntax? ParseUpTo(Parsed file, int at)
    {
        var lexed = Lexer.Read($"{file.Text.Slice(0, at)}x");
        var last = lexed.Tokens.Count - 1;
        while (last >= 0 && lexed.Tokens[last].End == lexed.Tokens[last].Start) last--;
        if (last < 0 || lexed.Tokens[last].Kind != TokenKind.Name || lexed.Tokens[last].Start != at) return null;
        EndLineBefore(lexed, lexed.FirstOfLine(last));
        // A list that is open here goes on up to its ] further down, whether its lines are indented or not.
        var closedLater = Tokens.Begin(file.Syntax.File, file.IsLibrary, Braces.Mend(Lexer.Read(file.Text))).ClosedBehind(at);
        // Each brace that is open here may have its other one further down, or get it yet. Where that makes no sense some are missing in front of the name, and
        // the indentation tells where. Lines that have just been written can lack that too, so it only counts if it makes more sense.
        var asWritten = ReadUpTo(file, at, Braces.Close(lexed), closedLater);
        if (asWritten.Errors == 0) return asWritten.Syntax;
        var asIndented = ReadUpTo(file, at, Braces.ByIndentation(lexed), closedLater);
        return asIndented.Errors <= asWritten.Errors ? asIndented.Syntax : asWritten.Syntax;
    }

    // The line in front of the one that begins with token number `first` can have been left alone as well: with a `bat.`, or with no more than a type. It would
    // take the name that comes next for its own. When that stands no further to the right, the line ends with a ; instead.
    static void EndLineBefore(Lexed lexed, int first)
    {
        if (first == 0 || lexed.Tokens[first].Kind != TokenKind.Name || !TakesName(lexed.Tokens[first - 1].Kind)) return;
        var before = lexed.FirstOfLine(first - 1);
        while (before > 0 && lexed.Tokens[before - 1].Kind == TokenKind.Dot) before = lexed.FirstOfLine(before - 1);
        if (lexed.ColumnAt(lexed.Tokens[first].Start) > lexed.ColumnAt(lexed.Tokens[before].Start)) return;
        var end = lexed.Tokens[first - 1].End;
        lexed.Tokens.Insert(first, new Token(TokenKind.Semicolon, end, end, false, ""));
    }

    // Whether a name behind it is a member of it, or a variable of this type, or where a jump goes.
    static bool TakesName(TokenKind kind) => kind switch
    {
        TokenKind.Dot or TokenKind.Name or TokenKind.Greater or TokenKind.Question or TokenKind.Var or TokenKind.Void or TokenKind.Break or TokenKind.Continue => true,
        _ => TypeParser.IsBuiltIn(kind),
    };

    // What the tokens of a file say that ends with the name at byte `at`, and how many mistakes there are in front of it.
    static (FileSyntax Syntax, int Errors) ReadUpTo(Parsed file, int at, Lexed lexed, List<int> closedLater)
    {
        var tokens = Tokens.Begin(file.Syntax.File, file.IsLibrary, lexed);
        tokens.Cut = at;
        tokens.ClosedLater = closedLater;
        var syntax = DeclarationParser.ReadFile(tokens);
        return (syntax, tokens.Errors().Count(error => error.At.Start < at));
    }
}
