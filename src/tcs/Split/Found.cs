using Il;
using Shapes;

namespace Split;

// What the GPU does for a function of the standard library: the number of the instruction in GLSL.std.450, or one of these.
enum Native { None, Bits, Floats, Extended }
record struct Operation(Native Native, int Number);

// The numbers of what the pass knows by its name. A name keeps its number while the program is being edited.
class Found
{
    // In a stage, a call of this reads a number of a list of the GPU, as an int
    public const int ReadNumber = -2;

    public required TypeId Four; // Lub.Vec4
    public required TypeId Floats; // the words that a stage reads
    public required TypeId Binding; // Lub.Binding: a name, and what the shader has under it
    public required TypeId Bindings;
    public required TypeId BindingValue;
    public required int TextureCase; // of Lub.BindingValue
    public required int BufferCase;
    public required TypeId? Color; // Lub.Color, only in a program that uses it
    public required int Draw; // what a draw calls in the end
    public required TypeId? Code; // Lub.GpuCode: what a stage is for the CPU, only in a program that draws
    public required int Fill; // what a list of the GPU calls in the end
    public required int Sample;
    public required int Ddx; // how much a number of a pixel grows to the next pixel, to the right and down
    public required int Ddy;
    public required HashSet<int> Items; // the functions that read an item of a list of the GPU
    public required HashSet<int> Counts; // and those that tell how many there are
    public required HashSet<int> Repeats; // Lists.Repeat, for each type of item
    public required int BitsOf; // externals
    public required int FloatOf;
    public required int Least;
    public required int Most;
    public required List<Operation> Operations; // by external
    public required HashSet<int> Asking; // externals of the engine that change nothing
    public required List<string> Names; // of everything that it was looked for in

    // null when nothing in the program draws with functions.
    public static Found? In(Program program)
    {
        var draw = FunctionOf(program, "Lub.Split.Draw") ?? -1;
        var fill = FunctionOf(program, "Lub.Split.Fill") ?? -1;
        if (draw < 0 && fill < 0) return null;
        HashSet<int> asking = [];
        List<Operation> operations = [];
        for (var i = 0; i < program.Externals.Count; i++)
        {
            var name = program.Externals[i].Name;
            if (name == "Lub_Gfx_Size") asking.Add(i);
            operations.Add(OperationOf(name));
        }
        HashSet<int> items = [];
        HashSet<int> counts = [];
        HashSet<int> repeats = [];
        for (var i = 0; i < program.Functions.Count; i++)
        {
            var name = program.Functions[i].Name;
            if (name.StartsWith("TinySystem.Lists.Repeat<")) repeats.Add(i);
            if (!name.StartsWith("Lub.GpuList<")) continue;
            if (name.EndsWith(">.At")) items.Add(i);
            if (name.EndsWith(">.Count")) counts.Add(i);
        }
        var value = TypeOf(program, "Lub.BindingValue");
        return new Found
        {
            Four = TypeOf(program, "Lub.Vec4"),
            Floats = TypeOf(program, "TinySystem.List<float>"),
            Binding = TypeOf(program, "Lub.Binding"),
            Bindings = TypeOf(program, "TinySystem.List<Lub.Binding>"),
            BindingValue = value,
            TextureCase = CaseOf(program, value, "Lub.TextureRef"),
            BufferCase = CaseOf(program, value, "Lub.BufferRef"),
            Color = TypeOrNull(program, "Lub.Color"),
            Draw = draw,
            Code = TypeOrNull(program, "Lub.GpuCode"),
            Fill = fill,
            Sample = FunctionOf(program, "Lub.Gpu.Sample") ?? -1, // only in a program that calls it
            Ddx = FunctionOf(program, "Lub.Gpu.Ddx") ?? -1,
            Ddy = FunctionOf(program, "Lub.Gpu.Ddy") ?? -1,
            Items = items,
            Counts = counts,
            Repeats = repeats,
            BitsOf = ExternalOf(program, "TinySystem_Bits_OfFloat"),
            FloatOf = ExternalOf(program, "TinySystem_Bits_ToFloat"),
            Least = ExternalOf(program, "TinySystem_Math_Min_int"),
            Most = ExternalOf(program, "TinySystem_Math_Max_int"),
            Operations = operations,
            Asking = asking,
            Names = NamesIn(program),
        };
    }

