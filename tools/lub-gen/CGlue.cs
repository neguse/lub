namespace LubGen;

// src/gen/lub_glue.c: every function of the engine in the form that a program calls (TcsNative in src/tcs-runtime/tcs.h).
// The VM finds them in lub_externals, the C of `tcs c` by their names. How a value lies in the memory of a program stands in tcs.h;
// a struct whose name starts with G_ is one that lies there in another way than in the C API.
sealed class CGlue
{
    const string Prologue = """
        // clang-format off
        // Written by tools/lub-gen; scripts/gen-api.sh writes it again.
        // The functions of the engine as a program calls them. The rules for the memory of a program are in src/tcs-runtime/tcs.h.
        #include "../api_internal.h"
        #include "../lub_glue.h"
        #include "../tcs-runtime/tcs.h"
        #include <assert.h>
        #include <string.h>

        static LubStr text(const TcsString *from) {
          return (LubStr){from->bytes, from->count};
        }

        static TcsString *string(TcsHeap *heap, LubStr from) {
          return tcs_string(heap, from.ptr, from.len);
        }

        static void *room(LubContext *ctx, int32_t count, size_t size) {
          return lub_api_frame_memory(lub_api_app(ctx), (size_t)count * size);
        }

        // Whether a value lies in memory as the same numbers in every way to run a
        // game. .NET puts the parts of a tuple in an order of its own.
        static bool is_numbers(const TcsType *type) {
          if (type->kind == TCS_BYTE || type->kind == TCS_INT || type->kind == TCS_LONG ||
              type->kind == TCS_FLOAT || type->kind == TCS_DOUBLE || type->kind == TCS_ENUM)
            return true;
          if (type->kind != TCS_VALUE || type->name[0] == '(')
            return false;
          for (int32_t i = 0; i < type->member_count; i++)
            if (!is_numbers(type->members[i].type))
              return false;
          return true;
        }

        static bool done(TcsHeap *heap, LubContext *ctx, LubStatus status) {
          if (status == LUB_ERROR)
            tcs_stop(heap, "%s", lub_last_error(ctx));
          return status == LUB_OK;
        }

        // A Func of the program while a function of the engine may call it.
        typedef struct Callback {
          TcsHeap *heap;
          TcsFunc *func;
        } Callback;

        """;

    readonly Text types = new(2), helpers = new(2), functions = new(2);
    readonly HashSet<string> known = [];
    int variable;

    public static string Write(Api api)
    {
        var glue = new CGlue();
        foreach (var function in api.Functions) glue.Function(function);
        glue.functions.Block("const TcsExternal lub_externals[] =", () =>
        {
            foreach (var function in api.Functions) glue.functions.Line($"{{\"{Names.External(function)}\", {Names.External(function)}}},");
        }, "};");
        glue.functions.Line("const int32_t lub_externals_count = (int32_t)(sizeof(lub_externals) / sizeof(lub_externals[0]));");
        return $"{Prologue}{glue.types}\n{glue.helpers}\n{glue.functions}";
    }

    // ---- How a value lies in the memory of the program

    static bool IsPointer(Use use) => use is StringUse or ListUse or FuncUse || use is NamedUse { Type.Kind: Kind.Class };

    string Memory(Use use)
    {
        switch (use)
        {
            case NumberUse: return CHeader.Of(use);
            case NamedUse when Api.IsPlain(use): return CHeader.Of(use);
            case StringUse: return "TcsString *";
            case ListUse: return "TcsList *";
            case FuncUse: return "TcsFunc *";
            case MaybeUse x when IsPointer(x.Of): return Memory(x.Of);
            case MaybeUse x:
                var maybe = $"G_Maybe_{(x.Of is NumberUse n ? n.Name : ((NamedUse)x.Of).Type.Name)}";
                var of = Memory(x.Of);
                if (known.Add(maybe)) types.Line($"typedef struct {{ int32_t has; {of} value; }} {maybe};");
                return maybe;
            case NamedUse x:
                var name = "G_" + x.Type.Name;
                if (known.Add(name))
                {
                    var members = x.Type.Members.Select(member => $"{Memory(member.Type)} {Names.Member(member.Name)};").ToList();
                    types.Line(x.Type.Kind == Kind.Union
                        ? $"typedef struct {{ int32_t which; union {{ {string.Join(" ", members)} }} of; }} {name};"
                        : $"typedef struct {{ {string.Join(" ", members)} }} {name};");
                }
                return x.Type.Kind == Kind.Class ? name + " *" : name;
            default: throw new Mistake("this type can not stand here");
        }
    }

