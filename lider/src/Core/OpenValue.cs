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
    public required ValueKind Kind;
    // What it is called to the user
    public required string Name;
    // Where in its line it stood when it was opened: a pull at the numbers before it does not move the handles
    public required int Start;
    // The numbers that can be pulled one by one, the quaternion that is turned, or the color that is picked
    public List<Dial> Dials = [];
    public Turning? Turn = null;
    public Shades? Picked = null;
    // Which number of the line is the first of a vector or a quaternion
    public int First = 0;
    // What an angle turns around (length 1)
    Vec3 axis = new Vec3(0, 1, 0);
    // The last digit of a vector, which is never less than 1 px of its picture, and px of that for 1 when it was opened: what the hand goes by, however the picture looks later
    public int PictureDigits = 0;
    public float PictureZoom = 1;
    // The text and the cursor when it was opened, or as a pull left them
    string stood = "";
    List<string> lines = [];
    int change = 0;

    public static OpenValue At(Window window, ValuePlace place)
    {
        var doc = window.Code().Doc();
        var text = doc.View.Doc;
        var line = text.ValuesOf(place.Line);
        var part = place.IsColor ? line.Colors[place.Nth] : line.PartOf(place.Nth);
        var isWhole = part.Kind == ValueKind.Color || part.Kind == ValueKind.Vector || part.Kind == ValueKind.Quaternion;
        var opened = new OpenValue
        {
            Window = window,
            Doc = doc,
            Place = place,
            Kind = part.Kind,
            Name = isWhole ? LineValues.NameOfWhole(text.Lines, place.Line, part) : LineValues.NameOf(text.Lines, place.Line, place.Nth),
            Start = place.IsColor ? part.Start : line.Numbers[place.Nth].Start,
            First = part.First,
        };
        switch (part.Kind)
        {
            case ValueKind.Color:
                opened.Picked = Shades.Of(line.TextOf(part), line.ColorOf(part));
                break;
            case ValueKind.Quaternion:
                opened.Turn = Turning.Of(line.TextOf(part), line.QuaternionAt(part.First));
                break;
            case ValueKind.Vector:
                opened.Dials = [Dial.Of(line, part.First), Dial.Of(line, part.First + 1), Dial.Of(line, part.First + 2)];
                foreach (var dial in opened.Dials)
                    opened.PictureDigits = Math.Max(opened.PictureDigits, dial.Digits);
                opened.PictureZoom = SmallPicture.FitFor(opened.Vector().Length(), opened.PictureDigits);
                break;
            default:
                opened.Dials = [Dial.Of(line, place.Nth)];
                opened.axis = (line.AxisOf(place.Nth) ?? opened.axis).Normalize();
                break;
        }
        opened.Stay();
        return opened;
    }

    // Whether a small picture with arrows or rings belongs to it
    public bool HasPicture() => Kind == ValueKind.Vector || Kind == ValueKind.Quaternion || Kind == ValueKind.Angle;

    public Vec3 Vector() => new Vec3((float)Dials[0].Value, (float)Dials[1].Value, (float)Dials[2].Value);

    // What ring nth turns around
    public Vec3 AxisAt(int nth) => Turn != null ? SmallPicture.AxisOf(nth) : axis;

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
        if (Turn is { } turn)
        {
            if (First + 4 > line.Numbers.Count)
                return false;
            turn.Take(line.TextOf(line.PartOf(First)), line.QuaternionAt(First));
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
            Start = line.Colors[Place.Nth].Start;
        }
        else
            Place = Place with { Line = at };
        lines = now;
        change = Doc.View.Doc.ChangeId();
        return true;
    }

    // Where in its line the text stands that a pull writes anew: one number, or all numbers of a color or a quaternion (null)
    public (int Start, int End) Stands(Dial? dial)
    {
        var line = Values();
        if (dial is { } one)
            return (line.Numbers[one.Nth].Start, line.Numbers[one.Nth].End);
        var whole = Place.IsColor ? line.Colors[Place.Nth] : line.PartOf(First);
        return (whole.From, whole.To);
    }

    // The text that stood there when it was opened
    public string Back(Dial? dial) => dial is { } one ? one.Back() : Picked is { } shades ? shades.Back() : Turn is { } turn ? turn.Back() : "";
}
