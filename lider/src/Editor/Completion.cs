// The list of the names that can stand where the user types.
// tcs says them, once for each name: which can stand where it begins, the likely ones first. What is typed of it then only picks from them.
using LiderCore;

namespace LiderEditor;

// Where a name begins in the doc of View, or could begin
record struct NamePlace(DocView View, int Line, int Col);

// A row of the list. Methods that share a name are one row, and More tells how many others there are
record struct NameRow(CodeName Name, int More);

class Completion
{
    // The most rows, and the most lines about the chosen one, that are seen at once
    const int MaxRows = 8;
    const int MaxNotes = 4;
    // So few rows are enough below the line when a call is seen above it: the list is next to what is typed then
    const int FewRows = 4;
    // The most columns of a row, the least where `///` lines are to be read, and those between the parameters and the type
    public const int MaxCells = 72;
    const int DocCells = 44;
    const int Gap = 2;

    public required NamePlace Place;
    // What can stand there, and why nothing can where somebody could expect it
    public required List<NameRow> All;
    public required string Why;
    // Whether nothing but a name can stand there, and the call in whose ( ) it is
    public required bool OnlyNames;
    public required CodeCall? Call;
    // How often tcs had been asked when it said these
    public required int Asked;
    // Whether all of them are listed while nothing is typed of the name: behind a point, and when the user asked for it. Elsewhere those that fit are, if only a name can stand there
    public required bool IsForNothing;
    // Whether the cursor was within a name, which is what is changed then, and not in front of one
    public required bool IsWithin;
    // Whether the user closed the list. It does not come back for the same name, unless all that is typed of it is taken away
    bool isClosed = false;
    // Whether the name has been put in
    bool isDone = false;

    // What is typed of the name, the rows that fit it, the best first, the chosen one, and the first that is seen (from 0) where there is room for as many as then.
    // Of names that come by themselves while nothing is typed none is chosen (-1): Enter still breaks the line
    string typed = "";
    public List<NameRow> Rows = [];
    int chosen = -1;
    int first = 0;
    // The part of a row that Scroll has not scrolled yet
    float scrollRest = 0;

    // Where the list and its rows were drawn last, and the most columns that it had: it does not get narrower with every letter
    Area drawn = new Area(0, 0, 0, 0);
    Area drawnRows = new Area(0, 0, 0, 0);
    int widest = 0;
    // What the call takes in whose ( ) the name is, where that is seen in the same view. The list is on the other side of it
    public Area? Beside = null;

    // Beginning -------------------------------------------------------------------

    // The characters in front of a value
    const string Signs = "(,[{=:";

    // The one for the name at the cursor of view, now that the user has typed this character there or taken it away (that of now if it is the same name).
    // null if no name begins or goes on with the character
    public static Completion? After(Editor editor, DocView view, string letter, bool isTaken, Completion? now)
    {
        if (view.Bar || PlaceIn(view) is not { } place)
            return null;
        if (now is { } known && known.MovesTo(place))
            return known;
        var count = view.Doc.Selected().Col1 - place.Col;
        var isName = letter.ByteCount() == 1 && Lexer.IsNameByte(letter.ByteAt(0));
        if (!isName && letter != "." && letter != "\n" && (letter == "" || !Signs.Contains(letter)))
            return null;
        var isBehindPoint = IsBehindPoint(place);
        if (count > 0 ? Lexer.IsDigit(view.Doc.Lines[place.Line - 1].ByteAt(place.Col - 1)) : !isBehindPoint && !IsBehindSign(place))
            return null;
        if (view.Doc.Highlighter.IsInComment(view.Doc.Lines, place.Line, place.Col))
            return null;
        return Begin(editor, place, isBehindPoint, count > (isName && !isTaken ? 1 : 0));
    }

    // The one for the name at the cursor of view, because the user asked for it (null if no name can be typed there)
    public static Completion? At(Editor editor, DocView view) => !view.Bar && PlaceIn(view) is { } place ? Begin(editor, place, true, true) : null;

