namespace Machine;

using TinySystem;

// What tcs needs from the machine that it runs on.
static partial class Host
{
    /// What stands behind the name of the program on the command line.
    public static partial List<string> Arguments();
    /// null when there is no such file, or when it can not be read.
    public static partial List<byte>? ReadOrNull(string path);
    /// false when the file can not be written.
    public static partial bool Write(string path, List<byte> bytes);
    /// What is wrong with the command line, or with a file as a whole: one line.
    public static partial void Error(string line);
    /// What the writer has to change in a source file. Line and column count from 1, and a column is a character.
    public static partial void Mistake(string path, int line, int column, string text);
    /// The place that the command line asks about, before its names. onlyNames: whether nothing can be written there but a name.
    public static partial void Place(bool onlyNames);
    /// The call that the place is in, if it is in one. The parts of CallAt say what these are.
    public static partial void Call(string name, List<string> parameters, int at, string doc, int others);
    /// A name that can stand at the place that the command line asks about, the likely ones first. `kind` is a word for people: field, method, record struct.
    /// The parts of Candidate say what the others are. `path`, `line` and `column` are those of its declaration, as in Mistake. What the language itself
    /// has comes from no file: "", 0 and 0.
    public static partial void Name(string name, string kind, string parameters, string then, string type, string doc, bool fits, string path, int line, int column);
    /// The number that the process gives back when Main has returned.
    public static partial void SetExitCode(int code);
}
