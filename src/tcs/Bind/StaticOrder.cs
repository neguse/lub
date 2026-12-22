using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Which statics the initial value of each static reads, and by that the order in which they get their values: as they stand in the text, but
// each behind those that it reads.
class StaticOrder
{
    public required DeclarationReader Declared;
    // Whether something that runs before the game does has been written since the last time.
    public bool IsOld = true;
    public List<int> InOrder = []; // their numbers
    public List<Entry> Statics = [];
    public List<Entry> Wrong = []; // those that are only kept and would read one without its value

    // Puts them in order again, if they are others now. What is wrong with them, or null. The first `rooted` of `visited` are those that a new
    // Binder would come to.
    public List<Error>? Find(List<Entry> visited, int rooted)
    {
        List<Entry> now = [];
        List<Entry> asked = [];
        for (var i = 0; i < visited.Count; i++)
            if (visited[i].Source is InitialSource or GameSource)
            {
                now.Add(visited[i]);
                if (i < rooted) asked.Add(visited[i]);
            }
        Wrong = [];
        IsOld = IsOld || now.Count != Statics.Count || now.Any(entry => !entry.IsOrdered);
        foreach (var entry in Statics) entry.IsOrdered = false;
        foreach (var entry in now) entry.IsOrdered = true;
        var inText = InText();
        IsOld = IsOld || !Alike.All(Statics, inText, (one, other) => one == other);
        if (!IsOld) return null;
        Statics = inText;
        for (var i = 0; i < Statics.Count; i++) Statics[i].Place = i;
        foreach (var entry in visited) entry.RunsFirst = false;
        // A game is made when all statics have their values.
        foreach (var entry in Statics) entry.Reads = entry.Source is GameSource ? [] : new Reach { }.Find(entry);
        var wrong = AskTypes(asked);
        if (wrong.Count > 0) return wrong.Select(one => one.Error);
        if (asked.Count < now.Count) Wrong = AskTypes(now).Select(one => one.Entry);
        InOrder = [];
        var isDone = Lists.Repeat(false, Statics.Count);
        for (var i = 0; i < Statics.Count; i++) AddTo(isDone, i);
        return null;
    }

    // The program is written with this order.
    public void Settle()
    {
        IsOld = false;
        Declared.HasOtherOrder = false;
    }

    List<Entry> InText()
    {
        List<Entry> all = [];
        foreach (var type in Declared.Names.InOrder)
            foreach (var field in type.Fields)
                if (field.Entry is { } entry && entry.IsOrdered) all.Add(entry);
        foreach (var type in Declared.Names.InOrder)
            if (type.Game is { } entry && entry.IsOrdered) all.Add(entry);
        return all;
    }

    // C# fills the statics of one type from top to bottom, and those of another type when the first of them is read. Where that would find a
    // static without its value, the program is refused.
    List<Misplaced> AskTypes(List<Entry> asked)
    {
        List<Misplaced> wrong = [];
        var edges = Declared.Names.Types.Select(type => NoEdges());
        foreach (var entry in asked)
            if (FieldOf(entry) is { } field)
                foreach (var read in entry.Reads)
                    if (FieldOf(read) is { } other)
                    {
                        edges[field.In.Number].Add(other.In.Number);
                        if (field.In == other.In && entry.Place <= read.Place) wrong.Add(Reads(entry, field, read, "stands further down and has no value yet; put it above"));
                    }
        var components = Components.Find(edges);
        foreach (var entry in asked)
            if (FieldOf(entry) is { } field)
                foreach (var read in entry.Reads)
                    if (FieldOf(read) is { } other && field.In != other.In && components[field.In.Number] == components[other.In.Number])
                        wrong.Add(Reads(entry, field, read, "is read here, and its type reads statics of this type; put them all into one type"));
        return wrong;
    }

    static List<int> NoEdges() => [];

    static DeclaredField? FieldOf(Entry entry) => entry.Source is InitialSource initial ? initial.Field : null;

    static Misplaced Reads(Entry entry, DeclaredField field, Entry read, string why) => new Misplaced(entry, new Error(field.Syntax.Name.At, $"{read.Name} {why}"));

    // No static reads itself, so each can wait for the ones that it reads.
    void AddTo(List<bool> isDone, int place)
    {
        if (isDone[place]) return;
        isDone[place] = true;
        foreach (var read in Statics[place].Reads) AddTo(isDone, read.Place);
        InOrder.Add(Statics[place].Number);
    }
}

record struct Misplaced(Entry Entry, Error Error);

// Every static that an initial value reads, also through what it calls and the objects it makes.
class Reach
{
    HashSet<Entry> functions = [];
    HashSet<Entry> statics = [];
    List<Entry> open = [];

    public List<Entry> Find(Entry entry)
    {
        open.Add(entry);
        while (open.Count > 0)
        {
            var next = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            next.RunsFirst = true;
            foreach (var need in next.Needs) Add(need.Entry);
        }
        return statics.Items().OrderBy(one => one.Place);
    }

    void Add(Entry entry)
    {
        switch (entry.Source)
        {
            case InitialSource or GameSource: statics.Add(entry); break;
            case MethodSource or MakerSource or AnswerSource:
                if (functions.Contains(entry)) return;
                functions.Add(entry);
                open.Add(entry);
                break;
            case TypeSource: break;
        }
    }
}
