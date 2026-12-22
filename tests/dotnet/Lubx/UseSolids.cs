using Lub;
using Lubx;

namespace UseLubx;

/// `Mesh3d`、`Shapes`、`Sdf`、`SdfPanel`、`Bones`、`Renderer3d`: 立体。
class UseSolids
{
    const string GlowVs = """
        struct VSOut { float4 color : COLOR; float4 pos : SV_Position; };
        struct V { float3 pos; float pad0; float3 normal; float pad1; float3 color; float pad2; float2 mr; float2 pad3; };
        StructuredBuffer<V> verts;
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          VSOut o;
          o.pos = mul(r3d.mvp, float4(verts[vid].pos, 1.0f));
          o.color = float4(verts[vid].normal * 0.5f + 0.5f, 1.0f) * r3d.tint;
          return o;
        }
        """;
    const string GlowFs = """
        LUB_TEXTURE2D(pattern);
        struct FSIn { float4 color : COLOR; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return i.color * LUB_SAMPLE_LOD(pattern, i.color.xy);
        }
        """;

    Renderer3d ren = new Renderer3d
    {
        Key = "use_ren",
        Viewport = new Rect(0, 80, 320, 200),
        Background = new Color(0.3f, 0.4f, 0.5f),
        Fog = new Renderer3dFog { Color = new Color(0.5f, 0.6f, 0.7f), Density = 0.02f },
        Outline = new Renderer3dOutline { Color = Color.Black, Threshold = 0.4f },
        Exposure = 0.2f,
        Vignette = 0.3f,
    };
    Mesh3d cube = new Mesh3d { Key = "use_cube" };
    Mesh3d cylinder = new Mesh3d { Key = "use_cylinder" };
    Mesh3d ball = new Mesh3d { Key = "use_ball" };
    Mesh3d mixed = new Mesh3d { Key = "use_mixed" };
    Mesh3d doll = new Mesh3d { Key = "use_doll" };
    Mesh3d many = new Mesh3d { Key = "use_many" };
    SdfShape? shape = null;
    Atlas pattern = new Atlas { Key = "use_pattern" };
    float time = 0;

    static SdfShape Doll()
    {
        var body = Sdf.Sphere(0.5f).Paint(Color.Hex(0xC05030), 0, 0.6f);
        var hat = Sdf.CappedCone(new Vec3(0, 0.4f, 0), new Vec3(0, 1.1f, 0), 0.35f, 0).Round(0.03f);
        var arm = Sdf.Capsule(new Vec3(0.5f, 0.1f, 0), new Vec3(1.1f, 0.1f, 0), 0.14f)
            .Paint(Color.Hex(0x30A060))
            .Bone("arm", new Vec3(0.5f, 0.1f, 0));
        return body.Smin(hat, 0.1f).Bone("body", Vec3.Zero).Union(arm);
    }

