using System.Text;

namespace LubGen;

// Every name in C comes from the one in the declarations by a rule: Gfx.BeginPass is lub_gfx_begin_pass, GfxPixelFormat.Rgba8 is
// LUB_GFX_PIXEL_FORMAT_RGBA8, DrawOptions is LubDrawOptions. The name for a program is Lub_Gfx_BeginPass (tcs.h).
static class Names
{
    // A word starts at a capital behind a small letter or a digit, and at the last capital of a row: XCount is x_count, IOStatus is io_status.
    public static string Snake(string name)
    {
        var text = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && (!char.IsUpper(name[i - 1]) || i + 1 < name.Length && char.IsLower(name[i + 1])))
                text.Append('_');
            text.Append(char.ToLowerInvariant(name[i]));
        }
        return text.ToString();
    }

    static readonly HashSet<string> Keywords = ["float", "double", "int", "long", "bool", "default", "register", "operator", "new", "this", "class", "template"];

    // A member or a parameter in C. One that would be a word of C or C++ gets a _ behind it.
    public static string Member(string name) => Snake(name) is var snake && Keywords.Contains(snake) ? snake + "_" : snake;

    public static string Function(ApiFunction function) => $"{Snake(function.Space)}_{Snake(function.Owner)}_{Snake(function.Name)}";
    public static string External(ApiFunction function) => $"{function.Space}_{function.Owner}_{function.Name}";
    public static string Type(ApiType type) => "Lub" + type.Name;
    public static string Number(ApiType type, string name) => $"LUB_{Snake(type.Name).ToUpperInvariant()}_{Snake(name).ToUpperInvariant()}";
}

// The parameters that a function has in C, which is what the header, the glue and .NET agree on.
enum Way
{
    Value, // as it is
    Text, // LubStr
    Pointer, // const T *, never NULL
    Maybe, // const T *, NULL for null
    List, // const T *, int32_t count
    Generic, // const void *, int32_t count, int32_t size of one
    Func, // the function, void *user
}

static class Shape
{
    public static Way Of(Use use) => use switch
    {
        ListUse { Of: GenericUse } => Way.Generic,
        ListUse => Way.List,
        StringUse => Way.Text,
        FuncUse or MaybeUse { Of: FuncUse } => Way.Func,
        MaybeUse => Way.Maybe,
        _ when Api.IsPlain(use) => Way.Value,
        NamedUse => Way.Pointer,
        _ => throw new Mistake("this type can not be a parameter"),
    };

    public static FuncUse Func(Use use) => use as FuncUse ?? (FuncUse)((MaybeUse)use).Of;

    // What a function gives: one place for each, and whether it can be nothing.
    public static (IReadOnlyList<ApiMember> Outs, bool CanBeNone) Results(ApiFunction function) => function.Result switch
    {
        null => ([], false),
        TupleUse x => (x.Elements, false),
        MaybeUse x => ([new ApiMember("out", x.Of)], true),
        { } x => ([new ApiMember("out", x)], false),
    };
}

// Lines of source text with their indent.
sealed class Text(int step)
{
    readonly StringBuilder text = new();
    int depth;

    public void Line(string line = "") => text.Append(' ', line == "" ? 0 : depth * step).Append(line).Append('\n');

    public void Block(string head, Action inside, string close = "}")
    {
        Line(head == "" ? "{" : head + " {");
        depth++;
        inside();
        depth--;
        Line(close);
    }

    public override string ToString() => text.ToString();
}
