// The commands that lider knows, as data: what each is called, what it does, and how it behaves on a key.
// Keymap and the key file of the user name commands, and the search looks them up by name. Lider runs them.
using LiderCore;
using LiderEditor;

// The commands of lider itself, in the order in which the search lists them
enum LiderCommand
{
    FocusGame, HideScreens, AnchorScreen, SetKey, ResetKeys, ToggleKeyboard,
    Pause, Restart, StepBack, StepForward, Compare, CopyToDraft,
    OpenSearch, GoToDefinition, GoBack, NextError, SwitchDiff, DeleteFile,
    CloseWindow, NextTab, PreviousTab, MoveTabLeft, MoveTabRight,
    FocusLeft, FocusRight, FocusUp, FocusDown, MoveWindowBack, MoveWindowForward,
    Grow, Shrink, Widen, Narrow, Heighten, Lower, MoreMains, FewerMains, Zen, MoveToNextScreen,
    NextArrangement, SaveArrangement, SaveState, ToggleInspector, ToggleLoad, CycleJuice,
}

// Moves focus to the code window of this number (from 1)
record struct FocusCodeWindow(int Number);

// Goes back to the arrangement of this name
record struct GoToArrangement(string Name);

// Goes back to the saved state of the game of this name
record struct GoToState(string Name);

union Command(EditCommand, LiderCommand, FocusCodeWindow, GoToArrangement, GoToState);

static class LiderCommands
{
    // The commands that the search lists (those of the editor are in EditorCommands)
    public static List<Command> All(List<string> arrangements, List<string> states)
    {
        List<Command> all = [];
        foreach (var command in Enum.GetValues<LiderCommand>())
            all.Add(command);
        for (var i = 1; i <= 9; i++)
            all.Add(new FocusCodeWindow(i));
        foreach (var name in arrangements)
            all.Add(new GoToArrangement(name));
        foreach (var name in states)
            all.Add(new GoToState(name));
        return all;
    }

    public static CommandInfo InfoOf(Command command) => command switch
    {
        // The editor finds out itself whether its command applies
        EditCommand c => new CommandInfo(EditorCommands.NameOf(c), "", true, true),
        LiderCommand c => InfoOfOwn(c),
        FocusCodeWindow c => new CommandInfo($"window:focus-{c.Number}", $"{c.Number} 番目のコードのウィンドウへ"),
        GoToArrangement c => new CommandInfo($"arrange:{c.Name}", $"配置「{c.Name}」に戻す"),
        GoToState c => new CommandInfo($"state:load:{c.Name}", $"状態「{c.Name}」に戻す"),
    };

