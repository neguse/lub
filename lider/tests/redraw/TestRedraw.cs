// When typing changes only one line, the window's board redraws only the band of the changed line, and the pixels match a full redraw.
// The same editor view is drawn on a board that redrew only the band and on a board drawn fully from scratch, and the textures of the 3 layers are read back and compared.
// Even after waiting without typing for longer than the number of frames after which lub discards unused resources (default 120), a scroll still redraws only a part.
// Scrolling shifts the texture and redraws only the lines that came into view, and the pixels match a board drawn fully from scratch.
// A notice and an error are drawn as soon as they come and are gone as soon as they go, and the one does not hide the other.
// The value of a line that they cover is not drawn, and pressing there does not find it.
// The value stands two characters behind the text as the editor draws it, also when a tab is in that.
// A changed line does not show through a question that covers it.
// The board of a closed window (drawn during the closing animation) keeps its texture even if only Declare is called without redrawing.
using Lub;
using LiderCore;
using LiderEditor;

// What the test draws with, and the boards that all show the same file
class Drawing
{
    public required MonoText Text;
    public required Document Doc;
    // Draws until the glyph atlas has every character
    public required PanelView Warm;
    // Redraws only the lines that changed
    public required PanelView Part;
    // Is drawn once and then only declared, as the board of a window that closes
    public required PanelView Closing;
    // A texture that is dropped and declared again is another one
    public TextureRef? ClosingFace = null;
    // The board of this round that is drawn from scratch
    public PanelView? Whole = null;
}

class TestRedraw : IGame
{
    // More frames than lub keeps what is not declared
    const int LongTime = 150;

