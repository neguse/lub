// What a test says at its end: PASS, or FAIL with the first thing that was wrong. lub then ends with 0 or 1.
using Lub;
using LiderCore;

static class Test
{
    public static bool Failed = false;

    public static void Check(bool ok, string message)
    {
        if (ok || Failed)
            return;
        Failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }

    public static void Pass()
    {
        if (Failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    // An error that stopped the last Init or Frame. Every Frame of a test begins with this
    public static void CheckError()
    {
        if (App.TakeError() is { } error)
            Check(false, error);
    }

    public static void Near(float got, float want, string what, float within = 0.001f) =>
        Check(Math.Abs(got - want) <= within, $"{what}: {got}, want {want}");

    // The first line that has part in it (-1 if none has)
    public static int LineWith(List<string> lines, string part) => lines.IndexOrNull(line => line.Contains(part)) ?? -1;

    // The text of the file at path ("" if there is none)
    public static string FileText(string path) => Io.LoadText(path).Text ?? "";
    public static bool Exists(string path) => Io.Stat(path).Kind != IoKind.Missing;

    // The character that key types on a US keyboard (0 if none)
    public static int CodeOf(Key key, bool shift = false) => UsLayout.Code(key, shift);

    // The key that types letter on a US keyboard, alone or with Shift (null if none does)
    public static Key? KeyOrNull(string letter, bool shift) => Enum.GetValues<Key>().FirstOrNull(key => CodeOf(key, shift) == letter.CodeAt(0));
    public static Key KeyOf(string letter) => KeyOrNull(letter, false) ?? throw new Exception($"no key types '{letter}'");
}
