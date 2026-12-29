// Feedback of operations. Sounds are checked by name.
//   - Saving plays save, and when the update arrives, land plays, the frame shakes, the whole screen flashes, and the seconds appear in the title
//   - When updates arrive in a row within 2 seconds, it does not flash and the shake is smaller
//   - A compile error plays error, and when the fix arrives, fixed plays and the particles increase (confetti)
//   - Typing plays key, jumping plays move, and a marker appears on the window jumped to
//   - juice:cycle changes in the order no sound, reduced effects, everything. With no sound nothing plays, and with reduced effects it does not flash
//   - The peak (amplitude) of the played sounds is lower than the game's sounds (0.1 to 0.3), and from highest to lowest they are fixed, land, error, save, move
using Lub;
using LiderCore;

class TestJuice : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    // Upper limit of lider's sound peak (the game's sound peak is 0.1 to 0.3)
    const float MaxPeak = 0.1f;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        // The shake and the flash fade within a few frames, so what is left of them may not depend on the clock
        lider.Frame(1.0f / 60);
    }

    void TestFrame(float dt)
    {
        frames++;
        if (Test.Failed || frames < 5 || frames % 3 != 0)
            return;
        var w = lider.Work();
        if (stage == 0)
            w.FocusOn(Options.TestFile);
        else if (stage == 1)
        {
            lider.ForgetLanding();
            Ed.Put(lider.FocusFile(), "// a\n");
            Ed.SaveFile(lider.FocusFile());
        }
        else if (stage == 2)
        {
            Test.Check(lider.LastCue() == Cues.Save, $"saving did not sound: {lider.LastCue()}");
            w.Reloaded(false, [], path => null);
        }
        else if (stage == 3)
        {
            var mark = lider.ReactionOf(lider.FocusWindow());
            Test.Check(lider.LastCue() == Cues.Land, $"landing did not sound: {lider.LastCue()}");
            Test.Check(lider.Flash() > 0, "landing did not flash");
            Test.Check(mark.Shake > 0.5f, $"landing did not shake the frame: {mark.Shake}");
            Test.Check(mark.LandLabel > 0 && mark.LandSeconds >= 0, "the seconds are not shown");
            Test.Check(lider.TitleOf(lider.FocusWindow()).Label.EndsWith("s"), $"the title has no seconds: {lider.TitleOf(lider.FocusWindow()).Label}");
            lider.EndFlash();
            mark.Shake = 0;
            Ed.Put(lider.FocusFile(), "// b\n");
            Ed.SaveFile(lider.FocusFile());
            w.Reloaded(false, [], path => null);
        }
        else if (stage == 4)
        {
            var mark = lider.ReactionOf(lider.FocusWindow());
            Test.Check(lider.Flash() == 0, "a repeated landing flashed");
            Test.Check(mark.Shake > 0 && mark.Shake < 0.5f, $"a repeated landing shook too much: {mark.Shake}");
            w.TakeErrors([new BuildError(lider.FocusFile().Path(), 1, 1, "broken")]);
        }
        else if (stage == 5)
        {
            Test.Check(lider.LastCue() == Cues.Error, $"the error did not sound: {lider.LastCue()}");
            lider.ForgetLanding();
            Ed.Put(lider.FocusFile(), "// c\n");
            Ed.SaveFile(lider.FocusFile());
            w.Reloaded(false, [], path => null);
        }
        else if (stage == 6)
        {
            Test.Check(lider.LastCue() == Cues.Fixed, $"fixing did not celebrate: {lider.LastCue()}");
            Test.Check(lider.ParticleCount() > 60, $"no confetti: {lider.ParticleCount()}");
            w.Back();
            w.Remember(w.Here());
            w.Back();
        }
        else if (stage == 7)
        {
            Test.Check(lider.LastCue() == Cues.Move, $"jumping did not sound: {lider.LastCue()}");
            Test.Check(lider.ReactionOf(lider.FocusWindow()).Arrive > 0, "the arrival is not marked");
            lider.SetJuice(1);
            lider.ForgetCue();
            lider.ForgetLanding();
            Ed.Put(lider.FocusFile(), "// d\n");
            Ed.SaveFile(lider.FocusFile());
            w.Reloaded(false, [], path => null);
        }
        else if (stage == 8)
        {
            Test.Check(lider.LastCue() == "", $"the muted landing sounded: {lider.LastCue()}");
            Test.Check(lider.Flash() > 0, "effects stopped with the sound");
            lider.EndFlash();
            lider.SetJuice(0);
            lider.ForgetLanding();
            Ed.Put(lider.FocusFile(), "// e\n");
            Ed.SaveFile(lider.FocusFile());
            w.Reloaded(false, [], path => null);
        }
        else
        {
            Test.Check(lider.Flash() == 0, "the reduced effects still flash");
            List<string> order = [Cues.Fixed, Cues.Land, Cues.Error, Cues.Save, Cues.Move];
            for (var i = 0; i < order.Count; i++)
            {
                var peak = lider.CuePeaks().GetOrNull(order[i]) ?? -1;
                Test.Check(peak > 0 && peak <= MaxPeak, $"{order[i]} peaked at {peak}, want 0 to {MaxPeak}");
                if (i > 0 && lider.CuePeaks().ContainsKey(order[i - 1]))
                    Test.Check(peak < lider.CuePeaks()[order[i - 1]], $"{order[i]} ({peak}) is not quieter than {order[i - 1]} ({lider.CuePeaks()[order[i - 1]]})");
            }
            Test.Pass();
        }
        stage++;
    }
}
