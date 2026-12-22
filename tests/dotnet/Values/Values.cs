// Values of every kind go to the engine and come back: numbers, text, lists, bytes, options, unions, keys, results that can be missing, functions.
// Whatever ties the program to the engine, the lines are the ones in expected.txt.
using Lub;

record struct Corner(Vec2 At, Vec2 Pad, Color Color);

class Values : IGame
{
    int frame = 0;
    bool isRead = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 32, Height = 16, ReadbackFixedLatency = true });
        Line($"args {App.Args().Count}: {App.Args().Join("|")}");
    }

    public void Frame(float dt)
    {
        frame += 1;
        if (App.TakeError() is { } error)
        {
            Line($"stopped: {error}");
            App.Quit(1);
        }
        if (frame == 1)
        {
            Files();
            Meshes();
            Fonts();
            Sounds();
            Flat();
            Solid();
        }
        Draw();
        if (isRead && !App.Quitting())
        {
            Line("done");
            App.Quit(7);
        }
        else if (frame > 60)
        {
            Line("the picture never came back");
            App.Quit(1);
        }
    }

    static void Line(string text) => Console.WriteLine(text);
    static string Bytes(List<byte> numbers) => numbers.Select(number => $"{number}").Join(" ");
    static string Floats(List<float> numbers) => numbers.Select(number => $"{number}").Join(" ");

    static void Files()
    {
        Line("-- files");
        var gone = Io.LoadText("data/gone.txt");
        Line($"{gone.Text ?? "none"} {gone.Status} {gone.Error != null}");
        Line(Io.SaveText("save/values/files/日本語.txt", "one\ntwo 二\n") ?? "saved");
        var text = Io.LoadText("save/values/files/日本語.txt");
        Line($"{text.Text ?? "none"}|{text.Status}|{text.Error ?? "none"}");
        if (Io.LoadBytes("save/values/files/日本語.txt").Data is { } bytes)
            Line($"{bytes.Count}: {bytes.At(0)} {bytes.At(8)} {Bytes(bytes.ToList())}");
        Line($"{Io.Stat("save/values/files").Kind} {Io.Stat("save/values/files/日本語.txt").Size} {Io.Stat("nowhere").Kind}");
        if (Io.ListDirectory("save/values/files") is { } entries) Line(entries.Select(entry => $"{entry}").Join(" "));
        Line(Io.ListDirectory("nowhere") == null ? "no such directory" : "a directory");

        List<byte> pixels = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 9, 8, 7, 6];
        Line(Png.Save("save/values/files/four.png", pixels, 2, 2, 8) ?? "saved");
        var image = Png.Load("save/values/files/four.png");
        Line($"{image.Width} {image.Height} {image.Format} {image.Stride} {image.Status}");
        if (image.Pixels is { } loaded)
        {
            Line(Bytes(loaded.ToList()));
            Line(Png.Save("save/values/files/again.png", loaded, 2, 2, 8) ?? "saved");
        }
        Line(Io.Remove("save/values/files/four.png") ?? "removed");
        Line(Io.Remove("save/values/files/four.png") == null ? "removed" : "refused");

        var model = Io.LoadGltf("models/08_box.glb");
        Line($"{model.Status} {model.Error ?? "none"} {model.Primitives.Count}");
        foreach (var part in model.Primitives)
        {
            Line($"{part.Mesh.Positions.Count} {part.Mesh.Indices.Count} {part.Mesh.Positions[1]} {part.Mesh.BoundsMin} {part.Mesh.BoundsMax}");
            if (part.Material is { } material)
                Line($"{part.MaterialIndex} {material.Name ?? "none"} {material.BaseColor} {material.Metallic} {material.AlphaMode} {material.BaseColorPath ?? "none"}");
        }
    }

    static void Meshes()
    {
        Line("-- meshes");
        List<SdfNode> nodes = [
            new SdfNode(MeshSdfOp.Bone, 1, -1, [0, 0.5f, 0], "head"),
            new SdfNode(MeshSdfOp.Paint, 2, -1, [1, 0.5f, 0.25f, 0, 1], ""),
            new SdfNode(MeshSdfOp.Sphere, -1, -1, [0.5f], ""),
        ];
        var mesh = Mesh.SdfMesh(nodes, 0, 8, 0.1f);
        Line($"{mesh.Positions.Count} {mesh.Indices.Count} {mesh.Colors[0]} {mesh.MetalRough[0]} {mesh.Joints.Count} {mesh.Weights.Count} {mesh.Bones.Select(bone => $"{bone}").Join(" ")}");
        Line($"{mesh.Positions[0]} {mesh.Normals[0]} {mesh.Cell} {mesh.BoundsMin}");
        var row = Mesh.Interleave(mesh, MeshLayout.PositionNormalColorSkin);
        Line($"{row.Count} {Floats(row.Take(6))}");
        var triangle = new MeshData { Positions = [new Vec3(0, 0, 0), new Vec3(1, 0, 0), new Vec3(0, 1, 0)], Indices = [0, 1, 2] };
        Line(Floats(Mesh.Interleave(triangle, MeshLayout.PositionNormalUv)));
        List<float> grid = [];
        for (var i = 0; i < 27; i++) grid.Add(i == 13 ? -1 : 1);
        var net = Mesh.SurfaceNets(grid, 3, 3, 3, 1, new Vec3(-1, -1, -1));
        Line($"{net.Positions.Count} {net.Indices.Count} {net.Positions[0]}");
    }

    static void Fonts()
    {
        Line("-- fonts");
        if (Io.LoadBytes("fonts/MPLUS1p-subset.ttf").Data is not { } font) return;
        if (Font.Metrics(font) is { } metrics && Font.Metrics(font.ToList()) is { } same) Line($"{metrics} {same}");
        if (Font.Glyph(font, 'g', 16) is { } glyph)
            Line($"{glyph.Width} {glyph.Height} {glyph.OffsetX} {glyph.OffsetY} {glyph.Advance} {glyph.Coverage.Count} {Bytes(glyph.Coverage.Skip(20).Take(8))}");
        Line(Font.Glyph(font, 0x10FFFF, 16) == null ? "no such glyph" : "a glyph");
        if (Font.GlyphMesh(font, 'g') is { } shape) Line($"{shape.Mesh.Positions.Count} {shape.Mesh.Indices.Count} {shape.Advance}");
    }

    static void Sounds()
    {
        Line("-- sounds");
        List<float> samples = [];
        for (var i = 0; i < 100; i++) samples.Add(i % 10 * 0.1f);
        Line(Audio.KeepSound("saw", 1) == null ? "no sound yet" : "a sound");
        var saw = Audio.UseSound("saw", samples, 1, 48000, 1);
        Line(Audio.KeepSound("saw", 1) == saw ? "kept" : "another sound");
        Audio.Play(saw, volume: 0.1f, pan: -1);
        Audio.Voice("hum", saw, loop: true);
        Line($"{Audio.VoicePlaying("hum")} {Audio.VoicePlaying("ding")} {Audio.Info().Sounds}");
        if (Io.LoadBytes("sounds/test_audio_decode.wav").Data is { } file && Audio.Decode(file) is { } decoded)
        {
            Line($"{decoded.Channels} {decoded.Rate} {decoded.Samples.Count}");
            _ = Audio.UseSound("decoded", decoded.Samples, decoded.Channels, decoded.Rate, 1);
        }
        List<byte> noise = [1, 2, 3];
        Line(Audio.Decode(noise) == null ? "no sound in it" : "a sound");
    }

    void Draw()
    {
        var vertex = """
            struct Corner { float2 at; float2 pad; float4 color; };
            StructuredBuffer<Corner> corners;
            cbuffer Uniforms { float4x4 turn; float4 tints[2]; float2 shift; float strength; };
            struct Out { float4 position : SV_Position; float4 color : COLOR; };
            [shader("vertex")]
            Out vs_main(uint id : LUB_VERTEX_ID)
            {
                Out o;
                o.position = mul(turn, float4(corners[id].at + shift, 0, 1));
                o.color = corners[id].color * tints[1] * strength;
                return o;
            }
            """;
        var fragment = """
            LUB_TEXTURE2D(picture);
            struct In { float4 position : SV_Position; float4 color : COLOR; };
            [shader("fragment")]
            float4 fs_main(In i) : SV_Target { return i.color * LUB_SAMPLE(picture, float2(0.5, 0.5)); }
            """;
        var shader = Gfx.UseShader("shader", vertex, fragment, 1);
        List<Corner> corners = [
            new Corner(new Vec2(-1, -1), Vec2.Zero, new Color(1, 0, 0)), new Corner(new Vec2(3, -1), Vec2.Zero, new Color(1, 0, 0)),
            new Corner(new Vec2(-1, 3), Vec2.Zero, new Color(1, 0, 0)),
        ];
        var buffer = Gfx.KeepBuffer("corners", 1) ?? Gfx.UseBuffer("corners", corners, 1);
        List<byte> white = [255, 255, 255, 255];
        List<float> tints = [0, 0, 0, 0, 1, 1, 1, 1];
        var picture = Gfx.UseTexture("picture", 1, 1, GfxPixelFormat.Rgba8, white, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var target = Gfx.UseTextureEmpty("target", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var extra = Gfx.UseTextureEmpty("extra", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 1), ExtraTargets = [new ColorTarget(extra, new Color(0, 1, 0))] });
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = target, Load = GfxLoadAction.Load });
        Gfx.Draw(shader, 3, [
            new Binding("corners", buffer), new Binding("turn", Mat4.Identity), new Binding("tints", tints),
            new Binding("shift", Vec2.Zero), new Binding("strength", 0.5f), new Binding("picture", picture),
        ], new DrawOptions
        {
            Blend = new Blend(GfxBlendFactor.One, GfxBlendFactor.One, GfxBlendOp.Add, GfxBlendFactor.One, GfxBlendFactor.Zero, GfxBlendOp.Add),
            Cull = GfxCull.None,
            Depth = false,
            DepthWrite = false
        });
        Gfx.EndPass();
        if (frame == 1)
        {
            Line("-- pictures");
            Line($"{Gfx.Size().Width} {Gfx.Size().Height} {target.Id != extra.Id} {Gfx.KeepTexture("picture", 1) == picture} {Gfx.KeepTexture("picture", 2) == null}");
            Gfx.RequestRead("target", target, 41);
            Gfx.RequestRead("extra", extra, 42);
        }
        if (Gfx.TakeRead("target") is { } read) Line($"{read.Id} {read.Width} {read.Height} {read.Format} {Bytes(read.Pixels.ToList().Take(4))}");
        if (Gfx.TakeRead("extra") is { } other)
        {
            Line($"{other.Id} {Bytes(other.Pixels.ToList().Take(4))}");
            isRead = true;
        }
    }

    static string FlatName(ShapeView2d shape) => $"{shape.Body}/{shape.Shape}/{shape.Chain}:{shape.Tag}";
    static string SolidName(ShapeView3d shape) => $"{shape.Body}/{shape.Shape}:{shape.Tag}";

    // What the functions given to the steps were asked
    List<string> met = [];
    List<string> rubbed = [];
    int touches = 0;

    static void AddNew(List<string> all, string one)
    {
        if (!all.Contains(one)) all.Add(one);
    }

    bool Meets(ShapeView2d a, ShapeView2d b)
    {
        AddNew(met, FlatName(a) == "ground/floor/:stone" ? $"{FlatName(a)} {FlatName(b)}" : $"{FlatName(b)} {FlatName(a)}");
        return true;
    }

    bool Touches(int points)
    {
        touches += 1;
        return points >= 0;
    }

    float Rubs(MaterialValue a, MaterialValue b)
    {
        AddNew(rubbed, $"{Math.Min(a.MaterialId, b.MaterialId)} {Math.Max(a.MaterialId, b.MaterialId)}");
        return a.Value * b.Value;
    }

    void Flat()
    {
        Line("-- 2d");
        var world = Phys2d.World("flat", new WorldOptions2d { Gravity = new Vec2(0, -10), HitEventThreshold = 0.1f });
        Phys2d.Begin(world);
        var ground = Phys2d.Body(world, "ground", new BodyOptions2d { });
        Phys2d.Shape(ground, "floor", new BoxShape2d { HalfSize = new Vec2(10, 1), Center = new Vec2(0, -1) }, new ShapeOptions { Tag = "stone", MaterialId = 3 });
        Phys2d.Chain(ground, "fence", [new Vec2(20, 0), new Vec2(15, 0), new Vec2(12, 1), new Vec2(12, 4), new Vec2(12, 6)],
            new ChainOptions2d { Tag = "wire", Materials = [new SurfaceMaterial(0.1f, 0, 1), new SurfaceMaterial(0.2f, 0, 2), new SurfaceMaterial(0.3f, 0, 3), new SurfaceMaterial(0.4f, 0, 4), new SurfaceMaterial(0.5f, 0, 5)] });
        var ball = Phys2d.Body(world, "ball", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 0.6f), Velocity = new Vec2(1, -5) });
        Phys2d.Shape(ball, "round", new CircleShape2d { Radius = 0.5f },
            new ShapeOptions { Tag = "rubber", MaterialName = "gum", MaterialId = 9, ContactEvents = true, HitEvents = true, PreSolve = true, Filter = new CollisionFilter(2, CollisionFilter.All) });
        var crate = Phys2d.Body(world, "crate", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(5, 3) });
        Phys2d.Shape(crate, "hull", new PolygonShape2d([new Vec2(-0.5f, -0.5f), new Vec2(0.5f, -0.5f), new Vec2(0, 0.5f)], 0), new ShapeOptions { });
        Phys2d.Shape(crate, "pill", new CapsuleShape2d(new Vec2(0, 0), new Vec2(0, 1), 0.2f), new ShapeOptions { });
        Phys2d.Joint(world, "hinge", new JointOptions2d
        {
            BodyA = ground,
            BodyB = crate,
            AnchorA = new Vec2(5, 4),
            AnchorB = new Vec2(0, 1),
            Kind = new RevoluteJoint2d { Limit = new JointLimit(-1, 1), Motor = new JointMotor(2, 50) },
        });
        Line($"{Phys2d.StepInfo(world)}");
        Phys2d.Step(world, 0.05f, filter: (a, b) => Meets(a, b), preSolve: contact => Touches(contact.PointCount), friction: (a, b) => Rubs(a, b), restitution: (a, b) => 0.5f);
        Line($"{Phys2d.StepInfo(world)}");
        Line($"{met.OrderBy(name => name).Join("; ")} {touches > 0} {rubbed.OrderBy(name => name).Join("; ")}");
        foreach (var hit in Phys2d.Contacts(world, Phys2dEventKind.Hit)) Line($"hit {FlatName(hit.A)} {FlatName(hit.B)} {hit.Normal} {hit.ApproachSpeed}");
        Line($"{Phys2d.BodyState(ball)}");
        Line($"{Phys2d.Mass(ball)} {Phys2d.WorldPoint(ball, new Vec2(1, 0))}");
        if (Phys2d.FindShape(ball, "round") is { } round) Line($"{Phys2d.ShapeInfo(round)}");
        if (Phys2d.FindChain(ground, "fence") is { } fence) Line(Phys2d.ChainSegments(fence).Select(segment => FlatName(segment)).Join(" "));
        Line(Phys2d.BodyJoints(crate).Select(joint => $"{joint}").Join(" "));
        if (Phys2d.FindJoint(world, "hinge") is { } hinge)
        {
            var held = Phys2d.JointInfo(hinge);
            Line($"{held.View} {held.Angle ?? -99} {held.Speed ?? -99} {held.Length ?? -99}");
        }
        Line($"{(Phys2d.FindBody(world, "ball") == ball ? "found" : "lost")} {(Phys2d.FindShape(ball, "none") == null ? "none" : "one")} {(Phys2d.FindChain(ball, "fence") == null ? "none" : "one")} {(Phys2d.FindJoint(world, "none") == null ? "none" : "one")}");
        if (Phys2d.Raycast(world, new Vec2(-5, 5), new Vec2(0, -10), CollisionFilter.Default) is { } ray) Line($"{ray}");
        Line(Phys2d.Raycast(world, new Vec2(-5, 5), new Vec2(0, 10), CollisionFilter.Default) == null ? "the sky" : "a shape");
        Line(Phys2d.RaycastAll(world, new Vec2(5, 9), new Vec2(0, -20), CollisionFilter.Default).Select(hit => FlatName(hit.Shape)).OrderBy(name => name).Join(" "));
        if (Phys2d.ShapeCast(world, new BoxShape2d { HalfSize = new Vec2(1, 1), Center = new Vec2(-5, 5) }, new Vec2(0, -8), CollisionFilter.Default) is { } cast) Line($"{cast.Fraction} {FlatName(cast.Shape)}");
        Line(Phys2d.OverlapBounds(world, new Bounds2d(new Vec2(-1, -1), new Vec2(1, 2)), CollisionFilter.Default).Select(shape => FlatName(shape)).OrderBy(name => name).Join(" "));
        Line($"{Phys2d.CastMover(world, new CapsuleShape2d(new Vec2(-5, 3), new Vec2(-5, 4), 0.5f), new Vec2(0, -5), CollisionFilter.Default)}");
        Line($"{Phys2d.CollideMover(world, new CapsuleShape2d(new Vec2(-5, 0.4f), new Vec2(-5, 1), 0.5f), CollisionFilter.Default).Select(plane => $"{plane}").Join(" ")}");
        var seen = Phys2d.Debug(world, new DebugOptions2d { Joints = true, Area = new Bounds2d(new Vec2(-50, -50), new Vec2(50, 50)) });
        Line($"{seen.Circles.Count} {seen.Capsules.Count} {seen.Polygons.Count} {seen.Polygons.Any(one => one.Points.Count == 3)} {seen.Segments.Count > 0}");
        var many = Phys2d.Counters(world);
        Line($"{many.Bodies} {many.Shapes} {many.Joints} {Phys2d.Profile(world).Step >= 0} {Phys2d.WorldInfo(world)}");
    }

    void Solid()
    {
        Line("-- 3d");
        var world = Phys3d.World("solid", new WorldOptions3d { HitEventThreshold = 0.1f });
        Phys3d.Begin(world);
        var ground = Phys3d.Body(world, "ground", new BodyOptions3d { });
        Phys3d.Shape(ground, "land", new MeshShape3d
        {
            Positions = [new Vec3(-5, 0, -5), new Vec3(-5, 0, 5), new Vec3(5, 0, 5), new Vec3(5, 0, -5)],
            Indices = [0, 1, 2, 0, 2, 3],
            Materials = [new SurfaceMaterial(0.5f, 0, 21), new SurfaceMaterial(0.5f, 0, 22)],
            MaterialIndices = [0, 1],
        }, new ShapeOptions { Tag = "land" });
        List<float> heights = [];
        for (var i = 0; i < 16; i++) heights.Add(i % 3 * 0.1f);
        Phys3d.Shape(ground, "hills", new HeightFieldShape3d { Heights = heights, XCount = 4, ZCount = 4, Scale = new Vec3(1, 1, 1) }, new ShapeOptions { Tag = "hills" });
        var ball = Phys3d.Body(world, "ball", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(-2, 0.6f, -3), Velocity = new Vec3(0, -5, 0) });
        Phys3d.Shape(ball, "round", new SphereShape3d { Radius = 0.5f }, new ShapeOptions { Tag = "rubber", ContactEvents = true, HitEvents = true });
        Phys3d.Shape(ground, "pad", new BoxShape3d { HalfSize = new Vec3(1, 1, 1), Center = new Vec3(8, -1, 0) }, new ShapeOptions { });
        var cube = Phys3d.Body(world, "cube", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(8, 0.6f, 0), Velocity = new Vec3(0, -5, 0) });
        Phys3d.Shape(cube, "box", new BoxShape3d { HalfSize = new Vec3(0.5f, 0.5f, 0.5f) }, new ShapeOptions { PreSolve = true });
        var tool = Phys3d.Body(world, "tool", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(0, 6, 0), Rotation = new Quat(0, 0, 0, 1) });
        Phys3d.Shape(tool, "handle", new CylinderShape3d { Height = 2, Radius = 0.2f, Sides = 8 }, new ShapeOptions { });
        Phys3d.Shape(tool, "tip", new HullShape3d { Points = [new Vec3(0, 1, 0), new Vec3(1, 1, 0), new Vec3(0, 2, 0), new Vec3(0, 1, 1)] }, new ShapeOptions { });
        var shelf = Phys3d.Body(world, "shelf", new BodyOptions3d { Position = new Vec3(0, 12, 0) });
        Phys3d.Shape(shelf, "parts", new CompoundShape3d([
            new CompoundPart3d(new BoxShape3d { HalfSize = new Vec3(1, 0.1f, 1) }, new SurfaceMaterial(0.5f, 0, 31)),
            new CompoundPart3d(new CapsuleShape3d(new Vec3(2, 0, 0), new Vec3(3, 0, 0), 0.3f), new SurfaceMaterial(0.5f, 0, 32)),
        ]), new ShapeOptions { Tag = "shelf" });
        Phys3d.Joint(world, "arm", new JointOptions3d { BodyA = shelf, BodyB = tool, AnchorA = new Vec3(0, -5, 0), AnchorB = new Vec3(0, 1, 0), Kind = new SphericalJoint3d { ConeLimit = 0.5f, TwistLimit = new JointLimit(-1, 1) } });
        touches = 0;
        Phys3d.Step(world, 0.05f, filter: (a, b) => a.Body != b.Body, preSolve: contact => Touches(contact.PointCount),
            friction: (a, b) => Math.Max(a.Value, b.Value), restitution: (a, b) => 0.5f);
        Line($"{Phys3d.StepInfo(world)} {touches > 0}");
        foreach (var hit in Phys3d.Contacts(world, Phys3dEventKind.Hit)) Line($"hit {SolidName(hit.A)} {SolidName(hit.B)} {hit.Normal} {hit.ApproachSpeed}");
        Line($"{Phys3d.BodyState(ball)}");
        Line($"{Phys3d.Mass(ball)}");
        if (Phys3d.FindShape(ball, "round") is { } round) Line($"{Phys3d.ShapeInfo(round)}");
        if (Phys3d.FindJoint(world, "arm") is { } arm)
        {
            var held = Phys3d.JointInfo(arm);
            Line($"{held.View} {held.Angle ?? -99} {held.Length ?? -99} {(held.MotorTorqueVector is { } torque ? $"{torque}" : "none")}");
        }
        if (Phys3d.Raycast(world, new Vec3(-4, 5, 4), new Vec3(0, -10, 0), CollisionFilter.Default) is { } ray) Line($"{ray}");
        Line(Phys3d.RaycastAll(world, new Vec3(2.5f, 20, 0), new Vec3(0, -30, 0), CollisionFilter.Default).Select(hit => $"{SolidName(hit.Shape)} {hit.MaterialId} {hit.Child}").OrderBy(name => name).Join("; "));
        if (Phys3d.ShapeCast(world, new SphereShape3d { Radius = 0.25f, Center = new Vec3(-4, 5, 4) }, new Vec3(0, -10, 0), CollisionFilter.Default) is { } cast) Line($"{SolidName(cast.Shape)} {cast.Fraction}");
        Line(Phys3d.OverlapShape(world, new BoxShape3d { HalfSize = new Vec3(3, 3, 3), Center = new Vec3(0, 6, 0) }, CollisionFilter.Default).Select(shape => SolidName(shape)).OrderBy(name => name).Join(" "));
        Line($"{Phys3d.CollideMover(world, new CapsuleShape3d(new Vec3(-4, 0.4f, 4), new Vec3(-4, 1, 4), 0.5f), CollisionFilter.Default).Count}");
        var many = Phys3d.Counters(world);
        Line($"{many.Bodies} {many.Shapes} {many.Joints} {Phys3d.WorldInfo(world)}");
    }
}
