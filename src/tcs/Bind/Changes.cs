using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What is different from the last program. An entry that does not hold any more is written here; what comes out the same is the very same object
// again.
class Changes
{
    public required DeclarationReader Declared;
    public required TypeTable Table;
    public required Entries Entries;
    public required StaticOrder Order;
    public required Standing Standing;
    public bool IsAnew = true; // the walk has begun again, so nothing of the last program can be taken over
    public bool HasOtherTypes = true; // a type is another one
    public bool HasOtherStatics = false; // the walk has come to a static that was not there
    public List<Entry> Rewritten = []; // the entries that are not in the last program as they are now
    public List<int> Left = []; // the functions that these had there
    public int Turn = 0; // of the last writer, see Entry.Noted
    List<Entry> written = []; // those in which something stands
    static readonly Place Nowhere = new Place(0, 0, 0);

    // Whether what is written still holds.
    public static bool Holds(Entry entry, Written? now) => entry.Reading is { } reading && !reading.IsStale && entry.Written == now;

    public void Write(Entry entry, Written? now)
    {
        Empty(entry);
        Rewritten.Add(entry);
        var reading = Declared.Backlog.Begin(entry, 0);
        entry.Reading = reading;
        entry.Written = now;
        if (!entry.IsWritten) written.Add(entry);
        entry.IsWritten = true;
        if (entry.RunsFirst || entry.Source is InitialSource) Order.IsOld = true;
        var to = new EntryWriter { Entries = Entries, Entry = entry, Contents = new Contents { Table = Table, Facts = Declared.Facts, For = reading }, Turn = Turn };
        if (now is { } known && known.IsWrong) Specializer.Note(to, known);
        else Fill(to, now);
        if (now is { } taken && entry.Arguments.Count == 0) taken.Take();
        Standing.See(entry);
    }

    void Fill(EntryWriter to, Written? now)
    {
        var entry = to.Entry;
        switch (entry.Source)
        {
            case MethodSource:
                if (now is { } body) Specializer.Write(to, body, entry.Number, entry.Name);
                else if (entry.Method is { } method) WriteExternal(to, method);
                break;
            case MakerSource:
                if (now is { } maker) Specializer.Write(to, maker, entry.Number, entry.Name);
                break;
            case InitialSource x:
                if (now is not { } initial) break;
                entry.Draft = new DraftStatic(entry.Name, to.Type(x.Field.Type, initial.Name), x.Field.Syntax.Kind == FieldKind.StaticReadonly, InitialText.Of(Declared, x.Field, initial));
                var name = $"initial({entry.Name})";
                Specializer.Write(to, initial, Entries.Functions.NumberOf(name), name);
                break;
            case AnswerSource x: to.Add(entry.Number, new Answers { To = to }.Write(entry.Name, x.Ability, x.Type), null); break;
            case GameSource x: new GameWriter { To = to }.Write(x.Type.Number, entry.Name); break;
            case TypeSource x:
                HasOtherTypes = true;
                entry.Type = AsBefore(entry.Number, new TypeInfo { Name = entry.Name, Shape = new ShapeWriter { To = to }.Write(x.Type) });
                break;
        }
    }

    void WriteExternal(EntryWriter to, Method method)
    {
        var entry = to.Entry;
        if (Declared.Names.Types[method.In.Number] is not { } type) return;
        var name = $"{(type.Space == "" ? "" : $"{type.Space}_")}{Table.NameOf(method.In)}_{method.Name}";
        var parameters = method.Parameters.Select(parameter => Table.Fill(parameter.Type, entry.Arguments));
        if (!method.IsAlone && parameters.Count > 0) name = $"{name}_{Table.Short(parameters[0])}";
        if (method.Kind == MethodKind.Instance) parameters = [Table.MakeDeclared(method.In, entry.Arguments), .. parameters];
        var made = new External
        {
            Name = name,
            IsRuntime = Known.IsOfLibrary(type.Space),
            Parameters = parameters.Select(one => to.Type(one, Nowhere)),
            Result = to.Type(Table.Fill(method.Result, entry.Arguments), Nowhere),
        };
        var last = Entries.Externals.Last(entry.Number);
        entry.External = SameIl.IsExternal(last, made) ? last : made;
    }

    // The very same object as in the last program, when it says the same.
    public TypeInfo AsBefore(int number, TypeInfo made)
    {
        var last = Entries.Types.Last(number);
        return SameIl.IsType(last, made) ? last : made;
    }

    // Nothing stands in it any more.
    public void Empty(Entry entry)
    {
        foreach (var one in entry.Functions) Left.Add(one.Number);
        Clear(entry);
        Turn++;
    }

    void Clear(Entry entry)
    {
        Declared.Backlog.Drop(entry.Reading);
        entry.Reading = null;
        entry.Written = null;
        entry.Needs = [];
        entry.Faults = null;
        entry.Functions = [];
        entry.Type = null;
        entry.External = null;
        entry.Sets = null;
        entry.Asks = null;
        entry.Calls = null;
        entry.Does = null;
    }

    // Of what is not in the program only the number is kept.
    public void ClearOthers(Walk walk)
    {
        List<Entry> left = [];
        foreach (var entry in written)
            if (walk.HasBeenTo(entry)) left.Add(entry);
            else
            {
                Clear(entry);
                entry.IsWritten = false;
                entry.Static = null;
            }
        written = left;
    }

    // The program has all of them now.
    public void Settle()
    {
        IsAnew = false;
        HasOtherStatics = false;
        Rewritten = [];
        Left = [];
    }
}
