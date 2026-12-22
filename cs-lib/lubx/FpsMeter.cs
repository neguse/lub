using Lub;

namespace Lubx;

/// 1 秒に何 frame 進んでいるかを覚えておく。
/// 毎 frame `Tick` を呼ぶ。
class FpsMeter
{
    /// 最後に測れた値。
    /// 起動した直後はまだ測れていないので、`new` で渡した値のまま。
    public float Fps = 60;

    public float Tick()
    {
        var measured = Sys.ActualFps();
        if (measured > 0) Fps = measured;
        return Fps;
    }
}
