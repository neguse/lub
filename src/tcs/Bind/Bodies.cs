using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// The third step: each piece of source that says what the program does, read alone. It sees the rest of the program through the facts only.
class Bodies
{
    public required DeclarationReader Declared;
    public required bool IsTold; // see BodyReader.Start

    // Reads every piece that says something new or has got an answer that is another one now.
    public void Update()
    {
        var pieces = Declared.Backlog.Pieces;
        Declared.Backlog.Pieces = [];
        foreach (var piece in pieces)
            if (piece.IsThere && (piece.Reading is not { } before || before.IsStale)) Read(piece);
    }

    public void Read(Piece piece)
    {
        switch (piece.Of)
        {
            case DeclaredMethod x:
                if (x.Method is { } method) ReadMethod(piece, x, method);
                break;
            case DeclaredField x:
                if (x.Syntax.Initial is { } initial && x.Static is { } number) ReadInitial(piece, x, initial, number);
                break;
            case DeclaredType x:
                if (x.Head is { } head) ReadMaker(piece, x, head);
                break;
        }
    }

    BodyReader Start(Piece piece, Name name, TypeNumber type, List<TypeId> variables, Purpose purpose, TypeId result)
    {
        Declared.Backlog.Drop(piece.Reading);
        var reading = Declared.Backlog.Begin(piece, name.At.Start);
        piece.Reading = reading;
        if (variables.Count > 0) Declared.HasOtherGrowth = true;
        var contents = new Contents { Table = Declared.Table, Facts = Declared.Facts, For = reading };
        var body = BodyReader.Start(contents, new Site(Declared.Names.Files[name.At.File].Scope, type, variables), name.At, purpose, result, IsTold);
        body.To.Functions.Add(new Template([], [], 0, result, []));
        return body;
    }

    void End(Piece piece, BodyReader body)
    {
        piece.Written = body.To;
        body.To.IsWrong = body.Contents.For.Errors != null;
        foreach (var entry in piece.Entries) Declared.Backlog.Entries.Add(entry);
        Declared.Backlog.End(body.Contents.For);
    }

    void ReadMethod(Piece piece, DeclaredMethod declared, Method method)
    {
        var name = declared.Syntax.Signature.Name;
        var body = Start(piece, name, method.In, method.Variables, Purpose.Run, method.Result);
        DeclareParameters(body, method.Kind, declared.Syntax.Signature, method.Parameters.Select(parameter => parameter.Type));
        // What the declaration has said about them is not said again.
        body.Contents.For.Errors = null;
        var count = body.Locals.Count;
        var code = ReadBody(body, declared.Syntax.Body, method.Result);
        if (body.Here.IsReached() && method.Result != Types.None && method.Result != TypeTable.Unknown && declared.Syntax.Body is BlockSyntax)
            body.Wrong(name.At, $"not every way through {name.Text} ends with return");
        if (body.Here.IsReached() && method.Result == Types.None) code.Add(Writer.End(name.At));
        body.Finish(0, code, method.Result, count);
        End(piece, body);
    }

    // They are the first locals, and `this` stands in front of them.
    public static void DeclareParameters(BodyReader body, MethodKind kind, Signature signature, List<TypeId> types)
    {
        if (kind == MethodKind.Instance) body.This = body.Declare(new Name(signature.Name.At, "this"), Lookup.OwnType(body), new LocalRule(HasValue.Always, true));
        for (var i = 0; i < types.Count; i++) _ = body.Declare(signature.Parameters[i].Name, types[i], new LocalRule(HasValue.Always, false));
    }

    public static List<Statement> ReadBody(BodyReader body, Body syntax, TypeId result)
    {
        switch (syntax)
        {
            case BlockSyntax x: return Statements.ReadBlock(body, x.Statements);
            case ArrowBody x: return ReadArrow(body, x.Value, result);
            case NoBody: return [];
        }
        throw new Exception("a form of body that nobody reads");
    }

    static List<Statement> ReadArrow(BodyReader body, Outcome outcome, TypeId result)
    {
        switch (outcome)
        {
            case ThrowSyntax stop: return Statements.ReadThrow(body, stop.At, stop);
            case ExpressionSyntax value:
                if (result == Types.None)
                {
                    if (value.Form is InvocationSyntax) return Statements.ReadCall(body, value.At, value, "write the method with { } and _ = in front of the call");
                    body.Wrong(value.At, "a method that gives nothing has a call behind its =>, without ( ) around it");
                    return [];
                }
                return [Writer.Make(value.At, new Return(Expressions.ReadAs(body, value, result)))];
        }
        throw new Exception("neither a value nor a throw");
    }

    void ReadInitial(Piece piece, DeclaredField field, ExpressionSyntax initial, StaticNumber number)
    {
        var body = Start(piece, field.Syntax.Name, field.In, [], Purpose.Initial, field.Type);
        body.Initial = number;
        var code = Expressions.ReadAs(body, initial, field.Type);
        body.Finish(0, [Writer.Make(initial.At, new Return(code))], field.Type, 0);
        End(piece, body);
    }

    // The function that puts the initial values into a new object.
    void ReadMaker(Piece piece, DeclaredType type, TypeHead head)
    {
        var name = Names.HeadingOf(Declared.Names.DeclarationOf(type.Sources[0])).Name;
        var body = Start(piece, name, type.Number, head.Variables, Purpose.Initial, Types.None);
        // Not body.This: an initial value does not see the object.
        var self = body.Declare(new Name(name.At, "this"), Lookup.OwnType(body), new LocalRule(HasValue.Always, true));
        List<Statement> code = [];
        foreach (var field in type.Fields)
            if (field.Syntax.Kind == FieldKind.Instance && field.Syntax.Initial is { } initial)
                code.Add(Writer.Make(initial.At, new StoreField(body.Load(self), field.Number, Expressions.ReadAs(body, initial, field.Type))));
        code.Add(Writer.End(name.At));
        body.Finish(0, code, Types.None, 1);
        End(piece, body);
    }
}
