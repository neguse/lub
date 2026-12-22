namespace Machine;

// What tcs needs from the machine that it runs on.
static partial class Host
{
    /// What stands behind the name of the program on the command line.
    public static partial List<string> Arguments();
    /// null when there is no such file, or when it can not be read.
    public static partial List<byte>? ReadOrNull(string path);
    /// false when the file can not be written.
    public static partial bool Write(string path, List<byte> bytes);
    /// One line on standard error.
    public static partial void Error(string line);
    /// The number that the process gives back when Main has returned.
    public static partial void SetExitCode(int code);
}
