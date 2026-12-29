// Alt+D (game:compare) shows the saved version and the draft version of the game side by side (DraftGame).
//   - The backdrop screen is split evenly into left and right, with the saved version on the left and the draft version on the right
//   - The draft version copies the saved version's state when it starts, and afterwards advances by the same frames (the counts match)
//   - Text rewritten without saving goes only into the draft version (the saved version and the file on disk do not change)
//   - Unsaved text of a file that is none of the game's sources does not reach it
//   - While the game is paused, the picture of the draft version stays as it was drawn, also when its window takes another number of px
//   - If the draft version cannot be compiled, its tag says it is showing "最後に通った版"
//   - The version whose values lider looks at becomes the version of the game image window that last had focus
//   - Calling it again, or the draft version's close mark, goes back to the saved version only
using Lub;
using LiderCore;
using LiderEditor;

class TestCompare : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    int copiedAt = 0;
    int savedBefore = 0;
    int draftBefore = 0;
    int pictureW = 0;
    Window? moved = null;
    Document? doc = null;

    public void Init()
    {
        lider.Init(640, 360, overlay: true);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        lider.Frame(dt);
        // Wait for the game build
        if (lider.GameFrames() == 0)
            return;
        frames++;
        Test.Check(frames < 1200, $"stopped at stage {stage}");
        var w = lider.Work();
        if (stage == 0 && SavedCount() >= 30)
        {
            lider.Run("game:compare");
            stage = 1;
        }
        else if (stage == 1 && lider.DraftCopies() > 0)
        {
            var windows = lider.Backdrop().Windows;
            Test.Check(windows.Count == 2, $"want 2 game windows, got {windows.Count}");
            var left = LiderTest.WholeOf(windows[0]);
            var right = LiderTest.WholeOf(windows[1]);
            Test.Check(left.W > 0 && Math.Abs(left.W - right.W) <= 1 && left.X < right.X && Math.Abs(left.X + left.W - right.X) <= 1,
                $"the windows are not side by side: {left.X}+{left.W} and {right.X}+{right.W}");
            // While side by side, both images get a title band, and each image fits below it
            var body = LiderTest.ContentOf(windows[1]);
            Test.Check(windows[0].TitleBar > 0 && body.Y == right.Y + windows[1].TitleBar && Math.Abs(body.H + windows[1].TitleBar - right.H) <= 1,
                $"the picture is not under the title bar: {body.Y}+{body.H} in {right.Y}+{right.H}");
            copiedAt = SavedCount();
            stage = 2;
        }
        else if (stage == 2)
        {
            // The frame after the copy (where both have advanced 1 frame)
            var draft = DraftCount();
            var saved = SavedCount();
            Test.Check(draft >= 30 && draft == saved, $"the draft is not in step with the saved version: draft {draft}, saved {saved} (copied at {copiedAt})");
            w.FocusOn(Options.TestFile);
            doc = w.Focus();
            Ed.Retype(doc ?? throw new Exception("no doc"), "return 1;", "1", "100");
            List<string> others = ["work/notes.txt", "work/TestCompare.cs"];
            foreach (var other in others)
                Ed.Retype(w.Open(other), "TestCompare", "TestCompare", "not a program");
            stage = 3;
        }
        else if (stage == 3 && lider.DraftStatus().Reloads > 0)
        {
            savedBefore = SavedCount();
            draftBefore = DraftCount();
            frames = 0;
            stage = 4;
        }
        else if (stage == 4 && frames == 10)
        {
            var saved = SavedCount() - savedBefore;
            var draft = DraftCount() - draftBefore;
            Test.Check(saved > 0 && saved < 20, $"the saved version should keep its speed: {saved} in 10 frames");
            Test.Check(draft >= 500, $"the draft should run the unsaved edit: {draft} in 10 frames");
            var d = doc ?? throw new Exception("no doc");
            Test.Check(d.Dirty(), "the edit should stay unsaved");
            Test.Check(Test.FileText(Options.TestFile).Contains("return 1;"), "the file on disk changed");
            Test.Check(lider.DraftLabel() == "編集中", $"label {lider.DraftLabel()}");
            lider.TogglePause();
            pictureW = lider.DraftPictureW();
            // On the code screen its picture has the size of a panel
            var beside = lider.Backdrop().Windows[1];
            moved = beside;
            lider.MoveToNextScreen(beside);
            stage = 41;
        }
        else if (stage == 41)
        {
            Test.Check(lider.DraftPictureW() == pictureW, $"the picture of the paused draft was remade: {pictureW} px wide, then {lider.DraftPictureW()}");
            lider.TogglePause();
            stage = 42;
        }
        else if (stage == 42)
        {
            var window = moved ?? throw new Exception("no draft window");
            var px = (int)(window.Size.X * PanelView.BasePxW / PanelView.BaseW);
            Test.Check(px != pictureW && lider.DraftPictureW() == px, $"the picture of the running draft is {lider.DraftPictureW()} px wide, want {px} (it was {pictureW} beside the saved version)");
            w.MoveTo(window, lider.Backdrop());
            Ed.Retype(doc ?? throw new Exception("no doc"), "return 100;", "100", "100 +");
            stage = 5;
        }
        else if (stage == 5 && lider.DraftStatus().BuildErrors.Count > 0)
        {
            Test.Check(lider.DraftLabel() == "編集中 (変換エラー: 最後に通った版)", $"label {lider.DraftLabel()}");
            // Pressing the draft version's title moves focus to it, and pressing its close mark stops the side-by-side view. The saved version's title has no close mark
            var saved = LiderTest.WholeOf(lider.Backdrop().Windows[0]);
            var draft = LiderTest.WholeOf(lider.Backdrop().Windows[1]);
            // On a small display the Code window overlaps the game image's title, so move the Code screen down out of the way (the nearer title gets pressed first)
            w.CodeScreen.Shift(0, -3);
            // The right end is the move-to-Space mark, so press to its left
            var bar = lider.Backdrop().Windows[0].TitleBar;
            lider.Click(saved.X + saved.W - bar * 1.5f, saved.Y + bar * 0.5f);
            Test.Check(lider.DraftShown() && w.Focused() == lider.Backdrop().Windows[0], "a click near the right end of the saved title closed something or did not focus it");
            lider.Click(draft.X + draft.W * 0.5f, draft.Y + bar * 0.5f);
            Test.Check(lider.DraftShown() && w.Focused() == lider.Backdrop().Windows[1], "a click on the draft title did not move the focus");
            Test.Check(!lider.WatchesDraft(), "lider watched the draft before the focus moved to it");
            stage = 51;
        }
        else if (stage == 51)
        {
            // lider looks at the version that has focus: values come from the draft version, and the version name appears in the inspector title
            var watched = LiderTest.NumberIn(lider.WatchedValues(LiderTest.Game), "Count");
            Test.Check(lider.WatchesDraft(), "lider does not watch the focused draft");
            Test.Check(watched == DraftCount() && watched != SavedCount(), $"the watched count {watched} is not the draft's {DraftCount()} (saved {SavedCount()})");
            Test.Check(lider.TitleOf(lider.InspectWindow()).Label.Contains("編集中"), $"the inspector title does not name the draft: {lider.TitleOf(lider.InspectWindow()).Label}");
            var draft = LiderTest.WholeOf(lider.Backdrop().Windows[1]);
            var bar = lider.Backdrop().Windows[0].TitleBar;
            lider.Click(draft.X + draft.W - bar * 0.5f, draft.Y + bar * 0.5f);
            Test.Check(w.Focused() == lider.Backdrop().Windows[0], "closing the focused draft did not move the focus to the saved version");
            stage = 6;
        }
        else if (stage == 6)
        {
            Test.Check(!lider.WatchesDraft(), "lider still watches the closed draft");
            Test.Check(lider.Backdrop().Windows.Count == 1 && !lider.DraftShown(), "the close mark did not go back to the saved version");
            Test.Pass();
        }
    }

    // The game's Count in the saved version, in the draft, and in the one that lider watches
    int SavedCount() => LiderTest.NumberIn(lider.Values(LiderTest.Game), "Count");
    int DraftCount() => LiderTest.NumberIn(lider.DraftValues(LiderTest.Game), "Count");
}
