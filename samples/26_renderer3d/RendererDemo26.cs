// A scene drawn with Renderer3d of Lubx, which makes the light, the shadows and the haze around bright things.
// Run: lub samples/26_renderer3d/RendererDemo26.csproj
// Words after -- change the picture: style (fog, lines around things, dark corners), nossao (no dark in the gaps
// between things), and debug=ao, debug=bloom or debug=hdr (a picture from the middle of the work, not the last one).
using Lub;
using Lubx;

class RendererDemo26 : IGame
{
    Renderer3d renderer = new Renderer3d { Key = "demo26" };
    Mesh3d cube = new Mesh3d { Key = "demo26_cube" };
    Mesh3d cylinder = new Mesh3d { Key = "demo26_cyl" };
    Mesh3d ball = new Mesh3d { Key = "demo26_sph" };
    Mesh3d snowman = new Mesh3d { Key = "demo26_chara" };
    float time = 0;

    public void Init()
    {
        // The shadows reach this far around the point that the camera looks at
        renderer.Shadow.Extent = 7;
        foreach (var word in App.Args()) Set(word);
    }

    void Set(string word)
    {
        switch (word)
        {
            case "style":
                renderer.Fog = new Renderer3dFog { Color = new Color(0.55f, 0.6f, 0.7f), Density = 0.045f };
                renderer.Outline = new Renderer3dOutline { Color = new Color(0.1f, 0.08f, 0.12f), Threshold = 0.4f };
                renderer.Vignette = 0.35f;
                break;
            case "nossao":
                renderer.Ssao.Enabled = false;
                break;
            case "debug=ao":
                renderer.DebugView = Renderer3dDebugView.Ao;
                break;
            case "debug=bloom":
                renderer.DebugView = Renderer3dDebugView.Bloom;
                break;
            case "debug=hdr":
                renderer.DebugView = Renderer3dDebugView.Hdr;
                break;
            default:
                Console.WriteLine($"unknown word: {word}");
                break;
        }
    }

    public void Frame(float dt)
    {
        time += dt;
        if (App.JustLoaded()) MakeMeshes();

        // The camera goes around the scene
        renderer.Begin(new Camera
        {
            Eye = new Vec3(Math.Cos(time * 0.3f) * 7.5f, 4.2f, Math.Sin(time * 0.3f) * 7.5f),
            Target = new Vec3(0, 0.7f, 0),
            Fov = MathUtil.Radians(42),
        });

        // Before they are scaled, the cube and the ball are 2 high and the cylinder 1
        Draw(cube, new Vec3(0, -0.1f, 0), new Vec3(5.5f, 0.1f, 5.5f), Color.Hex(0x76816F));
        renderer.Draw(cube,
            Mat4.Translate(new Vec3(-2.2f, 0.5f, 1.2f)) * Mat4.RotateY(-time * 0.7f) * Mat4.Scale(Vec3.Splat(0.5f)),
            new Draw3dOptions { Tint = Color.Hex(0xE8A33D) });
        Draw(cylinder, new Vec3(2.1f, 0.6f, 1.4f), new Vec3(0.45f, 1.2f, 0.45f), Color.Hex(0x4FB8C4));
        Draw(ball, new Vec3(1.6f, 0.55f + Math.Abs(Math.Sin(time * 2)) * 0.8f, -1.6f), Vec3.Splat(0.55f), Color.Hex(0xE85C5C));
        // A pane of glass
        renderer.Draw(cube, Mat4.Translate(new Vec3(0, 0.9f, 2.6f)) * Mat4.Scale(new Vec3(1.6f, 0.9f, 0.04f)),
            new Draw3dOptions { Tint = new Color(0.55f, 0.75f, 0.95f, 0.35f), Blend = Blends.Alpha });
        // A lamp. It is brighter than white, so there is a haze of light around it.
        Draw(ball, new Vec3(-1.9f, 2.6f, -1.9f), Vec3.Splat(0.22f), new Color(5, 4.2f, 2.4f));

        renderer.Draw(snowman, Mat4.RotateY(Math.PI), new Draw3dOptions { Bones = Pose() });
        renderer.End();
    }

    void MakeMeshes()
    {
        cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
        cylinder.SetParts([Shapes.Cylinder(Vec3.Zero, 1, 1, Color.White, 28)]);
        ball.SetParts([Shapes.Sphere(Vec3.Zero, 1, Color.White, 14, 24)]);
        snowman.SetSdf(Snowman(), 48);
    }

    void Draw(Mesh3d mesh, Vec3 position, Vec3 size, Color color)
    {
        renderer.Draw(mesh, Mat4.Translate(position) * Mat4.Scale(size), new Draw3dOptions { Tint = color });
    }

    // A shape that the CPU makes a mesh of once. Bones turn its parts, see Pose(). In 19_sdf the GPU makes one in each frame
    static SdfShape Snowman()
    {
        var body = Sdf.Sphere(0.5f).Move(new Vec3(0, 0.5f, 0)).Bone("body", new Vec3(0, 0.3f, 0));
        var head = Sdf.Sphere(0.32f).Move(new Vec3(0, 1.05f, 0)).Bone("head", new Vec3(0, 0.8f, 0));
        var left = Sdf.Capsule(new Vec3(0.42f, 0.75f, 0), new Vec3(0.95f, 1.05f, 0), 0.09f)
            .Bone("arm_l", new Vec3(0.42f, 0.75f, 0));
        var right = Sdf.Capsule(new Vec3(-0.42f, 0.75f, 0), new Vec3(-0.95f, 1.05f, 0), 0.09f)
            .Bone("arm_r", new Vec3(-0.42f, 0.75f, 0));
        var eyes = Sdf.Sphere(0.045f).Move(new Vec3(0.11f, 1.14f, -0.27f)).MirrorX().Paint(Color.Hex(0x24211E), 0, 0.3f);
        var nose = Sdf.Capsule(new Vec3(0, 1.02f, -0.30f), new Vec3(0, 1, -0.48f), 0.05f).Paint(Color.Hex(0xE07830));
        return body.Smin(head, 0.08f).Smin(left, 0.05f).Smin(right, 0.05f).Paint(Color.Hex(0xF2EEE6)).Union(eyes).Union(nose);
    }

    // The snowman waves both arms to the same side
    List<float> Pose()
    {
        var wave = Math.Sin(time * 3) * 0.5f;
        var nod = -Math.Sin(time * 1.7f) * 0.12f;
        return Bones.Pack(snowman.Data, bone => bone.Name switch
        {
            "arm_l" => Bones.PivotRot(bone.Pivot, Mat4.RotateZ(-0.3f - wave * 0.6f)),
            "arm_r" => Bones.PivotRot(bone.Pivot, Mat4.RotateZ(0.3f - wave * 0.6f)),
            "head" => Bones.PivotRot(bone.Pivot, Mat4.RotateX(nod)),
            _ => null,
        });
    }
}
