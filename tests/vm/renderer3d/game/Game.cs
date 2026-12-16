// Checks that Renderer3d does not keep holding the draw commands of the frame after drawing them in End() (if it kept them until the next frame, the saved copy of the state would keep them alive).
// Opens ../child/Child.cs with App.Use.
// It is checked after App.Step, so the Child.Ren seen here is after End().
using System;
using Lub;

public static class Game
{
    static int frame;
    static bool done;

    static string ChildCsproj()
    {
        // GAME_CS is test/game/Game.cs (the mount test is the directory of the test)
        var game = Environment.GetEnvironmentVariable("GAME_CS") ?? "";
        return game.Replace("game/Game.cs", "child/Child.csproj");
    }

    static void Finish(string message, int code)
    {
        done = true;
        Console.WriteLine(message);
        App.Quit(code);
    }

    public static void OnInit()
    {
        App.Config(new ConfigOpts { Width = 64, Height = 64 });
    }

    public static void OnFrame(float dt)
    {
        if (done)
            return;
        var rt = Gfx.UseTexture("child", 64, 64, Gfx.PixelFormat.Rgba8, null, 1, new TextureOpts { Target = true });
        if (rt == null) return;
        var child = App.Use("child", ChildCsproj());
        var ok = App.Step(child, rt, dt);
        Gfx.BeginPass(new PassOpts { Target = Gfx.MainTex, ClearColor = new float[] { 0, 0, 0, 1 } });
        Gfx.EndPass();
        if (Sys.Seconds() > 120)
        {
            Finish("FAIL the opened app never drew", 1);
            return;
        }
        // Step is false while waiting for the build
        if (!ok) return;
        frame++;
        bool drawn = false;
        foreach (var n in Sys.Inspect("Child", 0, 10, child))
            if (n.Name == "Drawn" && n.Text != "0")
                drawn = true;
        if (!drawn)
            return;
        foreach (var n in Sys.Inspect("Child.Ren", 0, 100, child))
            if (n.Name == "draws")
            {
                if (n.Count != 0)
                    Finish("FAIL Renderer3d kept " + n.Count + " draws after End()", 1);
                else
                    Finish("PASS", 0);
                return;
            }
        Finish("FAIL Child.Ren has no draws", 1);
    }
}