    // Every shape and every way to change one, in rows.
    static SdfShape Many()
    {
        var up = new Vec3(0, 0.5f, 0);
        var box = Sdf.Box(new Vec3(0.3f, 0.1f, 0.1f)).Rotate(new Vec3(0, 0, 1), 0.5f);
        var ball = Sdf.Sphere(0.25f);
        List<SdfShape> shapes = [
            Sdf.Box(Vec3.Splat(0.2f)).Round(0.05f),
            Sdf.RoundBox(new Vec3(0.3f, 0.2f, 0.2f), 0.05f).Twist(1),
            Sdf.BoxFrame(Vec3.Splat(0.3f), 0.04f),
            Sdf.Ellipsoid(new Vec3(0.3f, 0.2f, 0.1f)).Bend(0.5f),
            Sdf.RoundCone(Vec3.Zero, up, 0.2f, 0.1f),
            Sdf.CappedCylinder(Vec3.Zero, up, 0.2f).Onion(0.05f),
            Sdf.RoundedCylinder(0.2f, 0.3f, 0.05f),
            Sdf.Torus(0.25f, 0.1f).Elongate(new Vec3(0.1f, 0, 0)),
            Sdf.CappedTorus(1, 0.3f, 0.05f),
            Sdf.Link(0.1f, 0.2f, 0.05f),
            Sdf.HexPrism(0.2f, 0.1f).Extrude(0.1f),
            Sdf.TriPrism(0.2f, 0.1f),
            Sdf.Octahedron(0.3f).Scale(0.8f),
            Sdf.Pyramid(0.2f, 0.4f),
            Sdf.CutSphere(0.3f, 0.1f),
            Sdf.SolidAngle(0.6f, 0.4f),
            Sdf.Rhombus(0.3f, 0.2f, 0.05f, 0.02f),
            Sdf.Vesica(Vec3.Zero, new Vec3(0.4f, 0, 0), 0.1f).PolarRepeat(5),
            Sdf.Sphere(0.1f).Move(new Vec3(0.2f, 0.1f, 0.1f)).MirrorX().MirrorY().MirrorZ(),
            Sdf.Box(new Vec3(0.05f, 0.3f, 0.1f)).Revolve(0.2f),
            Sdf.Sphere(0.1f).Repeat(new Vec3(0.3f, 0, 0), 1, 0, 0),
            Sdf.Sphere(0.3f).Displace(0.05f, 4, 3, 1),
            ball.Subtract(box),
            ball.Ssub(box, 0.05f),
            ball.Intersect(box),
            ball.Smax(box, 0.05f),
            ball.Xor(box),
            ball.UnionChamfer(box, 0.05f),
            ball.IntersectChamfer(box, 0.05f),
            ball.SubtractChamfer(box, 0.05f),
            ball.UnionStairs(box, 0.1f, 3),
            ball.Groove(box, 0.05f, 0.05f),
            ball.Tongue(box, 0.05f, 0.05f),
            ball.Pipe(box, 0.05f),
            ball.Engrave(box, 0.05f),
        ];
        var rows = shapes[0];
        for (var i = 1; i < shapes.Count; i++) rows = rows.Union(shapes[i].Move(new Vec3(i % 7 * 0.9f, i / 7 * -0.9f, 0)));
        return rows;
    }

    void Build()
    {
        Check.That(!cube.Ready(), "a mesh without data can not be drawn");
        cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
        Check.That(cube.Ready() && cube.IndexCount == 36, "the cube can be drawn");
        cylinder.SetParts([Shapes.Cylinder(Vec3.Zero, 1, 1, Color.White)]);
        ball.SetParts([Shapes.Sphere(Vec3.Zero, 1, Color.White)]);

        List<MeshPart> parts = [
            Shapes.Box(Vec3.Zero, new Vec3(0.5f, 0.25f, 0.5f), new Color(0.8f, 0.3f, 0.3f)),
            Shapes.Sphere(new Vec3(0, 0.6f, 0), 0.4f, new Color(0.3f, 0.3f, 0.8f), 8, 12),
            Shapes.Quad(new Vec3(-1, 0, -1), new Vec3(-1, 0, 1), new Vec3(1, 0, 1), new Vec3(1, 0, -1), Vec3.Up, new Color(0.5f, 0.5f, 0.5f)),
            Shapes.Tri(new Vec3(-1, 1, 0), new Vec3(0, 2, 0), new Vec3(1, 1, 0), new Vec3(0, 0, -1), Color.White),
        ];
        mixed.SetParts(parts);
        Check.That(mixed.IndexCount == 36 + 8 * 12 * 6 + 6 + 3, "three corners for each triangle");
        var made = mixed.Data;
        mixed.SetParts([.. parts]);
        Check.That(mixed.Data == made, "the same parts make no new mesh");
        parts[0] = parts[0] with { Roughness = 0.5f };
        mixed.SetParts(parts);
        Check.That(mixed.Data != made, "a part that differs makes a new mesh");

        doll.SetSdf(Doll(), 40, 0.05f);
        Check.That(doll.Skinned && !cube.Skinned, "the doll has bones");
        made = doll.Data;
        doll.SetSdf(Doll(), 40, 0.05f);
        Check.That(doll.Data == made, "the same shape makes no new mesh");
        doll.SetSdf(Doll().Scale(0.9f), 40, 0.05f);
        Check.That(doll.Data != made, "a shape that differs makes a new mesh");
        doll.SetSdf(Doll(), 40, 0.05f);
        var rows = Many();
        many.SetSdf(rows, 120);
        shape = rows;
        pattern.SetPixels(2, 2, Lists.Repeat((byte)255, 16));
    }

