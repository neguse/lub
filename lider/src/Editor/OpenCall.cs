// What a call takes while the user writes its arguments: its parameters, above the line with its (, and what is to be said about the one that is written now.
// The text tells which ( is open and which argument stands behind it. tcs tells what is taken there. It is asked once for each argument, because the
// types of the next one can follow from what is written of the others.
using LiderCore;

namespace LiderEditor;

// An argument in the doc of View: the ( at Line, Col is open, Number arguments stand between that and the cursor, and Name is written in front of its value ("" without one)
record struct Argument(DocView View, int Line, int Col, int Number, string Name);

// Where the value of an argument begins, or can begin
record struct ArgumentPlace(Argument Argument, int Line, int Col);

// A token of the text, and where it begins
record struct TokenPlace(Token Token, int Line, int Col);

class OpenCall
{
    // The most lines about the parameter that is written now
    const int MaxNotes = 2;
    // So many lines are looked at for the (
    const int Far = 200;

    public required Argument Argument;
    // null if the ( is none of a call
    public required CodeCall? Call;
    // How often tcs had been asked when it said this
    public required int Asked;
    // Whether the user closed it. It does not come back for the same (
    bool isClosed = false;
    // The text and the cursor for which Argument was found
    int change = -1;
    Selection cursor = new Selection(0, 0, 0, 0);

    // Beginning -------------------------------------------------------------------

    // The one for the argument in which the cursor of view stands (null if it is in none)
    public static OpenCall? At(Editor editor, DocView view) =>
        PlaceIn(view) is { } place ? new OpenCall { Argument = place.Argument, Call = editor.CallAt(view, place.Line, place.Col), Asked = editor.Asked } : null;

    // Follows the cursor into other arguments and out of them. false if it is in none, and if nothing is known of the call
    public bool Follow(Editor editor)
    {
        var view = Argument.View;
        if (change == view.Doc.ChangeId() && cursor == view.Doc.Selected() && view.Doc.SelectionCount() == 1)
            return true;
        change = view.Doc.ChangeId();
        cursor = view.Doc.Selected();
        if (PlaceIn(view) is not { } place)
            return false;
        if (place.Argument == Argument)
            return true;
        if (Call == null)
            return false;
        isClosed = isClosed && place.Argument.Line == Argument.Line && place.Argument.Col == Argument.Col;
        Argument = place.Argument;
        if (isClosed)
            return true;
        Call = editor.CallAt(view, place.Line, place.Col);
        Asked = editor.Asked;
        return true;
    }

    // The argument in which the cursor stands. null with several cursors or a selection
    static ArgumentPlace? PlaceIn(DocView view)
    {
        var cursor = view.Doc.Selected();
        if (view.Bar || !view.Doc.Highlighter.CSharp || view.Doc.SelectionCount() != 1 || cursor.Line1 != cursor.Line2 || cursor.Col1 != cursor.Col2)
            return null;
        // How many ) ] and } have been passed whose other end has not, and how many commas
        var depth = 0;
        var number = 0;
        // The first tokens of the argument that have been passed, the first one in front, up to 3
        List<TokenPlace> front = [];
        for (var line = cursor.Line1; line >= Math.Max(1, cursor.Line1 - Far); line--)
        {
            List<Token> tokens = view.Doc.Highlighter.TokensOf(view.Doc.Lines, line);
            var end = tokens.Sum(token => token.Text.ByteCount()) + 1;
            for (var i = tokens.Count - 1; i >= 0; i--)
            {
                var col = end - tokens[i].Text.ByteCount();
                var isBehind = line == cursor.Line1 && col >= cursor.Col1;
                end = col;
                if (isBehind || tokens[i].Kind == TokenKind.Space || tokens[i].Kind == TokenKind.Comment)
                    continue;
                var text = tokens[i].Kind == TokenKind.Mark ? tokens[i].Text : "";
                if (text == ")" || text == "]" || text == "}")
                    depth++;
                else if (depth > 0 && (text == "(" || text == "[" || text == "{"))
                    depth--;
                else if (depth == 0 && (text == "{" || text == ";"))
                    return null;
                else if (depth == 0 && text == "(")
                    return Of(new Argument(view, line, col, number, ""), front, cursor);
                else if (depth == 0 && text == ",")
                {
                    number++;
                    continue;
                }
                else if (depth == 0 && text == "[")
                    number = 0;
                if (depth == 0 && number == 0)
                    front = [new TokenPlace(tokens[i], line, col), .. front.Take(2)];
            }
        }
        return null;
    }

    // The place of the argument that begins with these tokens, up to the cursor
    static ArgumentPlace Of(Argument argument, List<TokenPlace> front, Selection cursor)
    {
        var isNamed = front.Count > 1 && front[0].Token.Kind == TokenKind.Name && front[1].Token.Text == ":";
        var first = isNamed ? 2 : 0;
        var (line, col) = first < front.Count ? (front[first].Line, front[first].Col) : (cursor.Line1, cursor.Col1);
        return new ArgumentPlace(argument with { Name = isNamed ? front[0].Token.Text : "" }, line, col);
    }

    // Seeing ----------------------------------------------------------------------

    public bool IsShown() => Call != null && !isClosed;

    // false if it is not seen
    public bool Close()
    {
        if (!IsShown())
            return false;
        isClosed = true;
        return true;
    }

    // Everything that decides how it is drawn, in one text
    public string Look() => IsShown() ? $"{Asked}" : "";

