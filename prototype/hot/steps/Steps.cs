using Cli;
using Common;
using Il;
using Layers;
using Live;
using Machine;
using Pack;
using Split;

namespace Measure;

// Throwaway. `steps [--gpu <form>]... <saves> <old> <new, with # for the number of the save> <file>...`: how long each step of a save takes.
// The forms are those that a stage is written in.
static class Measurement
{
    static Session session = new Session { };
    static List<SourceFile> files = [];
    static List<List<double>> times = [[], [], [], [], []];
    static List<int> sizes = [];
    static int step = 0;

    static void Main()
    {
        var arguments = Host.Arguments();
        List<Form> forms = [];
        while (arguments.Count > 1 && arguments[0] == "--gpu")
        {
            forms.Add(StageText.FormOrNull(arguments[1]) ?? throw new Exception($"there is no form {arguments[1]}"));
            arguments = arguments.Skip(2);
        }
        if (step == 0 && forms.Count > 0) session.Splitter.Forms = forms;
        var count = arguments[0].ToIntOrNull() ?? 10;
        if (step == 0)
        {
            files = Sources.ReadOrNull(arguments.Skip(3)) ?? throw new Exception("the files can not be read");
            Save(files);
        }
        else if (step <= count)
        {
            var game = files[files.Count - 1];
            Save([game with { Text = (game.Text ?? "").Replace(arguments[1], arguments[2].Replace("#", $"{1000 + step}")) }]);
        }
        else
        {
            List<string> names = ["parse", "bind", "split", "emit", "pack"];
            var line = "";
            for (var i = 0; i < names.Count; i++) line = $"{line}{names[i]} {times[i].Skip(1).OrderBy(time => time)[count / 2]:F2} (first {times[i][0]:F2}); ";
            Console.WriteLine($"{line}patch {sizes[sizes.Count - 1] / 1024} KiB");
            _ = Clock.Memory();
        }
        step++;
    }

    static void Save(List<SourceFile> changed)
    {
        var a = Clock.Now();
        session.Files.Take(changed, []);
        var b = Clock.Now();
        var bound = session.Bind();
        var c = Clock.Now();
        if (bound is not Program program) throw new Exception("there are mistakes");
        var split = session.Splitter.Split(program, session.Files.All);
        var d = Clock.Now();
        if (split is not Program made) throw new Exception("a GPU can not do it");
        var patch = session.Take(made);
        var e = Clock.Now();
        sizes.Add(Packer.Pack(patch).Count);
        var f = Clock.Now();
        times[0].Add(b - a);
        times[1].Add(c - b);
        times[2].Add(d - c);
        times[3].Add(e - d);
        times[4].Add(f - e);
    }
}
