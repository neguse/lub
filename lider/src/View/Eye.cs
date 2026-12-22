// The viewer's eye: from where lider's space is seen, and what a pixel of the display or a ray meets in it.
// Outside XR it stands at the origin and looks forward. The row of windows on the cylinder is slid and zoomed for reading; screens fixed to the view and flat screens are not.
// In XR it is the head. Boards are then drawn once for each of its two eyes.
// Things on a screen are drawn and hit in a reference layout (the cylinder's axis through the anchor's origin, height 0), and Pose carries them to where the screen is.
using Lub;
using Lubx;

namespace LiderCore;

class Eye
{
    const float Near = 0.05f;
    const float Far = 100;

    // Size of the display (px)
    public int DisplayW = 1;
    public int DisplayH = 1;
    // Vertical field of view outside XR. Narrowing it with the wheel zooms in for reading: by 4 degrees per notch, between 15 and 90 degrees
    public float Fov = Space.FlatFov;
    const float NotchFov = 4 * (Math.PI / 180);
    const float MinFov = 15 * (Math.PI / 180);
    const float MaxFov = 90 * (Math.PI / 180);
    // View-projection of the world outside XR, as the last frame was drawn
    public Mat4 World = Mat4.Zero;
    // How far the row is slid to the side outside XR, in proportion to the depth
    public float SlidX = 0;
    // Whether anything was drawn with World yet (until then the row is not slid)
    bool slid = false;
    // View-projection of what is fixed to the view (outside XR the camera with the default field of view, in XR the eye being drawn), and the matrix from the view to lider's space (identity outside XR)
    Mat4 view = Mat4.Identity;
    Mat4 toWorld = Mat4.Identity;
    // Whether the last frame was drawn for the eyes of XR
    public bool InXr = false;
    // Direction of the head in XR
    public Ray Gaze = new Ray(new Vec3(0, 0, 0), new Vec3(0, 0, 1));
    XrAnchor anchor = new XrAnchor { };

    // Whether the cylinder around the viewer is unrolled: outside XR you cannot turn your head to read
    public bool Unrolled() => !Xr.Active();

    // How the cylinder around the viewer is seen, and how screen is seen
    public ScreenShape Around() => Unrolled() ? ScreenShape.Plane : ScreenShape.Cylinder;
    public ScreenShape ShapeOf(Screen screen) => screen.OnPlane() ? ScreenShape.Plane : Around();

    // ---- Where the eye is

    // Outside XR, before anything of a frame is placed: the display has this size
    public void Stand(int displayW, int displayH)
    {
        InXr = false;
        DisplayW = displayW;
        DisplayH = displayH;
        view = Camera(Space.FlatFov);
        toWorld = Mat4.Identity;
        if (!slid)
            World = Camera(Fov);
    }

    // Outside XR, shifts the row sideways and up, both in proportion to the depth (every layer shifts by the same angle).
    // Moving the eye would cause parallax between the layers, so it stays at the origin
    public void Slide(float x, float y)
    {
        World = Camera(Fov) * (Mat4.Identity with { M02 = x, M12 = y });
        SlidX = x;
        slid = true;
    }

    public void Zoom(float notches)
    {
        Fov = Math.Max(MinFov, Math.Min(MaxFov, Fov - notches * NotchFov));
    }

    // Half of the height that the display shows at that depth (meters)
    public float HalfHeight(float depth) => depth * Math.Tan(Fov * 0.5f);

    // View-projection of the camera at the origin that looks forward, with this vertical field of view
    Mat4 Camera(float fov) => Camera3d.Vp(new Camera3dOptions
    {
        Eye = new Vec3(0, 0, 0),
        Target = new Vec3(0, 0, 1),
        Fov = fov,
        Near = Near,
        Far = Far,
        Aspect = (float)DisplayW / DisplayH,
    });

    // In XR, takes over the pose of the head. Returns the left and the right eye, none while there is no pose
    public List<XrView> Look()
    {
        if (Xr.View(XrEye.Left, Near, Far) is not { } left || Xr.View(XrEye.Right, Near, Far) is not { } right)
            return [];
        if (!anchor.IsSet())
            anchor.Recenter(left, right);
        InXr = true;
        // The head is at the midpoint of both eyes and looks along the left eye's direction
        var middle = (left.Position + right.Position) * 0.5f;
        Gaze = FromXr(middle, left.Orientation * new Vec3(0, 0, -1));
        var flip = Mat4.Scale(new Vec3(1, 1, -1));
        toWorld = flip * anchor.ToLocal().Inverse() * Mat4.Translate(middle) * left.Orientation.ToMat4() * flip;
        return [left, right];
    }

    // In XR, what follows is drawn for that eye. Returns its view-projection of the world
    public Mat4 Through(XrView eye)
    {
        var world = Space.FromXr(anchor.ViewProjection(eye));
        view = world * toWorld;
        return world;
    }