    LiderTest lider = new LiderTest { };
    TextureReads reads = new TextureReads { Key = "test_redraw" };
    TraceLog log = new TraceLog { };
    Drawing? made = null;
    int frames = 0;
    int lastVersion = -1;
    int typedAt = 0;
    int comparedAt = 0;
    int scrolledAt = 0;
    // How often the notices or the errors of the board have changed, and the front layer when it had both
    int told = 0;
    Picture withBoth = new Picture(0, 0, 0, 0);

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        frames++;
        if (Test.Failed || frames < 3)
            return;
        Test.Check(frames < 900, "the readback did not arrive");
        if (made is not { } drawing)
        {
            made = Make();
            return;
        }
        var text = drawing.Text;
        var doc = drawing.Doc;
        var part = drawing.Part;
        if (typedAt == 0)
        {
            Ed.Step();
            Ed.Prepare(drawing.Warm, text, log);
            // One more frame without a new glyph, and the atlas is complete
            if (text.Version == lastVersion)
            {
                Ed.Prepare(part, text, log);
                Ed.Prepare(drawing.Closing, text, log);
                drawing.ClosingFace = drawing.Closing.FaceTexture;
                typedAt = frames + 1;
            }
            lastVersion = text.Version;
            return;
        }
        if (frames == typedAt)
        {
            Ed.Put(doc, "1");
            Ed.Step();
            Ed.Prepare(part, text, log);
            Test.Check(text.Version == lastVersion, "typing drew a new glyph");
            Test.Check(part.RedrawnLines == 1, $"typing one character redrew {part.RedrawnLines} lines (-1 is all)");
            CompareWithWhole(drawing, "test_redraw_full");
            return;
        }
        if (comparedAt > 0)
            drawing.Closing.Declare(text);
        Ed.Prepare(part, text, log);
        if (drawing.Whole is { } whole)
            Ed.Prepare(whole, text, log);
        if (!reads.Done())
            return;
        if (comparedAt == 0)
        {
            reads.CheckLayers("redrawing one line");
            comparedAt = frames;
        }
        else if (scrolledAt == 0 && frames >= comparedAt + LongTime)
        {
            Test.Check(drawing.Closing.FaceTexture == drawing.ClosingFace, "the textures of a panel kept by Declare were dropped");
            var top = Ed.FirstLine(doc.View);
            Ed.Scroll(doc.View, -1.3f);
            Ed.Step();
            Ed.Prepare(part, text, log);
            Test.Check(Ed.FirstLine(doc.View) > top, "scrolling did not move the view");
            Test.Check(part.RedrawnLines >= 0, "scrolling redrew everything");
            CompareWithWhole(drawing, "test_redraw_scrolled");
            scrolledAt = frames;
        }
        else if (scrolledAt > 0)
            TellNext(drawing);
    }

    void TellNext(Drawing drawing)
    {
        var part = drawing.Part;
        switch (told)
        {
            case 0:
                reads.CheckLayers("scrolling");
                part.Fields = [new FieldValue { Line = Ed.LastLine(drawing.Doc.View) - 1, Text = "7", Path = "Target.Low" }];
                break;
            case 1:
                reads.CheckLayers("a value came");
                CheckValue(drawing, true);
                part.Notices = ["a notice"];
                break;
            case 2:
                reads.CheckLayers("a notice came");
                CheckValue(drawing, false);
                part.Errors = [new BuildError("Target.cs", 3, 1, "an error")];
                part.ErrorsVersion++;
                break;
            case 3:
                reads.CheckLayers("an error came");
                withBoth = reads.At(2);
                part.Notices = [];
                break;
            case 4:
                reads.CheckLayers("the notice went");
                Test.Check(reads.At(2) != withBoth, "the error hides the notice");
                part.Errors = [];
                part.ErrorsVersion++;
                break;
            case 5:
                reads.CheckLayers("the error went");
                CheckValue(drawing, true);
                TypeTab(drawing);
                break;
            case 6:
                reads.CheckLayers("a tab came");
                Ed.Focus(drawing.Doc.View);
                Ed.ScrollToTop(drawing.Doc.View, 1);
                drawing.Doc.MoveTo(1, 0);
                Ed.Put(drawing.Doc, "1");
                Ed.AskDelete(drawing.Doc.View);
                told++;
                return;
            case 7:
                AskOverChange(drawing);
                return;
            default:
                Test.Check(reads.At(0) == reads.At(1), "the changed line shows through the question");
                Test.Pass();
                return;
        }
        told++;
        Ed.Prepare(part, drawing.Text, log);
        CompareWithWhole(drawing, $"test_redraw_told{told}");
    }

    // Draws the question over a changed line, and over the same line without the change, when the glyph atlas has the characters of the question
    void AskOverChange(Drawing drawing)
    {
        var text = drawing.Text;
        var doc = drawing.Doc;
        var isComplete = text.Version == lastVersion;
        lastVersion = text.Version;
        if (!isComplete)
            return;
        Test.Check(doc.LineChanged(1), "the line behind the question did not change");
        var over = PanelView.Make("test_redraw_over_changed", doc);
        Ed.Prepare(over, text, log);
        Ed.Type("n");
        Ed.Ctrl(Key.Z);
        _ = doc.Sync();
        Test.Check(!doc.LineChanged(1), "undo did not take the change back");
        Ed.AskDelete(doc.View);
        var plain = PanelView.Make("test_redraw_over_plain", doc);
        Ed.Prepare(plain, text, log);
        reads.Ask([TextureReads.Drawn(over.FrontTexture), TextureReads.Drawn(plain.FrontTexture)]);
        told++;
    }

    Drawing Make()
    {
        lider.FocusGame();
        var text = MonoText.Make("test_redraw_mono", "data/UDEVGothic-Regular.ttf", 15);
        var doc = Ed.OpenFile(Options.TestFile, text);
        doc.MoveTo(10, doc.Text(10).ByteCount());
        return new Drawing
        {
            Text = text,
            Doc = doc,
            Warm = PanelView.Make("test_redraw_warm", doc),
            Part = PanelView.Make("test_redraw_partial", doc),
            Closing = PanelView.Make("test_redraw_closing", doc),
        };
    }

    // Whether the value beside its line is to be seen and to be pressed
    void CheckValue(Drawing drawing, bool isThere)
    {
        var view = drawing.Doc.View;
        var line = drawing.Part.Fields[0].Line;
        var body = Ed.Line(view, line);
        var x = Ed.TextX(view) + (Cells.Before(body, body.ByteCount()) + 3) * drawing.Text.CellW;
        var y = Ed.LineY(view, line) + Ed.LineHeight(view) / 2;
        Test.Check(reads.At(6).InkEnd > 0 == isThere, $"the value of line {line}, at {y} of {drawing.Part.PxH} px, is drawn up to column {reads.At(6).InkEnd}");
        Test.Check(drawing.Part.ValueAt(x, y) != null == isThere, $"the value of line {line} is {(isThere ? "not " : "")}found at {x},{y}");
    }

    static void TypeTab(Drawing drawing)
    {
        var view = drawing.Doc.View;
        var line = drawing.Part.Fields[0].Line;
        Ed.SetCursor(view, line, 1);
        Ed.Insert(view, "\t");
        Ed.Step();
        var end = Ed.ColX(view, line, Ed.Line(view, line).ByteCount() + 1) + 2 * drawing.Text.CellW;
        var y = Ed.LineY(view, line) + Ed.LineHeight(view) / 2;
        Test.Check(drawing.Part.ValueAt(end - 6, y) == null && drawing.Part.ValueAt(end + 1, y) != null && drawing.Part.ValueAt(end + 3 * drawing.Text.CellW, y) != null,
            $"the value of a line with a tab does not begin at {end}");
    }

    // Draws another board from scratch and asks for the pixels of it and of the one that redraws a part
    void CompareWithWhole(Drawing drawing, string key)
    {
        var whole = PanelView.Make(key, drawing.Doc);
        whole.Notices = drawing.Part.Notices;
        whole.Errors = drawing.Part.Errors;
        whole.ErrorsVersion = drawing.Part.ErrorsVersion;
        whole.Fields = drawing.Part.Fields;
        Ed.Prepare(whole, drawing.Text, log);
        Test.Check(whole.RedrawnLines == -1, "a new panel did not draw everything");
        drawing.Whole = whole;
        reads.AskLayers(drawing.Part, whole);
    }
}
