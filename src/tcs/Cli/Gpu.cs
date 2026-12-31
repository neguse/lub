using Machine;
using Split;

namespace Cli;

// What a command that takes apart what the GPU runs has behind its own words: [--gpu <form>]..., the forms that it is written in, and then the rest.
record struct ForGpu(Splitter Splitter, List<string> Rest);

static class Gpu
{
    public static string Usage() => $"[--gpu <{StageText.Names()}>]...";

    // null when it names a form that there is none of. Then the reason has been written out.
    public static ForGpu? ReadOrNull(List<string> arguments)
    {
        List<Form> forms = [];
        var next = 0;
        while (next < arguments.Count && arguments[next] == "--gpu")
        {
            var name = next + 1 < arguments.Count ? arguments[next + 1] : "";
            if (StageText.FormOrNull(name) is not { } form)
            {
                Host.Error($"--gpu \"{name}\": there is no such form. It is one of {StageText.Names()}");
                return null;
            }
            if (!forms.Contains(form)) forms.Add(form);
            next += 2;
        }
        var splitter = new Splitter { };
        if (forms.Count > 0) splitter.Forms = forms;
        return new ForGpu(splitter, arguments.Skip(next));
    }
}
