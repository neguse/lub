using Common;
using Il;
using Syntax;

namespace Layers;

// The doors of the compiler, and what they take and give where it is more than one of the four data:
//
//   Parser.Parse       a SourceFile, alone                       -> Parsed
//   binder.Bind        the Parsed of all files at once           -> Bound
//   Emitter.Emit       an Il.Function, alone                     -> Code.Routine
//   CWriter.Write      a Code.Module                             -> the text of one C file
//   Packer.Pack        a Code.Patch                              -> bytes for the VM
//   session.Update     the SourceFile that are new or changed    -> Answer
//   Formatter.Format   a Parsed without errors, alone            -> the text of the file with other white space
//   Parser.ParseUpTo   a Parsed and a place in it, alone         -> the FileSyntax that ends there
//   finder.Find        that, and the Parsed of all files         -> Candidates
//   draft.NamesAt      a place in a file, as the editor has it   -> Candidates
//
// Only Parse and Bind can refuse. The doors behind them have no way to say no, because nothing is left to refuse. Formatter and the last three stand
// beside the way from a program to what runs: nothing of a build goes through them.
//
// What an edit costs has to follow from what was edited, not from how much there is. So a few objects stay while a program is being edited; no other
// door keeps anything. A Binder has what it made of the files before, and what is as it was it hands on as the same objects (see Shapes.cs). A
// Session has a Binder, the Routine of each Function, and the Module that the VM has. A new Binder gives the same program for the same files, only
// with other numbers. A Finder has what the declarations say, and a Draft a Finder: they stand beside the Session of the same program, because they also
// see what is not saved yet.

// One file, read. The tree holds what could be read also when there are errors, so that an editor can go on helping.
record struct Parsed(FileInfo File, bool IsLibrary, string Text, FileSyntax Syntax, List<Error> Errors);

// The program, or why there is none: at least one Error, those of Parse among them, in the order of the files and places.
union Bound(Program, Refused);
record struct Refused(List<Error> Errors);

// The bytes that put the VM up to date, or why it goes on with what it has.
union Answer(List<byte>, Refused);

// The names that can stand at one place of a file that is being edited: from a Finder the nearest first, from a Draft the likely ones. Why: what is in the way where somebody could expect more, and "" elsewhere.
// OnlyNames: whether no number, text or truth can be written there, so that the names that fit are worth seeing before one is typed. Call: null where the place is in none.
record struct Candidates(List<Candidate> Names, string Why, bool OnlyNames, CallAt? Call);
record struct Candidate(
    string Name, // as it is written there: Speed, Kind.Bat, radius:
    CandidateKind Kind,
    string Parameters, // of a method, as they are written: (Vec3 at, float r = 1). Of a type with type parameters <T>. "" where there are none
    string Then, // what always stands behind the name there: the ( of a method, or its () if it takes nothing, the ` = ` of a field that is set, and the space behind `radius:`
    string Type, // of the value, or of what the method gives. "" for a type
    string Doc, // the text of its `///` lines
    Place? At, // the name where it is declared. null for what the language itself has
    bool Fits); // whether it is of the type that the place asks for

// The call whose ( ) the place is in, the innermost one, as far as it is written.
record struct CallAt(
    string Name, // of the method, and `new Cell` of a new value
    List<string> Parameters, // each as it is written: float r = 1
    int At, // which of them the argument is for in which the place is, from 0. -1 when there are not so many
    string Doc, // the text of its `///` lines
    int Others); // how many more methods of this name there are: for other kinds of numbers

enum CandidateKind
{
    Local, Field, Const, Part, EnumName, Method, Argument,
    Class, StaticClass, Value, Union, Enum, Interface, BuiltIn, TypeParameter, Namespace, Loop,
}
