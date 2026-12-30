using Common;
using Layers;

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
}
