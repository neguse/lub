// Checks the operation hints (HintRules.For).
//   - For each pointed thing, only the operations that work at that moment are listed (open/close is not shown on lines that cannot be opened)
//   - VR shows controller buttons, and non-VR shows keys and the mouse
//   - Showing/hiding the inspector is always listed, and the frame-step operation only while paused
//   - The jump-to-error-line operation is listed only while there are errors to jump to
//   - What a number, a square of a color, and the handles beside them do is told while the mouse is on them. While something is pulled, Esc gives it back
//   - The rule that stacks the hint windows from an edge (Stack) stacks them from the bottom without changing their size
using Lub;
using LiderCore;
using LiderEditor;

class TestHints : IGame
{
    LiderTest lider = new LiderTest { };

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        Expect(new HintContext { Vr = true, Target = HintTarget.Window },
            "Trigger R:カーソルを置く・引いて選ぶ|StickUpDown R:scroll|Face X:インスペクタを出す");
        Expect(new HintContext { Vr = true, Target = HintTarget.Inspect, InspectShown = true },
            "StickUpDown R:scroll|Face X:インスペクタへ移る (もう一度でしまう)");
        Expect(new HintContext { Vr = true, Target = HintTarget.Inspect, InspectShown = true, Openable = true, Open = true },
            "Trigger R:閉じる|StickUpDown R:scroll|Face X:インスペクタへ移る (もう一度でしまう)");
        Expect(new HintContext { Vr = true, Target = HintTarget.Nothing, Paused = true },
            "Trigger R:指した物を描いたコードを開く|Face X:インスペクタを出す|StickLeftRight L:1 frame 戻す・進める");
        Expect(new HintContext { Vr = false, Target = HintTarget.Inspect, InspectShown = true, Openable = true, Jump = true },
            "MouseLeft:宣言へ飛ぶ|MouseWheel:scroll|KeyCap Alt+I:インスペクタへ移る (もう一度でしまう)|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを止める|KeyCap Shift+F5:ゲームを最初から作り直す");
        Expect(new HintContext { Vr = false, Target = HintTarget.Window, Paused = true },
            "MouseLeft:カーソルを置く・引いて選ぶ|KeyCap 右ドラッグ:窓の並びを変える (ホイールで大きさ)|MouseWheel:scroll|KeyCap Ctrl+P:file と宣言と命令を探す|KeyCap Ctrl+B Ctrl+-:定義へ飛ぶ・戻る|KeyCap Ctrl+Tab:隣のタブへ|KeyCap Ctrl+Alt+←→:タブを隣の窓へ移す|KeyCap Alt+←→↑↓:隣のウィンドウへ|KeyCap Ctrl+W:タブを閉じる|KeyCap Alt+I:インスペクタを出す|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを続ける|KeyCap Shift+F5:ゲームを最初から作り直す|KeyCap F6/F7:1 frame 戻す・進める");
        Expect(new HintContext { Vr = true, Target = HintTarget.Window, InstanceMark = true },
            "Trigger R:この個体に絞り込む・やめる|StickUpDown R:scroll|Face X:インスペクタを出す");
        Expect(new HintContext { Vr = true, Target = HintTarget.Window, MoreMark = true },
            "Trigger R:続きの個体を並べる|StickUpDown R:scroll|Face X:インスペクタを出す");
        Expect(new HintContext { Vr = false, Target = HintTarget.Inspect, InspectShown = true, Openable = true, Scope = true },
            "MouseLeft:ここに絞り込む|MouseWheel:scroll|KeyCap Alt+I:インスペクタへ移る (もう一度でしまう)|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを止める|KeyCap Shift+F5:ゲームを最初から作り直す");
        Expect(new HintContext { Vr = true, Target = HintTarget.Inspect, InspectShown = true, Crumb = true },
            "Trigger R:ここまで戻る|StickUpDown R:scroll|Face X:インスペクタへ移る (もう一度でしまう)");
        Expect(new HintContext { Vr = false, Target = HintTarget.Nothing, What = ["Pipe.Draw (Pipes.cs:34)", "← Flappy.Draw (Flappy.cs:86)"] },
            "None:Pipe.Draw (Pipes.cs:34)|None:← Flappy.Draw (Flappy.cs:86)|MouseLeft:このコードを開く");
        Expect(new HintContext { Vr = false, Target = HintTarget.Close },
            "MouseLeft:窓を閉じる|KeyCap Alt+I:インスペクタを出す|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを止める|KeyCap Shift+F5:ゲームを最初から作り直す");
        Expect(new HintContext { Vr = false, Target = HintTarget.Close, Errors = true },
            "MouseLeft:窓を閉じる|KeyCap Alt+I:インスペクタを出す|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを止める|KeyCap Shift+F5:ゲームを最初から作り直す|KeyCap Ctrl+E:エラーの行へ");
        Expect(new HintContext { Vr = false, Target = HintTarget.Nothing },
            "KeyCap 右ドラッグ:窓の列を動かす|KeyCap Ctrl+P:file と宣言と命令を探す|KeyCap F1:ゲームを触る|KeyCap Alt+I:インスペクタを出す|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを止める|KeyCap Shift+F5:ゲームを最初から作り直す");
        // What can be pulled in the text, and what is open beside it
        Expect(new HintContext { Vr = false, Target = HintTarget.Window, Number = true },
            "MouseLeft:数字を変えるツマミを出す|KeyCap 右ドラッグ:窓の並びを変える (ホイールで大きさ)|MouseWheel:scroll|KeyCap Ctrl+P:file と宣言と命令を探す|KeyCap Ctrl+B Ctrl+-:定義へ飛ぶ・戻る|KeyCap Ctrl+Tab:隣のタブへ|KeyCap Ctrl+Alt+←→:タブを隣の窓へ移す|KeyCap Alt+←→↑↓:隣のウィンドウへ|KeyCap Ctrl+W:タブを閉じる|KeyCap Alt+I:インスペクタを出す|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを止める|KeyCap Shift+F5:ゲームを最初から作り直す");
        Expect(new HintContext { Vr = false, Target = HintTarget.Window, Color = true },
            "MouseLeft:色を選ぶ|KeyCap 右ドラッグ:窓の並びを変える (ホイールで大きさ)|MouseWheel:scroll|KeyCap Ctrl+P:file と宣言と命令を探す|KeyCap Ctrl+B Ctrl+-:定義へ飛ぶ・戻る|KeyCap Ctrl+Tab:隣のタブへ|KeyCap Ctrl+Alt+←→:タブを隣の窓へ移す|KeyCap Alt+←→↑↓:隣のウィンドウへ|KeyCap Ctrl+W:タブを閉じる|KeyCap Alt+I:インスペクタを出す|KeyCap Alt+Enter:窓を画面いっぱいに広げる|KeyCap F5:ゲームを止める|KeyCap Shift+F5:ゲームを最初から作り直す");
        Expect(new HintContext { Vr = false, Target = HintTarget.Handle, Pulls = true, Rolls = true },
            "MouseLeft:引いて変える (放すと保存する)|MouseWheel:1 目盛りを細かく・粗くする|KeyCap Esc:しまう");
        Expect(new HintContext { Vr = false, Target = HintTarget.Handle, Before = true, Undoes = true },
            "MouseLeft:この値に戻す|KeyCap Ctrl+Z:引く前に戻す|KeyCap Esc:しまう");
        Expect(new HintContext { Vr = false, Target = HintTarget.Handle, Pulls = true, Rolls = true, Pulled = true },
            "MouseLeft:引いて変える (放すと保存する)|MouseWheel:1 目盛りを細かく・粗くする|KeyCap Esc:引く前に戻す");
        // A color has no steps, and between the handles there is nothing to pull
        Expect(new HintContext { Vr = false, Target = HintTarget.Handle, Pulls = true },
            "MouseLeft:引いて変える (放すと保存する)|KeyCap Esc:しまう");
        Expect(new HintContext { Vr = false, Target = HintTarget.Handle }, "KeyCap Esc:しまう");
        // The list of names is in front of the text, so nothing of the window is told there
        Expect(new HintContext { Vr = false, Target = HintTarget.Names },
            "MouseLeft:この名前を入れる|MouseWheel:scroll|KeyCap Tab:選んである名前を入れる|KeyCap Esc:しまう");
        Expect(new HintContext { Vr = true, Target = HintTarget.Names }, "Trigger R:この名前を入れる|StickUpDown R:scroll");
        // When moved to the bottom-right corner, the edge-stacking rule stacks windows from the bottom with a margin from the edge, without changing their size
        var screen = new Screen { Name = "test", Size = new Vec2(4, 2), Layout = new Stack { } };
        var a = new Window { Content = new Hints { Card = new HintCard { } }, Size = new Vec2(1, 0.5f) };
        var b = new Window { Content = new Hints { Card = new HintCard { } }, Size = new Vec2(0.6f, 0.2f) };
        screen.Windows.Add(a);
        screen.Windows.Add(b);
        screen.Arrange();
        var margin = new Stack { }.Margin;
        var position = LiderTest.PositionOf(a);
        Test.Near(position.X + 0.5f, 2 - margin, "the first window is not at the right edge");
        Test.Near(position.Y - 0.25f, -1 + margin, "the first window is not at the bottom edge");
        var p = LiderTest.PositionOf(b);
        Test.Near(p.X + 0.3f, 2 - margin, "the second window is not at the right edge");
        Test.Near(p.Y - 0.1f, position.Y + 0.25f + margin, "the second window is not above the first");
        Test.Check(a.Size.X == 1 && b.Size.Y == 0.2f, "the layout changed the sizes");
        Test.Pass();
    }

    void Expect(HintContext c, string want)
    {
        var got = "";
        foreach (var h in HintRules.For(c, new Keymap { }))
            got = $"{got}{(got == "" ? "" : "|")}{Name(h.Icon)}{(h.Key == "" ? "" : $" {h.Key}")}:{h.Label}";
        Test.Check(got == want, $"got {got}, want {want}");
    }

    static string Name(HintIcon icon)
    {
        switch (icon)
        {
            case HintIcon.Face: return "Face";
            case HintIcon.Trigger: return "Trigger";
            case HintIcon.StickUpDown: return "StickUpDown";
            case HintIcon.StickLeftRight: return "StickLeftRight";
            case HintIcon.KeyCap: return "KeyCap";
            case HintIcon.MouseLeft: return "MouseLeft";
            case HintIcon.None: return "None";
            default: return "MouseWheel";
        }
    }
}
