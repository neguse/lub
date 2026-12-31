/// What lider asks of the compiler in lub. The C is in src/tcs_extension.c, which lub links in with lider.
static partial class Tcs
{
    /// The text of a C# file with its white space as `tcs format` has it. A text with a mistake in its grammar comes back as it is.
    /// isLibrary: it is a .ref.cs.
    public static partial string Format(string text, bool isLibrary);

    /// Which names can stand in the file `path` of a game where one begins, or could begin. The game that runs knows nothing of it.
    /// project: the .csproj of the game. All other paths begin in its directory.
    /// edited: the files that are not saved, with the text that they have in the editor.
    /// line, column: they count from 1, and a column is a character.
    public static partial CodeNames NamesAt(string project, List<EditedFile> edited, string path, int line, int column);
}

record struct EditedFile(string Path, string Text);

/// The names that can stand at a place, the likely ones first. Why: what is in the way where somebody could expect some, and "" elsewhere.
/// OnlyNames: whether no number, text or truth can be written there.
/// Call: the innermost call whose ( ) the place is in. null when it is in none.
record struct CodeNames(List<CodeName> Names, string Why, bool OnlyNames, CodeCall? Call);

/// Name: of the method, or `new Vec3` of a new value.
/// Parameters: each as it is declared, like float r = 1.
/// At: which of them is written at the place, from 0. -1 when none is left.
/// Doc: the text of its `///` lines.
/// Others: how many more methods of this name there are.
record struct CodeCall(string Name, List<string> Parameters, int At, string Doc, int Others);

/// Name: as it is written there, like Speed, Kind.Bat or radius:.
/// Kind: a word for it, like field, method or record struct.
/// Parameters: of a method, as they are declared, with the ( ). Of a type with type parameters those, with the < >.
/// Then: what always stands behind the name there: the ( of a method, or its () if it takes nothing, and the ` = ` of a field that is set.
/// Type: of the value, or of what the method gives. "" for a type.
/// Doc: the text of its `///` lines.
/// Fits: whether it is of the type that the place asks for.
/// Path, Line, Column: where it is declared. "", 0 and 0 for what the language itself has.
record struct CodeName(string Name, string Kind, string Parameters, string Then, string Type, string Doc, bool Fits, string Path, int Line, int Column);
