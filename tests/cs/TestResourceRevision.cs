// The version of a declaration names the contents.
// The Version of a ref is the one it was declared with, another version is another ref of the same resource, and the same version is the same ref in a later frame, too.
using Lub;

class TestResourceRevision : IGame
{
    static readonly List<float> data = [0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f];
    BufferRef? first = null;
    BufferRef? second = null;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (first is not { } b1)
        {
            first = Gfx.UseBuffer("rev_test", data, 1);
            return;
        }
        if (second is not { } b2)
        {
            var edited = Gfx.UseBuffer("rev_test", data, 2);
            Check.That(edited.Version == 2 && b1.Version == 1, $"versions {b1.Version} and {edited.Version}, want 1 and 2");
            Check.That(edited != b1 && edited.Id == b1.Id, "another version must be another ref of the same buffer");
            second = edited;
            return;
        }
        Check.That(Gfx.UseBuffer("rev_test", data, 2) == b2, "the same version must be the same ref");
        Check.That(Gfx.KeepBuffer("rev_test", 1) == null && Gfx.KeepBuffer("rev_test", 2) == b2, "only the last version must be there");
        Check.Pass();
    }
}
