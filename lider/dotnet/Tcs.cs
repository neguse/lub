// The .NET half of lider/src/Tcs.ref.cs. The compiler is only in lub, so on .NET a text stays as it is, and no names are known.
static partial class Tcs
{
    public static partial string Format(string text, bool isLibrary) => text;
    public static partial CodeNames NamesAt(string project, List<EditedFile> edited, string path, int line, int column) => new([], "", false, null);
}
