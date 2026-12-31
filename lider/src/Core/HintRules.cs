// Hints for the actions that work on the pointed thing at that moment (the button, and what pressing it does).
// Obvious actions, such as grabbing with grip, are not shown.
using LiderEditor;

namespace LiderCore;

enum HintIcon
{
    // The Key letter in a circle (A or X on a controller)
    Face,
    // Pulling a trigger, and tilting a stick up/down or left/right. Key is the hand (L or R)
    Trigger,
    StickUpDown,
    StickLeftRight,
    // The Key letter in a key cap
    KeyCap,
    MouseLeft,
    MouseWheel,
    // A text-only line without an icon
    None,
}

enum HintTarget
{
    // An empty spot (the game's objects)
    Nothing,
    Window,
    // A window's close mark
    Close,
    Inspect,
    // The right or bottom edge of a window
    Edge,
    // What is open beside a number or a color (CodeHandles)
    Handle,
    // The list of the names that can stand where one types
    Names,
}

class Hint
{
    public required HintIcon Icon;
    public string Key = "";
    public string Label = "";
}

class HintContext
{
    public HintTarget Target = HintTarget.Nothing;
    // When pointing at an inspector line, whether that line can be opened and whether it is open
    public bool Openable = false;
    // Pointing at a value that can be edited while paused
    public bool Editable = false;
    public bool Open = false;
    // Whether pointing at a jump-to-declaration mark, a scope-in mark, or a breadcrumb
    public bool Jump = false;
    public bool Scope = false;
    public bool Crumb = false;
    // Whether pointing at an instance mark or the show-more mark on a class line in the window
    public bool InstanceMark = false;
    public bool MoreMark = false;
    // Whether pointing at a number or at the square of a color in the text
    public bool Number = false;
    public bool Color = false;
    // On what is open beside them: whether there is something to pull, whether it is pulled now, whether the wheel changes its steps,
    // whether what the value was before is pointed at, and whether undo takes a pull back
    public bool Pulls = false;
    public bool Pulled = false;
    public bool Rolls = false;
    public bool Before = false;
    public bool Undoes = false;
    public bool InspectShown = false;
    // Whether the focused window's text differs from the version the game is running, and whether the running version is shown side by side
    public bool Differs = false;
    public bool SideBySide = false;
    public bool Paused = false;
    // Whether there is a compile error to jump to
    public bool Errors = false;
    // Strength of sounds and effects (Effects.Juice)
    public int Juice = 2;
    // Code that drew the pointed game object (innermost first)
    public List<string> What = [];
    public bool Zen = false;
    public bool Vr = false;
}

