namespace LubGen;

// dotnet/Lub/Lub.g.cs: the other half of the `partial` declarations, which calls the C API in the shared library.
// It becomes part of the assembly of the game, like the declarations. LubCall.cs beside it holds what it needs.
sealed class DotNet
{
    const string Prologue = """
        // Written by tools/lub-gen; scripts/gen-api.sh writes it again.
        // The functions of the engine on .NET. A value made of numbers goes across as it is; everything else is written into a struct of
        // LubNative, which lies in memory like the one of the same name in include/lub/lub_api.h.
        #nullable enable

        """;

    // They stand behind the namespace, where C# looks before it looks at the types of the game.
    static readonly string[] Usings = ["System.Runtime.CompilerServices", "System.Runtime.InteropServices", "TinySystem"];

    readonly Text natives = new(4), externs = new(4), helpers = new(4), callbacks = new(4);
    readonly HashSet<string> known = [];
    int variable;

    public static string Write(Api api)
    {
        var writer = new DotNet();
        var owners = new Text(4);
        foreach (var space in api.Functions.GroupBy(function => function.Space))
        {
            owners.Block($"namespace {space.Key}", () =>
            {
                foreach (var name in space.Key == "Lub" ? Usings : ["Lub", .. Usings]) owners.Line($"using {name};");
                foreach (var owner in space.GroupBy(function => (function.Owner, IsValue: function.Self != null)))
                    owners.Block($"{(owner.Key.IsValue ? "unsafe partial record struct" : "static unsafe partial class")} {owner.Key.Owner}", () =>
                    {
                        foreach (var function in owner) writer.Function(owners, function);
                    });
            });
        }
        var native = new Text(4);
        native.Block("namespace Lub", () =>
        {
            foreach (var name in Usings) native.Line($"using {name};");
            native.Line("static unsafe partial class LubNative");
            native.Line("{");
            native.Line($"{writer.natives}{writer.externs}".TrimEnd());
            native.Line("}");
            native.Line("static unsafe class LubConvert");
            native.Line("{");
            native.Line($"{writer.helpers}{writer.callbacks}".TrimEnd());
            native.Line("}");
        });
        return $"{Prologue}\n{owners}\n{native}";
    }

    static readonly HashSet<string> Keywords =
        ["in", "out", "lock", "ref", "params", "base", "this", "new", "event", "object", "string", "bool", "float", "int", "long", "double", "byte", "operator", "default", "checked", "fixed", "as", "is", "else"];

    static string Field(string name) => Names.Snake(name) is var snake && Keywords.Contains(snake) ? "@" + snake : snake;

    // The type in C#, as the game writes it.
    static string Managed(Use use) => use switch
    {
        NumberUse x => x.Name,
        StringUse => "string",
        NamedUse x => x.Type.Name,
        MaybeUse x => Managed(x.Of) + "?",
        ListUse x => $"List<{Managed(x.Of)}>",
        FuncUse x => $"Func<{string.Join(", ", x.Parameters.Append(x.Result).Select(Managed))}>",
        TupleUse x => $"({string.Join(", ", x.Elements.Select(one => $"{Managed(one.Type)} {one.Name}"))})",
        GenericUse x => x.Name,
        _ => throw new Mistake("this type can not stand here"),
    };

