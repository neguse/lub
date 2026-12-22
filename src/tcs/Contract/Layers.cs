using Common;
using Il;
using Syntax;

namespace Layers;

// What the doors of the compiler take and give, where it is more than one of the four data. The doors are
//
//   Parser.Parse    a SourceFile, alone                  -> Parsed
//   Binder.Bind     the Parsed of all files at once      -> Bound
//   Emitter.Emit    Il.Program                           -> Code.Module
//   CWriter.Write   Code.Module                          -> the text of one C file
//   Packer.Pack     Code.Module                          -> bytes for the VM
//   Planner.Plan    the Module that runs and the new one -> Reload.Plan
//
// Only Parse and Bind can refuse. The doors behind them have no way to say no, because nothing is left to refuse. Nothing is kept from one
// call to the next.

// One file, read. The tree holds what could be read also when there are errors, so that an editor can go on helping.
record struct Parsed(FileInfo File, bool IsLibrary, FileSyntax Syntax, List<Error> Errors);

// The program, or why there is none: at least one Error, those of Parse among them, in the order of the files and places.
union Bound(Program, Refused);
record struct Refused(List<Error> Errors);
