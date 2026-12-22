// phys2d smoke: a ball falls, a contact begin with the ground is obtained, and contacts can be enumerated from the body.
using Lub;

class TestPhysicsBox2d : IGame
{
    int frame = 0;
    bool sawContact = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame = frame + 1;

        var world = Phys2d.World("smoke", new WorldOptions2d {
            Gravity = new Vec2(0, -10),
            FixedDt = 1.0f / 60.0f,
            Substeps = 4,
            MaxSteps = 1,
        });
        Phys2d.Begin(world);

        var ground = Phys2d.Body(world, "ground", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, -0.25f) });
        _ = Phys2d.Shape(ground, "solid", new BoxShape2d { HalfSize = new Vec2(4, 0.25f) }, new ShapeOptions
        {
            Density = 0,
            Friction = 0.8f,
            ContactEvents = true,
        });

        var ball = Phys2d.Body(world, "ball", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 2.0f) });
        _ = Phys2d.Shape(ball, "solid", new CircleShape2d { Radius = 0.25f }, new ShapeOptions
        {
            Density = 1,
            Friction = 0.4f,
            ContactEvents = true,
        });

        _ = Phys2d.Step(world, 1.0f / 60.0f);

        var pose = Phys2d.BodyState(ball);

        var contacts = Phys2d.Contacts(world, Phys2dEventKind.Begin);
        foreach (var contact in contacts)
        {
            var a = $"{contact.A.Body}/{contact.A.Shape}";
            var b = $"{contact.B.Body}/{contact.B.Shape}";
            if ((a == "ball/solid" && b == "ground/solid") || (a == "ground/solid" && b == "ball/solid"))
                sawContact = true;
        }
        if (sawContact && Phys2d.BodyContacts(ball).Count == 0)
        {
            Check.Fail("body contact enumeration missing ball contact");
            return;
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.02f, 0.03f, 0.04f) });
        Gfx.EndPass();

        if (frame == 30 && !(pose.Position.Y < 1.0f))
        {
            Check.Fail($"ball did not fall by frame 30: y={pose.Position.Y}");
            return;
        }

        if (sawContact)
        {
            Check.Pass();
            return;
        }

        if (frame > 180)
            Check.Fail("contact begin not observed");
    }
}
