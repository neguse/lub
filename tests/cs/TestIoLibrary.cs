// cs-lib/... is in the pack embedded in lub, and in the shared library of .NET: it can be read and listed, has no real path, and cannot be written or removed.
using Lub;

class TestIoLibrary : IGame
{
    int step = 0;

    public void Init()
    {
    }

    // What is in the directory, as "Directory a, File b.txt".
    static string Names(string path) =>
        Io.ListDirectory(path) is { } entries ? entries.Select(entry => $"{entry.Kind} {entry.Name}").Join(", ") : "nothing";

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        step++;
        if (step == 1)
        {
            var stubStat = Io.Stat("cs-lib/Lub.ref.cs");
            Check.That(stubStat.Kind == IoKind.File && stubStat.Size > 0, "cs-lib/Lub.ref.cs is not in the pack");
            var file = Io.LoadText("cs-lib/Lub.ref.cs");
            Check.That(file.Status == IoStatus.Ready && file.Text is { } text && text.Contains("static partial class Io"), "LoadText of cs-lib/Lub.ref.cs");
            Check.That(Names("cs-lib").Contains("File Lub.ref.cs") && Names("cs-lib").Contains("Directory lubx"), $"ListDirectory of cs-lib: {Names("cs-lib")}");
            var packed = Io.RealPath("cs-lib/Lub.ref.cs");
            Check.That(packed == null, $"cs-lib/Lub.ref.cs has a real path: {packed ?? ""}");
            var readOnly = Io.Remove("cs-lib/Lub.ref.cs") ?? "removed";
            Check.That(readOnly.Contains("read-only"), $"Remove in cs-lib: {readOnly}");
            var save = Io.SaveText("cs-lib/lubx/Added.cs", "static class Added { }") ?? "saved";
            Check.That(save.Contains("read-only"), $"SaveText in cs-lib: {save}");
            return;
        }
        var added = Io.Stat("cs-lib/lubx/Added.cs").Kind;
        Check.That(added == IoKind.Missing, "a failed save added a file to cs-lib");
        Check.Pass();
    }
}
