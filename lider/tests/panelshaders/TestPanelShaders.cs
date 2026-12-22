// The shaders the windows use are declared before any file window is open.
// If shader creation starts on the frame that first opens a file, that frame stalls while they are created.
using Lub;
using LiderCore;

class TestPanelShaders : IGame
{
    Lider lider = new Lider { };
    int frames = 0;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        frames++;
        if (frames < 3)
            return;
        if (Lider.Work is not { } w || w.Windows().Count != 0)
        {
            Console.WriteLine("FAIL the workspace is missing or already has a window");
            App.Quit(1);
            return;
        }
        // TODO(tcs): Gfx.KeepShader(key, version) asks whether it is still there
        // TODO(tcs): Gfx.LookupShader is gone
        if (Gfx.LookupShader("lider_panel_clear") == null || Gfx.LookupShader("lider_panel_copy") == null)
        {
            Console.WriteLine("FAIL the window shaders are not declared before the first window opens");
            App.Quit(1);
            return;
        }
        Console.WriteLine("PASS");
        App.Quit(0);
    }
}
