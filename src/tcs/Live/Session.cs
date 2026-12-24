using Bind;
using Code;
using Common;
using Emit;
using Il;
using Layers;
using Pack;
using Parse;
using Split;

namespace Live;

// One program while it is being edited, and the VM that runs it.
class Session
{
    public Binder Binder = new Binder { }; // only the measurement looks into it
    public Splitter Splitter = new Splitter { };
    // Each file by its number, which is the one in the place of an Error. One that is gone is an empty file.
    public List<Parsed> Files = [];
    Dictionary<string, int> numbers = [];
    // Each function by its number, as it went through Emit, and what came out.
    List<Function> functions = [];
    List<Routine> routines = [];
    Module? has = null; // what the VM has

    // `changed` is every file that is new or says something else now, all of them at first, and `gone` the paths of those that are not there any
    // more. The bytes say what has to become different in the VM; they fit to one that has taken all bytes before them.
    public Answer Update(List<SourceFile> changed, List<string> gone)
    {
        Read(changed, gone);
        switch (Bind())
        {
            case Refused refused: return refused;
            case Program program:
                switch (Splitter.Split(program, Files))
                {
                    case Refused impossible: return impossible;
                    case Program split: return Packer.Pack(Take(split));
                }
                break;
        }
        throw new Exception("neither a program nor refused");
    }

    // The steps of Update.
    public void Read(List<SourceFile> changed, List<string> gone)
    {
        foreach (var source in changed) ReadOne(source);
        foreach (var path in gone) ReadOne(new SourceFile(path, "", false));
    }

    public Bound Bind() => Binder.Bind(Files);

    public Patch Take(Program program)
    {
        var module = Emitted(program);
        var patch = Between(has, module);
        has = module;
        return patch;
    }

    void ReadOne(SourceFile source)
    {
        var number = numbers.GetOrNull(source.Path) ?? Files.Count;
        var parsed = Parser.Parse(number, source);
        if (number < Files.Count)
        {
            Files[number] = parsed;
            return;
        }
        numbers[source.Path] = number;
        Files.Add(parsed);
    }

    Module Emitted(Program program)
    {
        for (var i = 0; i < program.Functions.Count; i++)
        {
            var function = program.Functions[i];
            if (i == functions.Count)
            {
                functions.Add(function);
                routines.Add(Emitter.Emit(function));
            }
            else if (functions[i] != function)
            {
                functions[i] = function;
                routines[i] = Emitter.Emit(function);
            }
        }
        return Emitter.Join(program, [.. routines]);
    }

    static Patch Between(Module? before, Module now) => before is { } old
        ? new Patch
        {
            Module = now,
            Files = Others(old.Files.Count, now.Files.Count, i => old.Files[i] == now.Files[i]),
            Types = Others(old.Types.Count, now.Types.Count, i => old.Types[i] == now.Types[i]),
            Statics = Others(old.Statics.Count, now.Statics.Count, i => old.Statics[i] == now.Statics[i]),
            Functions = Others(old.Functions.Count, now.Functions.Count, i => old.Functions[i] == now.Functions[i]),
            Homes = Others(old.Homes.Count, now.Homes.Count, i => old.Homes[i] == now.Homes[i]),
            Externals = Others(old.Externals.Count, now.Externals.Count, i => old.Externals[i] == now.Externals[i]),
        }
        : new Patch
        {
            Module = now,
            Files = Others(0, now.Files.Count, i => false),
            Types = Others(0, now.Types.Count, i => false),
            Statics = Others(0, now.Statics.Count, i => false),
            Functions = Others(0, now.Functions.Count, i => false),
            Homes = Others(0, now.Homes.Count, i => false),
            Externals = Others(0, now.Externals.Count, i => false),
        };

    // The numbers that are new or that stand for something else now.
    static List<int> Others(int before, int now, Func<int, bool> isSame)
    {
        List<int> others = [];
        for (var i = 0; i < now; i++)
            if (i >= before || !isSame(i)) others.Add(i);
        return others;
    }
}
