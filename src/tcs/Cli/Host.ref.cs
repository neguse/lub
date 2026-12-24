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
    /// The number that the process gives back when Main has returned.
    public static partial void SetExitCode(int code);
}
