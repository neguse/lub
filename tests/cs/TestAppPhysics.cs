// App.Save / App.Load / Lubx.AppTimeline with a Phys2d world: the world is part of the state of an opened app.
// TestAppPhysicsChild steps a world and fills main with a color made from the bits of every pose and the numbers of contact events.
// The same color means the same poses bit for bit.
// The world has a ball thrown at a stack of boxes on a floor, a pendulum on a joint, a ramp made of a chain, a body that is gone after frame 9, a body that appears at frame 6, and a restitution callback.
// The ball is also read through a ref the app keeps from its first frame.
// The opener opens 3 apps and reads back the textures they drew.
//   a advances every frame, and is the reference until it goes back at frame 16.
//   b loads the state of a at frame 4, and draws the same colors as a from there on.
//   frame 16: a and b load the state of a saved at frame 8, and draw the colors from frame 8 again.
//   c is stepped by an AppTimeline: frames 8..9 pause 3 back (frame 4), frame 10 pauses 1 back (frame 6), frame 11 resumes from frame 6.
using System;
using System.Collections.Generic;
using Lub;
using Lubx;

public static class TestAppPhysicsChild
{
    static int frame;
    static BodyRef? kept;
    const float step = 1.0f / 60.0f;

    static float Bounce(MaterialView a, MaterialView b)
    {
        return 0.5f * ((a.Restitution ?? 0) + (b.Restitution ?? 0)) + 0.125f;
    }

    // Every bit of v changes the result: scaling by 2 is exact, so the mantissa comes out as an integer
    static int Mix(int h, float v)
    {
        var sign = v < 0 ? 1 : 0;
        if (v < 0) v = -v;
        var exponent = 0;
        var mantissa = 0;
        if (v > 0)
        {
            while (v >= 2 && exponent < 200) { v *= 0.5f; exponent++; }
            while (v < 1 && exponent > -200) { v *= 2; exponent--; }
            mantissa = (int)((v - 1) * 8388608.0f);
        }
        h = unchecked((h ^ mantissa) * 16777619);
        h = unchecked((h ^ exponent) * 16777619);
        return unchecked((h ^ sign) * 16777619);
    }

    static int MixPose(int h, BodyRef body)
    {
        var pose = Phys2d.Pose(body)!;
        h = Mix(h, pose.X);
        h = Mix(h, pose.Y);
        h = Mix(h, pose.Angle);
        h = Mix(h, pose.Vx);
        h = Mix(h, pose.Vy);
        return Mix(h, pose.W);
    }

