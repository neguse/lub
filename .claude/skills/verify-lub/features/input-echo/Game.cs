// Prints each OS input event it gets, and quits on Escape: the game of features/os-input.md.
using System;
using Lub;

public static class Game
{
    public static void OnInit()
    {
        App.Config(new ConfigOpts { Width = 1280, Height = 720 });
    }

    public static void OnEvent(EventData e)
    {
        if (e.Kind == EventKind.MouseMotion) return;
        Console.WriteLine("ev " + (int)e.Kind + " key=" + e.Key + " typed=" + e.Typed + " button=" + e.Button + " x=" + e.X + " y=" + e.Y + " dy=" + e.Dy);
        if (e.Kind == EventKind.KeyDown && e.Key == 41) App.Quit(0);
    }

    public static void OnFrame(float dt)
    {
        Gfx.BeginPass(new PassOpts { Target = Gfx.MainTex, ClearColor = new float[] { 0.05f, 0.05f, 0.15f, 1.0f } });
        Gfx.EndPass();
    }
}
