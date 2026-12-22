// Io.Stat / ListDirectory / Remove / RealPath, on the same file layer as Io.Load*.
// A relative path is in the directory of the project (tests/cs), and one that goes above it names nothing, even a file that is there. So does an absolute path: a game names no place of the machine.
// cs-lib/... is in the pack embedded in lub: it can be read and listed, has no real path, and cannot be written or removed.
using Lub;

class TestIoFiles : IGame
{
    int step = 0;

    // .lub/ is already in gitignore. The test removes what it made
    const string root = ".lub/io_files";

    public void Init()
    {
    }

    // What is in the directory, as "Directory a, File b.txt".
    static string Names(string path) =>
        Io.ListDirectory(path) is { } entries ? entries.Select(entry => $"{entry.Kind} {entry.Name}").Join(", ") : "nothing";

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var s = step;
        step++;
        if (s == 0)
        {
            Check.That(Io.SaveText($"{root}/b.txt", "bb") == null && Io.SaveText($"{root}/a/c.txt", "c") == null, "SaveText");
            var fileStat = Io.Stat($"{root}/b.txt");
            Check.That(fileStat.Kind == IoKind.File && fileStat.Size == 2, $"Stat of a file: {fileStat.Kind} {fileStat.Size}");
            var dir = Io.Stat($"{root}/a").Kind;
            Check.That(dir == IoKind.Directory, $"Stat of a directory: {dir}");
            var missingStat = Io.Stat($"{root}/missing.txt");
            Check.That(missingStat.Kind == IoKind.Missing && missingStat.Size == 0 && missingStat.Version == 0, "Stat of a missing path");
            Check.That(Names(root) == "Directory a, File b.txt", $"ListDirectory: {Names(root)}");
            Check.That(Io.ListDirectory($"{root}/b.txt") == null, "ListDirectory of a file is null");
            // The empty path is the directory of the project, as "." is
            Check.That(Names("") == Names(".") && Names("").Contains("File TestIoFiles.cs"), $"ListDirectory of the empty path: {Names("")}");
            Check.That(Io.Stat("").Kind == IoKind.Directory && Io.RealPath("") == Io.RealPath("."), "Stat and RealPath of the empty path");
            Check.That(Io.SaveText("", "x") != null && Io.SaveText(".", "x") != null && Io.Remove("") != null, "the directory of the project can not be written or removed");
            var realOrNull = Io.RealPath($"{root}/a/c.txt");
            Check.That(realOrNull is { } real && real.EndsWith("/tests/cs/.lub/io_files/a/c.txt"), $"RealPath is in the project: {realOrNull ?? ""}");
            Check.That(Io.Remove($"{root}/a") != null, "Remove of a directory that is not empty");
            Check.That(Io.Remove($"{root}/b.txt") == null, "Remove of a file");
            var removed = Io.Stat($"{root}/b.txt").Kind;
            Check.That(removed == IoKind.Missing, "the removed file is still there");
            Check.That(Io.Remove($"{root}/b.txt") != null, "Remove of a missing file");
            Check.That(Io.Remove($"{root}/a/c.txt") == null && Io.Remove($"{root}/a") == null, "Remove of a file and an empty directory");
            // This file, by a path that leaves the project and comes back
            var outside = "../cs/TestIoFiles.cs";
            var inside = Io.Stat("TestIoFiles.cs").Kind;
            Check.That(inside == IoKind.File, $"Stat of this file: {inside}");
            var above = Io.Stat(outside).Kind;
            Check.That(above == IoKind.Missing, $"Stat above the project: {above}");
            var aboveTextFile = Io.LoadText(outside);
            Check.That(aboveTextFile.Status == IoStatus.Error && aboveTextFile.Text == null && (aboveTextFile.Error ?? "").Contains("outside the project"),
                $"LoadText above the project: {aboveTextFile.Status} {aboveTextFile.Error ?? "no error"}");
            Check.That(Io.ListDirectory("..") == null, $"ListDirectory above the project: {Names("..")}");
            var aboveReal = Io.RealPath(outside);
            Check.That(aboveReal == null, $"RealPath above the project: {aboveReal ?? ""}");
            var aboveRemove = Io.Remove(outside) ?? "removed";
            Check.That(aboveRemove.Contains("outside the project"), $"Remove above the project: {aboveRemove}");
            var kept = Io.Stat("TestIoFiles.cs").Kind;
            Check.That(kept == IoKind.File, "this file is gone");
            var within = Io.Stat("data/../TestIoFiles.cs").Kind;
            Check.That(within == IoKind.File, $"a path that climbs inside the project: {within}");
            // This file and its directory by their absolute paths
            var a = Io.RealPath("TestIoFiles.cs") ?? "";
            var absoluteDirectory = Io.RealPath(".") ?? "";
            Check.That(absoluteDirectory != "" && (a.StartsWith("/") || a.Contains(":")), $"RealPath of this file: {a}");
            var byHost = Io.Stat(a).Kind;
            Check.That(byHost == IoKind.Missing, $"Stat of an absolute path: {byHost}");
            var hostTextFile = Io.LoadText(a);
            Check.That(hostTextFile.Status == IoStatus.Error && hostTextFile.Text == null && (hostTextFile.Error ?? "").Contains("is absolute"),
                $"LoadText of an absolute path: {hostTextFile.Status} {hostTextFile.Error ?? "no error"}");
            Check.That(Io.ListDirectory(absoluteDirectory) == null, $"ListDirectory of an absolute path: {Names(absoluteDirectory)}");
            var hostReal = Io.RealPath(a);
            Check.That(hostReal == null, $"RealPath of an absolute path: {hostReal ?? ""}");
            var hostRemove = Io.Remove(a) ?? "removed";
            Check.That(hostRemove.Contains("is absolute"), $"Remove of an absolute path: {hostRemove}");
            var still = Io.Stat("TestIoFiles.cs").Kind;
            Check.That(still == IoKind.File, "this file is gone after Remove of its absolute path");
        }
        else if (s == 1)
        {
            var stubStat = Io.Stat("cs-lib/Lub.ref.cs");
            Check.That(stubStat.Kind == IoKind.File && stubStat.Size > 0, "cs-lib/Lub.ref.cs is not in the pack");
            var file2 = Io.LoadText("cs-lib/Lub.ref.cs");
            Check.That(file2.Status == IoStatus.Ready && file2.Text is { } text && text.Contains("static partial class Io"), "LoadText of cs-lib/Lub.ref.cs");
            Check.That(Names("cs-lib").Contains("File Lub.ref.cs") && Names("cs-lib").Contains("Directory lubx"), $"ListDirectory of cs-lib: {Names("cs-lib")}");
            var packed = Io.RealPath("cs-lib/Lub.ref.cs");
            Check.That(packed == null, $"cs-lib/Lub.ref.cs has a real path: {packed ?? ""}");
            var readOnly = Io.Remove("cs-lib/Lub.ref.cs") ?? "removed";
            Check.That(readOnly.Contains("read-only"), $"Remove in cs-lib: {readOnly}");
            var save = Io.SaveText("cs-lib/lubx/Added.cs", "static class Added { }") ?? "saved";
            Check.That(save.Contains("read-only"), $"SaveText in cs-lib: {save}");
        }
        else
        {
            var added = Io.Stat("cs-lib/lubx/Added.cs").Kind;
            Check.That(added == IoKind.Missing, "a failed save added a file to cs-lib");
            Check.Pass();
        }
    }
}
