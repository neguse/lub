// Throwaway. Opens the harbor whose monster is a net of the GPU, keeps its state, goes on, goes back, and begins it anew.
using Lub;

class Back : IGame
{
    int frame = 0;

    public void Init() { }

    static (float X, float Y) At(int i) => i switch { 0 => (-1, 1), 1 => (3, 1), _ => (-1, -3) };

    public void Frame(float dt)
    {
        var app = App.Use("child", "games/march-list/Harbor.csproj", "");
        var (width, height) = Gfx.Size();
        var picture = Gfx.UseTextureEmpty("picture", width, height, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var error = frame == 20 ? App.Save(app, 0) : frame == 40 ? App.Load(app, 0) : null;
        if (error is { } text) Console.WriteLine($"error: {text}");
        if (frame == 60) App.Restart(app);
        if (!App.Step(app, picture, dt, new StepInput { })) Console.WriteLine($"error: frame {frame} stopped");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gpu.Draw(3, (i, k) => new Corner<Vec2>(new Vec4(At(i).X, At(i).Y, 0, 1), new Vec2(At(i).X * 0.5f + 0.5f, 0.5f - At(i).Y * 0.5f)), uv => Gpu.Sample(picture, uv), new DrawOptions { Cull = GfxCull.None, Depth = false });
        Gfx.EndPass();
        frame++;
    }
}
