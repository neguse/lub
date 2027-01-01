// What the objects need to draw themselves. Each of them is a cube with sides of 1, stretched and colored.
// Each calls Gpu.Draw in a method of its own: lider shows that line for what is picked in the picture.
// The screen is seen by one camera. In XR there is a view for each eye, and the game stands small in front of the player.
using Lub;
using Lubx;

// Where a picture of the game goes, and from where it is seen
record struct View(TextureRef Target, Mat4 Camera);

class Render
{
    public const int CubeVertices = 36;
    public static readonly DrawOptions Options = new DrawOptions { Cull = GfxCull.None };
    public static readonly Color Background = new Color(0.05f, 0.05f, 0.15f);

    // There are no vertices to read: the number of a corner says on which side of the cube it is and where on it.
    // The sides are not equally bright.
    public static Corner<Color> Cube(int i, Mat4 toScreen, Color color)
    {
        var side = i / 6;
        var n = i % 6;
        var a = n == 1 || n == 4 || n == 5 ? 0.5f : -0.5f;
        var b = n == 2 || n == 3 || n == 5 ? 0.5f : -0.5f;
        var s = side % 2 == 1 ? 0.5f : -0.5f;
        var (at, light) = (side / 2) switch
        {
            0 => (new Vec3(s, a, b), 0.7f),
            1 => (new Vec3(a, s, b), s > 0 ? 1 : 0.45f),
            _ => (new Vec3(a, b, s), 0.85f),
        };
        return new Corner<Color>(toScreen * Vec4.FromVec3(at, 1), new Color(color.R * light, color.G * light, color.B * light, color.A));
    }

    XrAnchor anchor = new XrAnchor { };

    // Where to draw in this frame: the screen, or both eyes. Empty when XR can not show this frame.
    public List<View> Views()
    {
        if (!Xr.Active())
        {
            var camera = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(0, 0, -8), Target = Vec3.Zero });
            return [new View(Gfx.MainTex, camera)];
        }

        if (Xr.View(XrEye.Left, 0.05f, 100) is not { } left || Xr.View(XrEye.Right, 0.05f, 100) is not { } right) return [];
        if (!anchor.IsSet()) anchor.Recenter(left, right);
        // 1 of the game is 0.18 m. It stands 2.6 m in front of the eyes, which is -z as in OpenXR, and a little lower.
        var world = Mat4.Translate(new Vec3(0, -0.15f, -2.6f)) * Mat4.Scale(Vec3.Splat(0.18f));
        return [
            new View(left.Target, anchor.ViewProjection(left) * world),
            new View(right.Target, anchor.ViewProjection(right) * world),
        ];
    }
}
