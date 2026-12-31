using Layers;
using Live;
using Machine;

namespace Cli;

// tcs names <path> <line> <column> [--gone <path>]... <file>...
//
// Which names can stand in the file <path> where one begins. The program is given like the one of `vm`, but the files say what stands in the editor.
static class NamesAt
{
    static Draft draft = new Draft { };

    public static int Run(List<string> arguments)
    {
        if (arguments.Count < 3 || arguments[1].ToIntOrNull() is not { } line || arguments[2].ToIntOrNull() is not { } column)
        {
            Host.Error("usage: tcs names <path> <line> <column> [--gone <path>]... <file>...");
            return 2;
        }
        if (Sources.ChangesOrNull(arguments.Skip(3)) is not { } changes) return 2;
        draft.Files.Take(changes.Files, changes.Gone);
        var path = arguments[0];
        // An editor also has files that are none of the program.
        if (draft.Files.Find(path) is not { } file) return 0;
        if (Spots.ByteAt(file, new Spot(line, column)) is not { } at)
        {
            Host.Error($"{path}({line},{column}): error: the file has no such place");
            return 2;
        }
        var answer = draft.NamesAt(file.Syntax.File, at);
        Host.Place(answer.OnlyNames);
        if (answer.Call is { } call) Host.Call(call.Name, call.Parameters, call.At, call.Doc, call.Others);
        foreach (var name in answer.Names) Tell(name);
        if (answer.Why == "") return 0;
        Host.Mistake(path, line, column, answer.Why);
        return 1;
    }

    static void Tell(Candidate name)
    {
        var kind = WordFor(name.Kind);
        if (name.At is { } at)
        {
            var file = draft.Files.All[at.File];
            var spot = Spots.Of(file, at.Start);
            Host.Name(name.Name, kind, name.Parameters, name.Then, name.Type, name.Doc, name.Fits, file.File.Path, spot.Line, spot.Column);
        }
        else Host.Name(name.Name, kind, name.Parameters, name.Then, name.Type, name.Doc, name.Fits, "", 0, 0);
    }

    public static string WordFor(CandidateKind kind) => kind switch
    {
        CandidateKind.Local => "local",
        CandidateKind.Field => "field",
        CandidateKind.Const => "const",
        CandidateKind.Part => "part",
        CandidateKind.EnumName => "enum name",
        CandidateKind.Method => "method",
        CandidateKind.Argument => "argument",
        CandidateKind.Class => "class",
        CandidateKind.StaticClass => "static class",
        CandidateKind.Value => "record struct",
        CandidateKind.Union => "union",
        CandidateKind.Enum => "enum",
        CandidateKind.Interface => "interface",
        CandidateKind.BuiltIn => "built in",
        CandidateKind.TypeParameter => "type parameter",
        CandidateKind.Namespace => "namespace",
        CandidateKind.Loop => "loop",
    };
}
