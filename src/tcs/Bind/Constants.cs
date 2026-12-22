using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// The values that are known before the program runs: the consts, and what stands behind the `=` of a parameter or a part. A const is read when
// the first one asks for it.
static class Constants
{
    public static void ReadAll(Declarations declarations)
    {
        for (var i = 0; i < declarations.Consts.Count; i++) _ = Read(declarations, new ConstNumber(i));
        foreach (var method in declarations.Methods)
            foreach (var parameter in method.Parameters)
                if (parameter.Default is { } value) ReadDefault(declarations, value, parameter.Type, new Site(method.File, IsLibrary(declarations, method.In), method.In, method.Variables));
        for (var i = 0; i < declarations.Members.Count; i++)
            if (declarations.Members[i].Content is ValueContent content)
                foreach (var part in content.Parts)
                    if (part.Default is { } value) ReadDefault(declarations, value, part.Type, SiteOf(declarations, new TypeNumber(i)));
    }

    static bool IsLibrary(Declarations declarations, TypeNumber type) => declarations.Names.Types[type.Number].IsLibrary;

    static Site SiteOf(Declarations declarations, TypeNumber type) =>
        new Site(declarations.Names.Types[type.Number].Sources[0].File, IsLibrary(declarations, type), type, declarations.Members[type.Number].Variables);

    // null when it has none; that is said where it is declared.
    public static Constant? Read(Declarations declarations, ConstNumber number)
    {
        var field = declarations.Consts[number.Number];
        switch (field.Value)
        {
            case Constant there: return there;
            case NotRead: break;
            case BeingRead:
                declarations.ConstErrors.Add(new Error(field.Name.At, $"{field.Name.Text} needs its own value"));
                field.Value = new NoConstant();
                return null;
            case NullConstant or NoConstant: return null;
        }
        field.Value = new BeingRead();
        var value = Evaluate(declarations, field.Initial, field.Type, new Site(field.File, IsLibrary(declarations, field.In), field.In, []));
        // It has been marked as wrong when it asked for itself.
        if (field.Value is BeingRead) field.Value = value is Constant found ? found : new NoConstant();
        if (field.Value is NoConstant && value is NullConstant) declarations.ConstErrors.Add(new Error(field.Initial.At, "a const is never null"));
        if (field.Value is Constant known) return known;
        return null;
    }

    static void ReadDefault(Declarations declarations, DefaultValue value, TypeId type, Site site)
    {
        value.Value = type == TypeTable.Unknown ? new NoConstant() : Evaluate(declarations, value.Syntax, type, site);
        // C# has no constant that is a case of a union.
        if (value.Value is not Constant || !IsUnion(declarations, type)) return;
        declarations.ConstErrors.Add(new Error(value.Syntax.At, $"only null stands for a union that is left out; write {Words.A(declarations.Table.Show(declarations.Table.InMaybe(type) ?? type))}? with null"));
        value.Value = new NoConstant();
    }

    static bool IsUnion(Declarations declarations, TypeId type) =>
        declarations.Table.Of(declarations.Table.InMaybe(type) ?? type) is Declared x && declarations.Names.Types[x.Type.Number].Declaration is UnionDeclaration;

    static ConstState Evaluate(Declarations declarations, ExpressionSyntax syntax, TypeId type, Site site)
    {
        var body = BodyReader.Start(declarations, site, syntax.At, Purpose.Constant, type);
        var operand = Expressions.Read(body, syntax);
        var state = operand.Form is NullOperand && body.Table().InMaybe(type) != null ? new NullConstant() : StateOf(Of(body, operand, body.Table().InMaybe(type) ?? type));
        foreach (var error in body.To.Errors) declarations.ConstErrors.Add(error);
        return state;
    }

    static ConstState StateOf(Constant? value) => value is { } known ? known : new NoConstant();

    // The value of the operand as this type, or an error.
    public static Constant? Of(BodyReader body, Operand operand, TypeId type)
    {
        if (operand.Form is Failed || type == TypeTable.Unknown) return null;
        if (operand.Form is Typed typed && typed.Constant is { } value)
        {
            if (!Conversions.Can(body, operand, type))
            {
                _ = Conversions.To(body, operand, type);
                return null;
            }
            if (body.Contents.CasesOf(type) != null)
            {
                body.Wrong(operand.At, $"what stands for {Words.A(body.Table().Show(type))} that is left out can only be null");
                return null;
            }
            return Numbers.KindOf(type) is { } kind ? Numbers.Change(value, kind) : value;
        }
        if (operand.Form is CharacterOperand character)
        {
            if (Numbers.KindOf(type) is { } wide && wide != NumberKind.Byte) return Numbers.Change(character.Number, wide);
            _ = Conversions.To(body, operand, type);
            return null;
        }
        if (operand.Form is NullOperand)
        {
            _ = Conversions.To(body, operand, type);
            return null;
        }
        body.Wrong(operand.At, "this has to be known before the program runs: a literal, a const, or a calculation with them");
        return null;
    }

    // What stands for a parameter or a part that is left out.
    public static Expression Default(DefaultValue value, TypeTable table, TypeId type) => value.Value switch
    {
        Constant known => table.InMaybe(type) is { } inside ? new NewCase(1, Numbers.Literal(known, inside), type) : Numbers.Literal(known, type),
        NullConstant => new NewCase(0, Writer.Nothing, type),
        NotRead or BeingRead or NoConstant => Writer.Broken,
    };
}
