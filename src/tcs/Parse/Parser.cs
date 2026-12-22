using Common;
using Layers;

namespace Parse;

// From the text of one file to its tree (docs/tcs/language.md, chapters 2, 3 and 18).
static class Parser
{
    public static Parsed Parse(int file, SourceFile source)
    {
        var lexed = Braces.Mend(Lexer.Read(source.Text));
        var tokens = new Tokens { File = file, IsLibrary = source.IsLibrary, Source = lexed };
        var syntax = DeclarationParser.ReadFile(tokens);
        var info = new FileInfo { Path = source.Path, LineStarts = lexed.LineStarts };
        return new Parsed(info, source.IsLibrary, source.Text, syntax, tokens.Errors());
    }
}
