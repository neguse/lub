// Io.Stat / List / Remove / RealPath, on the same file layer as Io.Load*.
// A relative path is in the directory of the project (tests/cs), and one that goes above it names nothing, even a file that is there. So does an absolute path: a game names no place of the machine.
// cs-lib/... is in the pack embedded in lub: it can be read and listed, has no real path, and cannot be written or removed.
using System;
using Lub;

public static class TestIoFiles
{
    static int step;

    // .lub/ is already in gitignore. The test removes what it made
    const string root = ".lub/io_files";

    public static void OnFrame(float dt)
    {
        Check.Frame();
        var s = step;
        step++;
        if (s == 0)
        {
            Io.SaveText(root + "/b.txt", "bb");
            Io.SaveText(root + "/a/c.txt", "c");
            Io.Stat(root + "/b.txt", out var file, out var size, out _);
            Check.That(file == Io.Kind.File && size == 2, "Stat of a file: " + file + " " + size);
            Io.Stat(root + "/a", out var dir, out _, out _);
            Check.That(dir == Io.Kind.Directory, "Stat of a directory: " + dir);
            Io.Stat(root + "/missing.txt", out var missing, out var zero, out var none);
            Check.That(missing == Io.Kind.Missing && zero == 0 && none == 0, "Stat of a missing path");
            Io.List(root, out var names);
            Check.That(names == "a/\nb.txt\n", "List of a directory: " + names);
            Io.List(root + "/b.txt", out var notDir);
            Check.That(notDir == null, "List of a file is null");
            Io.RealPath(root + "/a/c.txt", out var real);
            Check.That(real != null && real.EndsWith("/tests/cs/.lub/io_files/a/c.txt"), "RealPath is in the project: " + real);
            Check.That(!Io.Remove(root + "/a", out var full) && full != null, "Remove of a directory that is not empty");
            Check.That(Io.Remove(root + "/b.txt", out _), "Remove of a file");
            Io.Stat(root + "/b.txt", out var removed, out _, out _);
            Check.That(removed == Io.Kind.Missing, "the removed file is still there");
            Check.That(!Io.Remove(root + "/b.txt", out var gone) && gone != null, "Remove of a missing file");
            Check.That(Io.Remove(root + "/a/c.txt", out _) && Io.Remove(root + "/a", out _), "Remove of a file and an empty directory");
            // This file, by a path that leaves the project and comes back
            const string outside = "../cs/TestIoFiles.cs";
            Io.Stat("TestIoFiles.cs", out var inside, out _, out _);
            Check.That(inside == Io.Kind.File, "Stat of this file: " + inside);
            Io.Stat(outside, out var above, out _, out _);
            Check.That(above == Io.Kind.Missing, "Stat above the project: " + above);
            Io.LoadText(outside, out var aboveText, out _, out var aboveStatus, out var aboveError);
            Check.That(aboveStatus == Io.Status.Error && aboveText == null && aboveError != null && aboveError.Contains("outside the project"), "LoadText above the project: " + aboveStatus + " " + aboveError);
            Io.List("..", out var aboveNames);
            Check.That(aboveNames == null, "List above the project: " + aboveNames);
            Io.RealPath(outside, out var aboveReal);
            Check.That(aboveReal == null, "RealPath above the project: " + aboveReal);
            Check.That(!Io.Remove(outside, out var aboveRemove) && aboveRemove != null && aboveRemove.Contains("outside the project"), "Remove above the project: " + aboveRemove);
            Io.Stat("TestIoFiles.cs", out var kept, out _, out _);
            Check.That(kept == Io.Kind.File, "this file is gone");
            Io.Stat("data/../TestIoFiles.cs", out var within, out _, out _);
            Check.That(within == Io.Kind.File, "a path that climbs inside the project: " + within);
            // This file and its directory by their absolute paths
            Io.RealPath("TestIoFiles.cs", out var absolute);
            Io.RealPath(".", out var absoluteDir);
            Check.That(absolute != null && absoluteDir != null && (absolute.StartsWith("/") || absolute.Contains(":")), "RealPath of this file: " + absolute);
            Io.Stat(absolute!, out var byHost, out _, out _);
            Check.That(byHost == Io.Kind.Missing, "Stat of an absolute path: " + byHost);
            Io.LoadText(absolute!, out var hostText, out _, out var hostStatus, out var hostError);
            Check.That(hostStatus == Io.Status.Error && hostText == null && hostError != null && hostError.Contains("is absolute"), "LoadText of an absolute path: " + hostStatus + " " + hostError);
            Io.List(absoluteDir!, out var hostNames);
            Check.That(hostNames == null, "List of an absolute path: " + hostNames);
            Io.RealPath(absolute!, out var hostReal);
            Check.That(hostReal == null, "RealPath of an absolute path: " + hostReal);
            Check.That(!Io.Remove(absolute!, out var hostRemove) && hostRemove != null && hostRemove.Contains("is absolute"), "Remove of an absolute path: " + hostRemove);
            Io.Stat("TestIoFiles.cs", out var still, out _, out _);
            Check.That(still == Io.Kind.File, "this file is gone after Remove of its absolute path");
        }
        else if (s == 1)
        {
            Io.Stat("cs-lib/lub_stub.cs", out var stub, out var size, out _);
            Check.That(stub == Io.Kind.File && size > 0, "cs-lib/lub_stub.cs is not in the pack");
            Io.LoadText("cs-lib/lub_stub.cs", out var text, out _, out var status, out _);
            Check.That(status == Io.Status.Ready && text != null && text.Contains("public static class Io"), "LoadText of cs-lib/lub_stub.cs");
            Io.List("cs-lib", out var lib);
            Check.That(lib != null && lib.Contains("lub_stub.cs\n") && lib.Contains("lubx/\n"), "List of cs-lib: " + lib);
            Io.RealPath("cs-lib/lub_stub.cs", out var packed);
            Check.That(packed == null, "cs-lib/lub_stub.cs has a real path: " + packed);
            Check.That(!Io.Remove("cs-lib/lub_stub.cs", out var readOnly) && readOnly != null && readOnly.Contains("read-only"), "Remove in cs-lib: " + readOnly);
            Check.Error("save to cs-lib", "read-only");
            Io.SaveText("cs-lib/lubx/Added.cs", "public static class Added { }");
        }
        else
        {
            Io.Stat("cs-lib/lubx/Added.cs", out var added, out _, out _);
            Check.That(added == Io.Kind.Missing, "a failed save added a file to cs-lib");
            Check.Pass();
        }
    }

    public static ErrorAction OnError(string message)
    {
        return Check.OnError(message);
    }
}