    static Completion Begin(Editor editor, NamePlace place, bool isForNothing, bool isWithin)
    {
        var names = editor.NamesAt(place.View, place.Line, place.Col);
        var made = new Completion
        {
            Place = place,
            All = RowsOf(names.Names),
            Why = names.Why,
            OnlyNames = names.OnlyNames,
            Call = names.Call,
            Asked = editor.Asked,
            IsForNothing = isForNothing,
            IsWithin = isWithin,
        };
        made.Pick("");
        return made;
    }

    // Whether nothing but spaces is between the two places. The names are the same then, and are those for this one from now on
    bool MovesTo(NamePlace to)
    {
        if (to.View != Place.View || to.Line != Place.Line)
            return false;
        var line = to.View.Doc.Lines[to.Line - 1];
        for (var at = Math.Min(to.Col, Place.Col); at < Math.Max(to.Col, Place.Col); at++)
            if (Str.Byte(line, at - 1) != ' ')
                return false;
        Place = to;
        return true;
    }

    static List<NameRow> RowsOf(List<CodeName> names)
    {
        List<NameRow> rows = [];
        Dictionary<string, int> methods = [];
        foreach (var name in names)
        {
            if (name.Kind == "method" && methods.GetOrNull(name.Name) is { } at)
            {
                rows[at] = rows[at] with { More = rows[at].More + 1 };
                continue;
            }
            if (name.Kind == "method")
                methods[name.Name] = rows.Count;
            rows.Add(new NameRow(name, 0));
        }
        return rows;
    }

    // The name in which the cursor stands, or could begin one (null with several cursors or a selection)
    static NamePlace? PlaceIn(DocView view)
    {
        var cursor = view.Doc.Selected();
        if (view.Doc.SelectionCount() != 1 || cursor.Line1 != cursor.Line2 || cursor.Col1 != cursor.Col2)
            return null;
        return new NamePlace(view, cursor.Line1, Lexer.NameStart(view.Doc.Lines[cursor.Line1 - 1], cursor.Col1 - 1) + 1);
    }

    // Whether a point in front of it asks for a name: that of 1.5 does not, nor do two of them
    static bool IsBehindPoint(NamePlace place)
    {
        var line = place.View.Doc.Lines[place.Line - 1];
        var point = place.Col - 2;
        return Str.Byte(line, point) == '.' && Str.Byte(line, point - 1) != '.' && !Lexer.IsDigit(line.ByteAt(Lexer.NameStart(line, point)));
    }

    // Whether a value begins there: the last character in front of it, on its line or above it, says so
    static bool IsBehindSign(NamePlace place)
    {
        var lines = place.View.Doc.Lines;
        var line = place.Line;
        var text = lines[line - 1].Slice(0, place.Col - 1);
        while (line > 1 && Str.FirstInk(text) < 0)
        {
            line--;
            text = lines[line - 1];
        }
        var last = text.ByteCount() - 1;
        while (last >= 0 && Str.IsSpace(text.ByteAt(last)))
            last--;
        if (last < 0)
            return false;
        var start = Str.CharStart(text, last);
        return Signs.Contains(text.Slice(start, last + 1 - start));
    }

    // Choosing --------------------------------------------------------------------

    // Follows the cursor and the text. false if the name is done, if the cursor has left it, or if its line is out of sight
    public bool Follow()
    {
        if (isDone || PlaceIn(Place.View) is not { } place || place != Place || Place.Line < Place.View.FirstVisibleLine() || Place.Line > Place.View.LastVisibleLine())
            return false;
        var now = Place.View.Doc.GetText(Place.Line, Place.Col, Place.Line, Place.View.Doc.Selected().Col1);
        if (now == typed)
            return true;
        if (now == "" && isClosed)
            return false;
        Pick(now);
        return true;
    }

    // This is typed of the name now
    void Pick(string now)
    {
        typed = now;
        first = 0;
        chosen = now != "" || IsForNothing ? 0 : -1;
        Rows = now != "" ? NameFit.Best(All, now) : IsForNothing ? All : OnlyNames ? All.Where(row => row.Name.Fits) : [];
    }

    // Whether there are names to choose from. A word of the language that is typed whole is meant as such
    bool HasRows() => !isClosed && Rows.Count > 0 && !CSharpSyntax.IsReserved(typed);

    // The row that is chosen (null while none is)
    public NameRow? Chosen() => HasRows() && chosen >= 0 ? Rows[chosen] : null;

