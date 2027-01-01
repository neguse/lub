using System.Text;
using Code;
using Common;
using Pack;
using Shapes;
using Numbers = TinySystem.List<int>;

namespace VmTests;

// Modules that tcs does not write, for damage.c. Each asks for something that the VM must not do, and stands here with what the VM says to it.
// Some come one after another: then each is a Patch to the last one that the VM took.
static class Wrong
{
    static readonly TypeId None = new((int)Plain.None), Bool = new((int)Plain.Bool), Int = new((int)Plain.Int), Long = new((int)Plain.Long), Float = new((int)Plain.Float);
    static readonly TypeId Text = new((int)Plain.String);
    // The types of the module, which stand behind the plain ones.
    static readonly TypeId First = new((int)Plain.String + 1), Second = new((int)Plain.String + 2), Third = new((int)Plain.String + 3), Fourth = new((int)Plain.String + 4);

    // What stays the same from one module to the next is the same object.
    static readonly TypeInfo[] Plains = [.. Enum.GetValues<Plain>().Select(plain => new TypeInfo { Name = $"{plain}", Shape = plain })];
    static readonly TypeInfo Gone = new() { Name = "", Shape = Plain.None };
    static readonly Routine Idle = Routine("Main", [], None, [None], new ReturnOp(0));
    // Two of them have more methods than there may be.
    static readonly TypeInfo Many = new() { Name = "IMany", Shape = new InterfaceShape([.. Enumerable.Repeat(new FuncShape([], None), 40000)]) };

