using Il;
using Parse;
using Shapes;

namespace Bind;

// What a reload compares to find out whether a static gets its initial value again (Static.Written). That a type has got one more part, or that
// what is left out has another value, does not take away from the game what it holds: only what the writer has written for this static counts.
static class InitialText
{
    public static string Of(DeclarationReader declared, Program program, Entry entry)
    {
        if (entry.Source is not InitialSource source) return "null";
        var text = TextOf(declared, source.Field);
        // One that never changes and is made of values is a part of the code. It becomes what the code says now, also with what is left out.
        return entry.IsCode ? $"{text} {IlText.Initial(program, entry.Number)}" : text;
    }

    // Without spaces and comments, and with the values of what never changes.
    static string TextOf(DeclarationReader declared, DeclaredField field)
    {
        if (field.Syntax.Initial is not { } initial || field.Initial is not { } piece || piece.Written is not { } written) return "";
        var source = declared.Names.Files[initial.At.File].Parsed.Text.Slice(initial.At.Start, initial.At.End - initial.At.Start);
        List<string> pieces = [];
        foreach (var token in Lexer.Read(source).Tokens)
            if (token.End > token.Start) pieces.Add(source.Slice(token.Start, token.End - token.Start));
        foreach (var known in written.Consts) pieces.Add(known);
        foreach (var number in written.Statics)
        {
            var other = declared.Statics[number.Number];
            pieces.Add($"{other.Syntax.Name.Text}=({TextOf(declared, other)})");
        }
        return pieces.Join(" ");
    }
}
