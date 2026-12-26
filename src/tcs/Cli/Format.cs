using Formatting;
using Machine;
using Parse;

namespace Cli;

// tcs format <file>...: writes each file anew where its white space is not as the rules have it (Formatting).
static class Format
{
    public static int Run(List<string> arguments)
    {
        if (Sources.ReadOrNull(arguments) is not { } files) return 2;
        var code = 0;
        foreach (var file in files)
        {
            var parsed = Parser.Parse(0, file);
            if (parsed.Errors.Count > 0)
            {
                Check.Report([parsed], parsed.Errors);
                code = Math.Max(code, 1);
                continue;
            }
            var text = Formatter.Format(parsed);
            if (text == file.Text || Host.Write(file.Path, text.Utf8())) continue;
            Host.Error($"{file.Path}: error: this file can not be written");
            code = 2;
        }
        return code;
    }
}
