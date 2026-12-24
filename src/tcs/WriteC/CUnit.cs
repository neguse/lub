using Code;
using Common;
using Shapes;

namespace WriteC;

// What the functions of one C file share: what they are called, and the tables that they add to.
class CUnit
{
    public required Module Module;
    public required CTypes Types;
    public required Calls Calls;
    // For each constant string its number.
    Dictionary<string, int> strings = [];
    public List<string> StringLines = [];
    // For each statement that can stop its number in the table of places, by the function that it stands in.
    Dictionary<StopKey, int> stops = [];
    List<string> stopLines = [];
    // For each function that is made into a Func, how many values it keeps.
    Dictionary<int, int> kept = [];
    HashSet<int> makers = [];
    // The function types of which C is handed one.
    HashSet<TypeId> askedByC = [];
    // The interface methods that are called.
    public HashSet<MethodKey> Methods = [];
    public HashSet<int> Externals = [];

    public static CUnit Of(Module module)
    {
        var unit = new CUnit { Module = module, Types = new CTypes { Infos = module.Types }, Calls = Calls.Of(module) };
        foreach (var function in module.Functions)
            foreach (var instruction in function.Instructions)
                if (instruction is NewFuncOp made) unit.kept[made.Function] = made.Keeps.Count;
        foreach (var type in module.Types)
            if (type.Shape is ClassShape form) unit.makers.Add(form.Maker);
        foreach (var external in module.Externals)
            foreach (var type in external.Parameters)
                if (unit.IsFunc(type)) unit.askedByC.Add(unit.Types.ShapeOf(type) is MaybeShape maybe ? maybe.Of : type);
        return unit;
    }

    public Routine FunctionOf(int number) => Module.Functions[number];
    public External ExternalOf(int number) => Module.Externals[number];
    public Static StaticOf(int number) => Module.Statics[number];

    public bool IsMaker(int function) => makers.Contains(function);
    public bool IsLambda(int function) => kept.ContainsKey(function);
    public int KeptBy(int function) => kept.GetOrNull(function) ?? 0;
    public bool IsAskedByC(TypeId type) => askedByC.Contains(type);

    // Func<...> or Func<...>?
    public bool IsFunc(TypeId type) => Types.ShapeOf(type) switch
    {
        FuncShape => true,
        MaybeShape x => IsFunc(x.Of),
        _ => false,
    };

    // What a function of the program takes first is the heap, then, for a lambda, the Func, then the place for a large result, and then its
    // parameters, a large one by its place. Nobody changes it there: a register of the caller stands still during the call.

    // The number and, for whoever reads the C, the name.
    public string NameOf(int function)
    {
        var name = FunctionOf(function).Name.Chars().Select(one => "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Contains(one) ? one : "_").Join("");
        return $"f{function}_{name}";
    }

    public string HeadOf(int number)
    {
        var function = FunctionOf(number);
        List<string> parameters = ["TcsHeap *h"];
        if (IsLambda(number)) parameters.Add("TcsFunc *func");
        if (Types.IsLarge(function.Result)) parameters.Add($"{Types.Name(function.Result)} *to");
        for (var i = KeptBy(number); i < function.ParameterCount; i++)
        {
            var type = function.Registers[i].Type;
            parameters.Add($"{Types.Handed(type)}{(Types.IsLarge(type) ? "a" : "r")}{i}");
        }
        return $"static {Types.Result(function.Result)} {NameOf(number)}({parameters.Join(", ")})";
    }

    public string StringOf(string text)
    {
        if (strings.GetOrNull(text) is { } known) return $"TCS_CONSTANT_STRING(t{known})";
        var number = strings.Count;
        strings[text] = number;
        var bytes = text.Utf8();
        var head = $"static const struct {{ TcsBlock block; int32_t count; char bytes[{bytes.Count + 1}]; }} t{number} = {{TCS_CONSTANT_BLOCK, {bytes.Count},";
        if (bytes.Count <= CText.MostInQuotes) StringLines.Add($"{head} {CText.Quoted(text)}}};");
        else
        {
            StringLines.Add($"{head} {{");
            foreach (var line in CText.EachByte(bytes)) StringLines.Add(line);
            StringLines.Add("}};");
        }
        return $"TCS_CONSTANT_STRING(t{number})";
    }

    public int StopAt(int function, Span at)
    {
        var key = new StopKey(function, at);
        if (stops.GetOrNull(key) is { } known) return known;
        var number = stops.Count;
        stops[key] = number;
        stopLines.Add($"  {{{CText.Quoted(FunctionOf(function).Name)}, {{{PlaceOf(Module.Homes[function], at)}}}}}");
        return number;
    }

    // A TcsPlace: the file, the first byte and the one behind the last, the line and the column. A line 0 is no place at all.
    string PlaceOf(Home? home, Span at)
    {
        if (home is not { } from) return "\"\", 0, 0, 0, 0";
        var file = Module.Files[from.File];
        var start = from.Start + at.Start;
        var line = Lines.At(file.LineStarts, start);
        return $"{CText.Quoted(file.Path)}, {start}, {from.Start + at.End}, {line + 1}, {start - file.LineStarts[line] + 1}";
    }

    public List<string> Stops()
    {
        if (stopLines.Count == 0) return [];
        return [$"static const TcsCaller places[] = {{\n{stopLines.Join(",\n")}}};"];
    }
}

record struct StopKey(int Function, Span At);
record struct MethodKey(TypeId Interface, int Method);
