using Common;
using Syntax;

namespace Bind;

// All bodies, read. Each was read alone, so their order means nothing.
class Pieces
{
    public required List<Written?> Methods; // by MethodNumber; null for one without a body
    public required List<Written?> Makers; // by TypeNumber; null for what has no objects
    public required List<Written> Initials; // by StaticNumber

    public static Pieces Read(Declarations declarations)
    {
        var pieces = new Pieces { Methods = [], Makers = [], Initials = [] };
        for (var i = 0; i < declarations.Methods.Count; i++)
            pieces.Methods.Add(declarations.Methods[i].Body is NoBody ? null : Bodies.ReadMethod(declarations, new MethodNumber(i)));
        for (var i = 0; i < declarations.Members.Count; i++)
            pieces.Makers.Add(declarations.Members[i].Content is ClassContent content && !content.IsStatic ? Bodies.ReadMaker(declarations, new TypeNumber(i)) : null);
        for (var i = 0; i < declarations.Statics.Count; i++) pieces.Initials.Add(Bodies.ReadInitial(declarations, new StaticNumber(i)));
        return pieces;
    }

    public List<Written> All()
    {
        List<Written> all = [];
        foreach (var one in Methods)
            if (one is { } written) all.Add(written);
        foreach (var one in Makers)
            if (one is { } written) all.Add(written);
        return [.. all, .. Initials];
    }
}
