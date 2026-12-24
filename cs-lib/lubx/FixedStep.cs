namespace Lubx;

using Lub;
using TinySystem;

/// 画面の速さに関係なく、決まった間隔の tick でゲームを進める。
///
/// ```
/// step.Add(dt);
/// while (step.Next()) Tick();
/// ```
///
/// tick は、画面が速ければ 0 回の frame があり、遅ければ 1 frame に何回か続く。
/// key や button を押したかは、`Input` の代わりにここに聞く。tick の無い frame に押したものも、次の tick に届く。
class FixedStep
{
    /// 1 秒の tick の数。
    public float Hz = 60;
    /// 1 frame に続けて進める tick の数の上限。
    /// これより遅れた分は捨てる。
    public int MaxCatchUp = 8;

    // Time that has passed and that no tick has used yet
    float left = 0;
    // What was pressed since the last tick, and what the running tick can ask for
    FixedStepEdges waiting = new FixedStepEdges { };
    FixedStepEdges current = new FixedStepEdges { };

    /// 1 回の tick の時間 (秒)。
    public float TickDt() => 1 / Hz;

    /// 過ぎた時間を足す。毎 frame、`Next` の前に 1 度呼ぶ。
    public void Add(float dt)
    {
        waiting.Collect();
        left = Math.Min(left + Math.Max(dt, 0), TickDt() * MaxCatchUp);
    }

    /// 次の tick に進む時間が残っていれば、その分を使って true。
    public bool Next()
    {
        current.Clear();
        if (left + 1e-9f < TickDt()) return false;
        left = Math.Max(left - TickDt(), 0);
        var used = current;
        current = waiting;
        waiting = used;
        return true;
    }

    /// 残っている時間を捨て、この frame の tick を終える。
    /// 場面が変わったときのように、続きを進めたくないときに tick の中で呼ぶ。
    public void Stop()
    {
        left = 0;
    }

    /// 前の tick より後に、key を押したか。tick の中で読む。
    public bool KeyPressed(Key key) => current.KeysPressed.Contains(key);

    /// 前の tick より後に、key を離したか。tick の中で読む。
    public bool KeyReleased(Key key) => current.KeysReleased.Contains(key);

    /// 前の tick より後に、button を押したか。tick の中で読む。
    public bool MousePressed(MouseButton button = MouseButton.Left) => current.ButtonsPressed.Contains(button);

    /// 前の tick より後に、button を離したか。tick の中で読む。
    public bool MouseReleased(MouseButton button = MouseButton.Left) => current.ButtonsReleased.Contains(button);

    /// 前の tick より後に、slot の gamepad の button を押したか。tick の中で読む。
    public bool GamepadPressed(int slot, InputPadButton button) =>
        current.PadsPressed.Contains(new FixedStepPad(slot, button));

    /// 前の tick より後に、slot の gamepad の button を離したか。tick の中で読む。
    public bool GamepadReleased(int slot, InputPadButton button) =>
        current.PadsReleased.Contains(new FixedStepPad(slot, button));

    /// 最後の tick から次の tick までの、どこにいるか (0 から 1)。
    /// tick と tick の間をなめらかに描くのに使う。
    public float Alpha() => Math.Min(left / TickDt(), 1);
}

/// slot の gamepad の button。
record struct FixedStepPad(int Slot, InputPadButton Button);

/// `FixedStep` が覚えておく、押したものと離したもの。
class FixedStepEdges
{
    const int Slots = 4;

    public HashSet<Key> KeysPressed = [];
    public HashSet<Key> KeysReleased = [];
    public HashSet<MouseButton> ButtonsPressed = [];
    public HashSet<MouseButton> ButtonsReleased = [];
    public HashSet<FixedStepPad> PadsPressed = [];
    public HashSet<FixedStepPad> PadsReleased = [];

    /// この frame に押したものと離したものを足す。
    public void Collect()
    {
        foreach (var key in Enum.GetValues<Key>())
        {
            if (Input.KeyPressed(key)) KeysPressed.Add(key);
            if (Input.KeyReleased(key)) KeysReleased.Add(key);
        }
        foreach (var button in Enum.GetValues<MouseButton>())
        {
            if (Input.MousePressed(button)) ButtonsPressed.Add(button);
            if (Input.MouseReleased(button)) ButtonsReleased.Add(button);
        }
        // Also of a pad that is gone: its buttons are released in that frame
        for (var slot = 0; slot < Slots; slot++)
        {
            foreach (var button in Enum.GetValues<InputPadButton>())
            {
                if (Input.GamepadPressed(slot, button)) PadsPressed.Add(new FixedStepPad(slot, button));
                if (Input.GamepadReleased(slot, button)) PadsReleased.Add(new FixedStepPad(slot, button));
            }
        }
    }

    public void Clear()
    {
        KeysPressed.Clear();
        KeysReleased.Clear();
        ButtonsPressed.Clear();
        ButtonsReleased.Clear();
        PadsPressed.Clear();
        PadsReleased.Clear();
    }
}