    public static void OnFrame(float dt)
    {
        var world = Phys2d.World("main", new WorldOpts
        {
            Gravity = new Vec2d { X = 0, Y = -10 },
            FixedDt = step,
            Substeps = 4,
            MaxSteps = 1,
            Callbacks = new WorldCallbacks { Restitution = Bounce },
        })!;
        Phys2d.Begin(world);

        var floor = Phys2d.Body(world, "floor", new BodyDesc { Type = Phys2d.BodyType.Static, Initial = new InitialState { X = 0, Y = -0.5f } })!;
        Phys2d.Box(floor, "solid", new BoxDesc { Hx = 6, Hy = 0.5f, Friction = 0.6f, Contact = true });

        var bodies = new List<BodyRef>();
        for (var i = 0; i < 3; i++)
        {
            var box = Phys2d.Body(world, "box" + i, new BodyDesc
            {
                Type = Phys2d.BodyType.Dynamic,
                Initial = new InitialState { X = 0.15f * i, Y = 0.45f + 0.85f * i },
            })!;
            Phys2d.Box(box, "solid", new BoxDesc { Hx = 0.4f, Hy = 0.4f, Density = 1, Friction = 0.6f, Contact = true });
            bodies.Add(box);
        }
        var ball = Phys2d.Body(world, "ball", new BodyDesc
        {
            Type = Phys2d.BodyType.Dynamic,
            Initial = new InitialState { X = -1.6f, Y = 0.9f, Vx = 9, Vy = 2 },
        })!;
        Phys2d.Circle(ball, "solid", new CircleDesc { R = 0.3f, Density = 2, Restitution = 0.5f, Contact = true });
        bodies.Add(ball);
        kept ??= ball;
        bodies.Add(kept);
        var ramp = Phys2d.Body(world, "ramp", new BodyDesc { Type = Phys2d.BodyType.Static, Initial = new InitialState { X = -4, Y = 0 } })!;
        Phys2d.Chain(ramp, "slope", new ChainDesc { Points = new List<float> { -2, 3, -1, 2, 0, 1, 1, 0.5f, 2, 0.5f }, Friction = 0.3f });
        var roller = Phys2d.Body(world, "roller", new BodyDesc
        {
            Type = Phys2d.BodyType.Dynamic,
            Initial = new InitialState { X = -4.6f, Y = 2.0f, Vy = -3 },
        })!;
        Phys2d.Circle(roller, "solid", new CircleDesc { R = 0.25f, Density = 1, Contact = true });
        bodies.Add(roller);
        // Thrown down at the stack, and pruned while it touches
        if (frame < 10)
        {
            var temp = Phys2d.Body(world, "temp", new BodyDesc
            {
                Type = Phys2d.BodyType.Dynamic,
                Initial = new InitialState { X = 0.3f, Y = 3.4f, Vy = -8 },
            })!;
            Phys2d.Box(temp, "solid", new BoxDesc { Hx = 0.2f, Hy = 0.2f, Density = 1, Contact = true });
            bodies.Add(temp);
        }
        if (frame >= 6)
        {
            var late = Phys2d.Body(world, "late", new BodyDesc
            {
                Type = Phys2d.BodyType.Dynamic,
                Initial = new InitialState { X = 2.5f, Y = 1.2f, Vx = -7 },
            })!;
            Phys2d.Box(late, "solid", new BoxDesc { Hx = 0.2f, Hy = 0.2f, Density = 1, Contact = true });
            bodies.Add(late);
        }
        var bob = Phys2d.Body(world, "bob", new BodyDesc
        {
            Type = Phys2d.BodyType.Dynamic,
            Initial = new InitialState { X = 4, Y = 3 },
        })!;
        Phys2d.Circle(bob, "solid", new CircleDesc { R = 0.2f, Density = 1 });
        bodies.Add(bob);
        // The pivot is 1 to the left of the bob, so the bob starts level and swings down
        Phys2d.Joint(world, "arm", new JointDesc
        {
            Type = Phys2d.JointType.Revolute,
            BodyA = floor,
            BodyB = bob,
            LocalAnchorA = new Vec2d { X = 3, Y = 3.5f },
            LocalAnchorB = new Vec2d { X = -1, Y = 0 },
        });

        Phys2d.Step(world, step);
        // Stays in the world until the next Step applies it, across the end of the frame
        if (frame % 3 == 1)
            Phys2d.AddImpulse(ball, new Vec2d { X = 0.3f, Y = 0.6f });

        var h = unchecked((int)2166136261);
        foreach (var body in bodies) h = MixPose(h, body);
        h = unchecked((h ^ Phys2d.Contacts(world, Phys2d.EventKind.Begin).Count) * 16777619);
        h = unchecked((h ^ Phys2d.Contacts(world, Phys2d.EventKind.End).Count) * 16777619);
        Gfx.BeginPass(new PassOpts
        {
            Target = Gfx.MainTex,
            ClearColor = new float[] { (h & 255) / 255.0f, ((h >> 8) & 255) / 255.0f, ((h >> 16) & 255) / 255.0f, 1 },
        });
        Gfx.EndPass();
        frame++;
    }
}

public static class TestAppPhysics
{
    const int loadAt = 4, saveAt = 8, rewindAt = 16, frames = 24;
    static Readback? rbA;
    static Readback? rbB;
    static Readback? rbC;
    static int frame;
    static AppTimeline timeline = new AppTimeline(8, 100);
    // Read-back colors (red, green and blue packed per frame; -1 means not yet)
    static int[] colorA = new int[frames];
    static int[] colorB = new int[frames];
    static int[] colorC = new int[frames];

    public static void OnInit()
    {
        App.Config(new ConfigOpts
        {
            Backend = Environment.GetEnvironmentVariable("LUB_BACKEND") ?? "sdlgpu",
            ReadbackFixedLatency = true,
        });
        rbA = Gfx.Readback("app_physics_a");
        rbB = Gfx.Readback("app_physics_b");
        rbC = Gfx.Readback("app_physics_c");
        for (var i = 0; i < frames; i++)
        {
            colorA[i] = -1;
            colorB[i] = -1;
            colorC[i] = -1;
        }
    }

    static TextureRef? Target(string key)
    {
        var rt = Gfx.UseTexture(key, 4, 4, Gfx.PixelFormat.Rgba8, null, 1,
            new TextureOpts { Target = true, Filter = Gfx.Filter.Nearest });
        Check.That(rt != null, "UseTexture failed");
        return rt;
    }

