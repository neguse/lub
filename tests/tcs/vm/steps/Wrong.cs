using Code;
using Common;
using Pack;
using Shapes;
using Numbers = TinySystem.List<int>;

namespace VmTests;

// Modules that tcs does not write, for damage.c. Each asks for something that the VM must not do, and stands here with what the VM says to it.
static class Wrong
{
    static readonly TypeId None = new((int)Plain.None), Bool = new((int)Plain.Bool), Int = new((int)Plain.Int), Text = new((int)Plain.String);
    // The types of the module, which stand behind the plain ones.
    static readonly TypeId First = new((int)Plain.String + 1), Second = new((int)Plain.String + 2);

    static readonly (string Title, string Said, Module Module)[] All =
    [
        ("a maker gives its object away, and a required field has no value yet", "stopped: new(Hero) reads register 0 before it is set", Of(
            [new() { Name = "Hero", Shape = new ClassShape([new("Name", Text, true), new("Hp", Int, false)], 1, []) }],
            Routine("Main", [], None, [None, First, Text],
                new NewObjectOp(1), new StringOp(2, "Ann"), new StoreFieldOp(1, 0, 2), new ReturnOp(0)),
            Routine("new(Hero)", [First], None, [Int, Bool, None],
                new IntOp(1, 3), new StoreFieldOp(0, 1, 1), new CallOp(2, 2, [0]), new ReturnOp(3)),
            Routine("IsAnn", [First], Bool, [Text, Text, Bool],
                new LoadFieldOp(1, 0, 0), new StringOp(2, "Ann"), new EqualOp(3, 1, 2), new ReturnOp(3)))),
        ("a function gives a Func", "stopped: Made gives a Func", Of(
            [new() { Name = "Func<int>", Shape = new FuncShape([], Int) }],
            Routine("Main", [], None, [None, First, Int],
                new CallOp(1, 1, []), new CallFuncOp(2, 1, []), new ReturnOp(0)),
            Routine("Made", [], First, [First],
                new NewFuncOp(0, 2, []), new ReturnOp(0)),
            Routine("lambda", [], Int, [Int],
                new IntOp(0, 5), new ReturnOp(0)))),
        ("a function gives what may be a Func", "stopped: Made gives a Func", Of(
            [new() { Name = "Func<int>", Shape = new FuncShape([], Int) }, new() { Name = "Func<int>?", Shape = new MaybeShape(First) }],
            Routine("Main", [], None, [None, Second, First, Int],
                new CallOp(1, 1, []), new LoadCaseOp(2, 1, 1), new CallFuncOp(3, 2, []), new ReturnOp(0)),
            Routine("Made", [], Second, [First, Second],
                new NewFuncOp(0, 2, []), new NewCaseOp(1, 1, 0), new ReturnOp(1)),
            Routine("lambda", [], Int, [Int],
                new IntOp(0, 5), new ReturnOp(0)))),
    ];

    public static int Write(string folder)
    {
        for (var i = 0; i < All.Length; i++)
        {
            var name = Path.Combine(folder, $"wrong-{i + 1:00}");
            File.WriteAllBytes(name + ".module", BytesOf(All[i].Module));
            File.WriteAllText(name + ".expected", All[i].Said + "\n");
            File.WriteAllText(name + ".title", All[i].Title);
        }
        return 0;
    }

    // Main is the first function.
    static Module Of(TypeInfo[] types, params Routine[] functions) => new()
    {
        Files = [],
        Types = [.. Enum.GetValues<Plain>().Select(plain => new TypeInfo { Name = $"{plain}", Shape = plain }), .. types],
        Statics = [],
        StaticOrder = [],
        Functions = [.. functions],
        Homes = [.. functions.Select(_ => (Home?)null)],
        Externals = [],
        Games = [],
        Main = 0,
    };

    // The parameters are the first registers.
    static Routine Routine(string name, TypeId[] parameters, TypeId result, TypeId[] others, params Instruction[] instructions) => new()
    {
        Name = name,
        Registers = [.. parameters.Concat(others).Select(type => new Local("", type))],
        ParameterCount = parameters.Length,
        Result = result,
        Instructions = [.. instructions],
        Places = [.. instructions.Select(_ => new Span(0, 0))],
    };

    static byte[] BytesOf(Module module)
    {
        static Numbers Every(int count) => [.. Enumerable.Range(0, count)];
        return [.. Packer.Pack(new Patch
        {
            Module = module,
            Files = Every(module.Files.Count),
            Types = Every(module.Types.Count),
            Statics = Every(module.Statics.Count),
            Functions = Every(module.Functions.Count),
            Homes = Every(module.Homes.Count),
            Externals = Every(module.Externals.Count),
        })];
    }
}
