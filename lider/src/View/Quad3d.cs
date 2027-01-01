// Draws a textured board in 3D.
// The board is 1 x 1 centered on the origin (x right, y up, facing +z), placed by the model matrix.
// lider's boards are overlaid on the game image, so depth is not used and they overlap in drawing order (drawn from back to front).
using Lub;
using Lubx;

namespace LiderCore;

static class Quad3d
{
    // Less than this much of a color is not seen
    const float Least = 0.004f;
    // A curved board is made of flat ones side by side
    const int Parts = 32;
    static readonly DrawOptions Over = new DrawOptions { Blend = Blends.Alpha, Cull = GfxCull.None, Depth = false };

    // ---- What the GPU calculates

    // A corner of a flat board, which gives the pixels their place in the texture. uv is the part of the texture on the board
    static Corner<Vec2> FlatCorner(int i, Mat4 toScreen, Vec4 uv)
    {
        var c = Corners.At(i);
        return new Corner<Vec2>(toScreen * new Vec4(c.X - 0.5f, 0.5f - c.Y, 0, 1), new Vec2(MathUtil.Lerp(uv.X, uv.Z, c.X), MathUtil.Lerp(uv.Y, uv.W, c.Y)));
    }

    // A corner of a board along the cylinder, with v from v0 at the top to v1 at the bottom. It is where Space.At says, as for the rays that meet the board
    static Corner<Vec2> CurvedCorner(int i, Canvas on, float angle, float y, float r, float w, float h, float v0, float v1)
    {
        var c = Corners.At(i % Corners.Count);
        var u = (i / Corners.Count + c.X) / Parts;
        var at = on.Shape.At(angle + w / r * (u - 0.5f), y + h * (0.5f - c.Y), r);
        return new Corner<Vec2>(on.Vp * Vec4.FromVec3(at, 1), new Vec2(u, MathUtil.Lerp(v0, v1, c.Y)));
    }

    // The textures have their colors multiplied by alpha, and the blend does that again
    static Color? Tinted(TextureRef tex, Vec2 uv, Color tint)
    {
        var t = Gpu.Sample(tex, uv);
        var a = t.A * tint.A;
        if (a < Least)
            return null;
        var all = Math.Max(t.A, Least);
        return new Color(MathUtil.Saturate(t.R / all) * tint.R, MathUtil.Saturate(t.G / all) * tint.G, MathUtil.Saturate(t.B / all) * tint.B, a);
    }

    // A board with round corners. size is its width and height, corner the radius, and soft how wide the blur of its edge is
    static Color? Rounded(Vec2 uv, Color color, Vec2 size, float corner, float soft)
    {
        // How far the pixel is outside of the edge (below 0 inside)
        var q = new Vec2(Math.Abs((uv.X - 0.5f) * size.X), Math.Abs((uv.Y - 0.5f) * size.Y)) - size * 0.5f + Vec2.Splat(corner);
        var d = q.Max(Vec2.Zero).Length() + Math.Min(Math.Max(q.X, q.Y), 0) - corner;
        // At least as wide as a pixel
        var edge = Math.Max(Math.Abs(Gpu.Ddx(d)) + Math.Abs(Gpu.Ddy(d)), soft);
        var a = color.A * (1 - MathUtil.Smoothstep(-edge, edge * 0.5f, d));
        return a < Least ? null : color with { A = a };
    }

    // ---- The boards

    static readonly Atlas white = new Atlas { Key = "lider_white" };
    // Circle that is dense in the middle and fades to 0 toward the edge
    static readonly Atlas soft = new Atlas { Key = "lider_soft" };

    public static bool Ensure()
    {
        if (white.W == 0)
            white.SetPixels(4, 4, WhitePixels());
        white.Ensure();
        if (soft.W == 0)
            soft.SetPixels(32, 32, SoftPixels());
        soft.Ensure();
        return white.Texture != null;
    }

    static List<byte> SoftPixels()
    {
        List<byte> px = [];
        for (var y = 0; y < 32; y++)
            for (var x = 0; x < 32; x++)
            {
                var dx = (x + 0.5f) / 16 - 1;
                var dy = (y + 0.5f) / 16 - 1;
                var d = Math.Min(1, Math.Sqrt(dx * dx + dy * dy));
                px.Add(255);
                px.Add(255);
                px.Add(255);
                px.Add((byte)(int)(255 * (1 - d) * (1 - d)));
            }
        return px;
    }

    static List<byte> WhitePixels()
    {
        List<byte> px = [];
        for (var i = 0; i < 4 * 4 * 4; i++)
            px.Add(255);
        return px;
    }

    // Places a flat board by the model matrix
    public static void Textured(Canvas on, Mat4 model, TextureRef tex, Color tint)
    {
        Part(on, model, tex, tint, new Vec4(0, 0, 1, 1));
    }

    // Pastes only the part of the texture at uv (top left u0, v0, bottom right u1, v1)
    public static void Part(Canvas on, Mat4 model, TextureRef tex, Color tint, Vec4 uv)
    {
        var toScreen = on.Vp * model;
        var shown = tint with { A = tint.A * on.Opacity };
        Gpu.Draw(Corners.Count, (i, k) => FlatCorner(i, toScreen, uv), at => Tinted(tex, at, shown), Over);
    }

    // Curved board centered at angle angle and height y on the cylinder (radius r), with arc length w and height h
    // v0 to v1 is the vertical part of the texture to paste (top edge 0, bottom edge 1)
    public static void Curved(Canvas on, TextureRef tex, Color tint, float angle, float y, float r, float w, float h, float v0, float v1)
    {
        var shown = tint with { A = tint.A * on.Opacity };
        Gpu.Draw(Parts * Corners.Count, (i, k) => CurvedCorner(i, on, angle, y, r, w, h, v0, v1), uv => Tinted(tex, uv, shown), Over);
    }

    // Rounded-corner surface along the cylinder. soft is the edge blur width (used for shadows)
    public static void Round(Canvas on, Color color, float angle, float y, float r, float w, float h, float corner, float soft)
    {
        var shown = color with { A = color.A * on.Opacity };
        Gpu.Draw(Parts * Corners.Count, (i, k) => CurvedCorner(i, on, angle, y, r, w, h, 0, 1), uv => Rounded(uv, shown, new Vec2(w, h), corner, soft), Over);
    }

    public static void CurvedSolid(Canvas on, Color color, float angle, float y, float r, float w, float h)
    {
        if (white.Texture is { } texture)
            Curved(on, texture, color, angle, y, r, w, h, 0, 1);
    }

    // Round glow fading toward the edge
    public static void Soft(Canvas on, Mat4 model, Color color)
    {
        if (soft.Texture is { } texture)
            Textured(on, model, texture, color);
    }

    public static void Solid(Canvas on, Mat4 model, Color color)
    {
        if (white.Texture is { } texture)
            Textured(on, model, texture, color);
    }
}