static class HintRules
{
    public static List<Hint> For(HintContext c, Keymap keys)
    {
        List<Hint> hints = [];
        var press = c.Vr ? new Hint { Icon = HintIcon.Trigger, Key = "R", Label = "" } : new Hint { Icon = HintIcon.MouseLeft, Key = "", Label = "" };
        var scroll = c.Vr ? new Hint { Icon = HintIcon.StickUpDown, Key = "R", Label = "scroll" } : new Hint
        {
            Icon = HintIcon.MouseWheel,
            Key = "",
            Label = "scroll",
        };
        switch (c.Target)
        {
            case HintTarget.Edge:
                press.Label = "引いて窓の大きさを変える";
                hints.Add(press);
                return hints;
            case HintTarget.Handle:
                press.Label = c.Before ? "この値に戻す" : "引いて変える (放すと保存する)";
                if (c.Before || c.Pulls)
                    hints.Add(press);
                if (c.Rolls)
                    hints.Add(new Hint { Icon = HintIcon.MouseWheel, Key = "", Label = "1 目盛りを細かく・粗くする" });
                if (c.Undoes)
                    hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = KeysOf(keys, ["doc:undo"]), Label = "引く前に戻す" });
                hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = "Esc", Label = c.Pulled ? "引く前に戻す" : "しまう" });
                return Bound(hints);
            case HintTarget.Names:
                press.Label = "この名前を入れる";
                hints.Add(press);
                hints.Add(scroll);
                if (!c.Vr)
                {
                    hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = KeysOf(keys, ["autocomplete:complete"]), Label = "選んである名前を入れる" });
                    hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = "Esc", Label = "しまう" });
                }
                return Bound(hints);
            case HintTarget.Window:
                press.Label = c.Number ? "数字を変えるツマミを出す" : c.Color ? "色を選ぶ" : c.InstanceMark ? "この個体に絞り込む・やめる" : c.MoreMark ? "続きの個体を並べる" : c.Editable ? "値を書き換える" : "カーソルを置く・引いて選ぶ";
                hints.Add(press);
                if (!c.Vr)
                    hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = "右ドラッグ", Label = "窓の並びを変える (ホイールで大きさ)" });
                hints.Add(scroll);
                if (!c.Vr)
                {
                    hints.Add(new Hint
                    {
                        Icon = HintIcon.KeyCap,
                        Key = KeysOf(keys, ["search:open"]),
                        Label = "file と宣言と命令を探す",
                    });
                    hints.Add(new Hint
                    {
                        Icon = HintIcon.KeyCap,
                        Key = KeysOf(keys, ["code:go-to-definition", "code:back"]),
                        Label = "定義へ飛ぶ・戻る",
                    });
                    hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = KeysOf(keys, ["tab:next"]), Label = "隣のタブへ" });
                    hints.Add(new Hint
                    {
                        Icon = HintIcon.KeyCap,
                        Key = KeysOf(keys, ["tab:move-left", "tab:move-right"]),
                        Label = "タブを隣の窓へ移す",
                    });
                    hints.Add(new Hint
                    {
                        Icon = HintIcon.KeyCap,
                        Key = KeysOf(keys, ["window:focus-left", "window:focus-right", "window:focus-up", "window:focus-down"]),
                        Label = "隣のウィンドウへ",
                    });
                    hints.Add(new Hint
                    {
                        Icon = HintIcon.KeyCap,
                        Key = KeysOf(keys, ["window:close"]),
                        Label = "タブを閉じる",
                    });
                }
                break;
            case HintTarget.Close:
                press.Label = "窓を閉じる";
                hints.Add(press);
                break;
            case HintTarget.Inspect:
                if (c.Crumb)
                {
                    press.Label = "ここまで戻る";
                    hints.Add(press);
                }
                else if (c.Jump)
                {
                    press.Label = "宣言へ飛ぶ";
                    hints.Add(press);
                }
                else if (c.Scope)
                {
                    press.Label = "ここに絞り込む";
                    hints.Add(press);
                }
                else if (c.Openable)
                {
                    press.Label = c.Open ? "閉じる" : "開く";
                    hints.Add(press);
                }
                else if (c.Editable)
                {
                    press.Label = "値を書き換える";
                    hints.Add(press);
                }
                hints.Add(scroll);
                break;
            default:
                foreach (var w in c.What)
                    hints.Add(new Hint { Icon = HintIcon.None, Key = "", Label = w });
                // Game objects can be inspected or opened only while paused.
                // When pointing at something, shows only what it is and how to open it
                press.Label = c.What.Count > 0 ? "このコードを開く" : "指した物を描いたコードを開く";
                if (c.Paused || c.What.Count > 0)
                    hints.Add(press);
                if (c.What.Count > 0)
                    return hints;
                if (!c.Vr)
                {
                    hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = "右ドラッグ", Label = "窓の列を動かす" });
                    hints.Add(new Hint
                    {
                        Icon = HintIcon.KeyCap,
                        Key = KeysOf(keys, ["search:open"]),
                        Label = "file と宣言と命令を探す",
                    });
                    hints.Add(new Hint
                    {
                        Icon = HintIcon.KeyCap,
                        Key = KeysOf(keys, ["focus:game"]),
                        Label = "ゲームを触る",
                    });
                }
                break;
        }
        var tree = c.InspectShown ? "インスペクタへ移る (もう一度でしまう)" : "インスペクタを出す";
        hints.Add(c.Vr ? new Hint { Icon = HintIcon.Face, Key = "X", Label = tree } : new Hint
        {
            Icon = HintIcon.KeyCap,
            Key = KeysOf(keys, ["inspector:toggle"]),
            Label = tree,
        });
        if (!c.Vr)
            hints.Add(new Hint
            {
                Icon = HintIcon.KeyCap,
                Key = KeysOf(keys, ["window:zen"]),
                Label = c.Zen ? "窓を元の大きさに戻す" : "窓を画面いっぱいに広げる",
            });
        if (!c.Vr)
            hints.Add(new Hint
            {
                Icon = HintIcon.KeyCap,
                Key = KeysOf(keys, ["game:pause"]),
                Label = c.Paused ? "ゲームを続ける" : "ゲームを止める",
            });
        if (!c.Vr)
            hints.Add(new Hint
            {
                Icon = HintIcon.KeyCap,
                Key = KeysOf(keys, ["game:restart"]),
                Label = "ゲームを最初から作り直す",
            });
        if (!c.Vr && c.Errors)
            hints.Add(new Hint { Icon = HintIcon.KeyCap, Key = KeysOf(keys, ["code:next-error"]), Label = "エラーの行へ" });
        if (c.Paused)
            hints.Add(c.Vr ? new Hint { Icon = HintIcon.StickLeftRight, Key = "L", Label = "1 frame 戻す・進める" } : new Hint
            {
                Icon = HintIcon.KeyCap,
                Key = KeysOf(keys, ["game:step-back", "game:step-forward"]),
                Label = "1 frame 戻す・進める",
            });
        return Bound(hints);
    }

    // Lines for commands with no key assigned are not shown
    static List<Hint> Bound(List<Hint> hints)
    {
        List<Hint> bound = [];
        foreach (var hint in hints)
            if (hint.Icon != HintIcon.KeyCap || hint.Key != "")
                bound.Add(hint);
        return bound;
    }

    // How the keys assigned to commands are written in hints ("" if none is assigned).
    // Arrows with the same modifiers are combined into one ("Alt+←→"), keys without modifiers are joined with "/", and the others with spaces
    static string KeysOf(Keymap keys, List<string> names)
    {
        var text = "";
        var last = "";
        foreach (var name in names)
        {
            var shown = keys.ShownOf(name);
            if (shown == "")
                continue;
            var parts = shown.SplitBy("+");
            var key = parts[parts.Count - 1];
            var mods = "";
            for (var i = 0; i + 1 < parts.Count; i++)
                mods = $"{mods}{parts[i]}+";
            var arrow = key == "←" || key == "→" || key == "↑" || key == "↓";
            if (text == "")
                text = shown;
            else if (arrow && mods == last && mods != "")
                text = $"{text}{key}";
            else if (mods == "" && last == "")
                text = $"{text}/{shown}";
            else
                text = $"{text} {shown}";
            last = arrow || mods == "" ? mods : "\n";
        }
        return text;
    }
}
