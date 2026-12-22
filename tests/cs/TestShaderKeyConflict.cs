// Shaders with the same key refer to the same thing.
// A declaration with the same version returns the same ref, and a different version in the same frame is an error.
// A different version in the next frame is an edit, so it is recreated; this also works in the frame after one that ended with an error.
// A declaration that failed to compile is also a declaration; declaring the same version again is not a conflict and does not recompile.
using Lub;

class TestShaderKeyConflict : IGame
{
    int frame = 0;
    int good = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        var vsOrNull = Io.LoadText("data/test_swept_ref_error.vs.slang").Text;
        var fsOrNull = Io.LoadText("data/test_swept_ref_error.fs.slang").Text;
        if (vsOrNull is not { } vs || fsOrNull is not { } fs)
        {
            frame--;
            return;
        }
        if (frame == 5 || frame == 6)
        {
            // A failed version is not recompiled, so "recompile failed" appears in the log only once.
            var kept = Gfx.UseShader("conflict_sh", "broken", "broken", 105);
            var again = Gfx.UseShader("conflict_sh", "broken", "broken", 105);
            Check.That(kept == again && kept.Id == good,
                "a failed compile must keep the old shader without a conflict");
            return;
        }
        if (frame == 7)
        {
            Check.Pass();
            return;
        }
        var first = Gfx.UseShader("conflict_sh", vs, fs, frame);
        var second = Gfx.UseShader("conflict_sh", vs, fs, frame);
        Check.That(first.Version == frame && second.Version == frame, "the same version must return the same shader");
        good = first.Id;
        if (frame == 3)
        {
            Check.Error("a different version in the same frame must fail", "different versions");
            _ = Gfx.UseShader("conflict_sh", vs, fs, frame + 100);
        }
    }
}
