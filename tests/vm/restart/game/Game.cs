// App.Restart: one more frame that knows it is the last one, and then Init with a new game. What the game made while it ran is gone, its bodies
// and the app that it opened, and what is declared under a key stays, if it has the number of a file. The numbers that the game counts begin again, for
// other contents.
using Lub;

class Game : IGame
{
    static int statics = 0;
    int frames = 0;
    bool failed = false;

    public void Init()
    {
        if (frames != 0 || statics != 0) Fail($"Init after {frames} frames, the static is {statics}");
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frames += 1;
        statics += 1;
        var isSecond = Io.LoadText("first").Status == IoStatus.Ready;
        if (App.JustLoaded() != (frames == 1)) Fail($"frame {frames} is {(App.JustLoaded() ? "" : "not ")}the first one");
        if (App.Quitting() != (frames == 4)) Fail($"frame {frames} is {(App.Quitting() ? "" : "not ")}the last one");
        var file = Io.LoadText("test/child/Child.cs").Version;
        if (frames == 1 && isSecond && Gfx.KeepBuffer("kept", file) == null) Fail("the buffer is gone");
        if (frames == 1 && isSecond && Gfx.KeepBuffer("counted", 1) != null) Fail("the new game has not declared version 1 yet");
        if (!isSecond)
        {
            _ = Gfx.UseBuffer<float>("kept", [1.0f, 2.0f, 3.0f], file);
            _ = Gfx.UseBuffer<float>("counted", [1.0f, 2.0f, 3.0f], 1);
        }
        Fall(dt);
        StepChild(dt);

        if (frames == 3 && isSecond)
        {
            if (!failed) Console.WriteLine("PASS");
            App.Quit(failed ? 1 : 0);
        }
        else if (frames == 3)
        {
            App.Restart(App.Self);
        }
        if (frames == 4 && !isSecond) _ = Io.SaveText("first", "over");
        if (frames == 3 && failed) App.Quit(1);
        if (frames > 5) Fail("no restart came");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    // A flat and a round ball that begin at a height of 5, and fall
    void Fall(float dt)
    {
        var flat = Phys2d.World("main", new WorldOptions2d { });
        Phys2d.Begin(flat);
        var disc = Phys2d.Body(flat, "ball", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 5) });
        Phys2d.Shape(disc, "s", new CircleShape2d { Radius = 1 }, new ShapeOptions { });
        var deep = Phys3d.World("main", new WorldOptions3d { });
        Phys3d.Begin(deep);
        var ball = Phys3d.Body(deep, "ball", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(0, 5, 0) });
        Phys3d.Shape(ball, "s", new SphereShape3d { Radius = 1 }, new ShapeOptions { });
        if (frames == 1 && Phys2d.BodyState(disc).Position.Y != 5) Fail($"the disc begins at {Phys2d.BodyState(disc).Position.Y}");
        if (frames == 1 && Phys3d.BodyState(ball).Position.Y != 5) Fail($"the ball begins at {Phys3d.BodyState(ball).Position.Y}");
        Phys2d.Step(flat, dt);
        Phys3d.Step(deep, dt);
    }

    // The second frame asks for another start of the child, which its third step gives
    void StepChild(float dt)
    {
        var target = Gfx.UseTextureEmpty("target", 16, 16, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        if (frames == 2) App.Restart(child);
        if (!App.Step(child, target, dt, new StepInput { })) Fail("the child stopped");
        var restarts = App.Status(child).Restarts;
        if (frames < 4 && restarts != (frames == 1 ? 0 : 1)) Fail($"the child started again {restarts} times in frame {frames}");
    }

    void Fail(string message)
    {
        Console.WriteLine($"FAIL {message}");
        failed = true;
        App.Quit(1);
    }
}