    // ---- From the program into the C API

    // from is an expression of the type Memory(use); the value goes to {to}{name}, with {to}has_{name} or {to}{name}_count beside it. All of it is zero before.
    void In(Text text, Use use, string from, string to, string name)
    {
        switch (use)
        {
            case MaybeUse x:
                var has = IsPointer(x.Of) ? from : from + ".has";
                text.Block($"if ({has})", () =>
                {
                    text.Line($"{to}has_{name} = true;");
                    Item(text, x.Of, IsPointer(x.Of) ? from : from + ".value", to + name);
                });
                break;
            case ListUse x:
                text.Line($"{to}{name}_count = {from}->count;");
                Items(text, x, from, to + name);
                break;
            default:
                Item(text, use, from, to + name);
                break;
        }
    }

    void Items(Text text, ListUse use, string from, string to)
    {
        if (Api.IsPlain(use.Of))
        {
            text.Line($"{to} = {from}->items;");
            return;
        }
        var (all, i) = ($"all{++variable}", $"i{variable}");
        text.Block("", () =>
        {
            var one = CHeader.Of(use.Of);
            text.Line($"{one} *{all} = room(ctx, {from}->count, sizeof({one}));");
            text.Block($"for (int32_t {i} = 0; {i} < {from}->count; {i}++)", () => Item(text, use.Of, $"(({Memory(use.Of)} const *){from}->items)[{i}]", $"{all}[{i}]"));
            text.Line($"{to} = {all};");
        });
    }

    void Item(Text text, Use use, string from, string to)
    {
        if (Api.IsPlain(use)) text.Line($"{to} = {from};");
        else if (use is StringUse) text.Line($"{to} = text({from});");
        else text.Line($"{InOf(((NamedUse)use).Type)}(ctx, {(IsPointer(use) ? from : "&" + from)}, &{to});");
    }

    string InOf(ApiType type)
    {
        var name = "in_" + type.Name;
        if (!known.Add(name)) return name;
        var from = Memory(new NamedUse(type)).TrimEnd('*', ' ');
        var body = new Text(2);
        body.Block($"static void {name}(LubContext *ctx, const {from} *from, {Names.Type(type)} *to)", () =>
        {
            body.Line("(void)ctx;");
            body.Line("memset(to, 0, sizeof(*to));");
            if (type.Kind != Kind.Union)
            {
                foreach (var member in type.Members) In(body, member.Type, "from->" + Names.Member(member.Name), "to->", Names.Member(member.Name));
                return;
            }
            Cases(body, type, (member, at) =>
            {
                if (member.Type is ListUse list)
                {
                    body.Line($"to->of.{at}.count = from->of.{at}->count;");
                    Items(body, list, $"from->of.{at}", $"to->of.{at}.items");
                }
                else Item(body, member.Type, "from->of." + at, "to->of." + at);
            });
        });
        helpers.Line(body.ToString());
        return name;
    }

    static void Cases(Text body, ApiType type, Action<ApiMember, string> each) => body.Block("switch (from->which)", () =>
    {
        foreach (var member in type.Members)
        {
            body.Block($"case {Names.Number(type, member.Name)}:", () =>
            {
                body.Line($"to->which = {Names.Number(type, member.Name)};");
                each(member, Names.Member(member.Name));
                body.Line("break;");
            });
        }
    });

    // ---- From the C API into the program. type is an expression for the TcsType of the value, which only a list and an object are made with:
    // the functions for what holds neither do without it, so that a Func can get them

    void Out(Text text, Use use, string from, string name, string to, string type)
    {
        switch (use)
        {
            case MaybeUse x:
                text.Block($"if ({from}has_{name})", () =>
                {
                    if (!IsPointer(x.Of)) text.Line($"{to}.has = 1;");
                    OutItem(text, x.Of, from + name, IsPointer(x.Of) ? to : to + ".value", $"{type}->of");
                });
                break;
            case ListUse x: OutList(text, x, from + name, $"{from}{name}_count", to, type); break;
            default: OutItem(text, use, from + name, to, type); break;
        }
    }

    void OutList(Text text, ListUse use, string from, string count, string to, string type)
    {
        text.Line($"{to} = tcs_list(heap, {type}, {count});");
        if (Api.IsPlain(use.Of))
        {
            text.Line($"if ({count} > 0) memcpy({to}->items, {from}, (size_t){count} * sizeof(*{from}));");
            return;
        }
        var i = $"i{++variable}";
        text.Block($"for (int32_t {i} = 0; {i} < {count}; {i}++)", () =>
            OutItem(text, use.Of, $"{from}[{i}]", $"(({Memory(use.Of)}{(IsPointer(use.Of) ? "" : " ")}*){to}->items)[{i}]", $"{type}->of"));
    }

