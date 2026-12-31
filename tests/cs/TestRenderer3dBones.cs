// The bones of Renderer3d: one mesh is drawn twice in a frame, and the bones put it to two places. In the picture it has to stand at both, with a
// shadow beside each, and not where it is without bones.
using Lub;
using Lubx;

class TestRenderer3dBones : IGame
{
    const int Size = 128;

    int frame = 0;
    Renderer3d ren = new Renderer3d { Key = "r3d_bones" };
    Mesh3d ball = new Mesh3d { Key = "r3d_bones_ball" };
    Mesh3d floor = new Mesh3d { Key = "r3d_bones_floor" };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Size, Height = Size });
        ren.Ssao.Enabled = false;
        ren.Bloom.Enabled = false;
        ren.Aa.Enabled = false;
        ren.Dither = false;
        // From the right, so that the shadow of what is 1 above the floor falls 1 to its left
        ren.Light.Dir = new Vec3(1, 1, 0);
    }

    static List<float> At(Mesh3d mesh, Vec3 place) => Bones.Pack(mesh.Data, bone => Mat4.Translate(place));

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame == 1)
        {
            ball.SetSdf(Sdf.Sphere(0.4f).Paint(new Color(1, 0, 0)).Bone("ball", Vec3.Zero), 16);
            floor.SetParts([Shapes.Box(Vec3.Zero, new Vec3(12, 0.1f, 12), Color.White)]);
        }
        var above = Mat4.Translate(new Vec3(0, 1, 0));
        ren.Begin(new Camera { Eye = new Vec3(0, 8, 0), Target = Vec3.Zero, Up = new Vec3(0, 0, 1) });
        ren.Draw(floor, Mat4.Identity);
        ren.Draw(ball, above, new Draw3dOptions { Bones = At(ball, new Vec3(-1, 0, 0)) });
        ren.Draw(ball, above, new Draw3dOptions { Bones = At(ball, new Vec3(2, 0, 0)) });
        ren.End();

        var (w, h) = Gfx.Size();
        if (frame == 3) Gfx.RequestRead("r3d_bones", Assets.RenderTarget("r3d_bones/ldr", w, h, GfxPixelFormat.Rgba8), 1);
        if (Gfx.TakeRead("r3d_bones") is { } read)
        {
            Check.That(IsRed(read, -1) && IsRed(read, 2), $"at -1 and 2 there are {Seen(read, -1, 1)} and {Seen(read, 2, 1)}, want the red balls");
            var lit = Seen(read, 0, 0).Y;
            Check.That(lit > 100, $"the floor at 0, where the ball is without bones, has {lit}, want light");
            var (one, other) = (Seen(read, -2, 0).Y, Seen(read, 1, 0).Y);
            Check.That(one < lit * 0.8f && other < lit * 0.8f, $"beside the balls the floor has {one} and {other}, want shadows, darker than the {lit} in the light");
            Check.Pass();
            return;
        }
        Check.That(frame < 20, "the readback did not arrive");
    }

    bool IsRed(TextureRead read, float x)
    {
        var color = Seen(read, x, 1);
        return color.X > 60 && color.Y < color.X * 0.5f;
    }

    // The color in the picture, from 0 to 255, of what is at x, so high above the floor.
    Vec3 Seen(TextureRead read, float x, float height)
    {
        if (ren.ViewProj is not { } viewProj || Camera3d.Project(viewProj, new Vec3(x, height, 0), read.Width, read.Height) is not { } at) return Vec3.Zero;
        var from = (int)at.Y * read.Stride + (int)at.X * 4;
        return new Vec3(read.Pixels.At(from), read.Pixels.At(from + 1), read.Pixels.At(from + 2));
    }
}
