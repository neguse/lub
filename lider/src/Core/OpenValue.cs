// A value of the source whose handles are open, and what a pull at one of them does to its line. Only the text is known here: where the handles are seen is in HandleView.
using Lub;
using LiderEditor;

namespace LiderCore;

// Number nth of a line (from 1)
record struct ValuePlace(int Line, int Nth);

class OpenValue
{
    public required Window Window;
    public required Document Doc;
    public required int Line;
    // What it is called to the user
    public required string Name;
    // The numbers that can be pulled one by one
    public required List<Dial> Dials;
    // The text and the cursor when it was opened, or as a pull left them. Who goes on with the text has done with the handles
    string stood = "";

    public static OpenValue At(Window window, ValuePlace place)
    {
        var doc = window.Code().Doc();
        var opened = new OpenValue
        {
            Window = window,
            Doc = doc,
            Line = place.Line,
            Name = LineValues.NameOf(doc.View.Doc.Lines, place.Line, place.Nth),
            Dials = [Dial.Of(doc.View.Doc.ValuesOf(place.Line), place.Nth)],
        };
        opened.Stay();
        return opened;
    }

    public LineValues Values() => Doc.View.Doc.ValuesOf(Line);

    // What happened to the text up to now was done by the handles
    public void Stay()
    {
        stood = State();
    }

    public bool IsLeft() => stood != State();

    string State() => $"{Doc.View.Doc.ChangeId()} {Doc.View.Doc.Selections.Select(at => $"{at}").Join(" ")}";

    // Takes the numbers that stand in the text now. held is not one of them while it is pulled. false if they are gone
    public bool Follow(Dial? held)
    {
        if (Line > Doc.LineCount())
            return false;
        var numbers = Values().Numbers;
        foreach (var dial in Dials)
        {
            if (dial.Nth >= numbers.Count)
                return false;
            if (dial != held && dial.Text != numbers[dial.Nth].Text)
                dial.Take(numbers[dial.Nth]);
        }
        return true;
    }
}

// What is pulled now
class Pull
{
    public required Dial Dial;
    // The line and the number of the text when it was taken
    public required LineValues Was;
    public required int Change;
    // Whether it ever had another number since then: the game runs the text of the window from there on. And the names to which its line gave one (LineValues.ChangedFrom)
    public bool IsChanged = false;
    public List<string> Changed = [];
    // Whether the window of lider had the focus of the system in the last frame
    public bool HadFocus = false;
}

// How a pull stands: it goes on, it was saved (or an undo of it was), or the line is as it was before
enum PullState { On, Saved, Back }

// A line that a pull has changed. Names are those to which it gave another number (LineValues.ChangedFrom)
record struct LineChange(Document Doc, int Line, List<string> Names, PullState State);
