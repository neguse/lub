// Every part of cs-lib/lubx, each used once.
// The left half of the picture is what stands in space. The right half is flat, once with instances and once without, and both have to look the same.
using Lub;

namespace UseLubx;

class UseLubxGame : IGame
{
    UseFixedStep fixedStep = new UseFixedStep { };
    UseCameras cameras = new UseCameras { };
    UseAssets assets = new UseAssets { };
    UseSprites sprites = new UseSprites { };
    UseSolids solids = new UseSolids { };
    UseAppTimeline timeline = new UseAppTimeline { };
    int frame = 0;
    int whole = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
        fixedStep.Init();
        sprites.Init();
    }

    public void Frame(float dt)
    {
        if (App.TakeError() is { } error)
        {
            Console.WriteLine($"stopped: {error}");
            App.Quit(1);
            return;
        }
        frame += 1;
        fixedStep.Frame(dt);
        cameras.Frame();
        var files = assets.Frame();
        var pictures = sprites.Prepare(dt);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.1f) });
        Gfx.EndPass();
        solids.Draw(dt);
        solids.Panel();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        sprites.Draw();
        // The panel lies over the picture, so it is only shown for a moment
        if (whole < 3) Ui.Render();
        Gfx.EndPass();
        // The player that can open an app gets it as the argument
        if (App.Args().Count > 0) timeline.Frame(App.Use("child", App.Args()[0], ""), dt);

        if (files && pictures) whole += 1;
        if (whole == 30)
        {
            Console.WriteLine("lubx: all of it was used");
            App.Quit();
        }
        else if (frame == 300)
        {
            Console.WriteLine("lubx: a file never came");
            App.Quit(1);
        }
    }
}
