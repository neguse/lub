using Code;
using Il;
using Shapes;

namespace Reload;

// Compares the Module that the VM has with the new one, and says what becomes of the state (docs/tcs/language.md, chapter 16).
class Planner
{
    const string AskedByHash = "TinySystem.IRehash";

    public required Module Old;
    public required Module New;
    List<TypePlan> types = [];
    List<string> notes = [];

    // null when the state can stay as it is.
    public static Plan? Plan(Module old, Module now)
    {
        var planner = new Planner { Old = old, New = now };
        planner.PlanTypes();
        var again = planner.Again();
        if (planner.types.Count == 0 && again.Count == 0) return null;
        return new Plan { Again = again, Types = planner.types, Rehashes = planner.Rehashes(), Notes = planner.notes };
    }

    // ---- Statics

    // The ones that are new, those of another type or with another text behind the `=`, and those that read one of them for their initial value.
    List<int> Again()
    {
        List<int> again = [];
        foreach (var number in New.StaticOrder)
            if (IsOther(number) || New.Statics[number].Reads.Any(read => again.Contains(read))) again.Add(number);
        return again;
    }

    bool IsOther(int number)
    {
        if (number >= Old.Statics.Count) return true;
        var before = Old.Statics[number];
        var now = New.Statics[number];
        return before.Name == "" || before.Type != now.Type || before.Written != now.Written;
    }

    // ---- Types

    void PlanTypes()
    {
        for (var i = 0; i < Old.Types.Count; i++)
        {
            var before = Old.Types[i];
            var now = New.Types[i];
            if (before == now || before.Name == "") continue;
            var type = new TypeId(i);
            if (now.Name == "") Add(type, new Lost($"{before.Name} is gone"));
            else PlanType(type, before.Name, before.Shape, now.Shape);
        }
        foreach (var refused in Refusals()) types.Add(refused);
    }

    void Add(TypeId type, Change change)
    {
        types.Add(new TypePlan(type, change));
    }

    void PlanType(TypeId type, string name, Shape before, Shape now)
    {
        switch ((before, now))
        {
            case (EnumShape old, EnumShape x):
                if (NamesOf(name, old, x) is { } names) Add(type, new EnumPlan(names));
                break;
            case (ValueShape old, ValueShape x):
                if (PartsOf(name, old, x) is { } parts) Add(type, new ValuePlan(parts));
                break;
            case (UnionShape old, UnionShape x):
                if (CasesOf(name, old, x) is { } cases) Add(type, new UnionPlan(cases));
                break;
            case (ClassShape old, ClassShape x): PlanClass(type, name, old, x); break;
            // What has the same name holds the same, and what an interface can do is no state.
            case (MaybeShape, MaybeShape) or (ListShape, ListShape) or (FuncShape, FuncShape) or (InterfaceShape, InterfaceShape): break;
            default: Add(type, new Lost($"{name} was {KindOf(before)} and is {KindOf(now)}")); break;
        }
    }

    static string KindOf(Shape shape) => shape switch
    {
        EnumShape => "an enum",
        ValueShape => "a record struct",
        UnionShape => "a union",
        ClassShape => "a class",
        InterfaceShape => "an interface",
        Plain or MaybeShape or ListShape or FuncShape => "another kind of type",
    };

    // null when every name has the number that it had.
    static List<NamePlan>? NamesOf(string type, EnumShape before, EnumShape now)
    {
        List<NamePlan> plans = [];
        var isSame = true;
        foreach (var name in before.Names)
        {
            var there = now.Names.FirstOrNull(other => other.Name == name.Name);
            isSame = isSame && there == name;
            plans.Add(there is { } other ? new To(other.Number) : new Instead(now.Names[0].Number, $"{type}.{name.Name} is gone"));
        }
        return isSame ? null : plans;
    }

    // null when every part is where it was.
    static List<PartPlan>? PartsOf(string type, ValueShape before, ValueShape now)
    {
        List<PartPlan> plans = [];
        var isSame = before.Parts.Count == now.Parts.Count;
        foreach (var part in now.Parts)
        {
            var from = before.Parts.IndexOrNull(other => other.Name == part.Name && other.Type == part.Type);
            isSame = isSame && from == plans.Count;
            plans.Add(PartFrom(type, before, part, from));
        }
        return isSame ? null : plans;
    }

