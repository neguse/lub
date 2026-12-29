// Round trip of Io.SaveText / Io.LoadText.
// Parent directories are created, a string containing NUL comes back as is, and rewriting the same contents does not change the version.
// Saving to a directory and a path containing NUL fail with a reason, and the existing contents are not corrupted.
using Lub;

class TestIoText : IGame
{
    int step = 0;

    // Remains after the test finishes.
    // .lub/ is already in gitignore
    const string Root = ".lub/io_text";
    const string Path = ".lub/io_text/nested/scores.txt";

    static void Save(string path, string text)
    {
        if (Io.SaveText(path, text) is { } error) Check.Fail($"save to {path}: {error}");
    }

    static void SaveFails(string what, string path, string text)
    {
        var error = Io.SaveText(path, "invalid") ?? "saved";
        Check.That(error.Contains(text), $"{what}: want an error with '{text}', got '{error}'");
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var s = step;
        step++;
        if (s == 0)
        {
            var original = "得点: 123\n\0end";
            Save(Path, original);
            var file = Io.LoadText(Path);
            var text = file.Text;
            Check.That(file.Status == IoStatus.Ready && text == original, "original text did not round trip");
            Save(Path, "replacement");
            var replacedFile = Io.LoadText(Path);
            var replaced = replacedFile.Text;
            Check.That(replacedFile.Status == IoStatus.Ready && replaced == "replacement" && replacedFile.Version != file.Version, "replaced text or revision");
            Save(Path, "replacement");
            var sameFile = Io.LoadText(Path);
            var same = sameFile.Text;
            Check.That(same == "replacement" && sameFile.Version == replacedFile.Version, "same text must keep the revision");
        }
        else if (s == 1)
        {
            SaveFails("save to a directory", $"{Root}/nested", "cannot write");
        }
        else if (s == 2)
        {
            var text = Io.LoadText(Path).Text;
            Check.That(text == "replacement", "failed save must keep the file");
            SaveFails("save to a path with NUL", $"{Path}\0suffix", "invalid path");
        }
        else
        {
            Save(Path, "");
            var emptyFile = Io.LoadText(Path);
            var empty = emptyFile.Text;
            Check.That(emptyFile.Status == IoStatus.Ready && empty == "", "empty text must be ready and empty");
            Check.Pass();
        }
    }
}
