using Parse;

namespace Bind;

// What a reload compares to find out whether a static gets its initial value again (Static.Written). That a type has got one more part, or that
// what is left out has another value, does not take away from the game what it holds: only what the writer has written for this static counts.
// Another value of a static readonly in it is found by Reads.
static class InitialText
{
    // Without spaces and comments, and with the values of the consts in it.
    public static string Of(DeclarationReader declared, DeclaredField field, Written written)
    {
        if (field.Syntax.Initial is not { } initial) return "";
        var source = declared.Names.Files[initial.At.File].Parsed.Text.Slice(initial.At.Start, initial.At.End - initial.At.Start);
        List<string> pieces = [];
        foreach (var token in Lexer.Read(source).Tokens)
            if (token.End > token.Start) pieces.Add(source.Slice(token.Start, token.End - token.Start));
        foreach (var known in written.Consts) pieces.Add(known);
        return pieces.Join(" ");
    }
}
