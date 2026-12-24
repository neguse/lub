using Code;
using Shapes;

namespace WriteC;

// Code.Module to one C file that defines tcs_program. The arithmetic, the lists and the stops that it calls stand in tcs_c.h.
static class CWriter
{
    public static string Write(Module module)
    {
        var unit = CUnit.Of(module);
        // The functions first: they say what of the rest is needed.
        List<string> heads = [];
        List<string> bodies = [];
        for (var i = 0; i < module.Functions.Count; i++)
            if (unit.Calls.IsReached(i))
            {
                heads.Add($"{unit.HeadOf(i)};");
                foreach (var line in CFunction.Lines(unit, i)) bodies.Add(line);
            }
        List<string> program = Program(unit);
        List<string> lines =
        [
            "// Written by tcs.",
            "#include \"tcs_c.h\"",
            "#if defined(__clang__)",
            "#pragma STDC FP_CONTRACT OFF",
            "#elif defined(__GNUC__)",
            "// A union is copied whole, with the bytes that its other cases would use. gcc takes those for values that somebody forgot to set.",
            "#pragma GCC diagnostic ignored \"-Wmaybe-uninitialized\"",
            "#pragma GCC diagnostic ignored \"-Wuninitialized\"",
            "#elif defined(_MSC_VER)",
            "// A number too large for its type is Infinity, and so is a number divided by 0. cl warns where it finds one while it compiles.",
            "#pragma warning(disable : 4056 4723 4756)",
            "#endif",
            .. unit.Types.Structs(),
            $"typedef struct Statics {{ {unit.Types.Members(module.Statics.Select(one => one.Type), "s")} }} Statics;",
            $"static const TcsType types[{module.Types.Count}];",
            .. unit.StringLines,
            .. Externals(unit),
            .. heads,
            .. Funcs(unit),
            .. Methods(unit),
            .. bodies,
            .. unit.Types.Tables(),
            .. unit.Stops(),
            .. program,
        ];
        return $"{lines.Join("\n")}\n";
    }

    // ---- Funcs

    static List<string> Funcs(CUnit unit)
    {
        List<string> lines = [];
        for (var i = 0; i < unit.Module.Types.Count; i++)
        {
            var type = new TypeId(i);
            if (unit.Types.ShapeOf(type) is FuncShape form && unit.Calls.LambdasOf(type).Any(lambda => unit.Calls.IsReached(lambda)))
            {
                List<string> parameters = ["TcsHeap *", "TcsFunc *"];
                if (unit.Types.IsLarge(form.Result)) parameters.Add($"{unit.Types.Name(form.Result)} *");
                foreach (var parameter in form.Parameters) parameters.Add(unit.Types.Handed(parameter));
                lines.Add($"typedef {unit.Types.Result(form.Result)} (*F{i})({parameters.Join(", ")}); // {unit.Types.InfoOf(type).Name}");
                foreach (var lambda in unit.Calls.LambdasOf(type).Where(lambda => unit.Calls.IsReached(lambda)))
                    foreach (var line in Func(unit, lambda, type, form)) lines.Add(line);
            }
        }
        return lines;
    }

    static List<string> Func(CUnit unit, int lambda, TypeId type, FuncShape form)
    {
        List<string> lines = [];
        var keeps = unit.KeptBy(lambda);
        if (unit.IsAskedByC(type)) lines.Add(FromC(unit, lambda, form));
        if (keeps == 0) lines.Add($"static const TcsCode k{lambda} = {Head(unit, lambda, type)};");
        else
        {
            List<string> members = [];
            for (var i = 0; i < keeps; i++) members.Add($"{unit.Types.Name(unit.FunctionOf(lambda).Registers[i].Type)} r{i};");
            lines.Add($"typedef struct K{lambda} {{ TcsCode code; {members.Join(" ")} }} K{lambda};");
        }
        return lines;
    }

    public static string CodeOf(CUnit unit, int lambda, TypeId type) => $"(TcsCode){Head(unit, lambda, type)}";

    static string Head(CUnit unit, int lambda, TypeId type)
    {
        var result = unit.FunctionOf(lambda).Result;
        var size = unit.Types.IsNone(result) ? "0" : $"sizeof({unit.Types.Name(result)})";
        return $"{{{{{(unit.IsAskedByC(type) ? $"c{lambda}" : "NULL")}, {size}}}, (void (*)(void)){unit.NameOf(lambda)}}}";
    }

    // The way that C calls a Func: everything through pointers.
    static string FromC(CUnit unit, int lambda, FuncShape form)
    {
        List<string> arguments = ["h", "func"];
        var isLarge = unit.Types.IsLarge(form.Result);
        if (isLarge) arguments.Add("&to");
        for (var i = 0; i < form.Parameters.Count; i++)
        {
            var type = form.Parameters[i];
            arguments.Add(unit.Types.IsLarge(type) ? $"arguments[{i}]" : $"*({unit.Types.Name(type)} *)arguments[{i}]");
        }
        var call = $"{unit.NameOf(lambda)}({arguments.Join(", ")});";
        var result = unit.Types.Name(form.Result);
        var body = unit.Types.IsNone(form.Result) ? $"(void)into; {call}" : isLarge ? $"{result} to; {call} *({result} *)into = to;" : $"*({result} *)into = {call}";
        return $"static void c{lambda}(TcsHeap *h, TcsFunc *func, void *into, void *const *arguments) {{ {body}{(form.Parameters.Count == 0 ? " (void)arguments;" : "")} }}";
    }

    // ---- Interfaces

    public static string MethodName(MethodKey key) => $"i{key.Interface.Number}_{key.Method}";

