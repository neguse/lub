namespace Lub;

/// よく使う混ぜ方。
static class Blends
{
    /// 半透明。描く色を、その alpha の分だけ target の色に重ねる。
    public static readonly Blend Alpha = new Blend(
        GfxBlendFactor.SrcAlpha, GfxBlendFactor.OneMinusSrcAlpha, GfxBlendOp.Add,
        GfxBlendFactor.One, GfxBlendFactor.OneMinusSrcAlpha, GfxBlendOp.Add);

    /// 足し算。色も alpha も足す。
    public static readonly Blend Additive = new Blend(
        GfxBlendFactor.One, GfxBlendFactor.One, GfxBlendOp.Add,
        GfxBlendFactor.One, GfxBlendFactor.One, GfxBlendOp.Add);

    /// 掛け算。色も alpha も target の値に掛ける。
    public static readonly Blend Multiply = new Blend(
        GfxBlendFactor.Dst, GfxBlendFactor.Zero, GfxBlendOp.Add,
        GfxBlendFactor.DstAlpha, GfxBlendFactor.Zero, GfxBlendOp.Add);
}
