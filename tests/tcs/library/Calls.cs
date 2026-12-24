using System.Linq;

namespace LibraryTest;

// Writes the C that library_test.c needs: the types, and for each function a call through pointers. A function that is missing or has another
// signature than its declaration does not compile.
static class Calls
{
    sealed record InC(string Type, string Kind, int Of, bool IsList = false, bool IsStruct = false);

    // The first eight are those of Plain. A type refers to another one by its place here.
    static readonly (string Name, InC C)[] Types =
    [
        ("none", new("char", "TCS_NONE", -1)),
        ("bool", new("bool", "TCS_BOOL", -1)),
        ("byte", new("uint8_t", "TCS_BYTE", -1)),
        ("int", new("int32_t", "TCS_INT", -1)),
        ("long", new("int64_t", "TCS_LONG", -1)),
        ("float", new("float", "TCS_FLOAT", -1)),
        ("double", new("double", "TCS_DOUBLE", -1)),
        ("string", new("TcsString *", "TCS_STRING", -1)),
        ("string?", new("TcsString *", "TCS_MAYBE", 7)),
        ("List<string>", new("TcsList *", "TCS_LIST", 7, IsList: true)),
        ("List<byte>", new("TcsList *", "TCS_LIST", 2, IsList: true)),
        ("int?", new("MaybeInt", "TCS_MAYBE", 3, IsStruct: true)),
        ("long?", new("MaybeLong", "TCS_MAYBE", 4, IsStruct: true)),
        ("float?", new("MaybeFloat", "TCS_MAYBE", 5, IsStruct: true)),
        ("double?", new("MaybeDouble", "TCS_MAYBE", 6, IsStruct: true)),
        ("(string Before, string After)", new("Halves", "TCS_VALUE", -1, IsStruct: true)),
        ("(string Before, string After)?", new("MaybeHalves", "TCS_MAYBE", 15, IsStruct: true)),
        ("T", new("void *", "TCS_CLASS", -1)),
    ];

    static int Number(string type) => System.Array.FindIndex(Types, one => one.Name == type) is >= 0 and var at ? at : throw new System.Exception($"no C type for {type}");

    public static string Write(Declared[] functions)
    {
        var text = new System.Text.StringBuilder();
        void Line(string line) => _ = text.Append(line).Append('\n');
        Line("// Written by tests/tcs/library.");
        Line("#include \"library_test.h\"");
        foreach (var (name, value) in new[] { ("Int", "int32_t"), ("Long", "int64_t"), ("Float", "float"), ("Double", "double") })
            Line($"typedef struct {{ int32_t has; {value} value; }} Maybe{name};");
        Line("typedef struct { TcsString *before, *after; } Halves;");
        Line("typedef struct { int32_t has; Halves value; } MaybeHalves;");
        Line("static const TcsMember halves[] = {");
        Line("  {\"Before\", &types[TCS_STRING], offsetof(Halves, before), 0, false}, {\"After\", &types[TCS_STRING], offsetof(Halves, after), 0, false}};");
        foreach (var (i, (name, c)) in Types.Index())
            if (c.Kind == "TCS_MAYBE")
                Line($"static const TcsMember value_{i}[] = {{{{\"\", &types[{c.Of}], {(c.IsStruct ? $"offsetof({c.Type}, value)" : "0")}, 0, false}}}};");
        Line("const TcsType types[] = {");
        foreach (var (i, (name, c)) in Types.Index())
        {
            var members = c.Kind == "TCS_MAYBE" ? $"value_{i}, 1" : c.Kind == "TCS_VALUE" ? "halves, 2" : "NULL, 0";
            var pointers = c.Type.Contains('*') || c.Type.EndsWith("Halves") ? "true" : "false";
            Line($"  {{\"{name}\", {c.Kind}, sizeof({c.Type}), _Alignof({c.Type}), 0, {pointers}, {(c.Of < 0 ? "NULL" : $"&types[{c.Of}]")}, {members}}},");
        }
        Line("};");
        Line($"const int32_t type_count = {Types.Length};");
        foreach (var (i, f) in functions.Index())
        {
            var result = f.Result == "void" ? new InC("void", "", -1) : Types[Number(f.Result)].C;
            var parameters = f.Parameters.Select(p => Types[Number(p)].C.Type).ToArray();
            string[] before = ["TcsHeap *", .. result.IsList ? ["const TcsType *"] : result.IsStruct ? ["void *"] : System.Array.Empty<string>()];
            var returned = result.IsStruct ? "void" : result.Type;
            Line($"static {returned} (*const function_{i})({string.Join(", ", before.Concat(parameters))}) = {f.CName};");
            Line($"static void call_{i}(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *signature) {{");
            string[] passed = ["heap", .. result.IsList ? ["signature->result"] : result.IsStruct ? ["into"] : System.Array.Empty<string>(),
                .. parameters.Select((type, at) => $"*({type} *)arguments[{at}]")];
            var call = $"function_{i}({string.Join(", ", passed)})";
            Line($"  (void)into; (void)signature; {(returned == "void" ? "" : $"*({returned} *)into = ")}{call};");
            Line("}");
            Line($"static const TcsType *const parameters_{i}[] = {{{string.Join(", ", f.Parameters.Select(p => $"&types[{Number(p)}]").DefaultIfEmpty("NULL"))}}};");
        }
        Line("const Call calls[] = {");
        foreach (var (i, f) in functions.Index())
            Line($"  {{\"{f.CName}\", call_{i}, {{&types[{(f.Result == "void" ? 0 : Number(f.Result))}], parameters_{i}, {f.Parameters.Length}}}}},");
        Line("};");
        Line($"const int32_t call_count = {functions.Length};");
        return text.ToString();
    }
}
