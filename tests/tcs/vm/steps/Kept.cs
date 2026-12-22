using Code;
using Common;
using Pack;
using Shapes;
using FileInfo = Common.FileInfo;

namespace VmTests;

// Gives the parts of a Module the numbers that they had in the Modules before it: a number belongs to a name, and what is gone leaves a hole
// (src/tcs/Contract/Shapes.cs). Its patches hold as little as they can, whatever the numbers were in the Modules that it was given.
sealed class Kept
{
    readonly Numbers files = new(), types = new(), statics = new(), functions = new(), externals = new();
    readonly Dictionary<string, Numbers> fields = [];
    // What stands under each number, as bytes.
    readonly byte[][][] packed = [[], [], [], [], [], []];

    // The number of each name. One that comes up twice in a Module counts as two.
    sealed class Numbers
    {
        readonly Dictionary<string, int> all = [];
        public int[] To { get; private set; } = []; // for each number of the Module
        public int Count => all.Count;

        public void Take(IEnumerable<string> names)
        {
            var seen = new Dictionary<string, int>();
            To = [.. names.Select(name =>
            {
                if (name == "") return -1;
                var times = seen[name] = seen.GetValueOrDefault(name) + 1;
                var key = times == 1 ? name : $"{name} #{times}";
                if (!all.TryGetValue(key, out var number)) all[key] = number = all.Count;
                return number;
            })];
        }

        // One for each number that there is, from those of the Module.
        public TinySystem.List<T> Placed<T>(IReadOnlyList<T> of, T hole)
        {
            var placed = Enumerable.Repeat(hole, Count).ToArray();
            for (var i = 0; i < of.Count; i++)
                if (To[i] >= 0) placed[To[i]] = of[i];
            return [.. placed];
        }
    }

    public TinySystem.List<byte> Next(Module now)
    {
        var plain = Enum.GetNames<Plain>().Length;
        files.Take(now.Files.Select(file => file.Path));
        types.Take(now.Types.Select((type, i) => i < plain ? $"plain {i}" : type.Name));
        statics.Take(now.Statics.Select(one => one.Name));
        functions.Take(now.Functions.Select(function => function.Name));
        externals.Take(now.Externals.Select(one => $"{one.Name}({string.Join(", ", one.Parameters.Select(type => now.Types[type.Number].Name))}) {now.Types[one.Result.Number].Name}"));
        foreach (var type in now.Types)
            if (type.Shape is ClassShape made)
            {
                if (!fields.TryGetValue(type.Name, out var own)) fields[type.Name] = own = new();
                own.Take(made.Fields.Select(field => field.Name));
            }
        var module = new Module
        {
            Files = files.Placed([.. now.Files], new FileInfo { Path = "", LineStarts = [] }),
            Types = types.Placed([.. now.Types.Select(Renumbered)], new TypeInfo { Name = "", Shape = Plain.None }),
            Statics = statics.Placed([.. now.Statics.Select(Renumbered)], new Static { Name = "", Type = Types(Plain.None), IsReadonly = false, Initial = 0, Written = "", Reads = [] }),
            Functions = functions.Placed([.. now.Functions.Select(function => Renumbered(now, function))], new Routine { Name = "", Registers = [], ParameterCount = 0, Result = Types(Plain.None), Instructions = [], Places = [] }),
            Homes = functions.Placed([.. now.Homes.Select(home => home is { } at ? new Home(files.To[at.File], at.Start) : (Home?)null)], null),
            Externals = externals.Placed([.. now.Externals.Select(Renumbered)], new External { Name = "", IsRuntime = false, Parameters = [], Result = Types(Plain.None) }),
            StaticOrder = [.. now.StaticOrder.Select(number => statics.To[number])],
            Games = [.. now.Games.Select(game => new Game(game.Name, functions.To[game.Start], functions.To[game.Frame]))],
            Main = now.Main is { } main ? functions.To[main] : null,
        };
        return Packer.Pack(new Patch
        {
            Module = module,
            Files = Others(0, module.Files, one => Alone(files: one)),
            Types = Others(1, module.Types, one => Alone(types: one)),
            Statics = Others(2, module.Statics, one => Alone(statics: one)),
            Functions = Others(3, module.Functions, one => Alone(functions: one)),
            Homes = Others(4, module.Homes, one => Alone(homes: one)),
            Externals = Others(5, module.Externals, one => Alone(externals: one)),
        });
    }

    // A Module that has one thing.
    static Module Alone(TinySystem.List<FileInfo>? files = null, TinySystem.List<TypeInfo>? types = null, TinySystem.List<Static>? statics = null, TinySystem.List<Routine>? functions = null, TinySystem.List<Home?>? homes = null, TinySystem.List<External>? externals = null) =>
        new() { Files = files ?? [], Types = types ?? [], Statics = statics ?? [], StaticOrder = [], Functions = functions ?? [], Homes = homes ?? [], Externals = externals ?? [], Games = [], Main = null };