    // The type in LubNative.
    string Native(Use use)
    {
        if (Api.IsPlain(use)) return Managed(use);
        if (use is StringUse) return "LubNative.LubStr";
        var type = ((NamedUse)use).Type;
        var name = Names.Type(type);
        if (!known.Add(name)) return "LubNative." + name;
        var body = new Text(4);
        if (type.Kind == Kind.Union)
        {
            body.Block($"internal struct {name}", () =>
            {
                body.Line("public int which;");
                body.Line("public Of of;");
                body.Line("[StructLayout(LayoutKind.Explicit)]");
                body.Block("internal struct Of", () =>
                {
                    foreach (var member in type.Members)
                        body.Line($"[FieldOffset(0)] public {(member.Type is ListUse list ? $"LubNative.LubItems<{Native(list.Of)}>" : Native(member.Type))} {Field(member.Name)};");
                });
            });
        }
        else body.Block($"internal struct {name}", () =>
        {
            foreach (var member in type.Members)
            {
                var field = Field(member.Name);
                switch (member.Type)
                {
                    case ListUse x: body.Line($"public {Native(x.Of)}* {field}; public int {field}_count;"); break;
                    case MaybeUse x: body.Line($"public bool has_{field}; public {Native(x.Of)} {field};"); break;
                    default: body.Line($"public {Native(member.Type)} {field};"); break;
                }
            }
        });
        natives.Line(body.ToString());
        return "LubNative." + name;
    }

    // ---- From the game into the C API

    void In(Text text, Use use, string from, string to, string name)
    {
        switch (use)
        {
            case MaybeUse x:
                var some = $"some{++variable}";
                text.Block($"if ({from} is {{ }} {some})", () =>
                {
                    text.Line($"{to}has_{name} = true;");
                    Item(text, x.Of, some, to + name);
                });
                break;
            case ListUse x:
                text.Line($"{to}{name} = {Items(text, x, from)};");
                text.Line($"{to}{name}_count = {from}.Count;");
                break;
            default: Item(text, use, from, to + name); break;
        }
    }

    // An expression for the pointer to the items.
    string Items(Text text, ListUse use, string from)
    {
        if (Api.IsPlain(use.Of)) return $"call.Pin({from})";
        var (all, i) = ($"all{++variable}", $"i{variable}");
        text.Line($"var {all} = call.Room<{Native(use.Of)}>({from}.Count);");
        text.Block($"for (var {i} = 0; {i} < {from}.Count; {i}++)", () => Item(text, use.Of, $"{from}[{i}]", $"{all}[{i}]"));
        return all;
    }

    void Item(Text text, Use use, string from, string to)
    {
        if (Api.IsPlain(use)) text.Line($"{to} = {from};");
        else if (use is StringUse) text.Line($"{to} = call.Text({from});");
        else text.Line($"{InOf(((NamedUse)use).Type)}(call, {from}, out {to});");
    }

    string InOf(ApiType type)
    {
        var name = "In_" + type.Name;
        if (!known.Add(name)) return "LubConvert." + name;
        var body = new Text(4);
        body.Block($"internal static void {name}(LubCall call, {type.Name} from, out {Native(new NamedUse(type))} to)", () =>
        {
            body.Line("to = default;");
            if (type.Kind != Kind.Union)
            {
                foreach (var member in type.Members) In(body, member.Type, "from." + member.Name, "to.", Field(member.Name));
                return;
            }
            body.Block("switch (from)", () =>
            {
                foreach (var (member, i) in type.Members.Select((one, i) => (one, i)))
                    body.Block($"case {Managed(member.Type)} x:", () =>
                    {
                        body.Line($"to.which = {i};");
                        if (member.Type is ListUse list)
                        {
                            body.Line($"to.of.{Field(member.Name)}.items = {Items(body, list, "x")};");
                            body.Line($"to.of.{Field(member.Name)}.count = x.Count;");
                        }
                        else Item(body, member.Type, "x", "to.of." + Field(member.Name));
                        body.Line("break;");
                    });
            });
        });
        helpers.Line(body.ToString());
        return "LubConvert." + name;
    }

    // ---- From the C API into the game

    string Out(Use use, string from, string name) => use switch
    {
        MaybeUse x => $"{from}has_{name} ? {OutItem(x.Of, from + name)} : null",
        ListUse x => OutList(x, from + name, $"{from}{name}_count"),
        _ => OutItem(use, from + name),
    };

    string OutList(ListUse use, string from, string count) => Api.IsPlain(use.Of)
        ? $"LubCall.List({from}, {count})"
        : use.Of is StringUse ? $"LubCall.List({from}, {count}, &LubCall.String)" : $"LubCall.List({from}, {count}, &{OutOf(((NamedUse)use.Of).Type)})";

