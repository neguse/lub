using Bind;
using Code;
using Common;
using Emit;
using Il;
using Layers;
using Pack;
using Parse;
using Reload;

namespace Live;

// One program while it is being edited, and the VM that runs it.
class Session
{
    Binder binder = new Binder { };
    // Each file by its number. One that is gone is an empty file without a path.
    List<SourceFile> sources = [];
    List<Parsed> files = [];
    Dictionary<string, int> numbers = [];
    // Each function by its number, as it went through Emit, and what came out.
    List<Function> functions = [];
    List<Routine> routines = [];
    Module? has = null; // what the VM has

    // `now` is all files of the program, those that have not changed among them. The bytes say what has to become different in the VM; they fit
    // to one that has taken all bytes before them.
    public Answer Update(List<SourceFile> now)
    {
        Read(now);
        switch (binder.Bind(files))
        {
            case Refused refused: return refused;
            case Program program:
                var module = Emitted(program);
                var patch = Between(has, module);
                has = module;
                return Packer.Pack(patch);
        }
        throw new Exception("neither a program nor refused");
    }

    void Read(List<SourceFile> now)
    {
        HashSet<string> there = [];
        foreach (var source in now)
        {
            there.Add(source.Path);
            if (numbers.GetOrNull(source.Path) is { } number) Put(number, source);
            else
            {
                numbers[source.Path] = sources.Count;
                sources.Add(source);
                files.Add(Parser.Parse(files.Count, source));
            }
        }
        foreach (var (path, number) in numbers.Pairs())
            if (!there.Contains(path)) Put(number, new SourceFile("", "", false));
    }

    void Put(int number, SourceFile source)
    {
        if (sources[number] == source) return;
        sources[number] = source;
        files[number] = Parser.Parse(number, source);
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
            Plan = Planner.Plan(old, now),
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
            Plan = null,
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