    /// 左半分に描く。pass の外で呼ぶ。
    public void Draw(float dt)
    {
        time += dt;
        if (App.JustLoaded()) Build();
        Settings();
        ren.Begin(new Camera
        {
            Eye = new Vec3(1, 2, -10),
            Target = new Vec3(1, 0.5f, 0),
            Up = new Vec3(0, 1, 0),
            Fov = MathUtil.Radians(45),
            Near = 0.5f,
            Far = 60,
        });
        ren.Draw(cube, Mat4.Translate(new Vec3(1, -3, 0)) * Mat4.Scale(new Vec3(9, 0.1f, 5)),
            new Draw3dOptions { Tint = new Color(0.4f, 0.5f, 0.4f) });
        ren.Draw(many, Mat4.Translate(new Vec3(-2, 3.4f, 1)));
        ren.Draw(cylinder, Mat4.Translate(new Vec3(-4, -2, 0)));
        ren.Draw(ball, Mat4.Translate(new Vec3(-4, -0.5f, 0)));
        ren.Draw(mixed, Mat4.Translate(new Vec3(-1.5f, -2, -1)));

        var swing = Mat4.RotateZ(0.6f + Math.Sin(time * 3) * 0.4f);
        var bones = Bones.Pack(doll.Data, bone => bone.Name == "arm" ? Bones.PivotRot(bone.Pivot, swing) : null);
        Check.That(bones.Count == Bones.Max * 16, "there is a matrix for each bone");
        ren.Draw(doll, Mat4.Translate(new Vec3(1, -2, -2)), new Draw3dOptions { Bones = bones });
        ren.Draw(doll, Mat4.Translate(new Vec3(3, -2, -2)));

        ren.Draw(cube, Mat4.Translate(new Vec3(5, -2.2f, -2)) * Mat4.Scale(Vec3.Splat(0.5f)),
            new Draw3dOptions { Tint = new Color(0.4f, 0.7f, 1, 0.5f), Blend = Blends.Alpha });
        if (pattern.Ready() && pattern.Texture is { } texture)
        {
            var glow = Gfx.UseShader("use_glow", $"{Renderer3d.ShaderUniforms}{GlowVs}", GlowFs, 1);
            var options = new Draw3dOptions { Shader = glow };
            options.Textures["pattern"] = texture;
            ren.Draw(cube, Mat4.Translate(new Vec3(5, -2.2f, 1)) * Mat4.Scale(Vec3.Splat(0.5f)), options);
        }
        Check.That(ren.ViewProj != null, "Begin makes the matrix");
        ren.End();
        Plain();
    }

    void Settings()
    {
        ren.Light.Dir = new Vec3(-0.5f, 1, -0.7f);
        ren.Light.Intensity = 1.3f;
        ren.Sky.Intensity = 0.6f;
        ren.Shadow.Extent = 9;
        ren.Ssao.Strength = 0.9f;
        ren.Bloom.Threshold = 0.9f;
        ren.Aa.Enabled = true;
        ren.Dither = true;
        ren.DebugView = Renderer3dDebugView.Off;
    }

    /// 形の数を動かす部品を置く。
    public void Panel()
    {
        if (Ui.BeginWindow("shape") && shape is { } rows) SdfPanel.Draw(rows);
        Ui.EndWindow();
    }

    // A mesh of Shapes, with a shader of the game.
    static void Plain()
    {
        if (Assets.Shader("use_shader", "shapes/shapes.vs.slang", "shapes/shapes.fs.slang") is not { } shader) return;
        var mesh = Mesh.PartsMesh([Shapes.Box(Vec3.Zero, Vec3.Splat(0.5f), new Color(0.9f, 0.7f, 0.2f))]);
        var image = Assets.RenderTarget("use_plain_image", 64, 64, GfxPixelFormat.Rgba8, GfxFilter.Nearest, GfxWrap.Repeat);
        var depth = Assets.RenderTarget("use_plain_depth", 64, 64, GfxPixelFormat.Depth32f);
        var mvp = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(1.5f, 1.5f, -2), Target = Vec3.Zero });
        Gfx.BeginPass(new PassOptions { Target = image, DepthTarget = depth });
        Gfx.Draw(shader, mesh.Indices.Count,
            [
                new Binding("verts", Gfx.FrameData(Mesh.Interleave(mesh, MeshLayout.PositionNormalColor))),
                new Binding("indices", Gfx.FrameIndices(mesh.Indices)),
                new Binding("mvp", mvp),
            ],
            new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