    void OutItem(Text text, Use use, string from, string to, string type)
    {
        if (Api.IsPlain(use)) text.Line($"{to} = {from};");
        else if (use is StringUse) text.Line($"{to} = string(heap, {from});");
        else if (IsPointer(use))
        {
            text.Line($"{to} = tcs_object(heap, {type});");
            text.Line($"{OutOf(((NamedUse)use).Type)}(heap, {type}, &{from}, {to});");
        }
        else text.Line($"{OutOf(((NamedUse)use).Type)}(heap, {(HasList(use) ? type + ", " : "")}&{from}, &{to});");
    }

    string OutOf(ApiType type)
    {
        var name = "out_" + type.Name;
        if (!known.Add(name)) return name;
        var to = Memory(new NamedUse(type)).TrimEnd('*', ' ');
        var body = new Text(2);
        var typed = HasList(new NamedUse(type));
        body.Block($"static void {name}(TcsHeap *heap, {(typed ? "const TcsType *type, " : "")}const {Names.Type(type)} *from, {to} *to)", () =>
        {
            body.Line("(void)heap;");
            body.Line("memset(to, 0, sizeof(*to));");
            if (type.Kind == Kind.Union)
                Cases(body, type, (member, at) =>
                {
                    var of = $"type->members[from->which].type";
                    if (member.Type is ListUse list) OutList(body, list, $"from->of.{at}.items", $"from->of.{at}.count", "to->of." + at, of);
                    else OutItem(body, member.Type, "from->of." + at, "to->of." + at, of);
                });
            else
                foreach (var (member, i) in type.Members.Select((one, i) => (one, i)))
                    Out(body, member.Type, "from->", Names.Member(member.Name), "to->" + Names.Member(member.Name), $"type->members[{i}].type");
        });
        helpers.Line(body.ToString());
        return name;
    }

    // ---- The functions

    void Function(ApiFunction function)
    {
        var name = Names.External(function);
        var body = new Text(2);
        body.Block($"void {name}(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types)", () =>
        {
            body.Line("(void)into;");
            body.Line("(void)arguments;");
            body.Line("(void)types;");
            body.Line("LubContext *ctx = tcs_host(heap);");
            var arguments = new List<string> { "ctx" };
            var i = 0;
            if (function.Self is { } self) Argument(body, function, new ApiMember(self.Name, new NamedUse(self)), i++, arguments);
            foreach (var parameter in function.Parameters) Argument(body, function, parameter, i++, arguments);
            var (outs, canBeNone) = Shape.Results(function);
            foreach (var one in outs)
            {
                var at = Names.Member(one.Name);
                if (one.Type is ListUse list)
                {
                    body.Line($"const {CHeader.Of(list.Of)} *r_{at} = NULL;");
                    body.Line($"int32_t r_{at}_count = 0;");
                    arguments.Add($"&r_{at}, &r_{at}_count");
                    continue;
                }
                body.Line($"{CHeader.Of(one.Type)} r_{at};");
                body.Line($"memset(&r_{at}, 0, sizeof(r_{at}));");
                arguments.Add("&r_" + at);
            }
            var call = $"done(heap, ctx, {Names.Function(function)}({string.Join(", ", arguments)}))";
            body.Line(canBeNone ? $"bool has = {call};" : $"{call};");
            if (function.Result is { } result) Result(body, function, result, outs);
        });
        functions.Line(body.ToString());
    }

    void Result(Text body, ApiFunction function, Use result, IReadOnlyList<ApiMember> outs)
    {
        switch (result)
        {
            case TupleUse x:
                var members = string.Join(" ", x.Elements.Select(one => $"{Memory(one.Type)} {Names.Member(one.Name)};"));
                body.Line($"struct {{ {members} }} *to = into;");
                foreach (var (one, i) in outs.Select((one, i) => (one, i)))
                    Out(body, one.Type, "r_", Names.Member(one.Name), "to->" + Names.Member(one.Name), $"types->result->members[{i}].type");
                break;
            case MaybeUse x:
                var pointer = IsPointer(x.Of);
                Into(body, result, "types->result");
                body.Line("memset(to, 0, sizeof(*to));");
                body.Block("if (has)", () =>
                {
                    if (!pointer) body.Line("to->has = 1;");
                    Out(body, x.Of, "r_", "out", pointer ? "(*to)" : "to->value", "types->result->of");
                });
                break;
            default:
                Into(body, result, "types->result");
                Out(body, result, "r_", "out", "(*to)", "types->result");
                break;
        }
    }