    // The numbers under which something else stands now.
    TinySystem.List<int> Others<T>(int table, TinySystem.List<T> all, Func<TinySystem.List<T>, Module> alone)
    {
        var before = packed[table];
        var now = packed[table] = [.. all.Select(one => Packed(alone([one])))];
        return [.. Enumerable.Range(0, now.Length).Where(number => number >= before.Length || !before[number].SequenceEqual(now[number]))];
    }

    static byte[] Packed(Module module)
    {
        static TinySystem.List<int> First(int count) => count > 0 ? [0] : [];
        return [.. Packer.Pack(new Patch { Module = module, Files = First(module.Files.Count), Types = First(module.Types.Count), Statics = First(module.Statics.Count), Functions = First(module.Functions.Count), Homes = First(module.Homes.Count), Externals = First(module.Externals.Count) })];
    }

    static TypeId Types(Plain plain) => new((int)plain);

    TinySystem.List<int> Others(int table, int count, Module module)
    {
        var alone = new Module { Files = module.Files, Types = module.Types, Statics = module.Statics, StaticOrder = [], Functions = module.Functions, Homes = module.Homes, Externals = module.Externals, Games = [], Main = null };
        var before = packed[table];
        var now = packed[table] = [.. Enumerable.Range(0, count).Select(number =>
        {
            TinySystem.List<int> Of(int which) => which == table ? [number] : [];
            return (byte[])[.. Packer.Pack(new Patch { Module = alone, Files = Of(0), Types = Of(1), Statics = Of(2), Functions = Of(3), Homes = Of(4), Externals = Of(5) })];
        })];
        // The count of a table stands in the bytes too, but it is the same for all that stand in it, so only a table that grows is given whole.
        return [.. Enumerable.Range(0, count).Where(number => number >= before.Length || !Tail(before[number]).SequenceEqual(Tail(now[number])))];
    }

    // Without the mark and the lengths of the tables, which are written as numbers of one to five bytes.
    static IEnumerable<byte> Tail(byte[] bytes) => bytes;

    // ---- Other numbers in the same thing

    TypeId To(TypeId type) => new(types.To[type.Number]);
    TinySystem.List<TypeId> To(TinySystem.List<TypeId> all) => [.. all.Select(To)];
    TinySystem.List<int> ToFunctions(TinySystem.List<int> all) => [.. all.Select(number => functions.To[number])];
    FuncShape To(FuncShape shape) => new(To(shape.Parameters), To(shape.Result));

    TypeInfo Renumbered(TypeInfo type) => new()
    {
        Name = type.Name,
        Shape = type.Shape switch
        {
            Plain or EnumShape => type.Shape,
            ValueShape x => new ValueShape([.. x.Parts.Select(part => new Part(part.Name, To(part.Type), part.Default is { } function ? functions.To[function] : null))]),
            MaybeShape x => new MaybeShape(To(x.Of)),
            UnionShape x => new UnionShape([.. x.Cases.Select(one => new UnionCase(To(one.Type), one.IsBoxed))]),
            ClassShape x => new ClassShape(
                fields[type.Name].Placed([.. x.Fields.Select(field => new Field(field.Name, To(field.Type), field.IsRequired))], new Field("", Types(Plain.None), false)),
                functions.To[x.Maker],
                [.. x.Implements.Select(one => new Implementation(To(one.Interface), ToFunctions(one.Functions)))]),
            InterfaceShape x => new InterfaceShape([.. x.Methods.Select(To)]),
            ListShape x => new ListShape(To(x.Item)),
            FuncShape x => To(x),
        },
    };

    Static Renumbered(Static one) => new() { Name = one.Name, Type = To(one.Type), IsReadonly = one.IsReadonly, Initial = functions.To[one.Initial], Written = one.Written, Reads = [.. one.Reads.Select(number => statics.To[number])] };

    External Renumbered(External one) => new() { Name = one.Name, IsRuntime = one.IsRuntime, Parameters = To(one.Parameters), Result = To(one.Result) };

    Routine Renumbered(Module now, Routine function)
    {
        int FieldOf(int register, int field) => fields[now.Types[function.Registers[register].Type.Number].Name].To[field];
        return new()
        {
            Name = function.Name,
            Registers = [.. function.Registers.Select(register => new Local(register.Name, To(register.Type)))],
            ParameterCount = function.ParameterCount,
            Result = To(function.Result),
            Places = function.Places,
            Instructions = [.. function.Instructions.Select(instruction => instruction switch
            {
                LoadStaticOp x => x with { Static = statics.To[x.Static] },
                StoreStaticOp x => x with { Static = statics.To[x.Static] },
                LoadFieldOp x => x with { Field = FieldOf(x.Object, x.Field) },
                StoreFieldOp x => x with { Field = FieldOf(x.Object, x.Field) },
                NewFuncOp x => x with { Function = functions.To[x.Function] },
                CallOp x => x with { Function = functions.To[x.Function] },
                CallExternalOp x => x with { External = externals.To[x.External] },
                _ => instruction,
            })],
        };
    }
}
