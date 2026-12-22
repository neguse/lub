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
            // Its Needs have each only once.
            if (piece.Written is { } written && written.IsTaken) Bodies.Read(piece);
            if (piece.Reading is not { } reading) continue;
            List<Need> all = [.. entry.Needs];
            foreach (var use in piece.Written is { } now ? now.Uses : [])
                if (use.Target is Method method) all.Add(new Need(Entries.EntryOfMethod(method, use.Arguments), use.At));
                else if (use.Target is Ability ability) all.Add(new Need(Entries.EntryOfAnswer(ability, use.Arguments[0]), use.At));
            foreach (var need in all)
            {
                List<string> texts = [];
                FindWrong(need.Entry, leading, [], texts);
                foreach (var text in texts)
                {
                    var error = new Error(reading.Placed(need.At), text);
                    if (!said.Contains(error)) errors.Add(error);
                    said.Add(error);
                }
            }
        }
    }

    // What is wrong by itself, and all that has its place from where it is asked for and leads there.
    HashSet<Entry> FindLeading()
    {
        HashSet<Entry> leading = [];
        var inside = Walk.Visited.Where(entry => (entry.Arguments.Count > 0 || Entries.PieceOf(entry) == null) && !Walk.IsLeftOut(entry));
        foreach (var entry in inside)
            if (entry.Faults != null) leading.Add(entry);
        var before = 0;
        while (before < leading.Count)
        {
            before = leading.Count;
            foreach (var entry in inside)
                if (entry.Needs.Any(need => leading.Contains(need.Entry))) leading.Add(entry);
        }
        return leading;
    }

    static void FindWrong(Entry entry, HashSet<Entry> leading, HashSet<Entry> been, List<string> texts)
    {
        if (!leading.Contains(entry) || been.Contains(entry)) return;
        been.Add(entry);
        foreach (var fault in entry.Faults ?? []) texts.Add(fault.Text);
        foreach (var need in entry.Needs) FindWrong(need.Entry, leading, been, texts);
    }
}