    // Turns a point and direction in the XR LOCAL space into a ray in lider's space
    public Ray FromXr(Vec3 position, Vec3 direction)
    {
        var toAnchor = anchor.ToLocal().Inverse();
        var p = toAnchor.MulPoint(position);
        var d = toAnchor.MulDir(direction);
        return new Ray(new Vec3(p.X, p.Y, -p.Z), new Vec3(d.X, d.Y, -d.Z));
    }

    // ---- What a pixel or a ray meets

    // Ray through a pixel of the display
    public Ray RayAt(float x, float y) => Camera3d.ViewportRay(World, x, y, DisplayW, DisplayH);

    // The same, but in XR, which has no display, the direction of the head
    public Ray Pointed(float x, float y) => InXr ? Gaze : RayAt(x, y);

    // Where ray hits screen's surface (coordinates on the screen surface; null if it does not hit)
    public Vec2? Meet(Screen screen, Ray ray) =>
        OnCylinder(screen, ray) is { } at ? new Vec2(screen.XAt(at.Angle), screen.YAt(at.Y)) : null;

    // The same as an angle and a height on the cylinder of radius Space.R
    public CylinderPoint? OnCylinder(Screen screen, Ray ray) => ShapeOf(screen).Meet(RayOn(screen, ray), Space.R);

    // Where ray hits the board of width w and height h centered at angle and height y on screen (0..1 within the board; null if it does not hit)
    public Vec2? HitBoard(Screen screen, Ray ray, float angle, float y, float w, float h) =>
        ShapeOf(screen).HitBoard(RayOn(screen, ray), angle, y, Space.R, w, h);

    // Turns a ray in lider's space into the reference layout of screen
    Ray RayOn(Screen screen, Ray ray)
    {
        if (ByViewer(screen))
        {
            if (InXr)
            {
                var toHead = toWorld.Inverse();
                ray = new Ray(toHead.MulPoint(ray.Origin), toHead.MulDir(ray.Dir));
            }
            else
            {
                // The ray in view coordinates through the same pixel
                var px = PxOf(World, ray.At(1));
                ray = Camera3d.ViewportRay(view, px.X, px.Y, DisplayW, DisplayH);
            }
        }
        var back = Pose(screen).Inverse();
        return new Ray(back.MulPoint(ray.Origin), back.MulDir(ray.Dir));
    }

    // ---- Where something of the space is on the display, in the last frame drawn outside XR (px, top left is 0,0)

    public Vec2 PxOf(Mat4 vp, Vec3 p)
    {
        var c = vp * new Vec4(p.X, p.Y, p.Z, 1);
        return new Vec2((c.X / c.W * 0.5f + 0.5f) * DisplayW, (0.5f - c.Y / c.W * 0.5f) * DisplayH);
    }

    // A point in the reference layout of screen
    public Vec2 PxOn(Screen screen, Vec3 p) => PxOf(VpOf(screen, World), p);

    // (x, y) on screen's surface
    public Vec2 PxAt(Screen screen, float x, float y) => PxOn(screen, ShapeOf(screen).At(screen.AngleAt(x), screen.HeightAt(y), Space.R));

    // ---- Where to draw

    // Things on screen (world is for things in world coordinates)
    public Canvas CanvasOf(Screen screen, Canvas world) => world with { Vp = VpOf(screen, world.Vp), Shape = ShapeOf(screen) };

    // Draws a rectangle on screen's surface (center x and y, width, height) with a color or a texture
    public void DrawRect(Screen screen, Canvas world, Vec4 rect, Color color, TextureRef? picture = null)
    {
        var on = CanvasOf(screen, world);
        var k = screen.Apparent();
        var angle = screen.AngleAt(rect.X);
        var y = screen.HeightAt(rect.Y);
        if (picture is { } tex)
            Quad3d.Curved(on, tex, color, angle, y, Space.R, rect.Z * k, rect.W * k, 0, 1);
        else
            Quad3d.CurvedSolid(on, color, angle, y, Space.R, rect.Z * k, rect.W * k);
    }

    Mat4 VpOf(Screen screen, Mat4 world) => (ByViewer(screen) ? view : world) * Pose(screen);

    // Whether screen is drawn in viewer coordinates (rather than world coordinates).
    // Always for screens fixed to the view. Outside XR, flat screens too: sliding and zooming is for reading the row on the cylinder
    bool ByViewer(Screen screen) => screen.Anchor == ScreenAnchor.View || (!InXr && screen.OnPlane());

    // Matrix that carries screen from the reference layout to its current position.
    // Flat screens put their position into the surface coordinates and are drawn at radius Space.R, so they are scaled from the origin by the distance ratio and carried to the screen's distance
    Mat4 Pose(Screen screen)
    {
        if (screen.OnPlane())
        {
            var far = screen.Position.Z / Space.R;
            return Mat4.Scale(new Vec3(far, far, far));
        }
        var deeper = screen.Radius() - Space.R;
        // While the cylinder is unrolled, carry straight back
        if (Unrolled())
            return Mat4.Translate(new Vec3(0, screen.Position.Y, deeper));
        return Mat4.Translate(new Vec3(deeper * Math.Sin(screen.Angle()), screen.Position.Y, deeper * Math.Cos(screen.Angle())));
    }
}