    void Into(Text body, Use use, string type)
    {
        var memory = Memory(use);
        body.Line($"{memory}{(memory.EndsWith('*') ? "" : " ")}*to = into;");
        body.Line($"assert({type}->size == sizeof(*to));");
    }

    void Argument(Text body, ApiFunction function, ApiMember parameter, int i, List<string> arguments)
    {
        var name = "a_" + Names.Member(parameter.Name);
        var memory = Memory(parameter.Type is ListUse { Of: GenericUse } ? new ListUse(new NumberUse("byte")) : parameter.Type);
        var from = "*p_" + Names.Member(parameter.Name);
        body.Line($"{memory}{(memory.EndsWith('*') ? "" : " ")}const {from} = arguments[{i}];");
        body.Line($"assert(types->parameters[{i}]->size == sizeof({from}));");
        if (Shape.Of(parameter.Type) != Way.Value) from = $"({from})";
        switch (Shape.Of(parameter.Type))
        {
            case Way.Value: arguments.Add(from); break;
            case Way.Text: arguments.Add($"text({from})"); break;
            case Way.Pointer:
                body.Line($"{CHeader.Of(parameter.Type)} {name};");
                Item(body, parameter.Type, from, name);
                arguments.Add("&" + name);
                break;
            case Way.Maybe:
                var of = ((MaybeUse)parameter.Type).Of;
                body.Line($"bool has_{name} = false;");
                body.Line($"{CHeader.Of(of)} {name};");
                body.Line($"memset(&{name}, 0, sizeof({name}));");
                In(body, parameter.Type, from, "", name);
                arguments.Add($"has_{name} ? &{name} : NULL");
                break;
            case Way.List:
                body.Line($"const {CHeader.Of(((ListUse)parameter.Type).Of)} *{name};");
                Items(body, (ListUse)parameter.Type, from, name);
                arguments.Add($"{name}, {from}->count");
                break;
            case Way.Generic:
                body.Line($"if (!is_numbers(types->parameters[{i}]->of)) tcs_stop(heap, \"{function.Where}: {parameter.Name} must hold numbers, or record structs of numbers alone\");");
                arguments.Add($"{from}->items, {from}->count, (int32_t)types->parameters[{i}]->of->size");
                break;
            case Way.Func:
                body.Line($"Callback {name} = {{heap, {from}}};");
                arguments.Add($"{name}.func ? {CallbackOf(function, parameter)} : NULL, &{name}");
                break;
        }
    }

    string CallbackOf(ApiFunction function, ApiMember parameter)
    {
        var name = $"call_{function.Owner}_{function.Name}_{parameter.Name}";
        var func = Shape.Func(parameter.Type);
        var body = new Text(2);
        var parameters = func.Parameters.Select((one, i) => Shape.Of(one) == Way.Value ? $"{CHeader.Of(one)} a{i}" : $"const {CHeader.Of(one)} *a{i}");
        body.Block($"static {CHeader.Of(func.Result)} {name}(void *user, {string.Join(", ", parameters)})", () =>
        {
            body.Line("const Callback *callback = user;");
            body.Line("TcsHeap *heap = callback->heap;");
            for (var i = 0; i < func.Parameters.Count; i++)
            {
                var one = func.Parameters[i];
                if (HasList(one)) throw new Mistake($"{function.Where}: what {parameter.Name} gets can hold no list and no object"); // its TcsType is not known here
                if (Shape.Of(one) == Way.Value) continue;
                body.Line($"{Memory(one)} v{i};");
                body.Line($"{OutOf(((NamedUse)one).Type)}(heap, a{i}, &v{i});");
            }
            var values = func.Parameters.Select((one, i) => Shape.Of(one) == Way.Value ? $"&a{i}" : $"&v{i}");
            body.Line($"void *arguments[] = {{{string.Join(", ", values)}}};");
            body.Line($"{CHeader.Of(func.Result)} into;");
            body.Line("memset(&into, 0, sizeof(into));");
            body.Line("tcs_call_func(heap, callback->func, &into, arguments);");
            body.Line("return into;");
        });
        helpers.Line(body.ToString());
        return name;
    }

    static bool HasList(Use use) => use switch
    {
        ListUse => true,
        MaybeUse x => HasList(x.Of),
        NamedUse x => x.Type.Kind == Kind.Class || x.Type.Members.Any(member => HasList(member.Type)),
        _ => false,
    };
}
