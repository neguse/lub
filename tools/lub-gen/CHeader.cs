namespace LubGen;

// include/lub/lub_api.h
static class CHeader
{
    const string Prologue = """
        // clang-format off
        // The C API of lub.
        // Written by tools/lub-gen from the declarations of the engine; scripts/gen-api.sh writes it again.
        // What each function and each value means stands there: cs-lib/Lub.ref.cs.
        //
        // How a declaration becomes C:
        //   - Every function takes the context first and gives a LubStatus. A result goes to the pointers behind the arguments, one for each part of a tuple.
        //     After LUB_ERROR lub_last_error says why. LUB_NONE is the null of a T?, and nothing was written.
        //   - A record struct of numbers is a struct and goes by value. Every other record struct, class and union goes by pointer.
        //   - T? is a pointer that can be NULL; in a struct, has_x says whether x counts.
        //   - List<T> is a pointer and a count, and string is a LubStr.
        //   - A union says in `which` the member of `of` that counts.
        //   - Func is a function and a pointer that it gets back as its first argument. It is called only before the function returns.
        //   - What the game hands over is read only during the call. What it gets is good until the end of the frame.
        // One thread uses a context.
        #pragma once
        #include <stdbool.h>
        #include <stddef.h>
        #include <stdint.h>

        #ifdef __cplusplus
        extern "C" {
        #endif

        // Export of the shared library (lub_shared).
        // LUB_BUILD_SHARED is defined only when building the dll on Windows.
        #ifndef LUB_API
        #if defined(_WIN32) && defined(LUB_BUILD_SHARED)
        #define LUB_API __declspec(dllexport)
        #else
        #define LUB_API
        #endif
        #endif

        typedef struct LubContext LubContext;

        typedef enum LubStatus { LUB_OK = 0, LUB_ERROR = 1, LUB_NONE = 2 } LubStatus;

        // UTF-8, without a NUL.
        typedef struct LubStr {
          const char *ptr;
          int32_t len;
        } LubStr;

        // Why the last call gave LUB_ERROR. Good until the next call.
        LUB_API const char *lub_last_error(LubContext *ctx);

        """;

    const string Epilogue = """

        #ifdef __cplusplus
        }
        #endif

        """;

    public static string Write(Api api)
    {
        var text = new Text(2);
        foreach (var type in api.Types) Type(text, type);
        var owner = "";
        foreach (var function in api.Functions)
        {
            if (owner != function.Owner) text.Line($"\n// ---- {owner = function.Owner}\n");
            text.Line($"LUB_API LubStatus {Names.Function(function)}({string.Join(", ", Parameters(function))});");
        }
        return Prologue + text + Epilogue;
    }

    static IEnumerable<string> Parameters(ApiFunction function)
    {
        yield return "LubContext *ctx";
        if (function.Self is { } self) yield return $"{Of(new NamedUse(self))} {Names.Member(self.Name)}";
        foreach (var parameter in function.Parameters)
        {
            var name = Names.Member(parameter.Name);
            switch (Shape.Of(parameter.Type))
            {
                case Way.Value or Way.Text: yield return $"{Of(parameter.Type)} {name}"; break;
                case Way.Pointer: yield return $"const {Of(parameter.Type)} *{name}"; break;
                case Way.Maybe: yield return $"const {Of(((MaybeUse)parameter.Type).Of)} *{name}"; break;
                case Way.List: yield return $"const {Of(((ListUse)parameter.Type).Of)} *{name}, int32_t {name}_count"; break;
                case Way.Generic: yield return $"const void *{name}, int32_t {name}_count, int32_t {name}_size"; break;
                case Way.Func: yield return $"{Callback(Shape.Func(parameter.Type), name)}, void *{name}_user"; break;
            }
        }
        foreach (var result in Shape.Results(function).Outs)
        {
            var name = result.Name == "out" ? "out" : "out_" + Names.Member(result.Name);
            yield return result.Type is ListUse list ? $"const {Of(list.Of)} **{name}, int32_t *{name}_count" : $"{Of(result.Type)} *{name}";
        }
    }

    static string Callback(FuncUse func, string name) =>
        $"{Of(func.Result)} (*{name})({string.Join(", ", func.Parameters.Select(one => Shape.Of(one) == Way.Value ? Of(one) : $"const {Of(one)} *").Prepend("void *user"))})";

    public static string Of(Use use) => use switch
    {
        NumberUse x => x.Name switch { "byte" => "uint8_t", "int" => "int32_t", "long" => "int64_t", _ => x.Name },
        StringUse => "LubStr",
        NamedUse x => Names.Type(x.Type),
        _ => throw new Mistake("this type can not stand here"),
    };

    static void Type(Text text, ApiType type)
    {
        var name = Names.Type(type);
        text.Line();
        switch (type.Kind)
        {
            case Kind.Enum:
                text.Block($"typedef enum {name}", () =>
                {
                    foreach (var (member, number) in type.Numbers) text.Line($"{Names.Number(type, member)} = {number},");
                }, $"}} {name};");
                break;
            case Kind.Union:
                text.Block($"typedef struct {name}", () =>
                {
                    text.Block("enum", () =>
                    {
                        foreach (var (member, i) in type.Members.Select((one, i) => (one, i))) text.Line($"{Names.Number(type, member.Name)} = {i},");
                    }, "} which;");
                    text.Block("union", () =>
                    {
                        foreach (var member in type.Members)
                            text.Line(member.Type is ListUse list
                                ? $"struct {{ const {Of(list.Of)} *items; int32_t count; }} {Names.Member(member.Name)};"
                                : $"{Of(member.Type)} {Names.Member(member.Name)};");
                    }, "} of;");
                }, $"}} {name};");
                break;
            default:
                text.Block($"typedef struct {name}", () =>
                {
                    if (type.Members.Count == 0) text.Line("uint8_t unused;");
                    foreach (var member in type.Members) Member(text, member);
                }, $"}} {name};");
                break;
        }
    }

    static void Member(Text text, ApiMember member)
    {
        var name = Names.Member(member.Name);
        switch (member.Type)
        {
            case ListUse x: text.Line($"const {Of(x.Of)} *{name}; int32_t {name}_count;"); break;
            case MaybeUse x: text.Line($"bool has_{name}; {Of(x.Of)} {name};"); break;
            default: text.Line($"{Of(member.Type)} {name};"); break;
        }
    }
}
