using System.Text;
using Bind;
using Emit;
using Layers;
using Il;
using Pack;
using Parse;
using TcsTests;
using WriteC;

namespace RandomTests;

// tcs, as the test uses it: many programs go through it as one.
sealed class Compiler
{
    // Stands in front of what a method of a value is called on, where tcs may refuse the call because something sets that place before the method is
    // done. What is refused there gets a copy of the value instead, so the rest of the program is run all the same.
    public const string MaySet = "/*may set*/";

    // How often it did.
    public int Copies { get; private set; }

    readonly Parsed[] library;

    static readonly Common.SourceFile Nothing = new("", "", false);

    public Compiler(IEnumerable<SourceText> files)
    {
        library = [.. files.Select((file, number) => Parser.Parse(number, new Common.SourceFile(Path.GetFileName(file.Path), file.Text, true)))];
    }

    // What tcs makes of those that it takes, and why it does not take the others.
    public (IReadOnlyList<Source> Sources, Code.Module Module)? Compile(IReadOnlyList<Source> given, Dictionary<string, string> refused)
    {
        Source[] sources = [.. given];
        TinySystem.List<Parsed> files = [.. library, .. sources.Select((source, number) => Parser.Parse(library.Length + number, new Common.SourceFile(source.Path, source.Text, false)))];
        void Drop(int number, string why)
        {
            if (refused.TryAdd(sources[number].Name, why)) files[library.Length + number] = Parser.Parse(library.Length + number, Nothing);
        }
        while (sources.Any(source => !refused.ContainsKey(source.Name)))
        {
            try
            {
                switch (new Binder { }.Bind(files))
                {
                    case Il.Program program:
                        // Each begins with the name of a function.
                        var wrong = Sound.Check(program);
                        if (wrong.Count == 0) return ([.. sources.Where(source => !refused.ContainsKey(source.Name))], ModuleOf(program));
                        foreach (var why in wrong) Drop(sources.ToList().FindIndex(source => why.StartsWith($"{source.Name}.")), $"makes IL of it that is not sound: {why}");
                        break;
                    case Refused none:
                        foreach (var some in none.Errors.GroupBy(error => error.At.File))
                        {
                            var number = some.Key - library.Length;
                            if (number < 0) throw new TinySystem.Exception($"{some.First().Text} in {files[some.Key].File.Path}");
                            var text = Encoding.UTF8.GetBytes(sources[number].Text);
                            (int Start, int End, string Text)[] errors = [.. some.Select(error => (Encoding.UTF8.GetCharCount(text, 0, error.At.Start), Encoding.UTF8.GetCharCount(text, 0, error.At.End), error.Text))];
                            if (WithCopies(sources[number], errors) is { } other)
                            {
                                sources[number] = other;
                                files[some.Key] = Parser.Parse(some.Key, new Common.SourceFile(other.Path, other.Text, false));
                            }
                            else Drop(number, $"{errors[0].Text}: {sources[number].PlaceAt(errors[0].Start)}");
                        }
                        break;
                }
            }
            catch (Exception stop)
            {
                if (sources.Length > 1)
                {
                    // One of them alone says which.
                    var left = sources.Where(source => !refused.ContainsKey(source.Name)).ToArray();
                    return Compile([.. left.Where(source => Compile([source], refused) != null)], refused);
                }
                Drop(0, $"stops: {stop.Message}{stop.StackTrace?.Split('\n').FirstOrDefault()}");
            }
        }
        return null;
    }

    // The program with a copy at each of these places, or null when one of them is not marked with MaySet.
    Source? WithCopies(Source source, (int Start, int End, string Text)[] errors)
    {
        var text = source.Text;
        var end = text.Length;
        foreach (var error in errors.OrderByDescending(error => error.Start))
        {
            var mark = error.Start - MaySet.Length;
            if (!error.Text.EndsWith("is done with it; put it into a local first") || mark < 0 || text.AsSpan(mark, MaySet.Length) is not MaySet) return null;
            // One inside of the other is done the next time.
            if (error.End > end) continue;
            text = $"{text[..mark]}Aid.Is({text[error.Start..error.End]}){text[error.End..]}";
            end = mark;
            Copies++;
        }
        return source with { Text = text };
    }

    static Code.Module ModuleOf(Il.Program program)
    {
        TinySystem.List<Code.Routine> routines = [];
        foreach (var function in program.Functions) routines.Add(Emitter.Emit(function));
        return Emitter.Join(program, routines);
    }

    public static byte[] BytesOf(Code.Module module)
    {
        static TinySystem.List<int> All(int count)
        {
            TinySystem.List<int> all = [];
            for (var i = 0; i < count; i++) all.Add(i);
            return all;
        }
        return TinySystem.List<byte>.Storage(Packer.Pack(new Code.Patch
        {
            Module = module,
            Files = All(module.Files.Count),
            Types = All(module.Types.Count),
            Statics = All(module.Statics.Count),
            Functions = All(module.Functions.Count),
            Homes = All(module.Homes.Count),
            Externals = All(module.Externals.Count),
        })).ToArray();
    }

    public static string COf(Code.Module module) => CWriter.Write(module);
}
