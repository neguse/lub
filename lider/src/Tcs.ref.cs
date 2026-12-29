/// What lider asks of the compiler in lub. The C is in src/tcs_extension.c, which lub links in with lider.
static partial class Tcs
{
    /// The text of a C# file with its white space as `tcs format` has it. A text with a mistake in its grammar comes back as it is.
    /// isLibrary: it is a .ref.cs.
    public static partial string Format(string text, bool isLibrary);
}
