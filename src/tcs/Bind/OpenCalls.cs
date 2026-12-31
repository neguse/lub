using Common;
using Layers;
using Shapes;
using Syntax;

namespace Bind;

// What a call takes whose ( ) is still open at the caret, for the editor to show beside it.
static class OpenCalls
{
    // `types` stands for the T's of the method, as far as the arguments tell them.
    public static void OfMethod(BodyReader body, Caret caret, Callee callee, Method method, List<TypeId> types, List<Given> arguments)
    {
        if (caret.TypeOf(method.In) is not { } home || home.Methods.FirstOrNull(one => one.Method == method) is not { } declared) return;
        // What it is called on is written in front of it.
        var first = callee.IsExtension ? 1 : 0;
        var known = (callee.IsExtension && callee.Receiver is { } receiver ? Inference.Extended(body, method, receiver.Type, []) : null) ?? [.. callee.OfType, .. method.Variables.Skip(callee.OfType.Count)];
        for (var i = 0; i < types.Count; i++)
            if (types[i] != TypeTable.Unknown) known[i] = types[i];
        var signature = declared.Syntax.Signature;
        var texts = Offers.TextsOf(caret, signature.Parameters.Skip(first), method.Parameters.Skip(first).Select(parameter => body.Table().Fill(parameter.Type, known)));
        Enter(caret, arguments, callee.Name, method.Parameters.Skip(first).Select(parameter => parameter.Name), texts, first, signature.Doc, callee.Methods.Count - 1);
    }

    public static void OfNew(BodyReader body, Caret caret, TypeId type, List<Given> arguments)
    {
        if (body.Table().Of(type) is not Declared declared || caret.TypeOf(declared.Type) is not { } known || body.Contents.PartsOf(type) is not { } types
            || caret.Declared.Names.DeclarationOf(known.Sources[0]) is not ValueDeclaration syntax) return;
        Enter(caret, arguments, $"new {body.Table().Short(type)}", syntax.Parts.Select(part => part.Name.Text), Offers.TextsOf(caret, syntax.Parts, types), 0, syntax.Heading.Doc, 0);
    }

    // What a Func takes has no names.
    public static void OfFunc(BodyReader body, Caret caret, string name, Callable func, List<Given> arguments)
    {
        Enter(caret, arguments, name, func.Parameters.Select(type => ""), func.Parameters.Select(type => body.Table().Short(type)), 0, "", 0);
    }

    public static void OfNumberTest(BodyReader body, Caret caret, string name, TypeId type, List<Given> arguments)
    {
        Enter(caret, arguments, name, ["x"], [$"{body.Table().Short(type)} x"], 0, "", 0);
    }

    static void Enter(Caret caret, List<Given> arguments, string name, List<string> names, List<string> parameters, int first, string doc, int others)
    {
        if (arguments.Count == 0) return;
        var last = arguments[arguments.Count - 1];
        var number = last.Name is { } written ? names.IndexOrNull(one => one == written.Text) ?? -1 : arguments.Count - 1 - first;
        caret.EnterCall(last.At, new CallAt(name, parameters, number < parameters.Count ? number : -1, doc, others));
    }
}
