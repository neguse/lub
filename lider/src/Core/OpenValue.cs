// A value of the source whose handles are open. Only the text is known here: where the handles are seen is in HandleView.
using Lub;
using LiderEditor;

namespace LiderCore;

// Number nth, or color nth, of a line (from 1)
record struct ValuePlace(int Line, int Nth, bool IsColor);

class OpenValue
{
    public required Window Window;
    public required Document Doc;
    public required ValuePlace Place;
    // What it is called to the user
    public required string Name;
    // The numbers that can be pulled one by one, or the color that can be picked
    public List<Dial> Dials = [];
    public Shades? Picked = null;
    // The text and the cursor when it was opened, or as a pull left them
    string stood = "";
    List<string> lines = [];
    int change = 0;

    public static OpenValue At(Window window, ValuePlace place)
    {
        var doc = window.Code().Doc();
        var text = doc.View.Doc;
        var line = text.ValuesOf(place.Line);
        var name = place.IsColor ? LineValues.NameOfColor(text.Lines, place.Line, line.Colors[place.Nth]) : LineValues.NameOf(text.Lines, place.Line, place.Nth);
        var opened = new OpenValue { Window = window, Doc = doc, Place = place, Name = name };
        if (place.IsColor)
            opened.Picked = Shades.Of(line.TextOf(line.Colors[place.Nth]), line.ColorOf(line.Colors[place.Nth]));
        else
            opened.Dials = [Dial.Of(line, place.Nth)];
        opened.Stay();
        return opened;
    }

    public LineValues Values() => Doc.View.Doc.ValuesOf(Place.Line);

    // What happened to the text up to now was done by the handles
    public void Stay()
    {
        stood = State();
        lines = Doc.Lines();
        change = Doc.View.Doc.ChangeId();
    }

    // Whether somebody goes on with the text, who has done with the handles of a number. A color stays open: it is looked at while the rest is written
    public bool IsLeft() => Picked == null && stood != State();

    string State() => $"{Doc.View.Doc.ChangeId()} {Doc.View.Doc.Selections.Select(at => $"{at}").Join(" ")}";

    // Takes what stands in the text now. held is not taken while it is pulled. false if the value is gone
    public bool Follow(Dial? held)
    {
        if (!FollowLines())
            return false;
        var line = Values();
        if (Picked is { } shades)
        {
            var color = line.Colors[Place.Nth];
            shades.Take(line.TextOf(color), line.ColorOf(color));
        }
        foreach (var dial in Dials)
        {
            if (dial.Nth >= line.Numbers.Count)
                return false;
            if (dial != held && dial.Text != line.Numbers[dial.Nth].Text)
                dial.Take(line.Numbers[dial.Nth]);
        }
        return true;
    }

    // Finds the line and the color again after the text was edited. false if that can not be told
    bool FollowLines()
    {
        if (change == Doc.View.Doc.ChangeId())
            return true;
        var now = Doc.Lines();
        var (head, tail) = LineDiff.CommonEnds(lines, now);
        var at = Place.Line > lines.Count - tail ? Place.Line + now.Count - lines.Count : Place.Line;
        if (at > now.Count)
            return false;
        if (Place.IsColor)
        {
            var before = LineValues.Of(lines[Place.Line - 1], LineState.Code);
            var line = Doc.View.Doc.ValuesOf(at);
            // Another color may be written in front of it
            var nth = line.Colors.Count - (before.Colors.Count - Place.Nth);
            var isBehind = nth >= 0 && now[at - 1].Slice(line.Colors[nth].Start) == lines[Place.Line - 1].Slice(before.Colors[Place.Nth].Start);
            if (!isBehind && line.Colors.Count != before.Colors.Count)
                return false;
            Place = new ValuePlace(at, isBehind ? nth : Place.Nth, true);
        }
        else
            Place = Place with { Line = at };
        lines = now;
        change = Doc.View.Doc.ChangeId();
        return true;
    }

    // Where in its line the text stands that a pull writes anew
    public (int Start, int End) Stands(int nth)
    {
        var line = Values();
        return Picked != null ? (line.Colors[Place.Nth].From, line.Colors[Place.Nth].To) : (line.Numbers[Dials[nth].Nth].Start, line.Numbers[Dials[nth].Nth].End);
    }

    // The text that stood there when it was opened
    public string Back(int nth) => Picked is { } shades ? shades.Back() : Dials[nth].Back();
}