    string OutItem(Use use, string from) => Api.IsPlain(use) ? from
        : use is StringUse ? $"LubCall.String({from})"
        : $"{OutOf(((NamedUse)use).Type)}({from})";

    string OutOf(ApiType type)
    {
        var name = "Out_" + type.Name;
        if (!known.Add(name)) return "LubConvert." + name;
        var body = new Text(4);
        var head = $"internal static {type.Name} {name}({Native(new NamedUse(type))} from)";
        switch (type.Kind)
        {
            case Kind.Union:
                body.Block($"{head} => from.which switch", () =>
                {
                    foreach (var (member, i) in type.Members.Select((one, i) => (one, i)))
                        body.Line($"{i} => {(member.Type is ListUse list ? OutList(list, $"from.of.{Field(member.Name)}.items", $"from.of.{Field(member.Name)}.count") : OutItem(member.Type, "from.of." + Field(member.Name)))},");
                    body.Line($"_ => throw new Exception($\"{type.Name}: no case {{from.which}}\"),");
                }, "};");
                break;
            case Kind.Value:
                body.Line($"{head} => new({string.Join(", ", type.Members.Select(member => Out(member.Type, "from.", Field(member.Name))))});");
                break;
            default:
                body.Block($"{head} => new()", () =>
                {
                    foreach (var member in type.Members) body.Line($"{member.Name} = {Out(member.Type, "from.", Field(member.Name))},");
                }, "};");
                break;
        }
        helpers.Line(body.ToString());
        return "LubConvert." + name;
    }

    // ---- The functions

    void Function(Text text, ApiFunction function)
    {
        var parameters = string.Join(", ", function.Parameters.Select(one => $"{Managed(one.Type)} {one.Name}"));
        var isStatic = function.Self == null;
        var generic = function.TypeParameter is { } t ? $"<{t}>" : "";
        var types = new List<string> { "void* ctx" };
        text.Block($"public {(isStatic ? "static " : "")}partial {(function.Result is { } r ? Managed(r) : "void")} {function.Name}{generic}({parameters}){(generic == "" ? "" : $" where {function.TypeParameter} : struct")}", () =>
        {
            text.Line("using var call = LubCall.Begin();");
            var arguments = new List<string> { "call.Context" };
            if (function.Self is { } self)
            {
                types.Add($"{self.Name} self");
                arguments.Add("this");
            }
            foreach (var parameter in function.Parameters) Argument(text, function, parameter, types, arguments);
            var (outs, canBeNone) = Shape.Results(function);
            foreach (var one in outs)
            {
                var at = Names.Snake(one.Name);
                if (one.Type is ListUse list)
                {
                    text.Line($"{Native(list.Of)}* r_{at} = null;");
                    text.Line($"int r_{at}_count = 0;");
                    types.Add($"{Native(list.Of)}** r_{at}, int* r_{at}_count");
                    arguments.Add($"&r_{at}, &r_{at}_count");
                    continue;
                }
                text.Line($"{Native(one.Type)} r_{at} = default;");
                types.Add($"{Native(one.Type)}* r_{at}");
                arguments.Add("&r_" + at);
            }
            var run = $"call.Done(LubNative.{Names.Function(function)}({string.Join(", ", arguments)}))";
            text.Line(canBeNone ? $"if (!{run}) return null;" : $"{run};");
            if (function.Result is null) return;
            var values = outs.Select(one => Out(one.Type, "r_", Names.Snake(one.Name))).ToList();
            text.Line(values.Count == 1 ? $"return {values[0]};" : $"return ({string.Join(", ", values)});");
        });
        externs.Line($"[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int {Names.Function(function)}({string.Join(", ", types)});");
    }

