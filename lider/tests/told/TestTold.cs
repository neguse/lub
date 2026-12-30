// What a code window tells, errors and notices, stands below its text.
//   - The text gets lower for it, and as high as before when it is gone
//   - The line with the cursor stays in sight. The text does not move for that where it is in sight anyway, nor where one has scrolled away from it
//   - A press there is none on the text: it moves no cursor, selects nothing, and opens nothing for a number that would stand there
using Lub;
using LiderCore;
using LiderEditor;

class TestTold : IGame
{
    LiderTest lider = new LiderTest { };
    int stage = 0;
    int waited = 0;
    int first = 0;

    public void Init()
    {
        lider.Init(1280, 720);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        waited++;
        // The windows come to their places, and a change has a frame to be drawn
        if (!Test.Failed && waited > (stage == 1 ? 60 : 2))
        {
            waited = 0;
            TestFrame();
            stage++;
        }
        lider.Frame(1.0f / 60);
    }

    void TestFrame()
    {
        if (stage == 0)
        {
            lider.Work().FocusOn(Options.TestFile);
            lider.FocusCode();
            return;
        }
        var view = lider.FocusWindow().Code().View();
        var whole = lider.FocusWindow().PxH;
        switch (stage)
        {
            case 1:
                Test.Check(view.SizeY == whole, $"the text takes {view.SizeY} of {whole} px while nothing is told");
                view.ScrollToTop(1);
                lider.FocusFile().MoveTo(view.LastVisibleLine() - 3, 0);
                break;
            case 2:
                first = view.FirstVisibleLine();
                Tell(1);
                break;
            case 3:
                Test.Check(view.SizeY < whole && view.SizeY > whole - 40, $"the text takes {view.SizeY} of {whole} px while an error is told");
                Test.Check(view.FirstVisibleLine() == first, $"the text moved from line {first} to {view.FirstVisibleLine()}, though the cursor was in sight");
                Tell(3);
                break;
            case 4:
                var cursor = view.Doc.Selected().Line1;
                Test.Check(view.LineY(cursor) + view.LineHeight() <= view.SizeY, $"line {cursor} with the cursor is at {view.LineY(cursor)} of {view.SizeY} px");
                Test.Check(view.FirstVisibleLine() > first, "the text did not move, so the cursor was not at its end");
                PressBelow(view);
                break;
            case 5:
                // The last line of the text is there to be pressed
                var last = view.LastVisibleLine() - 1;
                PressAt(view.ColX(last, 6), view.LineY(last) + view.LineHeight() / 2);
                Test.Check(lider.FocusFile().Line() == last - 1, $"a press on line {last} went to line {lider.FocusFile().Line() + 1}");
                Tell(0);
                break;
            case 6:
                Test.Check(view.SizeY == whole, $"the text takes {view.SizeY} of {whole} px when the errors are gone");
                view.Scroll(-10);
                break;
            case 7:
                first = view.FirstVisibleLine();
                Test.Check(first > view.Doc.Selected().Line1, "the cursor is still in sight");
                Tell(3);
                break;
            default:
                Test.Check(view.SizeY < whole && view.FirstVisibleLine() == first, $"an error moved the text from line {first} to {view.FirstVisibleLine()}, away from where one looks");
                Test.Pass();
                break;
        }
    }

    // The file has so many errors
    void Tell(int errors)
    {
        List<BuildError> all = [];
        for (var i = 0; i < errors; i++)
            all.Add(new BuildError(Options.TestFile, 4 + i, 1, $"error {i}"));
        lider.Work().TakeErrors(all);
    }

    // Presses where the numbers of the lines below would be, and those of the lines themselves
    void PressBelow(DocView view)
    {
        var before = view.Doc.Selected();
        List<float> places = [view.GutterWidth() / 2, view.ColX(before.Line1, 22)];
        for (var y = view.SizeY + 2; y < lider.FocusWindow().PxH - 2; y += 5)
            foreach (var x in places)
            {
                PressAt(x, y);
                Test.Check(view.Doc.Selected() == before, $"a press at {x}, {y}, below the text, went to line {lider.FocusFile().Line() + 1}");
                Test.Check(lider.Opened() == null, $"a press at {x}, {y}, below the text, opened a number");
            }
    }

    void PressAt(float x, float y)
    {
        var at = lider.WindowPx(x, y);
        lider.MouseMove(at.X, at.Y);
        lider.Click(at.X, at.Y);
    }
}
