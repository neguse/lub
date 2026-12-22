// The app that ../game/Game.cs looks into: a ball, drawn with Renderer3d.
using Lub;
using Lubx;

class Child : IGame
{
    Renderer3d renderer = new Renderer3d { Key = "renderer" };
    Mesh3d ball = new Mesh3d { Key = "ball" };
    int drawn = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        if (App.JustLoaded()) ball.SetParts([Shapes.Sphere(Vec3.Zero, 1, Color.White, 4, 8)]);
        renderer.Begin(new Camera { Eye = new Vec3(0, 0, -3), Target = new Vec3(0, 0, 0) });
        renderer.Draw(ball, Mat4.Identity);
        renderer.End();
        if (ball.Ready()) drawn += 1;
    }
}
