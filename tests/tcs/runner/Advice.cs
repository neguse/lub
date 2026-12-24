using System.Text;
using System.Text.RegularExpressions;

namespace TcsTests;

// What an error says to write, where that is so exact that it can be written without a person: a cast, or the f of a float.
static partial class Advice
{
    [GeneratedRegex(@"write \((?<type>\w+)\)(?<where>\( \) around it| in front| in front, and \( \) around both)$")]
    private static partial Regex Cast();

    // Whether the other error is about what the first said to write, and not about something that is wrong there too.
    public static bool IsUseless(Mistake first, Mistake other) =>
        other.Text == first.Text || other.Text.StartsWith("a cast makes only") || Regex.IsMatch(other.Text, $"^this number does not fit into an? {Cast().Match(first.Text).Groups["type"]}$");

    // The edit of the file that does it, or null when the error leaves more open than that.
    public static Edit? In(Mistake mistake, SourceText file)
    {
        var written = Edits.TextAt(file, mistake.At);
        if (mistake.Text.EndsWith("write f behind the number")) return To($"{written}f");
        if (Cast().Match(mistake.Text) is not { Success: true } cast) return null;
        var type = cast.Groups["type"];
        return To(cast.Groups["where"].Value switch
        {
            " in front" => $"({type}){written}",
            "( ) around it" => $"({type})({written})",
            _ => $"(({type}){written})",
        });

        Edit To(string instead) => new($"becomes {instead}", mistake.At, Encoding.UTF8.GetBytes(instead));
    }
}
