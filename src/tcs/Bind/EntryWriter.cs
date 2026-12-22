using Common;
using Il;
using Shapes;

namespace Bind;

// Writes one entry: everything that it uses gets its number here, and is noted in its Needs.
class EntryWriter
{
    public required Entries Entries;
    public required Entry Entry;
    public required Contents Contents;
    public required int Turn; // see Entry.Noted

    void Need(Entry entry, Place at)
    {
        if (entry.Noted == Turn) return;
        entry.Noted = Turn;
        Entry.Needs.Add(new Need(entry, at));
    }

    public void Wrong(Place at, string text)
    {
        Entry.Faults = Few.With(Entry.Faults, new Fault(at, text));
    }

    // The number of a type without a T.
    public TypeId Type(TypeId type, Place at)
    {
        var entry = Entries.EntryOfType(type);
        Need(entry, at);
        return new TypeId(entry.Number);
    }

    public Expression Call(Method method, List<TypeId> arguments, List<Expression> values, TypeId result, Place at)
    {
        var entry = Entries.EntryOfMethod(method, arguments);
        Need(entry, at);
        return method.HasBody ? new Call(entry.Number, values, result) : new CallExternal(entry.Number, values, result);
    }

    public Entry Method(Method method, List<TypeId> arguments, Place at)
    {
        var entry = Entries.EntryOfMethod(method, arguments);
        Need(entry, at);
        return entry;
    }

    public int Function(Method method, List<TypeId> arguments, Place at) => Method(method, arguments, at).Number;

    // The function that puts the initial values into a new object of this type.
    public int Maker(TypeId type, Place at)
    {
        var entry = Entries.EntryOfMaker(type);
        Need(entry, at);
        return entry.Number;
    }

    public int Static(StaticNumber number, Place at)
    {
        var entry = Entries.EntryOfStatic(Entries.Declared.Statics[number.Number]);
        Need(entry, at);
        return entry.Number;
    }

    // The function that answers a question about a type.
    public int Answer(Ability ability, TypeId type, Place at)
    {
        var entry = Entries.EntryOfAnswer(ability, type);
        Need(entry, at);
        return entry.Number;
    }

    // The very same object as in the last program, when it says the same.
    public void Add(int number, Function made, KnownValue? of)
    {
        var last = Entries.Functions.Last(number);
        Entry.Functions.Add(new MadeFunction(number, SameIl.IsFunction(last, made) ? last : made, of));
    }
}
