using Common;
using Il;
using Syntax;

namespace Layers;

// The doors of the compiler, and what they take and give where it is more than one of the four data:
//
//   Parser.Parse      a SourceFile, alone                       -> Parsed
//   binder.Bind       the Parsed of all files at once           -> Bound
//   Emitter.Emit      an Il.Function, alone                     -> Code.Routine
//   CWriter.Write     a Code.Module                             -> the text of one C file
//   Packer.Pack       a Code.Patch                              -> bytes for the VM
//   session.Update    the SourceFile that are new or changed    -> Answer
//   Formatter.Format  a Parsed without errors, alone            -> the text of the file with other white space
//
// Only Parse and Bind can refuse. The doors behind them have no way to say no, because nothing is left to refuse. Formatter stands beside the way
// from a program to what runs: nothing of a build goes through it.
//
// What an edit costs has to follow from what was edited, not from how much there is. So two objects stay while a program is being edited; no other
// door keeps anything. A Binder has what it made of the files before, and what is as it was it hands on as the same objects (see Shapes.cs). A
// Session has a Binder, the Routine of each Function, and the Module that the VM has. A new Binder gives the same program for the same files, only
// with other numbers.

// One file, read. The tree holds what could be read also when there are errors, so that an editor can go on helping.
record struct Parsed(FileInfo File, bool IsLibrary, string Text, FileSyntax Syntax, List<Error> Errors);

// The program, or why there is none: at least one Error, those of Parse among them, in the order of the files and places.
union Bound(Program, Refused);
record struct Refused(List<Error> Errors);

// The bytes that put the VM up to date, or why it goes on with what it has.
union Answer(List<byte>, Refused);
