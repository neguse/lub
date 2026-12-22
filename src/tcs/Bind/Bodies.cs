using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Each piece of source that says what the program does, read once. The T's in it stay as they are.
static class Bodies
{
    public static Written ReadMethod(Declarations declarations, MethodNumber number)
    {
        var method = declarations.Methods[number.Number];
        var site = new Site(method.File, IsLibrary(declarations, method.In), method.In, method.Variables);
        var body = BodyReader.Start(declarations, site, method.Name.At, Purpose.Run, method.Result);
        body.To.Functions.Add(new Template([], [], 0, method.Result, []));
        if (method.Kind == MethodKind.Instance) body.This = body.Declare(new Name(method.Name.At, "this"), declarations.Members[method.In.Number].Self, new LocalRule(false, true));
        // What the declaration has said about them is not said again.
        var before = body.To.Errors.Count;
        foreach (var parameter in method.Parameters) _ = body.Declare(parameter.Name, parameter.Type, new LocalRule(false, false));
        while (body.To.Errors.Count > before) body.To.Errors.RemoveAt(body.To.Errors.Count - 1);
        var parameters = body.Locals.Count;
        var code = ReadBody(body, method);
        if (body.Set != null && method.Result != Types.None && method.Result != TypeTable.Unknown && method.Body is BlockSyntax)
            body.Wrong(method.Name.At, $"not every way through {method.Name.Text} ends with return");
        if (body.Set != null && method.Result == Types.None) code.Add(Writer.End(method.Name.At));
        body.Finish(0, code, method.Result, parameters);
        return body.To;
    }

    static bool IsLibrary(Declarations declarations, TypeNumber type) => declarations.Names.Types[type.Number].IsLibrary;

    static List<Statement> ReadBody(BodyReader body, Method method)
    {
        switch (method.Body)
        {
            case BlockSyntax x: return Statements.ReadBlock(body, x.Statements);
            case ArrowBody x: return ReadArrow(body, method, x.Value);
            case NoBody: return [];
        }
        throw new Exception("a form of body that nobody reads");
    }

    static List<Statement> ReadArrow(BodyReader body, Method method, Outcome outcome)
    {
        switch (outcome)
        {
            case ThrowSyntax stop: return Statements.ReadThrow(body, stop.At, stop);
            case ExpressionSyntax value:
                if (method.Result == Types.None)
                {
                    if (value.Form is InvocationSyntax) return Statements.ReadCall(body, value.At, value, "write the method with { } and _ = in front of the call");
                    body.Wrong(value.At, "a method that gives nothing has a call behind its =>");
                    return [];
                }
                return [Writer.Make(value.At, new Return(Expressions.ReadAs(body, value, method.Result)))];
        }
        throw new Exception("neither a value nor a throw");
    }

    public static Written ReadInitial(Declarations declarations, StaticNumber number)
    {
        var field = declarations.Statics[number.Number];
        var body = BodyReader.Start(declarations, new Site(field.File, IsLibrary(declarations, field.In), field.In, []), field.Name.At, Purpose.Initial, field.Type);
        body.Initial = number;
        body.To.Functions.Add(new Template([], [], 0, field.Type, []));
        var code = Expressions.ReadAs(body, field.Initial, field.Type);
        body.Finish(0, [Writer.Make(field.Initial.At, new Return(code))], field.Type, 0);
        return body.To;
    }

    // The function that puts the initial values into a new object.
    public static Written ReadMaker(Declarations declarations, TypeNumber type)
    {
        var members = declarations.Members[type.Number];
        var declared = declarations.Names.Types[type.Number];
        var body = BodyReader.Start(declarations, new Site(declared.Sources[0].File, declared.IsLibrary, type, members.Variables), declared.Heading.Name.At, Purpose.Initial, Types.None);
        body.To.Functions.Add(new Template([], [], 0, Types.None, []));
        // Not body.This: an initial value does not see the object.
        var self = body.Declare(new Name(declared.Heading.Name.At, "this"), members.Self, new LocalRule(false, true));
        List<Statement> code = [];
        if (members.Content is ClassContent content)
            for (var i = 0; i < content.Fields.Count; i++)
                if (content.Fields[i].Initial is { } initial)
                    code.Add(Writer.Make(initial.At, new StoreField(body.Load(self), i, Expressions.ReadAs(body, initial, content.Fields[i].Type))));
        code.Add(Writer.End(declared.Heading.Name.At));
        body.Finish(0, code, Types.None, 1);
        return body.To;
    }
}
