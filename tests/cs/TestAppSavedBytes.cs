// App.SavedBytes: what the copies that App.Save writes take.
// TestAppSavedBytesChild has a long list, of which it changes one number in each frame, and in front of it a text that grows. Its color comes from all of them.
//   frame 0..9: a copy of each frame. The first takes the whole state, and each one after it only what has changed
//   frame 10: all copies but one are dropped, and the app goes on from that one. Then it is dropped, too, and nothing is left
using Lub;

class TestAppSavedBytesChild : IGame
{
    public const int Numbers = 50000;
    string text = "";
    List<int> numbers = Lists.Repeat(0, Numbers);
    int frame = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        text = $"{text}x";
        numbers[frame * 1777 % numbers.Count] = frame + 1;
        var sum = text.ByteCount();
        foreach (var number in numbers) sum = (sum * 5 + number) % 251;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(sum / 255.0f, frame / 255.0f, 0) });
        Gfx.EndPass();
        frame++;
    }
}

class TestAppSavedBytes : IGame
{
    const int Saves = 10;
    const int Back = 4;
    const int Frames = 16;
    const int Whole = TestAppSavedBytesChild.Numbers * 4;
    // More than the state, and less than what two of them take
    const int WholeAndMore = Whole * 6 / 5;
    // The list is not in it. The small things behind the text are, as they have moved
    const int Little = Whole / 2;
    int frame = 0;
    List<int> red = Lists.Repeat(-1, Frames);
    List<int> green = Lists.Repeat(-1, Frames);

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            ReadbackFixedLatency = true,
        });
    }

    // Writes a copy and gives what it takes more than before
    static int Save(AppRef app, int slot)
    {
        var before = App.SavedBytes();
        var error = App.Save(app, slot);
        Check.That(error == null, $"Save to slot {slot}: {error ?? ""}");
        return App.SavedBytes() - before;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var target = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", "all.tcsb", "TestAppSavedBytesChild");
        if (frame == 0)
        {
            Check.That(App.SavedBytes() == 0, $"without a copy it is {App.SavedBytes()}");
            Check.That(App.Save(App.Use("none", "none.tcsb", ""), 0) != null, "an app that does not run has no state");
            Check.That(App.SavedBytes() == 0, $"a copy that was not written takes {App.SavedBytes()}");
        }
        if (frame < Saves)
        {
            var taken = Save(child, frame);
            if (frame == 0) Check.That(taken >= Whole && taken < WholeAndMore, $"the first copy takes {taken}, the numbers alone {Whole}");
            else Check.That(taken > 0 && taken < Little, $"the copy of frame {frame} takes {taken}");
        }
        if (frame == Saves)
        {
            _ = Save(child, 0);
            var again = Save(child, 0);
            Check.That(again == 0, $"the same state in the same slot takes {again} more");
            for (var slot = 0; slot < Saves; slot++)
                if (slot != Back) App.Drop(slot);
            Check.That(App.SavedBytes() >= Whole && App.SavedBytes() < WholeAndMore, $"one copy that is left takes {App.SavedBytes()}");
            var error = App.Load(child, Back);
            Check.That(error == null, $"Load: {error ?? ""}");
            App.Drop(Back);
            Check.That(App.SavedBytes() == 0, $"with all dropped it is {App.SavedBytes()}");
        }
        Check.That(App.Step(child, target, dt, new StepInput { }), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Gfx.RequestRead("app_saved_bytes", target, frame);
        if (Gfx.TakeRead("app_saved_bytes") is { } read)
        {
            red[read.Id] = read.Pixels.At(0);
            green[read.Id] = read.Pixels.At(1);
        }
        frame++;
        if (frame < Frames) return;
        // The read-back of the last 2 frames has not arrived yet
        for (var k = 0; k < Frames - 2; k++)
        {
            var shown = k < Saves ? k : Back + k - Saves;
            Check.That(green[k] == shown && red[k] == red[shown], $"frame {k}: drew {red[k]},{green[k]}, want frame {shown}, which drew {red[shown]}");
        }
        Check.Pass();
    }
}
