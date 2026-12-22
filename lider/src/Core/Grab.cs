// Grabs and moves windows, and stretches them with both hands.
// With one hand, the window follows the pointed point, keeping the offset between the grab point and the window center (a position on the screen surface).
// With both hands, the size changes by the ratio of the current distance between the hands to the distance when grabbed.
using Lub;

namespace LiderCore;

class Grab
{
    public const float MinScale = 0.5f;
    public const float MaxScale = 3;
    // Distance to bring a grabbed window forward (meters)
    public const float LiftDistance = 0.08f;
    public Window? Window = null;
    float xOffset = 0;
    float yOffset = 0;
    // While grabbed with both hands
    bool two = false;
    float startDistance = 0;
    float startScale = 0;

    public bool Holding() => Window != null;

    // Grabs window at (x, y) on the screen surface
    public void Start(Window window, float x, float y)
    {
        Window = window;
        two = false;
        xOffset = (window.Position is { } position ? position.X : x) - x;
        yOffset = (window.Position is { } p ? p.Y : 0) - y;
    }

    // The pointed point moved to (x, y) on the screen surface
    public void Move(float x, float y)
    {
        if (Window is not { } window || two)
            return;
        // The size stays as the arrangement rule set it
        window.Place(x + xOffset, y + yOffset);
    }

    // Changes the size of the grabbed window by dy wheel steps
    public void Zoom(float dy)
    {
        if (Window is { } window)
            Rescale(window, window.Scale * Math.Pow(1.1f, dy));
    }

    // Places the window center at (x, y) (size at the current scale)
    static void Place(Window window, float x, float y)
    {
        window.Place(x, y);
        window.Size = window.UnscaledSize() * window.Scale;
    }

    static void Rescale(Window window, float scale)
    {
        window.Scale = Math.Max(MinScale, Math.Min(MaxScale, scale));
        if (window.Position is { } position)
            Place(window, position.X, position.Y);
    }

    // The other hand grabbed too (hand positions are a and b)
    public void StartTwo(Vec3 a, Vec3 b)
    {
        if (Window is not { } window)
            return;
        two = true;
        startDistance = Math.Max(0.01f, (a - b).Length());
        startScale = window.Scale;
    }

    public void MoveTwo(Vec3 a, Vec3 b)
    {
        if (Window is not { } window || !two)
            return;
        Rescale(window, startScale * (a - b).Length() / startDistance);
    }

    // One hand released (with two hands, goes back to one hand and grabs again from the pointed point)
    public void ReleaseTwo(float x, float y)
    {
        if (Window is not { } window)
            return;
        Start(window, x, y);
    }

    public void Release()
    {
        Window = null;
        two = false;
    }
}
