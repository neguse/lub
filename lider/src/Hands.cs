// The controllers of XR: where each hand points, and what its trigger, grip, stick and buttons do. The grips grab and spread windows (Stage.Grab).
// What the other parts of lider are to do is given back. Hand 0 is the left one, hand 1 the right one.
using Lub;
using LiderCore;

// What the trigger of a hand did in this frame
enum TriggerMove { None, Pressed, Held, Released }

class Hands
{
    // Whether the trigger and the grip of each hand are pulled
    List<bool> trigger = [false, false];
    List<bool> grip = [false, false];
    // The screen at which each hand points (null for none), and the place on it
    List<Screen?> aimedAt = [null, null];
    List<Vec2> aimedPlace = [new Vec2(0, 0), new Vec2(0, 0)];
    // The hand that presses, until it lets go (-1 for none). The other one cannot press meanwhile
    int pressing = -1;
    // Whether the buttons of the left hand are down
    bool primary = false;
    bool secondary = false;
    // While the left stick is held to the side, seconds until the next frame
    float stepWait = 0;
    const float StepSeconds = 0.12f;

    static XrInput? InputOf(int hand) => Xr.Input(hand == 0 ? XrHand.Left : XrHand.Right);

    // A pull counts from 0.7 on and lasts until 0.3, so that a trembling finger does not repeat it
    static bool Pulled(float pull, bool before) => pull > (before ? 0.3f : 0.7f);

    // The ray along which hand points (null while its pose is not known)
    public static Ray? RayOf(Stage stage, int hand) =>
        InputOf(hand) is { } input && input.AimPose is { } aim ? stage.Eye.FromXr(aim.Position, aim.Orientation * new Vec3(0, 0, -1)) : null;

    static Vec3? GripPoint(Stage stage, int hand) =>
        InputOf(hand) is { } input && input.GripPose is { } pose ? stage.Eye.FromXr(pose.Position, new Vec3(0, 0, -1)).Origin : null;

    // The ray that counts as the pointer: that of the hand that presses, else of the right, else of the left hand. Without a hand it is where one looks
    public Ray Pointer(Stage stage) => (pressing >= 0 ? RayOf(stage, pressing) : null) ?? RayOf(stage, 1) ?? RayOf(stage, 0) ?? stage.Eye.Gaze;

    // ---- Where the hands point

    // Finds for each hand the screen at which it points: the nearest one with a window there, else the farthest one that its ray meets
    public void Aim(Stage stage)
    {
        for (var hand = 0; hand < 2; hand++)
        {
            aimedAt[hand] = null;
            if (RayOf(stage, hand) is not { } ray)
                continue;
            var onWindow = false;
            foreach (var screen in stage.Work.Screens)
            {
                if (!screen.Shown || stage.Eye.Meet(screen, ray) is not { } at)
                    continue;
                var hit = screen.Windows.Any(window => window.Position is { } middle
                    && Math.Abs(at.X - middle.X) <= window.Size.X * 0.5f && Math.Abs(at.Y - middle.Y) <= window.Size.Y * 0.5f);
                var better = aimedAt[hand] is not { } best || (hit && !onWindow)
                    || (hit == onWindow && (hit ? screen.Distance() < best.Distance() : screen.Distance() > best.Distance()));
                if (!better)
                    continue;
                aimedAt[hand] = screen;
                aimedPlace[hand] = at;
                onWindow = hit;
            }
        }
    }

    // Draws a dot where each hand points. It looks as large on every screen
    public void Draw(Stage stage, Canvas world)
    {
        for (var hand = 0; hand < 2; hand++)
        {
            if (aimedAt[hand] is not { } screen)
                continue;
            var size = 0.014f / screen.Apparent();
            stage.Eye.DrawRect(screen, world, new Vec4(aimedPlace[hand].X, aimedPlace[hand].Y, size, size), new Color(0.4f, 0.9f, 1.0f, 0.95f));
        }
    }

    // ---- What they do

    // Follows the trigger of hand. typing tells that a press can only be on the on-screen keyboard, which both hands press at once
    public TriggerMove Trigger(Stage stage, int hand, bool typing)
    {
        var before = trigger[hand];
        var down = RayOf(stage, hand) != null && InputOf(hand) is { } input && Pulled(input.Trigger, before);
        trigger[hand] = down;
        if (!down)
        {
            if (pressing != hand)
                return TriggerMove.None;
            pressing = -1;
            return TriggerMove.Released;
        }
        if (!before && (typing || pressing < 0))
        {
            if (!typing)
                pressing = hand;
            return TriggerMove.Pressed;
        }
        return pressing == hand ? TriggerMove.Held : TriggerMove.None;
    }

    // The right grip grabs the code window at pointer and moves it. With the left grip too, both hands spread it
    public void Grab(Stage stage, Ray pointer)
    {
        var w = stage.Work;
        var grab = stage.Grab;
        // Windows on the code screen are moved in its coordinates
        Vec2? at = stage.Eye.OnCylinder(w.CodeScreen, pointer) is { } on ? new Vec2(w.CodeScreen.XAt(on.Angle), on.Y) : null;
        var right = InputOf(1) is { } rightInput && Pulled(rightInput.Grip, grip[1]);
        var left = InputOf(0) is { } leftInput && Pulled(leftInput.Grip, grip[0]);
        if (right && !grip[1] && at is { } start && stage.CodeAt(pointer) is { } hit)
        {
            w.FocusWindow = hit.Window;
            if (stage.ScreenFor(hit.Window) == w.CodeScreen)
                grab.Start(hit.Window, start.X, start.Y);
        }
        if (!right && grip[1])
            grab.Release();
        if (grab.Holding())
        {
            if (!left && grip[0] && at is { } end)
                grab.ReleaseTwo(end.X, end.Y);
            if (left && GripPoint(stage, 0) is { } a && GripPoint(stage, 1) is { } b)
            {
                if (!grip[0])
                    grab.StartTwo(a, b);
                grab.MoveTwo(a, b);
            }
            else if (at is { } to)
                grab.Move(to.X, to.Y);
        }
        grip[1] = right;
        grip[0] = left;
    }

    // Whether the button of the left hand that shows the keyboard (Y) was pressed since the last call
    public bool KeyboardPressed()
    {
        var before = secondary;
        secondary = InputOf(0) is { } input && input.Secondary;
        return secondary && !before;
    }

    // The same for the button that shows the inspector (X)
    public bool InspectorPressed()
    {
        var before = primary;
        primary = InputOf(0) is { } input && input.Primary;
        return primary && !before;
    }

    // Notches by which the right stick scrolls, up to 6 per second
    public static float Notches(float dt) => InputOf(1) is { } input && Math.Abs(input.Stick.Y) > 0.2f ? input.Stick.Y * dt * 6 : 0;

    // Frames by which the left stick steps the paused game: -1 back, 1 forward, repeated while it is held to the side
    public int FrameSteps(bool paused, float dt)
    {
        var x = InputOf(0) is { } input ? input.Stick.X : 0;
        stepWait -= dt;
        if (Math.Abs(x) <= 0.6f)
            stepWait = 0;
        else if (paused && stepWait <= 0)
        {
            stepWait = StepSeconds;
            return x < 0 ? -1 : 1;
        }
        return 0;
    }
}