    static readonly (string Title, (string Said, Module Module)[] Steps)[] All =
    [
        ("a maker gives its object away, and a required field has no value yet", [("stopped: new(Hero) reads register 0 before it is set", Of(
            [new() { Name = "Hero", Shape = new ClassShape([new("Name", Text, true), new("Hp", Int, false)], 1, []) }],
            Routine("Main", [], None, [None, First, Text],
                new NewObjectOp(1), new StringOp(2, "Ann"), new StoreFieldOp(1, 0, 2), new ReturnOp(0)),
            Routine("new(Hero)", [First], None, [Int, Bool, None],
                new IntOp(1, 3), new StoreFieldOp(0, 1, 1), new CallOp(2, 2, [0]), new ReturnOp(3)),
            Routine("IsAnn", [First], Bool, [Text, Text, Bool],
                new LoadFieldOp(1, 0, 0), new StringOp(2, "Ann"), new EqualOp(3, 1, 2), new ReturnOp(3))))]),
        ("a function gives a Func", [("stopped: Made gives a Func", Of(
            [new() { Name = "Func<int>", Shape = new FuncShape([], Int) }],
            Routine("Main", [], None, [None, First, Int],
                new CallOp(1, 1, []), new CallFuncOp(2, 1, []), new ReturnOp(0)),
            Routine("Made", [], First, [First],
                new NewFuncOp(0, 2, []), new ReturnOp(0)),
            Routine("lambda", [], Int, [Int],
                new IntOp(0, 5), new ReturnOp(0))))]),
        ("a function gives what may be a Func", [("stopped: Made gives a Func", Of(
            [new() { Name = "Func<int>", Shape = new FuncShape([], Int) }, new() { Name = "Func<int>?", Shape = new MaybeShape(First) }],
            Routine("Main", [], None, [None, Second, First, Int],
                new CallOp(1, 1, []), new LoadCaseOp(2, 1, 1), new CallFuncOp(3, 2, []), new ReturnOp(0)),
            Routine("Made", [], Second, [First, Second],
                new NewFuncOp(0, 2, []), new NewCaseOp(1, 1, 0), new ReturnOp(1)),
            Routine("lambda", [], Int, [Int],
                new IntOp(0, 5), new ReturnOp(0))))]),
        ("a string of more pieces than there is room for", [("stopped: Main makes a string of too many pieces", Of(
            [],
            Routine("Main", [], None, [None, Text, Text],
                new StringOp(1, "Ann"), new NewStringOp(2, [.. Enumerable.Repeat(1, (1 << 21) + 1)]), new ReturnOp(0))))]),
        // Together the arguments take 4 GB and one Block.
        ("a call that hands over more than 32 bits can count", [("stopped: Main hands over too much in one call", Of(
            [
                new() { Name = "Row", Shape = new ValueShape([.. Enumerable.Repeat(new Part("", Long, null), 1024)]) },
                new() { Name = "Block", Shape = new ValueShape([.. Enumerable.Repeat(new Part("", First, null), 1024)]) },
                new() { Name = "ITaker", Shape = new InterfaceShape([new([.. Enumerable.Repeat(Second, 513)], None)]) },
                new() { Name = "Taker", Shape = new ClassShape([], 1, [new(Third, [2])]) },
            ],
            Routine("Main", [], None, [None, Long, First, Second, Fourth, Third],
                new LongOp(1, 5), new NewValueOp(2, [.. Enumerable.Repeat(1, 1024)]), new NewValueOp(3, [.. Enumerable.Repeat(2, 1024)]),
                new NewObjectOp(4), new AsInterfaceOp(5, 4), new CallInterfaceOp(0, 5, 0, [.. Enumerable.Repeat(3, 513)]), new ReturnOp(0)),
            Routine("new(Taker)", [Fourth], None, [None],
                new ReturnOp(1)),
            Routine("Take", [Fourth, .. Enumerable.Repeat(Second, 513)], None, [None],
                new ReturnOp(514))))]),
        ("a call that hands over more to C than there is room for", [("stopped: Main hands over too much in one call", Of(
            [],
            [new() { Name = "Game_Take", IsRuntime = false, Parameters = [.. Enumerable.Repeat(Int, (1 << 21) + 1)], Result = None }],
            Routine("Main", [], None, [None, Int],
                new IntOp(1, 3), new CallExternalOp(0, 0, [.. Enumerable.Repeat(1, (1 << 21) + 1)]), new ReturnOp(0))))]),
        ("a C function gives a Func, or what may be one",
        [
            ("refused: Game_Take gives a Func", Of([new() { Name = "Func<int>", Shape = new FuncShape([], Int) }],
                [new() { Name = "Game_Take", IsRuntime = false, Parameters = [], Result = First }], Idle)),
            ("refused: Game_Take gives a Func", Of([new() { Name = "Func<int>", Shape = new FuncShape([], Int) }, new() { Name = "Func<int>?", Shape = new MaybeShape(First) }],
                [new() { Name = "Game_Take", IsRuntime = false, Parameters = [], Result = Second }], Idle)),
        ]),
        ("a C function has a type that an earlier patch took away",
        [
            ("it runs", Of([new() { Name = "IThing", Shape = new InterfaceShape([]) }], Idle)),
            ("it runs", Of([Gone], Idle)),
            ("refused: type 8 is gone, and something still has it", Of([Gone], [Runtime("TinyInside_Primitives_HashObject", [First], Int)], Idle)),
        ]),
        ("patches that are refused leave room for one that is not",
        [
            ("it runs", Of([], Idle)),
            ("refused: there is no function Nowhere in C", Of([Many], [Runtime("Nowhere", [], None)], Idle)),
            ("refused: there is no function Nowhere in C", Of([Many], [Runtime("Nowhere", [], None)], Idle)),
            ("it runs", Of([Many], Idle)),
        ]),
        // The bits of 1.5f are the Level, so the last word of the floats is that number.
        ("the memory of a list goes behind floats, and nowhere else",
        [
            ("it runs", Memory(First, Third, new ValueShape([new("Size", Float, null), new("IsRed", Bool, null), new("Level", Int, null)]),
                new FloatOp(4, 2.5f), new IntOp(5, 1), new IntOp(6, 0x3FC00000), new NewValueOp(3, [4, 5, 6]), new NewListOp(1, [4]), new NewListOp(2, [3, 3]),
                new AddMemoryOp(1, 2),
                new LoadCountOp(7, 1), new IntOp(6, 7), new CompareOp(5, Relation.Equal, NumberKind.Int, 6, 7), new JumpIfOp(5, false, 16),
                new IntOp(6, 6), new LoadItemOp(8, 1, 6), new FloatOp(4, 1.5f), new CompareOp(5, Relation.Equal, NumberKind.Float, 4, 8), new JumpIfOp(5, true, 18),
                new StringOp(9, "other floats"), new StopOp(9),
                new ReturnOp(0))),
            ("stopped: Main has a List<Item> where a list of floats has to be", Memory(Third, Third, new ValueShape([new("Size", Float, null)]),
                new NewListOp(1, []), new NewListOp(2, []), new AddMemoryOp(1, 2), new ReturnOp(0))),
            ("stopped: Main has a List<Item> where a list of whole words has to be", Memory(First, Third, new ValueShape([new("Size", Float, null), new("Name", Text, null)]),
                new NewListOp(1, []), new NewListOp(2, []), new AddMemoryOp(1, 2), new ReturnOp(0))),
            ("stopped: Main has a List<Item> where a list of whole words has to be", Memory(First, Third, new ValueShape([new("Size", Long, null)]),
                new NewListOp(1, []), new NewListOp(2, []), new AddMemoryOp(1, 2), new ReturnOp(0))),
            ("stopped: Main has a List<Item> where a list of whole words has to be", Memory(First, Third, new ValueShape([new("IsRed", Bool, null), new("IsOpen", Bool, null)]),
                new NewListOp(1, []), new NewListOp(2, []), new AddMemoryOp(1, 2), new ReturnOp(0))),
        ]),
        ("a statement stands behind the last byte that a number can count", [("stopped: far away", FarAway(Of(
            [],
            Routine("Main", [], None, [None, Text],
                new StringOp(1, "far away"), new StopOp(1)))))]),
    ];