    // Whether the list is seen, or why there is none
    public bool IsShown() => HasRows() || !isClosed && All.Count == 0 && Why != "" && (typed != "" || IsForNothing);

    // Goes to the row by steps away, and on at the other end. false if there is no list
    public bool Choose(int by)
    {
        if (!HasRows())
            return false;
        first = First();
        chosen = chosen < 0 ? by > 0 ? 0 : Rows.Count - 1 : (chosen + by + Rows.Count) % Rows.Count;
        return true;
    }

    // Puts the chosen name into the text, or the first one, and what always stands behind it. Returns that ("" if there is nothing, or if it stands there already), and null if there is no list.
    // isRest: only if one is chosen and something is missing from its name
    public string? Complete(bool isRest)
    {
        if (!HasRows() || isRest && (chosen < 0 || Rows[chosen].Name.Name == typed))
            return null;
        var name = Rows[Math.Max(chosen, 0)].Name;
        var doc = Place.View.Doc;
        var line = doc.Lines[Place.Line - 1];
        var end = Place.Col - 1 + typed.ByteCount();
        if (IsWithin)
            end = Lexer.NameEnd(line, end);
        var then = IsThere(name.Then, line.Slice(end)) ? "" : name.Then;
        // What is typed of a name is no text that is taken away
        doc.Quiet = true;
        doc.Remove(Place.Line, Place.Col, Place.Line, end + 1);
        doc.Quiet = false;
        doc.TextInput($"{name.Name}{then}");
        isDone = true;
        return then;
    }

    // Whether the text goes on with the sign of `then`, or with the space if it is nothing else
    static bool IsThere(string then, string text)
    {
        var sign = Str.FirstInk(then);
        return sign < 0 ? text.StartsWith(then) : Str.Byte(text, Str.FirstInk(text)) == then.ByteAt(sign);
    }

    // Closes the list. false if there is none
    public bool Close()
    {
        if (!IsShown())
            return false;
        isClosed = true;
        return true;
    }

    // Seeing ----------------------------------------------------------------------

    // Whether the list stands below the line, or above it because there is more room, where it begins, and how much room there is (px)
    (bool IsBelow, float Y, float H) Room()
    {
        var view = Place.View;
        var top = view.LineY(Place.Line);
        var bottom = top + view.LineHeight();
        var enough = MaxRows + MaxNotes;
        if (Beside is { } call && call.Y < top)
        {
            top = call.Y;
            enough = FewRows;
        }
        else if (Beside is { } other)
            bottom = other.Y + other.H;
        var below = view.SizeY - bottom;
        return below >= Math.Min(top, enough * view.LineHeight()) ? (true, bottom, below) : (false, top, top);
    }

    // The most rows for which there is room. The names go before what there is to say
    int Most() => Math.Clamp((int)(Room().H / Place.View.LineHeight()), 1, MaxRows);

    // The first row that is seen: the chosen one is seen too, and no room stays empty behind the last one
    int First() => Math.Clamp(Math.Min(first, Rows.Count - Most()), Math.Max(0, chosen - Most() + 1), chosen < 0 ? Rows.Count : chosen);

    List<NameRow> SeenRows() => Rows.Skip(First()).Take(Most());

    // The mouse. x and y are px in view -------------------------------------------

    // Whether the list is in front of the text there
    public bool IsAt(DocView view, float x, float y) =>
        IsShown() && view == Place.View && x >= drawn.X && x < drawn.X + drawn.W && y >= drawn.Y && y < drawn.Y + drawn.H;

    // Chooses the name that is there. false if none is
    public bool ChooseAt(float y)
    {
        if (y < drawnRows.Y || y >= drawnRows.Y + drawnRows.H)
            return false;
        chosen = First() + (int)((y - drawnRows.Y) / drawnRows.H * SeenRows().Count);
        return true;
    }

    // The wheel was turned on the list, which goes as far as the text would. The chosen name is always one that is seen, because Enter puts it in
    public void Scroll(float notches)
    {
        var rows = scrollRest - notches * Style.WheelScroll / Place.View.LineHeight();
        var whole = (int)rows;
        scrollRest = rows - whole;
        first = Math.Clamp(First() + whole, 0, Math.Max(0, Rows.Count - Most()));
        if (chosen >= 0)
            chosen = Math.Clamp(chosen, first, Math.Max(first, Math.Min(first + Most(), Rows.Count) - 1));
    }

