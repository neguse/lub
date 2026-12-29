using Common;
using Shapes;
using Syntax;

namespace Bind;

// Whether a field on which a method of a value is called can get another value before the method is done. To C# the `this` of the method is the
// field itself, and here it is what stood there at the call. The two are the same as long as nobody sets the field, so any other call is
// refused.
//
// Nobody asks which object it is, and whether `this` is read after that. Whatever may run counts: what the arguments call, the method, and all
// that these come to. A lambda lives only as an argument, so either it is written in one of them, or the call uses one that came from outside:
// that one may do anything. An initial value never sets anything.
class Standing
{
    public required DeclarationReader Declared;
    // Whether something has been written since the last answer that can make it another one.
    public bool IsOld = true;
    HashSet<TypeNumber> interfaces = []; // those through which the last search came to a method
    // While it is asked.
    List<Entry> visited = [];
    HashSet<Entry> unclear = [];
    Dictionary<FieldKey, HashSet<Entry>> harmless = []; // those from which no way leads to one that sets the field
    Dictionary<Ask, List<Entry>>? methods = null; // what each ask can come to

    // The entry has been written.
    public void See(Entry entry)
    {
        if (entry.IsWatched || entry.Calls != null || entry.Does is { } does && does.Any(one => interfaces.Contains(one.Ask.Interface))) IsOld = true;
    }

    // What is wrong with the calls in these entries. `open` are those of which nobody knows all that runs there. Of a call that comes to one of them
    // nothing is said: when that one is right, the field may keep its value.
    public List<Error> Find(List<Entry> all, HashSet<Entry> open)
    {
        visited = all;
        unclear = open;
        harmless = [];
        methods = null;
        interfaces = [];
        foreach (var entry in all) entry.IsWatched = false;
        List<Error> wrong = [];
        foreach (var entry in all)
            foreach (var call in unclear.Contains(entry) ? [] : entry.Calls ?? [])
                if (WhyNot(call) is { } why && Entries.PieceOf(entry) is { } piece && piece.Reading is { } reading) wrong.Add(new Error(reading.Placed(call.At), why));
        IsOld = wrong.Count > 0;
        visited = [];
        unclear = [];
        return wrong;
    }

    string? WhyNot(FieldCall call)
    {
        if (IsReadonly(call.On)) return null;
        if (call.Func is { } func) return $"{NameOf(call.On)} may get another value in {func} before {call.Name} is done with it; put it into a local first";
        return FindSetter(call) is { } setter ? $"{NameOf(call.On)} gets another value in {NameOfMethod(setter)} before {call.Name} is done with it; put it into a local first" : null;
    }

    // The first of those that set the field, or null when nobody does or the call comes to one that is unclear.
    Entry? FindSetter(FieldCall call)
    {
        Entry? found = null;
        var seen = harmless.GetOrNull(call.On) ?? [];
        harmless[call.On] = seen;
        List<Entry> open = [.. call.Runs];
        foreach (var ask in call.Asks) AddMethods(open, ask);
        while (open.Count > 0)
        {
            var entry = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            if (seen.Contains(entry)) continue;
            seen.Add(entry);
            entry.IsWatched = true;
            var isUnclear = unclear.Contains(entry);
            if (isUnclear || entry.Sets is { } sets && sets.Contains(call.On))
            {
                // Those on the way here are not harmless.
                harmless.Remove(call.On);
                if (isUnclear) return null;
                found = found ?? entry;
                // Behind it only one that is unclear makes a difference.
                if (unclear.Count == 0) return found;
            }
            foreach (var need in entry.Needs)
                if (need.Entry.Source is MethodSource or AnswerSource) open.Add(need.Entry);
            foreach (var ask in entry.Asks ?? []) AddMethods(open, ask);
        }
        return found;
    }

    // Those of every class that is one: which of them the object is, nobody knows.
    void AddMethods(List<Entry> open, Ask ask)
    {
        interfaces.Add(ask.Interface);
        var known = methods ?? AllMethods();
        methods = known;
        foreach (var method in known.GetOrNull(ask) ?? []) open.Add(method);
    }

    Dictionary<Ask, List<Entry>> AllMethods()
    {
        Dictionary<Ask, List<Entry>> all = [];
        foreach (var entry in visited)
            foreach (var one in entry.Does ?? []) all[one.Ask] = Few.With(all.GetOrNull(one.Ask), one.Method);
        return all;
    }

    bool IsReadonly(FieldKey field) => field.In == null && Declared.Statics[field.Number].Syntax.Kind == FieldKind.StaticReadonly;

    string NameOf(FieldKey field)
    {
        if (field.In is not { } type) return NameIn(Declared.Statics[field.Number].In, Declared.Statics[field.Number].Syntax.Name.Text);
        var found = Declared.Names.Types[type.Number] is { } declared ? declared.Fields.FirstOrNull(one => one.Number == field.Number && one.IsThere) : null;
        return NameIn(type, found is { } own ? own.Syntax.Name.Text : "");
    }

    string NameOfMethod(Entry entry) => entry.Source is MethodSource x ? NameIn(x.Method.In, x.Method.Syntax.Signature.Name.Text) : entry.Name;

    string NameIn(TypeNumber type, string name) => $"{Declared.Table.NameOf(type)}.{name}";
}

// A field of a class, whichever object it is, or a static: that is in no object.
record struct FieldKey(TypeNumber? In, int Number);
// Which method of an interface is called, by its place there.
record struct Ask(TypeNumber Interface, int Method);
// The method by which a class does what is asked for there.
record struct Implemented(Ask Ask, Entry Method);

// How much stands in the lists of a piece that is being read.
record struct Extent(int Uses, int Asks, int Funcs);
// A call of a method of a value on a field, as its piece has it. What may run while it is made has come into the lists between the two.
record struct WrittenCall(FieldKey On, string Name, Extent Before, Extent After, Place At);
// The same with the entries of the program. Func: one from outside that it uses.
record struct FieldCall(FieldKey On, string Name, List<Entry> Runs, List<Ask> Asks, string? Func, Place At);
