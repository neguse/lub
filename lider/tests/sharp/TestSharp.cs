// Raising the text density makes the layer textures of the window's board an integer multiple, keeps the columns and line height in the window unchanged, and draws characters more finely in the same places.
// Even on a board with raised density, redrawing only the band of the typed line and scrolling give the same pixels as a board drawn fully from scratch.
using Lub;
using LiderCore;
using LiderEditor;

// The text in both densities, and the boards that all show the same file
class Drawing
{
    public required MonoText Coarse;
    public required MonoText Fine;
    public required Document Doc;
    public required PanelView Low;
    // In the fine density, redraws only the lines that changed
    public required PanelView Part;
    // The board of this round that is drawn from scratch
    public PanelView? Whole = null;
}

class TestSharp : IGame
{
    const int Density = 2;

    LiderTest lider = new LiderTest { };
    TextureReads reads = new TextureReads { Key = "test_sharp" };
    TraceLog log = new TraceLog { };
    Drawing? made = null;
    int frames = 0;
    int lastVersion = -1;
    int step = 0;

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
        Test.Check(frames < 1200, "the readback did not arrive");
        if (made is not { } drawing)
        {
            made = Make();
            return;
        }
        var doc = drawing.Doc;
        var fine = drawing.Fine;
        var part = drawing.Part;
        Ed.Step();
        _ = drawing.Low.Prepare(doc, drawing.Coarse, log);
        _ = part.Prepare(doc, fine, log);
        if (drawing.Whole is { } whole)
            _ = whole.Prepare(doc, fine, log);
        if (step == 0)
        {
            // Draw until the glyph atlas is complete, and redraw on the frame where the atlas arrives
            if (fine.Version == lastVersion)
            {
                reads.Ask([TextureReads.Drawn(drawing.Low.FaceTexture), TextureReads.Drawn(part.FaceTexture)]);
                step = 1;
            }
            lastVersion = fine.Version;
            return;
        }
        if (!reads.Done())
            return;
        if (step == 1)
        {
            var low = reads.At(0);
            var high = reads.At(1);
            Test.Check(low.Width == PanelView.BasePxW, $"the coarse texture is {low.Width} wide");
            Test.Check(high.Width == PanelView.BasePxW * Density, $"the fine texture is {high.Width} wide");
            Test.Check(low.InkEnd > 40, "the coarse panel drew nothing");
            // The character at the right edge appears in the same place (doubled in texture px, off by a few px due to differences in glyph shapes)
            Test.Check(Math.Abs(high.InkEnd - low.InkEnd * Density) <= 6, $"text ends at {high.InkEnd} and {low.InkEnd}");
            doc.Type("1");
            Ed.Step();
            _ = part.Prepare(doc, fine, log);
            Test.Check(part.RedrawnLines == 1, $"typing one character redrew {part.RedrawnLines} lines (-1 is all)");
            CompareWithWhole(drawing, "test_sharp_full");
            step = 2;
        }
        else if (step == 2)
        {
            reads.CheckLayers("typing");
            var top = Ed.FirstLine(doc.Id);
            Ed.Scroll(doc.Id, -1.3f);
            Ed.Step();
            _ = part.Prepare(doc, fine, log);
            Test.Check(Ed.FirstLine(doc.Id) > top, "scrolling did not move the view");
            Test.Check(part.RedrawnLines >= 0, "scrolling redrew everything");
            CompareWithWhole(drawing, "test_sharp_scrolled");
            step = 3;
        }
        else
        {
            reads.CheckLayers("scrolling");
            Test.Pass();
        }
    }

    Drawing Make()
    {
        Test.Check(PanelView.DensityFor(720) == 1, "720p should not raise the density");
        Test.Check(PanelView.DensityFor(1080) == 2, "1080p should double the density");
        Test.Check(PanelView.DensityFor(2160) == 3, "2160p should triple the density");
        Test.Check(PanelView.DensityFor(8640) == 3, "the density should be capped");
        var ttf = "data/UDEVGothic-Regular.ttf";
        var coarse = MonoText.Make("test_sharp_coarse", ttf, 15);
        var fine = MonoText.Make("test_sharp_fine", ttf, 15, Density);
        Test.Near(fine.CellW, coarse.CellW, "the cell width");
        Test.Near(fine.LineH, coarse.LineH, "the line height");
        var doc = Ed.OpenFile(Options.TestFile, coarse);
        doc.MoveTo(1, doc.Text(1).ByteCount());
        return new Drawing
        {
            Coarse = coarse,
            Fine = fine,
            Doc = doc,
            Low = PanelView.Make("test_sharp_low", doc.Id),
            Part = PanelView.Make("test_sharp_partial", doc.Id),
        };
    }

    // Draws another board from scratch and asks for the pixels of it and of the one that redraws a part
    void CompareWithWhole(Drawing drawing, string key)
    {
        var whole = PanelView.Make(key, drawing.Doc.Id);
        _ = whole.Prepare(drawing.Doc, drawing.Fine, log);
        drawing.Whole = whole;
        reads.AskLayers(drawing.Part, whole);
    }
}
