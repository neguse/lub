namespace Lubx;

using Lub;
using TinySystem;

/// 開いた app の最近の frame を覚えておき、止めて、過ぎた frame に戻る。
/// `App.Step` の代わりに `Step` で進める。
/// 覚えるのは、進める前の状態、見せた入力、dt。物理の world、音、file は戻らない (`App.Load` と同じ)。
/// 控えの番号を FirstSlot から Capacity 個使うので、ほかの `App.Save` では使わない。
class AppTimeline
{
    /// 覚えておく frame の数。
    public required int Capacity;
    /// 控えに使う最初の番号。
    public int FirstSlot = 0;
    /// 覚えている frame の数。
    public int Count = 0;
    /// 止めている位置。0 が最後に進んだ frame で、1 つ増えるごとに 1 つ前。止めていなければ -1。
    public int Position = -1;

    // Where the next frame is written, from 0 to Capacity - 1
    int head = 0;
    // The dt of the frame that is written at each place
    Dictionary<int, float> dts = [];
    // The next Step begins with the state of the frame that was shown until Resume
    bool resuming = false;

    /// back 個前の frame で止める。
    /// 覚えている範囲に収め、1 つも覚えていなければ何もしない。
    public void Pause(int back)
    {
        if (Count == 0) return;
        Position = Math.Clamp(back, 0, Count - 1);
    }

    /// 止めている frame から続ける。
    /// それより後の frame は忘れる。
    public void Resume()
    {
        if (Position < 0) return;
        // The frame that is shown runs once more and is written again
        head = PlaceOf(Position);
        Count -= Position + 1;
        Position = -1;
        resuming = true;
    }

    /// app を 1 frame 進める。引数と結果は `App.Step` と同じ。
    /// 止めている間は進めず、止めている frame を、覚えている状態と入力でもう一度動かす。コードを直せば、直したコードで描かれる。
    /// 状態を書けない app は、覚えずに進める。
    public bool Step(AppRef app, TextureRef target, float dt, StepInput input)
    {
        if (Position >= 0) return Replay(app, target, input);
        var slot = FirstSlot + head;
        if (resuming)
        {
            resuming = false;
            _ = App.Load(app, slot);
        }
        if (App.Save(app, slot) != null) return App.Step(app, target, dt, input);
        dts[head] = dt;
        head = (head + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
        var keep = input.Keep;
        input.Keep = slot;
        var stepped = App.Step(app, target, dt, input);
        input.Keep = keep;
        return stepped;
    }

    // The viewer moves on during a pause, so the eyes are the ones of now.
    bool Replay(AppRef app, TextureRef target, StepInput input)
    {
        var place = PlaceOf(Position);
        var slot = FirstSlot + place;
        if (App.Load(app, slot) != null) return false;
        return App.Step(app, target, dts[place], new StepInput { Xr = input.Xr, Eyes = input.Eyes, Replay = slot });
    }

    /// 止めている frame の、進める前の状態を書き換える。
    /// change は `Sys.InspectSet` などで app を書き換え、できたら null、できなければ理由を返す。
    /// 書き換えると、それより後の frame は忘れ、次の `Step` は書き換えた状態から動く。
    /// できたら null、できなければ理由で、覚えている frame は変わらない。
    public string? Edit(AppRef app, Func<string?> change)
    {
        if (Position < 0) return "not paused";
        var place = PlaceOf(Position);
        var slot = FirstSlot + place;
        var failed = App.Load(app, slot) ?? change() ?? App.Save(app, slot);
        if (failed != null) return failed;
        head = (place + 1) % Capacity;
        Count -= Position;
        Position = 0;
        return null;
    }

    /// 覚えている frame を全部忘れる。
    public void Clear()
    {
        for (var i = 0; i < Capacity; i++) App.Drop(FirstSlot + i);
        head = 0;
        Count = 0;
        Position = -1;
        resuming = false;
    }

    int PlaceOf(int back) => (head - 1 - back + Capacity * 2) % Capacity;
}
