// Renderer3d.RenderScale stops with an error when it is not more than 0 or is more than 2.
using Lub;
using Lubx;

class TestRenderer3dRenderScaleLimit : IGame
{
    static readonly List<float> Wrong = [0, -1, 2.5f];
    Renderer3d renderer = new Renderer3d { Key = "limit" };
    int next = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        // The largest one is right, and draws
        var isWrong = next < Wrong.Count;
        renderer.RenderScale = isWrong ? Wrong[next] : 2;
        next++;
        renderer.Begin(new Camera { Eye = new Vec3(0, 0, -5), Target = Vec3.Zero });
        if (isWrong) Check.Error($"a RenderScale of {renderer.RenderScale}", "RenderScale must be");
        renderer.End();
        if (!isWrong) Check.Pass();
    }
}
