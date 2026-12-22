using System.Text;

namespace TcsTests;

// Bytes of the file in UTF-8, the first one and the one behind the last.
readonly record struct Span(int Start, int End);

// The text into which both trees are turned, that of tcs and that of the C# compiler: a line for each node with its place, and what is in it
// below, further to the right. Two trees are the same when their texts are.
sealed class Outline
{
    readonly StringBuilder text = new();
    int depth;

    public void Line(string label) => text.Append(' ', depth * 2).Append(label).Append('\n');

    public void Line(string label, Span at) => Line($"{label} @{at.Start}-{at.End}");

    // The lines that `inside` writes belong to the last one.
    public void In(Action inside)
    {
        depth++;
        inside();
        depth--;
    }

    public override string ToString() => text.ToString();

    public static string Quote(string text)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in text)
        {
            if (c is < ' ' or > '~' or '"' or '\\') quoted.Append($"\\u{(int)c:X4}");
            else quoted.Append(c);
        }
        return quoted.Append('"').ToString();
    }
}
