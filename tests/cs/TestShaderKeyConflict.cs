// A shader is its source, and its key says which one it is.
// The same source returns the same ref, and another source for the key in the same frame is an error.
// Another source in the next frame is an edit, so it is compiled; this also works in the frame after one that ended with an error.
// A source that does not compile keeps the shader before it, and is a declaration too: declaring it again is not a conflict and does not compile it again.
// Without a shader before it, it is an error in every frame, until another source comes.
using Lub;

class TestShaderKeyConflict : IGame
{
    int frame = 0;
    ShaderRef? good = null;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (Io.LoadText("data/test_swept_ref_error.vs.slang").Text is not { } vs || Io.LoadText("data/test_swept_ref_error.fs.slang").Text is not { } fs)
            return;
        frame++;
        switch (frame)
        {
            case 5 or 6:
                // "recompile failed" is in the log only once.
                var kept = Gfx.UseShader("conflict_sh", "broken", "broken");
                var again = Gfx.UseShader("conflict_sh", "broken", "broken");
                Check.That(kept == again && kept == good, "a source that does not compile must keep the old shader without a conflict");
                break;
            case 7 or 8:
                Check.Error("a source that does not compile must fail without a shader before it", "shader compile error");
                _ = Gfx.UseShader("never_good_sh", "broken", "broken");
                break;
            case 9:
                Check.That(Gfx.UseShader("never_good_sh", vs, fs).Id != 0, "the mended source must compile");
                Check.Pass();
                break;
            default:
                var first = Gfx.UseShader("conflict_sh", vs, Edited(fs, frame));
                var second = Gfx.UseShader("conflict_sh", vs, Edited(fs, frame));
                Check.That(first == second && (good == null || first == good), "one key must return the same ref");
                good = first;
                if (frame != 3) break;
                Check.Error("another source in the same frame must fail", "different sources");
                _ = Gfx.UseShader("conflict_sh", vs, Edited(fs, frame + 100));
                break;
        }
    }

    static string Edited(string source, int edit) => $"{source}\n// {edit}\n";
}
