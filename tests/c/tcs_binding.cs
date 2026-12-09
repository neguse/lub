using System;
using System.Collections.Generic;
using Lub;

class BindingTest
{
    public static void Main()
    {
        Console.WriteLine(Gfx.MainTex.Version);
        var texture = Gfx.UseTexture("image", 1, 1, Gfx.PixelFormat.Rgba8,
            new List<int> { 255, 128, 0, 255 }, 7, new TextureOpts { Target = true });
        Console.WriteLine(texture.Version);
        var bindings = new Bindings();
        Gfx.BindingsSetTexture(bindings, "image", texture);
        Gfx.BindingsSetFloatArray(bindings, "color", new float[] { 1, 2, 3, 4 });
        Gfx.BindingsSetFloats(bindings, "scale", new List<float> { 5, 6 });
        // Struct records are passed by value, and the record field Blend? becomes has and value
        var blend = new Blend
        {
            Src = Gfx.BlendFactor.SrcAlpha, Dst = Gfx.BlendFactor.OneMinusSrcAlpha, Op = Gfx.BlendOp.Add,
            SrcAlpha = Gfx.BlendFactor.One, DstAlpha = Gfx.BlendFactor.OneMinusSrcAlpha, OpAlpha = Gfx.BlendOp.Max,
        };
        Gfx.Draw(3, bindings, new DrawOpts { Depth = false, Blend = blend with { Dst = Gfx.BlendFactor.One } });
        var view = Xr.View(0, .05f, 500);
        Console.WriteLine(view.Width);
        Console.WriteLine(view.ViewProjection[15]);
        Console.WriteLine(Xr.View(1, .05f, 500) == null);
        Console.WriteLine(view.Target != null);
        Audio.Voice("voice", 12, new VoiceOpts { Volume = .25f, Loop = true });
        Io.LoadBytes("data", out var bytes, out _, out _, out _);
        Console.WriteLine(Audio.SndBytes("sound", bytes, 1, 48000));
        Console.WriteLine(Audio.SndBytes("sound", null, 1, 48000, 5));
        Console.WriteLine(Audio.SndBytes("missing", null, 1, 48000, 6) == null);
        Console.WriteLine(Audio.Info().Rate);
        var mesh = Mesh.SdfMesh(new List<SdfNodeDesc> {
            new SdfNodeDesc { Op = Mesh.SdfOp.Sphere, Params = new List<float> { 1, 2 }, Name = "root" }
        }, 0, 8);
        Console.WriteLine(mesh.Positions.Count);
        Console.WriteLine(mesh.Bones![0].Name);
        Console.WriteLine(mesh.Uvs == null);
        var packed = Io.InterleavePncm(mesh);
        Console.WriteLine(packed.Count);
        Console.WriteLine(packed[1]);
        Console.WriteLine(Font.Glyph(bytes, 65, 12) == null);
        var glyph = Font.Glyph(bytes, 66, 12);
        Console.WriteLine(glyph.Bytes.Get(1));
        Console.WriteLine(glyph.W);
        var world = Phys2d.World("world", new WorldOpts { Substeps = 4, Gravity = new Vec2d { X = 0.5f, Y = -9.5f } })!;
        var body = Phys2d.FindBody(world, "b")!;
        var point = Phys2d.WorldPoint(body, new Vec2d { X = 1.5f, Y = -2 });
        var back = Phys2d.LocalPoint(body, point);
        Console.WriteLine(point.X + " " + point.Y + " " + back.X + " " + back.Y);
        var mass = Phys2d.Mass(body)!;
        Console.WriteLine(mass.Center.X + " " + mass.Center.Y + " " + mass.LocalCenter.Y);
        // Vec3d and Quat3d are struct records: arguments and results pass by value, a record field holds the value inline,
        // and a nullable field or result is has + value
        var world3 = Phys3d.World("world3", new WorldOpts3d { Gravity = new Vec3d { X = 0.5f, Y = -9.5f, Z = 2 } })!;
        var body3 = Phys3d.FindBody(world3, "b")!;
        var point3 = Phys3d.WorldPoint(body3, new Vec3d { X = 1.5f, Y = -2, Z = 4 });
        var back3 = Phys3d.LocalPoint(body3, point3);
        Console.WriteLine(point3.X + " " + point3.Y + " " + point3.Z + " " + back3.X + " " + back3.Y + " " + back3.Z);
        var copy3 = point3;
        copy3.X = 100;
        Console.WriteLine(point3.X + " " + copy3.X);
        var mass3 = Phys3d.Mass(body3)!;
        Console.WriteLine(mass3.Center.Z + " " + mass3.LocalCenter.X);
        Phys3d.Teleport(body3, new PoseDesc3d { Quat = new Quat3d { X = 0.5f, Y = -0.5f, Z = 0.25f, W = 1 } });
        Phys3d.Teleport(body3, new PoseDesc3d { Euler = new Vec3d { X = 1, Y = 2, Z = 3 } });
        Phys3d.Capsule(body3, "c", new CapsuleDesc3d { A = new Vec3d { Y = 0.5f }, B = new Vec3d { Y = 1.5f, Z = -1 }, R = 0.25f });
        var torque3 = Phys3d.JointMotorTorqueVector(Phys3d.FindJoint(world3, "j")!);
        Console.WriteLine(torque3 != null ? torque3.Value.Y : -1f);
        Console.WriteLine(Phys3d.JointMotorTorqueVector(Phys3d.FindJoint(world3, "none")!) == null);
        var angle = Phys2d.JointAngle(Phys2d.FindJoint(world, "j")!);
        Console.WriteLine(angle != null ? angle.Value : -1f);
        Console.WriteLine(Phys2d.JointAngle(Phys2d.FindJoint(world, "none")!) == null);
        Io.LoadGltf("none", out var missing, out _, out _, out _);
        Console.WriteLine(missing == null);
        Io.LoadGltf("a.glb", out var gltf, out _, out _, out _);
        Console.WriteLine(gltf!.Mesh.VertCount);
        Console.WriteLine(gltf.Material == null);
        var visits = 0;
        var bits = "";
        var query = new RaycastDesc { Dx = 1, Filter = new FilterDesc { CategoryBits = "0x1F" } };
        var hits = Phys2d.RaycastAll(world, query, hit =>
        {
            visits++;
            bits = hit.CategoryBits ?? "none";
            return hit.Fraction;
        });
        Console.WriteLine(visits);
        Console.WriteLine(hits.Count);
        Console.WriteLine(bits);
        var array = new float[] { 1, 2, 3, 4 };
        Console.WriteLine(Gfx.UseBufferArray("array", Gfx.BufferType.Storage, array, 3)!.Version);
        // For out arguments, each out location receives the value of that out
        Input.MousePos(out var mouseX, out var mouseY);
        Console.WriteLine(mouseX + " " + mouseY);
        Console.WriteLine(Gfx.ResourceInfo(42, out var key, out var version) + " " + key + " " + version);
        Console.WriteLine(Gfx.ResourceInfo(-1, out var staleKey, out _) + " " + (staleKey == null));
        Ui.ColorEdit3("c", .25f, .5f, .75f, out var newR, out var newG, out var newB);
        Console.WriteLine(newR + " " + newG + " " + newB);
    }

    // count exceeds the array.
    // The binding faults before calling the C API.
    public static void ArrayCount()
    {
        Gfx.UseBufferArray("array", Gfx.BufferType.Storage, new float[1], 2);
    }

    // Malformed bit mask string.
    // The binding faults before calling the C API.
    public static void EmptyMask() => RaycastWithMask("");
    public static void LongMask() => RaycastWithMask("0x1ffffffffffffffff");

    static void RaycastWithMask(string mask)
    {
        var world = Phys2d.World("world", new WorldOpts { Substeps = 4 })!;
        Phys2d.RaycastAll(world, new RaycastDesc { Dx = 1, Filter = new FilterDesc { CategoryBits = "0x1F", MaskBits = mask } }, hit => hit.Fraction);
    }
}
