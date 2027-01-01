// A snowman that is one function of a place (a signed distance field, SDF): Model() says how far the surface is from there, and what color it has.
// The GPU calls this function, and the snowman is drawn from it in two ways:
// - Left, as a mesh. The GPU spreads triangles over the surface, and Renderer3d draws them like those of the ground.
// - Right, by ray marching. Each pixel follows its ray until the function says that the surface is there. However near the camera is, no triangles show.
// Change a number of Model() and save: the next frame shows it on both sides.
// Run: lub samples/19_sdf/Sdf19.csproj
using Lub;
using Lubx;

class Sdf19 : IGame
{
    // The snowman has to stay inside of this box. What sticks out is cut off.
    static readonly Vec3 Low = new Vec3(-1.5f, -1.2f, -0.8f);
    static readonly Vec3 High = new Vec3(1.5f, 1.0f, 0.8f);

    // For the mesh, the longest side of the box is cut into this many cells. More of them show finer things and take longer.
    const int Cells = 64;
    // The mesh has room for this many squares, and takes as long as if all were there. With 64 cells the snowman has about 6000. What is more is missing.
    const int MostSquares = 10000;

    static readonly Color Night = new Color(0.09f, 0.09f, 0.12f);

    Renderer3d meshed = new Renderer3d { Key = "sdf19/meshed", Background = Night };
    // In its shadow map the snowman would be the box that the rays go through, so the shadows come from Shaded()
    Renderer3d marched = new Renderer3d { Key = "sdf19/marched", Background = Night, Shadow = new Renderer3dShadow { Enabled = false } };
    Mesh3d ground = new Mesh3d { Key = "sdf19/ground" };
    Mesh3d snowman = new Mesh3d { Key = "sdf19/snowman" };
    Mesh3d box = new Mesh3d { Key = "sdf19/box" };

    float time = 0;
    // How far the arms and the head are turned now
    float swing = 0;
    float nod = 0;

    SdfSurface Model(SdfPoint p)
    {
        // First what is done to the place, then the shape that is put there
        var body = p.Move(new Vec3(0, -0.42f, 0)).Sphere(0.72f);
        var face = Turned(p, new Vec3(0, 0.10f, 0), -nod);
        var head = face.Move(new Vec3(0, 0.48f, 0)).Sphere(0.46f);
        // One arm, and the same in a mirror
        var shoulder = new Vec3(0.56f, -0.32f, 0);
        var arms = Turned(p.MirrorX(), shoulder, -swing).Capsule(shoulder, new Vec3(1.04f, 0.24f, 0), 0.13f);
        // The eyes are hollows, and a hollow has the color of the shape that cuts it out
        var eyes = face.MirrorX().Move(new Vec3(0.17f, 0.56f, -0.40f)).Sphere(0.11f).Paint(Color.Hex(0x1E2130), 0, 0.15f);

        // Smin joins two shapes with a soft seam, and Ssub cuts one out with a soft edge
        return body.Smin(head, 0.22f).Smin(arms, 0.10f).Paint(Color.Hex(0xE58B52)).Ssub(eyes, 0.06f);
    }

    // Around a joint, like a bone
    static SdfPoint Turned(SdfPoint p, Vec3 joint, float rad) => p.Move(joint).Rotate(new Vec3(0, 0, 1), rad).Move(-joint);

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt;
        if (App.JustLoaded())
        {
            ground.SetParts([Shapes.Box(new Vec3(0, -1.1f, 0), new Vec3(1.6f, 0.1f, 1.6f), Color.Hex(0x76816F))]);
            box.SetParts([Shapes.Box((Low + High) * 0.5f, (High - Low) * 0.5f, Color.White)]);
        }
        swing = Math.Sin(time * 4) * 0.5f;
        nod = Math.Sin(time * 2) * 0.10f;

        var around = Math.Sin(time * 0.5f) * 0.8f;
        var camera = new Camera
        {
            Eye = new Vec3(Math.Sin(around) * 4.2f, 0.75f, Math.Cos(around) * -4.2f),
            Target = new Vec3(0, -0.05f, 0),
            Fov = MathUtil.Radians(45),
        };
        var (width, height) = Gfx.Size();
        meshed.Viewport = new Rect(0, 0, width / 2, height);
        marched.Viewport = new Rect(width / 2, 0, width - width / 2, height);
        DrawMesh(camera);
        DrawMarched(camera);
    }

    void DrawMesh(Camera camera)
    {
        // Three lists that the GPU calculates: how far the surface is from each point of a grid, a square for each place where it goes through the grid,
        // and the corners of the triangles. In a frame in which nothing that Model() reads has changed, they stay, and nothing is calculated.
        var field = SdfField.Of(Low, High, Cells);
        var far = Gpu.Fill("sdf19/far", field.Points(), i => Model(new SdfPoint(field.Point(i))).Distance);
        var squares = Gpu.Collect("sdf19/squares", field.Edges(), MostSquares, i => field.Square(far, i));
        var corners = Gpu.Fill("sdf19/corners", squares.Most * 6, i => field.Dressed(p => Model(p), far, squares, i));
        snowman.SetList(corners);

        meshed.Begin(camera);
        meshed.Draw(ground, Mat4.Identity);
        meshed.Draw(snowman, Mat4.Identity);
        meshed.End();
    }

    void DrawMarched(Camera camera)
    {
        marched.Begin(camera);
        if (marched.ViewProj is not { } toScreen) return;
        var light = marched.Lighting();
        marched.Draw(ground, Mat4.Identity, new Draw3dOptions { Pixels = Gpu.Pixels<Renderer3dLit, Color>(lit => Shaded(lit, light)) });
        // The pixels of the box are those that may see the snowman
        marched.Draw(box, Mat4.Identity, new Draw3dOptions { Pixels = Gpu.Pixels<Renderer3dLit, Pixel>(back => Marched(back, light, toScreen)) });
        marched.End();
    }

    // What a ray meets on its way through the box. It comes from the eye and ends at `back`, on the far side.
    Pixel? Marched(Renderer3dLit back, Renderer3dLighting light, Mat4 toScreen)
    {
        if (SdfMarch.Hit(p => Model(p), Low, High, light.Eye, back.At) is not { } hit) return null;
        var (rgb, metallic, roughness) = (hit.Surface.Rgb, hit.Surface.Metallic, hit.Surface.Roughness);
        // Light is added up in linear values, and the colors of the shape are sRGB
        var albedo = new Color(Math.Pow(rgb.X, 2.2f), Math.Pow(rgb.Y, 2.2f), Math.Pow(rgb.Z, 2.2f));
        if (Shaded(back with { At = hit.At, Normal = hit.Normal, MetalRough = new Vec2(metallic, roughness), Albedo = albedo }, light) is not { } color) return null;
        // The depth of the snowman and not of the box, so that the ground hides what is under it, and the rest hides the ground
        return new Pixel(color, SdfMarch.Depth(hit.At, toScreen));
    }

    // The color that Renderer3d gives a mesh, with as much of the light as comes past the snowman. The same function says how much that is.
    Color? Shaded(Renderer3dLit lit, Renderer3dLighting light)
    {
        var shine = SdfMarch.Light(p => Model(p), lit.At, light.Toward, near: 0.02f, far: 4, softness: 0.05f);
        return Renderer3dPasses.LitPixel(lit, light with { Color = light.Color * shine });
    }
}
