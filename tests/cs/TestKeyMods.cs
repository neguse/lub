// On web, a key from an environment where CapsLock is mapped to Ctrl (key is "Control", code is "CapsLock") reaches KeyDownEvent.Mods as Ctrl.
// The keys are prepared by the web verify (A9), which dispatches KeyboardEvents (not run on native).
// It dispatches a keydown of that Ctrl, a keydown of "s" (with ctrlKey), and keyups of "s" and Ctrl.
using Lub;

class TestKeyMods : IGame
{
    int frame = 0;
    long? pressed = null;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        foreach (var e in Input.Events())
            if (e is KeyDownEvent down && down.Key == Key.S) pressed = down.Mods;
        frame++;
        if (frame > 600)
        {
            Check.Fail("S was not pressed within 600 frames");
            return;
        }
        if (pressed is not { } mods)
            return;
        Check.That((mods & KeyMods.Ctrl) != 0, $"S pressed with the remapped Ctrl has Mods {mods}, want Ctrl (2)");
        Check.Pass();
    }
}
