using Common;
using Il;
using Shapes;

namespace Bind;

// The walk comes only once to what is wrong with some types inside of something with T's, and says it at the first place that has led there.
// This says it at all the others.
class Elsewhere
{
    public required Walk Walk;
    public required Entries Entries;
    public required Bodies Bodies;

    public void Say(List<Error> errors)
    {
        var leading = FindLeading();
        if (leading.Count == 0) return;
        HashSet<Error> said = [];
        foreach (var error in errors) said.Add(error);
        foreach (var entry in Walk.Visited)
        {
            if (entry.Arguments.Count > 0 || Entries.PieceOf(entry) is not { } piece || Walk.IsLeftOut(entry)) continue;
            if (!entry.Needs.Any(need => leading.Contains(need.Entry))) continue;
            foreach (var need in PlacesIn(entry, piece))
            {
                foreach (var text in WrongFrom(need.Entry, leading))
                {
                    var error = new Error(need.At, text);
                    if (!said.Contains(error)) errors.Add(error);
                    said.Add(error);
                }
            }
        }
    }

    // Everything that the piece uses, at every place where it does. In the Needs each stands only once.
    List<Need> PlacesIn(Entry entry, Piece piece)
    {
        List<Need> all = [];
        if (piece.Reading is not { } before) return all;
        foreach (var need in entry.Needs) all.Add(need with { At = before.Placed(need.At) });
        if (piece.Written is { } written && written.IsTaken) Bodies.Read(piece);
        if (piece.Reading is not { } reading || piece.Written is not { } now) return all;
        foreach (var use in now.Uses.Where(use => use.IsKnown()))
            if (use.Target is Method method) all.Add(new Need(Entries.EntryOfMethod(method, use.Arguments), reading.Placed(use.At)));
            else if (use.Target is Ability ability) all.Add(new Need(Entries.EntryOfAnswer(ability, use.Arguments[0]), reading.Placed(use.At)));
        return all;
    }

    // What is wrong by itself, and all that has its place from where it is asked for and leads there.
    HashSet<Entry> FindLeading()
    {
        HashSet<Entry> leading = [];
        var inside = Walk.Visited.Where(entry => (entry.Arguments.Count > 0 || Entries.PieceOf(entry) == null) && !Walk.IsLeftOut(entry));
        var found = inside.Where(entry => entry.Faults != null);
        if (found.Count == 0) return leading;
        Dictionary<Entry, List<Entry>> users = [];
        foreach (var entry in inside)
            foreach (var need in entry.Needs) users[need.Entry] = Few.With(users.GetOrNull(need.Entry), entry);
        foreach (var entry in found) leading.Add(entry);
        for (var i = 0; i < found.Count; i++)
            foreach (var user in users.GetOrNull(found[i]) ?? [])
            {
                if (leading.Contains(user)) continue;
                leading.Add(user);
                found.Add(user);
            }
        return leading;
    }

    // In the order in which the walk goes, with a list in place of the calls.
    static List<string> WrongFrom(Entry first, HashSet<Entry> leading)
    {
        List<string> texts = [];
        HashSet<Entry> been = [];
        List<Entry> ahead = [first]; // the next one last
        while (ahead.Count > 0)
        {
            var entry = ahead[ahead.Count - 1];
            ahead.RemoveAt(ahead.Count - 1);
            if (!leading.Contains(entry) || been.Contains(entry)) continue;
            been.Add(entry);
            foreach (var fault in entry.Faults ?? []) texts.Add(fault.Text);
            for (var i = entry.Needs.Count - 1; i >= 0; i--) ahead.Add(entry.Needs[i].Entry);
        }
        return texts;
    }
}
