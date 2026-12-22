// Buffers with the same key refer to the same thing.
// A declaration with the same version returns the same ref, and a different version in the same frame is an error.
// A different version in the next frame is an edit, so it is recreated; this also works in the frame after one that ended with an error.
// UseBufferEmpty has no version: another size in the same frame makes the buffer anew.
// KeepBuffer declares the same ref on a match, and is a query that does nothing on a miss.
// A match also counts as a declaration, so the form `KeepBuffer(key, v) ?? UseBuffer(key, data, v)` gives the same result whether the key is empty or still present.
using Lub;

class TestBufferKeyConflict : IGame
{
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static List<float> Data()
    {
        return [1, 2, 3, 4];
    }

    static BufferRef Use(int version) => Gfx.UseBuffer("conflict_buf", Data(), version);

    static BufferRef? Keep(int version) => Gfx.KeepBuffer("conflict_buf", version);

    static BufferRef Declare(string key, int version)
    {
        return Gfx.KeepBuffer(key, version)
            ?? Gfx.UseBuffer(key, Data(), version);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        switch (frame)
        {
            case 1 or 2:
                {
                    var first = Use(frame);
                    var second = Use(frame);
                    var third = Keep(frame);
                    Check.That(first.Version == frame && second == first && third == first,
                        "the same version must return the same buffer");
                    break;
                }
            case 3:
                _ = Use(3);
                Check.Error("a different version in the same frame must fail", "different versions");
                _ = Use(103);
                break;
            case 4:
                {
                    // The previous frame ended with an error, but a declaration in a different frame is an edit.
                    var edited = Use(4);
                    Check.That(edited.Version == 4, "the next frame must accept a new version");
                    // A declaration without data is a query, so a miss is not a conflict.
                    Check.That(Keep(104) == null, "a different version without data must be absent");
                    Check.That(Keep(4) == edited, "a miss must not change the stored version");
                    break;
                }
            case 5:
                {
                    var small = Gfx.UseBufferEmpty("empty_buf", 4 * 4);
                    Check.That(Gfx.UseBufferEmpty("empty_buf", 4 * 4) == small, "the same size must return the same buffer");
                    Check.That(Gfx.UseBufferEmpty("empty_buf", 8 * 4) == small, "another size must keep the ref");
                    break;
                }
            case 6:
                // The key is empty: the first one misses and declares with data.
                _ = Declare("repeat_buf", 1);
                Check.Error("two versions on an empty key must fail", "different versions");
                _ = Declare("repeat_buf", 2);
                break;
            case 7:
                // Version 1 remains in the key: the first one matches without data.
                _ = Declare("repeat_buf", 1);
                Check.Error("two versions on a kept key must fail the same way", "different versions");
                _ = Declare("repeat_buf", 2);
                break;
            default:
                Check.Pass();
                break;
        }
    }
}
