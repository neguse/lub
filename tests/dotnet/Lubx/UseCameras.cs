using Lub;
using Lubx;

namespace UseLubx;

/// `Camera2d`、`Camera3d`、`XrAnchor`、`FpsMeter`。
class UseCameras
{
    Camera2d camera2d = new Camera2d { Ppm = 50, OriginX = 320, OriginY = 340, LogicalW = 640, LogicalH = 360 };
    FpsMeter meter = new FpsMeter { Fps = 60 };

    public void Frame()
    {
        meter.Tick();
        Check.That(meter.Fps > 0, "there is a number of frames");
        Flat();
        Solid();
        Turned();
    }

    void Flat()
    {
        Check.Near(camera2d.Sx(1), 370, "Sx");
        Check.Near(camera2d.Sy(1), 290, "Sy");
        Check.Near(camera2d.Wx(370), 1, "Wx");
        Check.Near(camera2d.Wy(290), 1, "Wy");
        var (w, h) = Gfx.Size();
        var mouse = camera2d.MouseWorld();
        Check.Near(camera2d.Sx(mouse.X) * w / 640, Input.MousePos().X, "the x of the mouse, there and back");
        Check.Near(camera2d.Sy(mouse.Y) * h / 360, Input.MousePos().Y, "the y of the mouse, there and back");
    }

    static void Solid()
    {
        var vp = Camera3d.Vp(new Camera3dOptions
        {
            Eye = new Vec3(0, 0, -5),
            Target = Vec3.Zero,
            Up = new Vec3(0, 1, 0),
            Fov = MathUtil.Radians(90),
            Near = 1,
            Far = 9,
            Aspect = 2,
        });
        Check.That(Camera3d.Project(vp, new Vec3(0, 0, -6), 200, 100) == null, "what is behind the camera is nowhere");
        if (Camera3d.Project(vp, new Vec3(0, 5, 0), 200, 100) is not { } top) throw new Exception("the point is not on the screen");
        Check.Near(top.X, 100, "a point above is in the middle");
        Check.Near(top.Y, 0, "a point above is at the upper end");
        Check.That(top.Z > 0 && top.Z < 1, "a point has a depth");
        var ray = Camera3d.ViewportRay(vp, top.X, top.Y, 200, 100);
        Check.Near(ray.Dir.Length(), 1, "the length of the direction of a ray");
        if (ray.IntersectPlane(Vec3.Zero, new Vec3(0, 0, -1)) is not { } away) throw new Exception("the ray misses the plane");
        Check.Near(ray.At(away).Y, 5, "the ray goes through the point");
    }

    static void Turned()
    {
        var anchor = new XrAnchor { };
        Check.That(!anchor.IsSet() && anchor.ToLocal() == Mat4.Identity, "the anchor begins where the viewer began");
        // A quarter to the left, so that -x lies in front
        var turned = Quat.FromAxisAngle(new Vec3(0, 1, 0), Math.PI / 2);
        var left = new XrView(Gfx.MainTex, 8, 8, new Vec3(2, 1.6f, 0.03f), turned, Mat4.Identity);
        var right = left with { Position = new Vec3(2, 1.6f, -0.03f) };
        anchor.Recenter(left, right);
        Check.That(anchor.IsSet(), "the anchor is set");
        var ahead = anchor.ToLocal().MulPoint(new Vec3(0, 0, -1));
        Check.Near(ahead.X, 1, "x ahead of the viewer");
        Check.Near(ahead.Y, 1.6f, "y ahead of the viewer");
        Check.Near(ahead.Z, 0, "z ahead of the viewer");
        Check.Near(anchor.ViewProjection(left).MulPoint(new Vec3(0, 0, -1)).X, 1, "x ahead, in the view of an eye");
        anchor.Reset();
        Check.That(!anchor.IsSet() && anchor.ToLocal() == Mat4.Identity, "Reset goes back");
    }
}