    public static int Write(string folder)
    {
        for (var i = 0; i < All.Length; i++)
        {
            var name = Path.Combine(folder, $"wrong-{i + 1:00}");
            using var file = File.Create(name + ".patches");
            Module? taken = null;
            foreach (var (said, module) in All[i].Steps)
            {
                var bytes = BytesOf(taken, module);
                file.Write(Encoding.ASCII.GetBytes($"patch {bytes.Length}\n"));
                file.Write(bytes);
                if (!said.StartsWith("refused")) taken = module;
            }
            File.WriteAllText(name + ".expected", string.Concat(All[i].Steps.Select(step => step.Said + "\n")));
            File.WriteAllText(name + ".title", All[i].Title);
        }
        return 0;
    }

    // Main with a list in register 1, another one in register 2 and an Item in register 3.
    static Module Memory(TypeId list, TypeId from, ValueShape item, params Instruction[] instructions) => Of(
        [
            new() { Name = "List<float>", Shape = new ListShape(Float) }, new() { Name = "Item", Shape = item }, new() { Name = "List<Item>", Shape = new ListShape(Second) },
        ],
        Routine("Main", [], None, [None, list, from, Second, Float, Bool, Int, Int, Float, Text], instructions));

    static External Runtime(string name, TypeId[] parameters, TypeId result) => new() { Name = name, IsRuntime = true, Parameters = [.. parameters], Result = result };

    static Module Of(TypeInfo[] types, params Routine[] functions) => Of(types, [], functions);

    // Main is the first function.
    static Module Of(TypeInfo[] types, External[] externals, params Routine[] functions) => new()
    {
        Files = [],
        Types = [.. Plains, .. types],
        Statics = [],
        StaticOrder = [],
        Functions = [.. functions],
        Homes = [.. functions.Select(_ => (Home?)null)],
        Externals = [.. externals],
        Games = [],
        Main = 0,
    };

    static Module FarAway(Module of)
    {
        of.Files = [new Common.FileInfo { Path = "Far.cs", LineStarts = [0] }];
        of.Homes = [.. of.Functions.Select(_ => (Home?)new Home(0, int.MaxValue))];
        foreach (var function in of.Functions) function.Places = [.. function.Places.Select(_ => new Span(int.MaxValue, int.MaxValue))];
        return of;
    }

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

    static byte[] BytesOf(Module? before, Module now) =>
    [
        .. Packer.Pack(new Patch
        {
            Module = now,
            Files = Others(before?.Files, now.Files),
            Types = Others(before?.Types, now.Types),
            Statics = Others(before?.Statics, now.Statics),
            Functions = Others(before?.Functions, now.Functions),
            Homes = Others(before?.Homes, now.Homes),
            Externals = Others(before?.Externals, now.Externals),
        }),
    ];

    // The numbers of what was not there, or was another one.
    static Numbers Others<T>(TinySystem.List<T>? before, TinySystem.List<T> now) =>
        [.. Enumerable.Range(0, now.Count).Where(i => before == null || i >= before.Count || !EqualityComparer<T>.Default.Equals(before[i], now[i]))];
}