    // Drawing ---------------------------------------------------------------------

    // Everything that decides how it is drawn, in one text
    public string Look() => IsShown() ? $"{Asked};{typed};{chosen};{First()}" : "";

    // Draws it into its view: the names next to the line, and then what there is to say about the chosen one
    public void Draw(DrawList list)
    {
        if (!IsShown())
            return;
        var view = Place.View;
        var lh = view.LineHeight();
        var (isBelow, edge, room) = Room();
        var top = First();
        var seen = SeenRows();
        foreach (var row in seen)
            widest = Math.Max(widest, Math.Max(CellsOf(row), row.Name.Doc != "" ? DocCells : 0));
        if (seen.Count == 0)
            widest = Cells.Of(Why);
        var cells = Math.Min(Math.Min(widest, MaxCells), (int)((view.SizeX - Style.PaddingX * 2) / list.Metrics.CellW));

        var width = cells * list.Metrics.CellW + Style.PaddingX * 2;
        var x = Math.Clamp(view.ColX(Place.Line, Place.Col) - Style.PaddingX, 0, Math.Max(0, view.SizeX - width));
        var rowsH = seen.Count * lh;
        List<string> notes = seen.Count == 0 ? Cells.Wrap(Why, cells) : Chosen() is { } now ? NotesOf(now, cells, Math.Clamp((int)((room - rowsH) / lh), 0, MaxNotes)) : [];
        var notesH = notes.Count * lh;
        drawnRows = new Area(x, isBelow ? edge : edge - rowsH, width, rowsH);
        drawn = new Area(x, isBelow ? edge : edge - rowsH - notesH, width, rowsH + notesH);

        list.PushClip(drawn.X, drawn.Y, drawn.W, drawn.H);
        list.Rect(drawn.X, drawn.Y, drawn.W, drawn.H, Style.Background3);
        for (var i = 0; i < seen.Count; i++)
        {
            var y = drawnRows.Y + i * lh;
            if (top + i == chosen)
                list.Rect(x, y, width, lh, Style.Selection);
            DrawRow(list, seen[i], new Area(x + Style.PaddingX, y, cells * list.Metrics.CellW, lh), cells);
        }
        for (var i = 0; i < notes.Count; i++)
            _ = list.Text(notes[i], x + Style.PaddingX, (isBelow ? drawnRows.Y + rowsH : drawn.Y) + i * lh, Style.Text);
        if (Rows.Count > seen.Count)
            list.Rect(x + width - Style.ScrollbarSize, drawnRows.Y + rowsH * top / Rows.Count, Style.ScrollbarSize, rowsH * seen.Count / Rows.Count, Style.Scrollbar);
        list.PopClip();
    }

    // The type stands at the right end, whole if there is room for it. What is too long of the parameters is cut
    static void DrawRow(DrawList list, NameRow row, Area area, int cells)
    {
        var free = cells - Cells.Of(row.Name.Name) - Gap;
        var type = Cells.Fit(TypeOf(row.Name), free);
        var parameters = Cells.Fit(ParametersOf(row), free - Cells.Of(type));
        var x = list.Text(row.Name.Name, area.X, area.Y, Style.Syntax(ColorOf(row.Name)));
        _ = list.Text(parameters, x, area.Y, Style.LineNumber2);
        _ = list.TextIn(area, type, Style.LineNumber2, Align.Right);
    }

    static int CellsOf(NameRow row) => Cells.Of(row.Name.Name) + Cells.Of(ParametersOf(row)) + Gap + Cells.Of(TypeOf(row.Name));
    static string ParametersOf(NameRow row) => row.More > 0 ? $"{row.Name.Parameters} +{row.More}" : row.Name.Parameters;
    // Of a name that has no type because it is one, what it is
    static string TypeOf(CodeName name) => name.Type != "" ? name.Type : name.Kind == "built in" ? "" : name.Kind;

