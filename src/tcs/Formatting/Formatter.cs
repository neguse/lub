using Layers;
using Parse;

namespace Formatting;

static class Formatter
{
    // The text of a file without mistakes, with its white space as `dotnet format whitespace` has it, which is Roslyn with its own settings. It
    // moves tokens and comments, and never folds a line by its width.
    public static string Format(Parsed file)
    {
        var spacer = new Spacer
        {
            Text = file.Text,
            Layout = new Layout { Source = file.Text.Utf8() },
            LineBreak = file.Text.Contains("\r\n") ? "\r\n" : "\n",
        };
        spacer.Measure(Lexer.Read(file.Text).Tokens);
        MemberWalk.File(spacer.Sheet, file.Syntax);
        spacer.Settle();
        return spacer.Write();
    }
}
