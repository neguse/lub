// Pads from the web Gamepad API reach Input.Gamepad*.
// The pad is prepared by the web verify (A9), which replaces navigator.getGamepads (not run on native).
// The replaced pad uses the standard mapping, and shortly after connecting it tilts the left stick to the left and presses South, the right trigger, and D-pad up.
using Lub;

class TestGamepad : IGame
{
    int frame = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame > 600)
        {
            Check.Fail($"South was not pressed within 600 frames (connected={Input.GamepadConnected(0)})");
            return;
        }
        if (!Input.GamepadPressed(0, InputPadButton.South))
            return;
        Check.That(Input.GamepadDown(0, InputPadButton.South), "South must be down in the frame it is pressed");
        Check.That(Input.GamepadConnected(0) && !Input.GamepadConnected(1), "the pad must be in slot 0 only");
        Check.That(Math.Abs(Input.GamepadAxis(0, InputPadAxis.LeftX) + 1) < 0.001f, $"LeftX must be -1, got {Input.GamepadAxis(0, InputPadAxis.LeftX)}");
        Check.That(Math.Abs(Input.GamepadAxis(0, InputPadAxis.RightTrigger) - 1) < 0.001f, $"RightTrigger must be 1, got {Input.GamepadAxis(0, InputPadAxis.RightTrigger)}");
        Check.That(Input.GamepadDown(0, InputPadButton.DpadUp), "DpadUp must be down");
        Check.That(!Input.GamepadDown(0, InputPadButton.East), "East must be up");
        Check.Pass();
    }
}
