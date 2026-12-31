using Code;
using Shapes;

namespace WriteC;

// Who can call whom, and what follows from it: which functions the program can come to, and which lists each of them can make longer or
// shorter.
class Calls
{
    public required Module Module;
    // For each function type the functions that are made into one.
    Dictionary<TypeId, List<int>> lambdas = [];
    // For each interface the classes that have it, and how.
    Dictionary<TypeId, List<Implementer>> implementers = [];
    // For each function the ones that it can call.
    List<List<int>> called = [];
    // For each function the list types of which it, or one that it calls, can change a list. Every: any list at all.
    List<HashSet<TypeId>> changed = [];
    HashSet<int> reached = [];

    static readonly TypeId Every = new TypeId(0);

    public static Calls Of(Module module)
    {
        var calls = new Calls { Module = module };
        calls.FindMeanings();
        foreach (var function in module.Functions) calls.called.Add(calls.CalledFrom(function));
        calls.FindReached();
        calls.FindChanged();
        return calls;
    }

    public bool IsReached(int function) => reached.Contains(function);
    public List<int> LambdasOf(TypeId type) => lambdas.GetOrNull(type) ?? [];
    public List<Implementer> ImplementersOf(TypeId type) => implementers.GetOrNull(type) ?? [];

    void FindMeanings()
    {
        for (var i = 0; i < Module.Types.Count; i++)
            if (Module.Types[i].Shape is ClassShape form)
                foreach (var one in form.Implements)
                {
                    if (!implementers.ContainsKey(one.Interface)) implementers[one.Interface] = [];
                    implementers[one.Interface].Add(new Implementer(new TypeId(i), one.Functions));
                }
        Dictionary<TypeId, HashSet<int>> made = [];
        foreach (var function in Module.Functions)
            foreach (var instruction in function.Instructions)
                if (instruction is NewFuncOp one)
                {
                    var type = function.Registers[one.Into].Type;
                    if (!made.ContainsKey(type)) made[type] = [];
                    made[type].Add(one.Function);
                }
        foreach (var (type, functions) in made.Pairs()) lambdas[type] = functions.Items();
    }

    List<int> CalledFrom(Routine function)
    {
        HashSet<int> all = [];
        foreach (var instruction in function.Instructions)
            foreach (var one in CalledBy(function, instruction)) all.Add(one);
        return all.Items();
    }

    List<int> CalledBy(Routine function, Instruction instruction)
    {
        switch (instruction)
        {
            case CallOp x: return [x.Function];
            case NewObjectOp x: return Module.Types[function.Registers[x.Into].Type.Number].Shape is ClassShape made ? [made.Maker] : [];
            case CallInterfaceOp x: return ImplementersOf(function.Registers[x.Object].Type).Select(one => one.Functions[x.Method]);
            case CallFuncOp x: return LambdasOf(function.Registers[x.Func].Type);
            case CallExternalOp x:
                List<int> asked = [];
                foreach (var type in Module.Externals[x.External].Parameters) asked = [.. asked, .. LambdasOf(FuncOf(type))];
                return asked;
            default: return [];
        }
    }

    // What a parameter Func<...>? holds, if it is there.
    TypeId FuncOf(TypeId type) => Module.Types[type.Number].Shape is MaybeShape maybe ? maybe.Of : type;

    void FindReached()
    {
        List<int> open = [];
        if (Module.Main is { } main) open.Add(main);
        foreach (var game in Module.Games) open = [.. open, game.Make, game.Init, game.Frame];
        foreach (var number in Module.StaticOrder) open.Add(Module.Statics[number].Initial);
        while (open.Count > 0)
        {
            var next = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            if (reached.Contains(next)) continue;
            reached.Add(next);
            // A Func that is called here was made somewhere, and only what is reached itself can have made it.
            foreach (var instruction in Module.Functions[next].Instructions)
                if (instruction is NewFuncOp made) open.Add(made.Function);
                else if (!(instruction is CallFuncOp or CallExternalOp))
                    foreach (var one in CalledBy(Module.Functions[next], instruction)) open.Add(one);
        }
    }

    // ---- Lists that change

    void FindChanged()
    {
        List<List<int>> callers = Module.Functions.Select(function => Nobody());
        List<int> open = [];
        for (var i = 0; i < Module.Functions.Count; i++)
        {
            HashSet<TypeId> own = [];
            foreach (var instruction in Module.Functions[i].Instructions)
                if (ChangedAtOnce(Module.Functions[i], instruction) is { } type) own.Add(type);
            changed.Add(own);
            if (own.Count > 0) open.Add(i);
            foreach (var one in called[i]) callers[one].Add(i);
        }
        while (open.Count > 0)
        {
            var next = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            foreach (var caller in callers[next])
            {
                var before = changed[caller].Count;
                foreach (var type in changed[next].Items()) changed[caller].Add(type);
                if (changed[caller].Count > before) open.Add(caller);
            }
        }
    }

    static List<int> Nobody() => [];

    TypeId? ChangedAtOnce(Routine function, Instruction instruction) => instruction switch
    {
        AddItemOp x => function.Registers[x.List].Type,
        AddItemsOp x => function.Registers[x.List].Type,
        AddMemoryOp x => function.Registers[x.List].Type,
        InsertItemOp x => function.Registers[x.List].Type,
        RemoveItemOp x => function.Registers[x.List].Type,
        ClearListOp x => function.Registers[x.List].Type,
        CallExternalOp x => IsHandedMore(Module.Externals[x.External]) ? Every : null,
        _ => null,
    };

    // C of the engine may do anything to a list or an object that it is handed. C of the runtime only reads them.
    bool IsHandedMore(External external) =>
        !external.IsRuntime && external.Parameters.Any(type => !(Module.Types[type.Number].Shape is Plain or EnumShape));

    // Whether the instruction can change how many items a list of the type has, or where they are.
    public bool Changes(Routine function, Instruction instruction, TypeId list)
    {
        if (ChangedAtOnce(function, instruction) is { } type && (type == list || type == Every)) return true;
        return instruction switch
        {
            CallOp or NewObjectOp or CallInterfaceOp or CallFuncOp or CallExternalOp =>
                CalledBy(function, instruction).Any(one => changed[one].Contains(list) || changed[one].Contains(Every)),
            _ => false,
        };
    }
}

record struct Implementer(TypeId Class, List<int> Functions);