    // Where it stands in its view (null if it is not seen, also where the view has no room for it): above the line with the (, whose ( is below its own, and below
    // the line with the cursor if that is too high up
    public Area? Where()
    {
        if (!IsShown() || Call is not { } call)
            return null;
        var view = Argument.View;
        var lh = view.LineHeight();
        var cell = view.Metrics.CellW;
        var rows = RowsOf(call, CellsIn(view));
        var notes = NotesOf(call, CellsIn(view));
        var most = 0;
        foreach (var row in rows)
            most = Math.Max(most, row.Sum(part => Cells.Of(part.Text)));
        foreach (var note in notes)
            most = Math.Max(most, Cells.Of(note));
        var width = most * cell + Style.PaddingX * 2;
        var height = (rows.Count + notes.Count) * lh;
        var x = Math.Clamp(view.ColX(Argument.Line, Argument.Col) - Cells.Of(call.Name) * cell - Style.PaddingX, 0, Math.Max(0, view.SizeX - width));
        var above = view.LineY(Argument.Line) - height;
        var below = view.LineY(view.Doc.Selected().Line1) + lh;
        return above >= 0 ? new Area(x, above, width, height) : below + height <= view.SizeY ? new Area(x, below, width, height) : null;
    }

    static int CellsIn(DocView view) => Math.Clamp((int)((view.SizeX - Style.PaddingX * 2) / view.Metrics.CellW), 1, Completion.MaxCells);

    // Drawing ---------------------------------------------------------------------

    public void Draw(DrawList list)
    {
        if (Where() is not { } area || Call is not { } call)
            return;
        var view = Argument.View;
        var lh = view.LineHeight();
        var y = area.Y;
        list.PushClip(area.X, area.Y, area.W, area.H);
        list.Rect(area.X, area.Y, area.W, area.H, Style.Background3);
        foreach (var row in RowsOf(call, CellsIn(view)))
        {
            var x = area.X + Style.PaddingX;
            foreach (var part in row)
            {
                if (part.IsNow)
                    list.Rect(x, y, Cells.Of(part.Text) * list.Metrics.CellW, lh, Style.Selection);
                x = list.Text(part.Text, x, y, part.Color);
            }
            y += lh;
        }
        foreach (var note in NotesOf(call, CellsIn(view)))
        {
            _ = list.Text(note, area.X + Style.PaddingX, y, Style.Text);
            y += lh;
        }
        list.PopClip();
    }

    // The call in lines of up to so many columns, broken between the parameters. Those that do not fit into the first line stand a little to the right
    static List<List<CallPart>> RowsOf(CodeCall call, int cells)
    {
        List<CallPart> row = [new CallPart(call.Name, Style.Syntax(TokenColor.Function), false), new CallPart("(", Style.LineNumber2, false)];
        List<List<CallPart>> rows = [row];
        var used = Cells.Of(call.Name) + 1;
        for (var i = 0; i < call.Parameters.Count; i++)
        {
            var behind = i + 1 < call.Parameters.Count ? "," : ")";
            var text = Cells.Fit(call.Parameters[i], cells - Style.TabSize - 1);
            var isFirst = i == 0;
            if (used + Cells.Of(text) + (isFirst ? 1 : 2) > cells && used > Style.TabSize)
            {
                row = [new CallPart(Style.TabText, Style.LineNumber2, false)];
                rows.Add(row);
                used = Style.TabSize;
                isFirst = true;
            }
            if (!isFirst)
                row.Add(new CallPart(" ", Style.LineNumber2, false));
            row.Add(new CallPart(text, i == call.At ? Style.Accent : Style.LineNumber2, i == call.At));
            row.Add(new CallPart(behind, Style.LineNumber2, false));
            used += Cells.Of(text) + (isFirst ? 1 : 2);
        }
        if (call.Parameters.Count == 0)
            row.Add(new CallPart(")", Style.LineNumber2, false));
        if (call.Others > 0)
            row.Add(new CallPart($" +{call.Others}", Style.LineNumber2, false));
        return rows;
    }

    // The `///` lines that speak of the parameter that is written now
    static List<string> NotesOf(CodeCall call, int cells)
    {
        if (call.At < 0)
            return [];
        var declared = call.Parameters[call.At];
        var name = declared.Slice(0, declared.IndexOrNull(" = ") ?? declared.ByteCount());
        name = name.Slice((name.LastIndexOrNull(" ") ?? -1) + 1);
        List<string> notes = [];
        foreach (var line in call.Doc.SplitBy("\n"))
            if (Speaks(line, name))
                notes = [.. notes, .. Cells.Wrap(line, cells)];
        return notes.Take(MaxNotes);
    }

    static bool Speaks(string line, string name)
    {
        for (var at = line.IndexOrNull(name); at is { } found; at = line.IndexOrNull(name, found + 1))
            if (!Lexer.IsNameByte(Str.Byte(line, found - 1)) && !Lexer.IsNameByte(Str.Byte(line, found + name.ByteCount())))
                return true;
        return false;
    }

    // The mouse. x and y are px in view -------------------------------------------

    public bool IsAt(DocView view, float x, float y) => view == Argument.View && Where() is { } area && x >= area.X && x < area.X + area.W && y >= area.Y && y < area.Y + area.H;
}

// A piece of the call that is drawn in one color. IsNow: it is the parameter that is written now
record struct CallPart(string Text, int Color, bool IsNow);
