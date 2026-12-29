namespace Lubx;

using Lub;
using TinySystem;

/// 開いた app の最近の frame を覚えておき、止めて、過ぎた frame に戻る。
/// `App.Step` の代わりに `Step` で進める。
/// 覚えるのは、進める前の状態、見せた入力、dt。物理の world、音、file は戻らない (`App.Load` と同じ)。
/// 控えの番号を FirstSlot から大きいほうへ順に使うので、ほかの `App.Save` ではそれより小さい番号を使う。
class AppTimeline
{
    /// この app が持つ控えの全部に使ってよいメモリ (byte)。
    /// `App.SavedBytes` がこれを超えたら、古い frame から忘れる。最後の frame は、いつも覚えている。
    public required int MaxBytes;
    /// 控えに使う最初の番号。
    public int FirstSlot = 0;
    /// 覚えている frame の数。
    public int Count = 0;
    /// 止めている位置。0 が最後に進んだ frame で、1 つ増えるごとに 1 つ前。止めていなければ -1。
    public int Position = -1;

    // Where the next frame is written, counted from FirstSlot. The frames that are remembered are at the places before it, without a gap
    int head = 0;
    // The dt of the frame at each place
    Dictionary<int, float> dts = [];
    // The next Step runs the last frame once more, which was shown until Resume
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
        ForgetLater();
        Position = -1;
        resuming = true;
    }

    /// app を 1 frame 進める。引数と結果は `App.Step` と同じ。
    /// 止めている間は進めず、止めている frame を、覚えている状態と入力でもう一度動かす。コードを直せば、直したコードで描かれる。
    /// 状態を書けなければ、覚えずに進め、前の frame も全部忘れる。
    public bool Step(AppRef app, TextureRef target, float dt, StepInput input)
    {
        if (Position >= 0) return Replay(app, target, input);
        if (resuming)
        {
            resuming = false;
            head--;
            Count--;
            _ = App.Load(app, FirstSlot + head);
        }
        var slot = FirstSlot + head;
        if (App.Save(app, slot) != null)
        {
            // Else a pause would go to the last frame that could be written, however long ago that was
            Clear();
            return App.Step(app, target, dt, input);
        }
        dts[head] = dt;
        head++;
        Count++;
        var keep = input.Keep;
        input.Keep = slot;
        var stepped = App.Step(app, target, dt, input);
        input.Keep = keep;
        while (Count > 1 && App.SavedBytes() > MaxBytes) ForgetOldest();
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
        var slot = FirstSlot + PlaceOf(Position);
        var failed = App.Load(app, slot) ?? change() ?? App.Save(app, slot);
        if (failed != null) return failed;
        ForgetLater();
        return null;
    }

    /// 覚えている frame を全部忘れる。
    public void Clear()
    {
        while (Count > 0) ForgetOldest();
        head = 0;
        Position = -1;
        resuming = false;
    }

    int PlaceOf(int back) => head - 1 - back;

    void ForgetOldest()
    {
        Forget(head - Count);
        Count--;
    }

    // The frame that it is paused at becomes the last one
    void ForgetLater()
    {
        while (Position > 0)
        {
            head--;
            Count--;
            Position--;
            Forget(head);
        }
    }

    void Forget(int place)
    {
        App.Drop(FirstSlot + place);
        dts.Remove(place);
    }
}