    static PartPlan PartFrom(string type, ValueShape before, Part part, int? from)
    {
        if (from is { } old) return new From(old);
        if (part.Default is { } function) return new Fill(function);
        var what = before.Parts.Any(other => other.Name == part.Name) ? "has another type" : "is new";
        return new Lost($"{type}.{part.Name} {what}, and there is no value behind a = for it");
    }

    // null when every case has the number that it had.
    List<CasePlan>? CasesOf(string type, UnionShape before, UnionShape now)
    {
        List<CasePlan> plans = [];
        var isSame = true;
        foreach (var one in before.Cases)
        {
            var to = now.Cases.IndexOrNull(other => other.Type == one.Type);
            isSame = isSame && to == plans.Count;
            plans.Add(to is { } number ? new To(number) : new Gone($"{Old.Types[one.Type.Number].Name} is no {type} any more"));
        }
        return isSame ? null : plans;
    }

    void PlanClass(TypeId type, string name, ClassShape before, ClassShape now)
    {
        List<int> asMade = [];
        var isSame = before.Fields.Count == now.Fields.Count;
        for (var i = 0; i < now.Fields.Count; i++)
        {
            var field = now.Fields[i];
            var old = i < before.Fields.Count ? before.Fields[i] : new Field("", Types.None, false);
            isSame = isSame && old.Name == field.Name && old.Type == field.Type;
            if (field.Name == "" || old.Name != "" && old.Type == field.Type) continue;
            var what = old.Name == "" ? "is new" : "has another type";
            if (field.IsRequired)
            {
                Add(type, new Lost($"{name}.{field.Name} {what}, and a required field has no initial value"));
                return;
            }
            if (old.Name != "") notes.Add($"{name}.{field.Name} {what} and gets its initial value");
            asMade.Add(i);
        }
        if (!isSame) Add(type, new ClassPlan(asMade));
    }

    // For each interface the classes that had it and do not have it any more.
    List<TypePlan> Refusals()
    {
        Dictionary<TypeId, List<Refusal>> refusals = [];
        List<TypeId> order = [];
        for (var i = 0; i < Old.Types.Count; i++)
        {
            if (Old.Types[i].Shape is not ClassShape before || New.Types[i].Shape is not ClassShape now) continue;
            foreach (var one in before.Implements)
            {
                if (now.Implements.Any(other => other.Interface == one.Interface) || New.Types[one.Interface.Number].Name == "") continue;
                if (!refusals.ContainsKey(one.Interface))
                {
                    refusals[one.Interface] = [];
                    order.Add(one.Interface);
                }
                refusals[one.Interface].Add(new Refusal(new TypeId(i), $"{New.Types[i].Name} is no {New.Types[one.Interface.Number].Name} any more"));
            }
        }
        return order.Select(type => new TypePlan(type, new InterfacePlan(refusals[type])));
    }

    // ---- Keys

    // A key counts as another one when anything in the object can be: that costs a little time, and never leaves a key where nobody finds it.
    List<Rehash> Rehashes()
    {
        List<Rehash> rehashes = [];
        for (var i = 0; i < New.Types.Count; i++)
            if (New.Types[i].Shape is ClassShape made && HashOf(made) is { } function && made.Fields.Any(field => IsTouched(field.Type, [])))
                rehashes.Add(new Rehash(new TypeId(i), function));
        return rehashes;
    }

    int? HashOf(ClassShape made)
    {
        foreach (var one in made.Implements)
            if (New.Types[one.Interface.Number].Name == AskedByHash) return one.Functions[0];
        return null;
    }

    // Whether a value of the type holds one that changes. What stands behind a reference to an object is not in the value.
    bool IsTouched(TypeId type, HashSet<TypeId> seen)
    {
        if (seen.Contains(type)) return false;
        seen.Add(type);
        if (types.Any(one => one.Type == type && one.Change is EnumPlan or ValuePlan or UnionPlan)) return true;
        return New.Types[type.Number].Shape switch
        {
            ValueShape x => x.Parts.Any(part => IsTouched(part.Type, seen)),
            MaybeShape x => IsTouched(x.Of, seen),
            UnionShape x => x.Cases.Any(one => IsTouched(one.Type, seen)),
            ListShape x => IsTouched(x.Item, seen),
            Plain or EnumShape or ClassShape or InterfaceShape or FuncShape => false,
        };
    }
}
