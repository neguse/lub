// A game that reads the source of a library has it where it is exported to, also in a page, whose player carries none of it (web-export.library).
using Lub;

class TestIoLibraryShipped : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var file = Io.LoadText("cs-lib/Lub.ref.cs");
        Check.That(file.Text is { } text && text.Contains("static partial class Io"), $"cs-lib/Lub.ref.cs: {file.Status} {file.Error ?? ""}");
        Check.Pass();
    }
}
