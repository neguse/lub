// The C of these is in files.c.
static partial class Files
{
    // Gives the file from the path to
    public static partial void Move(string from, string to);
    // Writes a .csproj with a mistake to path once lub says that it compiles the whole project again
    public static partial void BreakMeanwhile(string path);
}