    // A name keeps its number, but nothing stands at the number while the program does not use it.
    public bool IsStillIn(Program program) => IsAll(Names, NamesIn(program));

    static List<string> NamesIn(Program program) => [.. program.Functions.Select(one => one.Name), "", .. program.Types.Select(one => one.Name), "", .. program.Externals.Select(one => one.Name)];

    static bool IsAll(List<string> ones, List<string> others)
    {
        if (ones.Count != others.Count) return false;
        for (var i = 0; i < ones.Count; i++)
            if (ones[i] != others[i]) return false;
        return true;
    }

    static int? FunctionOf(Program program, string name)
    {
        for (var i = 0; i < program.Functions.Count; i++)
            if (program.Functions[i].Name == name) return i;
        return null;
    }

    static TypeId? TypeOrNull(Program program, string name)
    {
        for (var i = 0; i < program.Types.Count; i++)
            if (program.Types[i].Name == name) return new TypeId(i);
        return null;
    }

    static TypeId TypeOf(Program program, string name) => TypeOrNull(program, name) ?? throw new Exception($"the program has no {name}");

    static int CaseOf(Program program, TypeId type, string name)
    {
        var wanted = TypeOf(program, name);
        if (program.Types[type.Number].Shape is UnionShape shape && shape.Cases.IndexOrNull(one => one.Type == wanted) is { } which) return which;
        throw new Exception($"no case is a {name}");
    }

    static int ExternalOf(Program program, string name)
    {
        for (var i = 0; i < program.Externals.Count; i++)
            if (program.Externals[i].Name == name) return i;
        throw new Exception($"the program has no {name}");
    }

    static Operation OperationOf(string name) => name switch
    {
        "TinySystem_Bits_OfFloat" => new Operation(Native.Bits, 0),
        "TinySystem_Bits_ToFloat" => new Operation(Native.Floats, 0),
        "TinySystem_Math_Round_float" => new Operation(Native.Extended, 2),
        "TinySystem_Math_Abs_float" => new Operation(Native.Extended, 4),
        "TinySystem_Math_Floor_float" => new Operation(Native.Extended, 8),
        "TinySystem_Math_Ceiling_float" => new Operation(Native.Extended, 9),
        "TinySystem_Math_Sin" => new Operation(Native.Extended, 13),
        "TinySystem_Math_Cos" => new Operation(Native.Extended, 14),
        "TinySystem_Math_Tan" => new Operation(Native.Extended, 15),
        "TinySystem_Math_Asin" => new Operation(Native.Extended, 16),
        "TinySystem_Math_Acos" => new Operation(Native.Extended, 17),
        "TinySystem_Math_Atan" => new Operation(Native.Extended, 18),
        "TinySystem_Math_Atan2" => new Operation(Native.Extended, 25),
        "TinySystem_Math_Pow" => new Operation(Native.Extended, 26),
        "TinySystem_Math_Exp" => new Operation(Native.Extended, 27),
        "TinySystem_Math_Log" => new Operation(Native.Extended, 28),
        "TinySystem_Math_Sqrt_float" => new Operation(Native.Extended, 31),
        "TinySystem_Math_Min_float" => new Operation(Native.Extended, 37),
        "TinySystem_Math_Min_int" => new Operation(Native.Extended, 39),
        "TinySystem_Math_Max_float" => new Operation(Native.Extended, 40),
        "TinySystem_Math_Max_int" => new Operation(Native.Extended, 42),
        _ => new Operation(Native.None, 0),
    };
}