    static void Read(Readback rb, TextureRef rt, int[] color)
    {
        Gfx.ReadTexture(rb, rt, frame, out var st, out var bytes, out _, out _, out _, out _, out var id, out _, out var err);
        if (frame < 2) return;
        Check.That(st == Gfx.ReadbackStatus.Ready, $"frame {frame}: got {st} {err}, want Ready");
        if (st != Gfx.ReadbackStatus.Ready) return;
        color[id] = bytes!.Get(0) | (bytes.Get(1) << 8) | (bytes.Get(2) << 16);
    }

    public static void OnFrame(float dt)
    {
        Check.Frame();
        var rtA = Target("a");
        var rtB = Target("b");
        var rtC = Target("c");
        if (rtA == null || rtB == null || rtC == null) return;
        const string module = "tests/cs/.lub/all.tcsb";
        var a = App.Use("a", module, "TestAppPhysicsChild");
        var b = App.Use("b", module, "TestAppPhysicsChild");
        var c = App.Use("c", module, "TestAppPhysicsChild");
        if (frame == loadAt)
        {
            Check.That(App.Save(a, 0, out var e1), $"Save: {e1}");
            Check.That(App.Load(b, 0, out var e2), $"Load into another app: {e2}");
        }
        if (frame == saveAt)
            Check.That(App.Save(a, 1, out var e3), $"Save: {e3}");
        if (frame == rewindAt)
        {
            Check.That(App.Load(a, 1, out var e4), $"Load into the same app: {e4}");
            Check.That(App.Load(b, 1, out var e5), $"Load: {e5}");
        }
        if (frame == 8) timeline.Pause(3);
        if (frame == 10) timeline.Pause(1);
        if (frame == 11) timeline.Resume();
        Check.That(App.Step(a, rtA, dt), $"frame {frame}: Step a failed");
        if (frame >= loadAt)
            Check.That(App.Step(b, rtB, dt), $"frame {frame}: Step b failed");
        Check.That(timeline.Step(c, rtC, dt), $"frame {frame}: Step c failed");
        Gfx.BeginPass(new PassOpts { Target = Gfx.MainTex, ClearColor = new float[] { 0, 0, 0, 1 } });
        Gfx.EndPass();
        Read(rbA!, rtA, colorA);
        Read(rbB!, rtB, colorB);
        Read(rbC!, rtC, colorC);
        frame++;
        if (frame < frames) return;
        // The read-back of the last 2 frames has not arrived yet
        var last = frames - 2;
        for (var k = 0; k < last; k++)
            Check.That(colorA[k] >= 0, $"frame {k}: no readback of a");
        // The world moves every frame (if all colors were the same, the comparisons below would check nothing)
        var distinct = new HashSet<int>();
        for (var k = 0; k < rewindAt; k++) distinct.Add(colorA[k]);
        Check.That(distinct.Count == rewindAt, $"only {distinct.Count} distinct colors in {rewindAt} frames");
        // b continues from the world of a
        for (var k = loadAt; k < last; k++)
            Check.That(colorB[k] == colorA[k], $"frame {k}: b drew {colorB[k]:x6}, a drew {colorA[k]:x6}");
        // After loading, the world goes through the frames after the saved one again
        for (var k = rewindAt; k < last; k++)
        {
            var from = saveAt + (k - rewindAt);
            Check.That(colorA[k] == colorA[from], $"frame {k}: a drew {colorA[k]:x6}, frame {from} drew {colorA[from]:x6}");
        }
        // c follows a, stays at the paused frame while paused, and goes on from there after resuming
        for (var k = 0; k < 8; k++)
            Check.That(colorC[k] == colorA[k], $"frame {k}: c drew {colorC[k]:x6}, a drew {colorA[k]:x6}");
        for (var k = 8; k < 10; k++)
            Check.That(colorC[k] == colorA[4], $"paused frame {k}: c drew {colorC[k]:x6}, frame 4 drew {colorA[4]:x6}");
        Check.That(colorC[10] == colorA[6], $"paused frame 10: c drew {colorC[10]:x6}, frame 6 drew {colorA[6]:x6}");
        for (var k = 11; k < last; k++)
        {
            var childFrame = 6 + (k - 11);
            if (childFrame >= rewindAt) break;
            Check.That(colorC[k] == colorA[childFrame], $"resumed frame {k}: c drew {colorC[k]:x6}, frame {childFrame} drew {colorA[childFrame]:x6}");
        }
        Check.Pass();
    }

    public static ErrorAction OnError(string message) { return Check.OnError(message); }
}