    // One function for each method: the object says which class it is of.
    static List<string> Methods(CUnit unit)
    {
        List<string> lines = [];
        foreach (var key in unit.Methods.Items())
        {
            var form = unit.Types.ShapeOf(key.Interface) is InterfaceShape shape ? shape.Methods[key.Method] : throw new Exception("not an interface");
            var isLarge = unit.Types.IsLarge(form.Result);
            List<string> parameters = isLarge ? ["TcsHeap *h", $"{unit.Types.Name(form.Result)} *to", "void *object"] : ["TcsHeap *h", "void *object"];
            List<string> arguments = [];
            foreach (var type in form.Parameters)
            {
                parameters.Add($"{unit.Types.Handed(type)}a{arguments.Count}");
                arguments.Add($", a{arguments.Count}");
            }
            var isNone = isLarge || unit.Types.IsNone(form.Result);
            var classes = unit.Calls.ImplementersOf(key.Interface);
            lines.Add($"static {unit.Types.Result(form.Result)} {MethodName(key)}({parameters.Join(", ")}) {{ // {unit.Types.InfoOf(key.Interface).Name}");
            if (classes.Count == 0)
            {
                foreach (var argument in arguments.Select(argument => argument.Replace(", ", ""))) lines.Add($"  (void){argument};");
                lines.Add("  (void)object;");
                if (isLarge) lines.Add("  (void)to;");
                lines.Add("  tcs_stop(h, \"no class has this interface\");");
            }
            if (classes.Count > 1) lines.Add("  const TcsType *type = tcs_type_of(object);");
            for (var i = 0; i < classes.Count; i++)
            {
                var call = $"{unit.NameOf(classes[i].Functions[key.Method])}(h, {(isLarge ? "to, " : "")}object{arguments.Join("")})";
                var line = isNone ? $"{{ {call}; return; }}" : $"return {call};";
                lines.Add(i == classes.Count - 1 ? $"  {line}" : $"  if (type == &types[{classes[i].Class.Number}]) {line}");
            }
            lines.Add("}");
        }
        return lines;
    }

    // ---- The engine and extensions

    static List<string> Externals(CUnit unit)
    {
        List<string> lines = [];
        foreach (var number in unit.Externals.Items())
        {
            var external = unit.ExternalOf(number);
            lines.Add($"void {external.Name}(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types);");
            var parameters = external.Parameters.Select(type => $"&types[{type.Number}]").Join(", ");
            if (external.Parameters.Count > 0) lines.Add($"static const TcsType *const p{number}[] = {{{parameters}}};");
            lines.Add($"static const TcsSignature x{number} = {{&types[{external.Result.Number}], {(external.Parameters.Count > 0 ? $"p{number}" : "NULL")}, {external.Parameters.Count}}};");
        }
        return lines;
    }

    // ---- The program

    static List<string> Program(CUnit unit)
    {
        var module = unit.Module;
        List<string> lines = [];
        List<string> statics = [];
        foreach (var one in module.Statics)
            statics.Add($"  {{{CText.Quoted(one.Name)}, &types[{one.Type.Number}], offsetof(Statics, s{statics.Count}), {(one.IsReadonly ? "true" : "false")}, NULL}}");
        if (statics.Count > 0) lines.Add($"static const TcsStatic statics[] = {{\n{statics.Join(",\n")}}};");
        lines.Add("static void start(TcsHeap *h) {");
        lines.Add("  (void)h;");
        foreach (var number in module.StaticOrder)
        {
            var place = $"((Statics *)(void *)h->statics)->s{number}";
            var initial = unit.NameOf(unit.StaticOf(number).Initial);
            // Not right into the static, which would stay half made if the program stopped.
            lines.Add(unit.Types.IsLarge(unit.StaticOf(number).Type) ? $"  {{ {unit.Types.Name(unit.StaticOf(number).Type)} to; {initial}(h, &to); {place} = to; }}" : $"  {place} = {initial}(h);");
        }
        lines.Add("}");
        List<string> games = [];
        lines.Add("static void call(TcsHeap *h, int32_t function, void *into, void *const *arguments) {");
        lines.Add("  (void)h;");
        lines.Add("  (void)into;");
        lines.Add("  (void)arguments;");
        lines.Add("  switch (function) {");
        if (module.Main is { } main) lines.Add($"  case {main}: {unit.NameOf(main)}(h); break;");
        foreach (var game in module.Games)
        {
            games.Add($"  {{{CText.Quoted(game.Name)}, {game.Make}, {game.Init}, {game.Frame}}}");
            lines.Add($"  case {game.Make}: {unit.NameOf(game.Make)}(h); break;");
            lines.Add($"  case {game.Init}: {unit.NameOf(game.Init)}(h); break;");
            lines.Add($"  case {game.Frame}: {unit.NameOf(game.Frame)}(h, *(const float *)arguments[0]); break;");
        }
        lines.Add("  default: break;");
        lines.Add("  }");
        lines.Add("}");
        if (games.Count > 0) lines.Add($"static const TcsGame games[] = {{\n{games.Join(",\n")}}};");
        var hasStops = unit.Stops().Count > 0;
        lines.Add("const TcsProgram tcs_program = {");
        lines.Add($"  .types = types, .type_count = {module.Types.Count},");
        lines.Add($"  .statics = {(statics.Count > 0 ? "statics" : "NULL")}, .static_count = {statics.Count}, .statics_size = sizeof(Statics),");
        lines.Add($"  .games = {(games.Count > 0 ? "games" : "NULL")}, .game_count = {games.Count}, .main = {module.Main ?? -1},");
        lines.Add($"  .start = start, .call = call, .places = {(hasStops ? "places" : "NULL")}, .callers = NULL, .attach = NULL, .detach = NULL}};");
        return lines;
    }
}
