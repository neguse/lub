// The Xr surface on a backend without an XR session.
// Active / Focused return false, View / Input return null, and a clip distance that is not one is an error.
// A pass to MainTex can begin as usual.
using Lub;

class TestXrInactive : IGame
{
    int step = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        // Advance the stage before a call that should fail (the frame ends there)
        var s = step;
        step++;
        if (s == 0)
        {
            Check.That(Xr.Active() == false, "Xr.Active must be false");
            Check.That(Xr.Focused() == false, "Xr.Focused must be false");
            Check.That(Xr.View(XrEye.Left, 0.05f, 500) == null, "Xr.View(0) must be null");
            Check.That(Xr.View(XrEye.Right, 0.05f, 500) == null, "Xr.View(1) must be null");
            Check.That(Xr.Input(XrHand.Left) == null, "Xr.Input(0) must be null");
            Check.That(Xr.Input(XrHand.Right) == null, "Xr.Input(1) must be null");
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
            Gfx.EndPass();
        }
        else if (s == 1)
        {
            Check.Error("Xr.View with near 0", "xr.view");
            _ = Xr.View(XrEye.Left, 0, 500);
        }
        else if (s == 2)
        {
            Check.Error("Xr.View with near > far", "xr.view");
            _ = Xr.View(XrEye.Left, 500, 0.05f);
        }
        else
        {
            Check.Pass();
        }
    }
}
