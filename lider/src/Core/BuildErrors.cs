// Error lines when tcs stops the build with a compile error (lub's OnBuildFailed).
// The line format is `path(line,col): error ID: message`. Lines in another format become errors without a path

namespace LiderCore;

class BuildError
{
    // The path passed to tcs (Workspace converts it to the list's path). "" for lines in another format
    public required string Path;
    // From 0. -1 for lines in another format
    public required int Line;
    // The latter part of `error ID: message` (the line as is for lines in another format)
    public required string Message;

    public static List<BuildError> Parse(string text)
    {
        List<BuildError> errors = [];
        foreach (var raw in text.SplitBy("\n"))
        {
            var s = raw.Trim();
            if (s == "")
                continue;
            errors.Add(ParseLine(s));
        }
        return errors;
    }

    static BuildError ParseLine(string s)
    {
        var close = Utf8.IndexOf(s, "): ");
        var open = close - 1;
        while (open > 0 && Utf8.At(s, open) != '(')
            open--;
        var comma = open > 0 ? Utf8.IndexOf(s, ",", open) : -1;
        if (open <= 0 || comma < 0 || comma > close || Utf8.Sub(s, open + 1, comma - open - 1).ToIntOrNull() is not { } line)
            return new BuildError { Path = "", Line = -1, Message = s };
        var message = Utf8.From(s, close + 3);
        var at = Utf8.IndexOf(message, ": ");
        if (message.StartsWith("error ") && at > 0)
            message = Utf8.From(message, at + 2);
        return new BuildError { Path = Utf8.Sub(s, 0, open), Line = line - 1, Message = message };
    }
}
