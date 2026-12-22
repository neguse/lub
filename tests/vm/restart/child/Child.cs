// The app that ../game/Game.cs opens and starts again.
using Lub;

class Child : IGame
{
    int frames = 0;

    public void Init()
    {
        Console.WriteLine("the child begins");
    }

    public void Frame(float dt)
    {
        frames += 1;
        var world = Phys2d.World("main", new WorldOptions2d { });
        Phys2d.Begin(world);
        var ball = Phys2d.Body(world, "ball", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 5) });
        _ = Phys2d.Shape(ball, "s", new CircleShape2d { Radius = 1 }, new ShapeOptions { });
        if (frames == 1 && Phys2d.BodyState(ball).Position.Y != 5) Console.WriteLine($"FAIL the child's ball begins at {Phys2d.BodyState(ball).Position.Y}");
        _ = Phys2d.Step(world, dt);
        if (App.Quitting()) Console.WriteLine("the child ends");
    }
}