    static CommandInfo InfoOfOwn(LiderCommand command) => command switch
    {
        LiderCommand.FocusGame => new CommandInfo("focus:game", "focus をゲームとコードの間で移す", OverField: true),
        LiderCommand.HideScreens => new CommandInfo("screen:hide", "ゲームの絵だけを出す・戻す"),
        LiderCommand.AnchorScreen => new CommandInfo("screen:anchor", "スクリーンを視点に固定する・ワールドに置く"),
        LiderCommand.SetKey => new CommandInfo("keys:set", "命令に割り当てる key を変える"),
        LiderCommand.ResetKeys => new CommandInfo("keys:reset", "key の割り当てを既定に戻す"),
        LiderCommand.ToggleKeyboard => new CommandInfo("keyboard:toggle", "画面のキーボードを出す・しまう"),
        LiderCommand.Pause => new CommandInfo("game:pause", "ゲームを止める・続ける", OverField: true),
        LiderCommand.Restart => new CommandInfo("game:restart", "ゲームを最初から作り直す", OverField: true),
        LiderCommand.StepBack => new CommandInfo("game:step-back", "1 frame 戻す", Repeats: true, OverField: true),
        LiderCommand.StepForward => new CommandInfo("game:step-forward", "1 frame 進める", Repeats: true, OverField: true),
        LiderCommand.Compare => new CommandInfo("game:compare", "編集中の版を並べる・やめる"),
        LiderCommand.CopyToDraft => new CommandInfo("game:copy-to-draft", "保存済みの版の状態を編集中の版に写す"),
        LiderCommand.OpenSearch => new CommandInfo("search:open", "file と宣言と命令を探す"),
        LiderCommand.GoToDefinition => new CommandInfo("code:go-to-definition", "定義へ飛ぶ"),
        LiderCommand.GoBack => new CommandInfo("code:back", "飛ぶ前の場所へ戻る"),
        LiderCommand.NextError => new CommandInfo("code:next-error", "次のエラーの行へ"),
        LiderCommand.SwitchDiff => new CommandInfo("code:diff-side", "動いている版との違いの出し方を替える"),
        LiderCommand.DeleteFile => new CommandInfo("file:delete", "file を消す"),
        LiderCommand.CloseWindow => new CommandInfo("window:close", "ウィンドウを閉じる (コードはタブを閉じる)", Repeats: true),
        LiderCommand.NextTab => new CommandInfo("tab:next", "隣のタブへ", Repeats: true),
        LiderCommand.PreviousTab => new CommandInfo("tab:previous", "前のタブへ", Repeats: true),
        LiderCommand.MoveTabLeft => new CommandInfo("tab:move-left", "タブを左のウィンドウへ移す", Repeats: true),
        LiderCommand.MoveTabRight => new CommandInfo("tab:move-right", "タブを右のウィンドウへ移す", Repeats: true),
        LiderCommand.FocusLeft => new CommandInfo("window:focus-left", "左のウィンドウへ", Repeats: true),
        LiderCommand.FocusRight => new CommandInfo("window:focus-right", "右のウィンドウへ", Repeats: true),
        LiderCommand.FocusUp => new CommandInfo("window:focus-up", "上のウィンドウへ", Repeats: true),
        LiderCommand.FocusDown => new CommandInfo("window:focus-down", "下のウィンドウへ", Repeats: true),
        LiderCommand.MoveWindowBack => new CommandInfo("window:move-back", "ウィンドウを並びの前へ動かす", Repeats: true),
        LiderCommand.MoveWindowForward => new CommandInfo("window:move-forward", "ウィンドウを並びの後ろへ動かす", Repeats: true),
        LiderCommand.Grow => new CommandInfo("window:grow", "ウィンドウを大きくする", Repeats: true),
        LiderCommand.Shrink => new CommandInfo("window:shrink", "ウィンドウを小さくする", Repeats: true),
        LiderCommand.Widen => new CommandInfo("window:widen", "ウィンドウの幅を広げる", Repeats: true),
        LiderCommand.Narrow => new CommandInfo("window:narrow", "ウィンドウの幅を狭める", Repeats: true),
        LiderCommand.Heighten => new CommandInfo("window:heighten", "ウィンドウの高さを広げる", Repeats: true),
        LiderCommand.Lower => new CommandInfo("window:lower", "ウィンドウの高さを狭める", Repeats: true),
        LiderCommand.MoreMains => new CommandInfo("layout:more-mains", "先頭に 1 枚ずつ並べるウィンドウを増やす", Repeats: true),
        LiderCommand.FewerMains => new CommandInfo("layout:fewer-mains", "先頭に 1 枚ずつ並べるウィンドウを減らす", Repeats: true),
        LiderCommand.Zen => new CommandInfo("window:zen", "ウィンドウを画面いっぱいに広げる・戻す"),
        LiderCommand.MoveToNextScreen => new CommandInfo("window:move-to-next-screen", "ウィンドウを次のスクリーンへ移す"),
        LiderCommand.NextArrangement => new CommandInfo("arrange:next", "次の配置へ"),
        LiderCommand.SaveArrangement => new CommandInfo("arrange:save", "今の配置を、名前を付けて控える"),
        LiderCommand.SaveState => new CommandInfo("state:save", "今のゲームの状態を、名前を付けて控える"),
        LiderCommand.ToggleInspector => new CommandInfo("inspector:toggle", "インスペクタを開く・focus を移す・閉じる"),
        LiderCommand.ToggleLoad => new CommandInfo("inspector:load", "インスペクタを値の木と負荷の一覧で切り替える"),
        LiderCommand.CycleJuice => new CommandInfo("juice:cycle", "音と演出の強さを変える"),
    };
}