    void Argument(Text text, ApiFunction function, ApiMember parameter, List<string> types, List<string> arguments)
    {
        var (name, local) = (parameter.Name, "a_" + Names.Snake(parameter.Name));
        switch (Shape.Of(parameter.Type))
        {
            case Way.Value:
                if (parameter.Type is NumberUse { Name: "bool" })
                {
                    types.Add($"byte {local}");
                    arguments.Add($"{name} ? (byte)1 : (byte)0");
                    break;
                }
                if (HasBool(parameter.Type)) throw new Mistake($"{function.Where}: {name} holds a bool, which .NET would hand over as four bytes");
                types.Add($"{Managed(parameter.Type)} {local}");
                arguments.Add(name);
                break;
            case Way.Text:
                types.Add($"LubNative.LubStr {local}");
                arguments.Add($"call.Text({name})");
                break;
            case Way.Pointer:
                text.Line($"{Native(parameter.Type)} {local};");
                Item(text, parameter.Type, name, local);
                types.Add($"{Native(parameter.Type)}* {local}");
                arguments.Add("&" + local);
                break;
            case Way.Maybe:
                var of = ((MaybeUse)parameter.Type).Of;
                text.Line($"var has_{local} = false;");
                text.Line($"{Native(of)} {local} = default;");
                In(text, parameter.Type, name, "", local);
                types.Add($"{Native(of)}* {local}");
                arguments.Add($"has_{local} ? &{local} : null");
                break;
            case Way.List:
                types.Add($"{Native(((ListUse)parameter.Type).Of)}* {local}, int {local}_count");
                arguments.Add($"{Items(text, (ListUse)parameter.Type, name)}, {name}.Count");
                break;
            case Way.Generic:
                text.Line($"if (RuntimeHelpers.IsReferenceOrContainsReferences<{function.TypeParameter}>()) throw new Exception(\"{function.Where}: a value in {name} can hold more than numbers\");");
                types.Add($"void* {local}, int {local}_count, int {local}_size");
                arguments.Add($"call.PinAny({name}), {name}.Count, Unsafe.SizeOf<{function.TypeParameter}>()");
                break;
            case Way.Func:
                var func = Shape.Func(parameter.Type);
                var type = $"delegate* unmanaged[Cdecl]<void*, {string.Join(", ", func.Parameters.Select(one => Shape.Of(one) == Way.Value ? Managed(one) : Native(one) + "*"))}, {Returned(func.Result)}>";
                types.Add($"{type} {local}, void* {local}_user");
                arguments.Add($"{name} is null ? null : &{CallbackOf(function, parameter, func)}, call.Callback({name})");
                break;
        }
    }

    static string Returned(Use use) => use is NumberUse { Name: "bool" } ? "byte" : Managed(use);

    static bool HasBool(Use use) => use is NumberUse { Name: "bool" } || use is NamedUse x && x.Type.Members.Any(member => HasBool(member.Type));

    string CallbackOf(ApiFunction function, ApiMember parameter, FuncUse func)
    {
        var name = $"Call_{function.Owner}_{function.Name}_{parameter.Name}";
        callbacks.Line("[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]");
        var parameters = func.Parameters.Select((one, i) => $"{(Shape.Of(one) == Way.Value ? Managed(one) : Native(one) + "*")} a{i}");
        callbacks.Block($"internal static {Returned(func.Result)} {name}(void* user, {string.Join(", ", parameters)})", () =>
        {
            var values = func.Parameters.Select((one, i) => Shape.Of(one) == Way.Value ? $"a{i}" : OutItem(one, $"*a{i}"));
            callbacks.Line("var callback = LubCallback.Of(user);");
            callbacks.Line($"try {{ {(Returned(func.Result) == "byte" ? $"return (({Managed(func)})callback.Func)({string.Join(", ", values)}) ? (byte)1 : (byte)0;" : $"return (({Managed(func)})callback.Func)({string.Join(", ", values)});")} }}");
            callbacks.Line("catch (System.Exception stop) { callback.Stop ??= stop; return default; }");
        });
        return "LubConvert." + name;
    }
}
