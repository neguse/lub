// Prints each input event it gets, but for the moves of the mouse, and quits on Escape: the game of features/os-input.md.
// C hides the cursor and shows it again, and prints where the mouse is.
using Lub;

class Game : IGame
{
    public void Init() => App.Config(new ConfigOptions { Width = 1280, Height = 720 });

    public void Frame(float dt)
    {
        foreach (var e in Input.Events()) Print(e);
        if (Input.KeyPressed(Key.C))
        {
            Input.CaptureMouse(!Input.MouseCaptured());
            Console.WriteLine($"MouseCaptured {Input.MouseCaptured()}, MousePos {Input.MousePos().X},{Input.MousePos().Y}");
        }
        if (Input.KeyPressed(Key.Escape)) App.Quit();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.15f) });
        Gfx.EndPass();
    }

    static void Print(InputEvent e)
    {
        switch (e)
        {
            case KeyDownEvent key: Console.WriteLine($"{key}"); break;
            case KeyUpEvent key: Console.WriteLine($"{key}"); break;
            case MouseDownEvent button: Console.WriteLine($"{button}"); break;
            case MouseUpEvent button: Console.WriteLine($"{button}"); break;
            case MouseWheelEvent wheel: Console.WriteLine($"{wheel}"); break;
            case MouseMoveEvent or WindowResizeEvent: break;
        }
    }
}