    static TokenColor ColorOf(CodeName name) => name.Kind == "method" ? TokenColor.Function : name.Type != "" || name.Kind == "loop" ? TokenColor.Symbol : TokenColor.Type;

    // The parameters if the row has no room for them, and what the `///` lines say, in up to `most` lines
    static List<string> NotesOf(NameRow row, int cells, int most)
    {
        List<string> notes = CellsOf(row) > cells ? Cells.Wrap($"{row.Name.Name}{row.Name.Parameters}", cells) : [];
        foreach (var line in row.Name.Doc.SplitBy("\n"))
            if (line != "")
                notes = [.. notes, .. Cells.Wrap(line, cells)];
        if (most == 0 || notes.Count <= most)
            return notes.Take(most);
        return [.. notes.Take(most - 1), Cells.Fit($"{notes[most - 1]}…", cells)];
    }
}

static class NameFit
{
    // The rows whose names fit what is typed, the best first
    public static List<NameRow> Best(List<NameRow> rows, string typed)
    {
        // Who types no capital means both
        var isCapital = typed != typed.ToLowerAscii();
        List<List<NameRow>> byRank = [[], [], [], []];
        foreach (var row in rows)
            if (RankOf(row.Name.Name, typed, isCapital) is { } rank)
                byRank[rank].Add(row);
        return [.. byRank[0], .. byRank[1], .. byRank[2], .. byRank[3]];
    }

    // 0: the whole name is typed. 1: it begins with what is typed. 2: only if large and small letters are the same. 3: what is typed are the beginnings of its words.
    // null: it does not fit. What stands behind the point of Kind.Bat, and behind the space of new Bat, can also be typed alone
    static int? RankOf(string name, string typed, bool isCapital)
    {
        var last = (name.LastIndexOrNull(".") ?? name.IndexOrNull(" ")) is { } gap ? gap + 1 : 0;
        if (Str.At(name, 0, typed) || Str.At(name, last, typed))
            return name == typed || name.Slice(last) == typed ? 0 : 1;
        if (BeginsWith(name, 0, typed) || BeginsWith(name, last, typed))
            return isCapital ? 2 : 1;
        return HasWords(name, typed) ? 3 : null;
    }

    static bool BeginsWith(string name, int at, string typed)
    {
        if (at + typed.ByteCount() > name.ByteCount())
            return false;
        for (var i = 0; i < typed.ByteCount(); i++)
            if (Small(name.ByteAt(at + i)) != Small(typed.ByteAt(i)))
                return false;
        return true;
    }

    static int Small(int b) => b >= 'A' && b <= 'Z' ? b + 32 : b;

    // Whether the letters of typed are in name in their order, each behind the one before it or where a word begins.
    // It goes through name once: bit n of `found` tells that the first n letters are in what it has passed, and of `last` that the nth is right behind it
    static bool HasWords(string name, string typed)
    {
        var count = typed.ByteCount();
        if (count > 60)
            return false;
        long found = 1;
        long last = 0;
        for (var i = 0; i < name.ByteCount(); i++)
        {
            var from = IsWordStart(name, i) ? found : last;
            last = 0;
            for (var n = 0; n < count && from >> n != 0; n++)
                if ((from >> n & 1) != 0 && Small(name.ByteAt(i)) == Small(typed.ByteAt(n)))
                    last |= 1L << (n + 1);
            found |= last;
        }
        return (found >> count & 1) != 0;
    }

    // Whether a word begins at byte at: D and S of DrawSprite, X and R of XRSpace.. , 2 of Vec2
    static bool IsWordStart(string name, int at)
    {
        int b = name.ByteAt(at);
        if (!Lexer.IsNameByte(b) || b == '_')
            return false;
        if (at == 0)
            return true;
        int before = name.ByteAt(at - 1);
        if (IsCapital(b))
            return !IsCapital(before) || at + 1 < name.ByteCount() && !IsCapital(name.ByteAt(at + 1)) && !Lexer.IsDigit(name.ByteAt(at + 1));
        return Lexer.IsDigit(b) ? !Lexer.IsDigit(before) : !Lexer.IsNameByte(before) || before == '_';
    }

    static bool IsCapital(int b) => b >= 'A' && b <= 'Z';
}
