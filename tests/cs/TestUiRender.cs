// Ui.Render draws using the UI shader of the runtime.
// On the export backend, that shader is also compiled for the export target (the export tests of tests/lub-test check this).
using Lub;

class TestUiRender : IGame
{
    int frames = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        if (Ui.BeginWindow("ui"))
            Ui.Text("hello");
        Ui.EndWindow();
        Ui.Render();
        Gfx.EndPass();
        frames++;
        if (frames >= 3)
            Check.Pass();
    }
}
