using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Where a type is written. Tuples and functions can not stand everywhere. Const and OfEnum are only asked for by Finder: the others say later what is wrong there.
enum TypeUse { Field, Const, Case, Parameter, Operand, Result, Local, Argument, OfEnum, Qualifier, New, Interface }

// Types as they are written, turned into numbers.
class TypeReader
{
    public required Contents Contents;
    public required Site Site;

    public TypeId Read(TypeSyntax syntax, TypeUse use)
    {
        switch (syntax.Form)
        {
            case NamedType named: return ReadNamed(syntax.At, named, use);
            case MaybeType maybe: return ReadMaybe(syntax.At, maybe, use);
            case TupleType tuple: return ReadTuple(syntax.At, tuple, use);
        }
        throw new Exception("a form of type that nobody reads");
    }

    TypeId Wrong(Place at, string text)
    {
        Contents.For.Wrong(at, text);
        return TypeTable.Unknown;
    }

    TypeId ReadNamed(Place at, NamedType named, TypeUse use)
    {
        if (Contents.Caret is { } caret && caret.Reach(new Name(at, named.Name), at))
        {
            Offers.OfType(Contents, caret, Site, use);
            return TypeTable.Unknown;
        }
        if (PlainNamed(named.Name) is { } plain) return plain;
        if (named.Name == Known.Func) return ReadFunc(at, named.Arguments, use);
        if (named.Name == Known.Exception) return Wrong(at, "Exception stands only in `throw new Exception(text)`");
        if (named.Name == Known.Enum) return Wrong(at, "Enum stands only in `Enum.GetValues<E>()`");
        if (Site.Variables.FirstOrNull(variable => IsNamed(variable, named.Name)) is { } variable)
            return named.Arguments.Count == 0 ? variable : Wrong(at, $"{named.Name} takes no types");
        var found = Contents.TypeNamed(Site.Scope, named.Name);
        switch (found)
        {
            case TypeNumber type: return ReadDeclared(at, type, named, use);
            case NoType: return Wrong(at, $"there is no type {named.Name}{Habits.Instead(named.Name)}");
            case UnclearType unclear: return Wrong(at, unclear.Why);
        }
        throw new Exception("a type that is neither there nor missing");
    }

    bool IsNamed(TypeId variable, string name) => Contents.Table.Of(variable) is Variable x && x.Name == name;

    public static readonly List<string> PlainNames = ["bool", "byte", "int", "long", "float", "double", "string"];

    public static TypeId? PlainNamed(string name) => name switch
    {
        "bool" => Types.Bool,
        "byte" => Types.Byte,
        "int" => Types.Int,
        "long" => Types.Long,
        "float" => Types.Float,
        "double" => Types.Double,
        "string" => Types.String,
        _ => null,
    };

    TypeId ReadDeclared(Place at, TypeNumber type, NamedType named, TypeUse use)
    {
        var table = Contents.Table;
        if (Contents.HeadOf(type) is not { } head) return Wrong(at, $"there is no type {named.Name}");
        if (use != TypeUse.Qualifier && head.IsStatic) return Wrong(at, $"{named.Name} is a static class; there are no values of it");
        var wanted = head.Variables.Count;
        if (named.Arguments.Count != wanted)
        {
            // The caret can stand in one of them, and in front of the others.
            if (Contents.Caret != null)
                foreach (var argument in named.Arguments) _ = Read(argument, TypeUse.Argument);
            return Wrong(at, $"{named.Name} takes {Words.Counted(wanted, "type")}, not {named.Arguments.Count}");
        }
        // Only a List may hold tuples, and only where a tuple may stand itself.
        var inside = type == table.Library.List && AllowsTuple(use) ? use : TypeUse.Argument;
        var made = table.MakeDeclared(type, named.Arguments.Select(argument => Read(argument, inside)));
        // One with a T in it is asked for when the T has a type.
        if (wanted > 0 && made != TypeTable.Unknown && !table.IsOpen(made)) Contents.For.Mentions = Few.With(Contents.For.Mentions, new Mention(made, at));
        return made;
    }

    TypeId ReadFunc(Place at, List<TypeSyntax> arguments, TypeUse use)
    {
        if (use != TypeUse.Parameter) return Wrong(at, "a Func stands only as the type of a parameter of a method; keep data instead, or an object with an interface");
        if (arguments.Count == 0) return Wrong(at, "a Func names at least the type of its result");
        if (arguments.Count > 5) return Wrong(at, "a Func takes at most 4 values");
        var types = arguments.Select(argument => Read(argument, TypeUse.Argument));
        return Contents.Table.MakeCallable(types.Take(types.Count - 1), types[types.Count - 1]);
    }

    TypeId ReadMaybe(Place at, MaybeType maybe, TypeUse use)
    {
        var of = Read(maybe.Of, use);
        return Contents.Table.Of(of) is Variable x && x.Constraint == Constraint.None
            ? Wrong(at, $"{x.Name} can stand for a T? itself, so there is no {x.Name}?")
            : Contents.Table.MakeMaybe(of);
    }

    static bool AllowsTuple(TypeUse use) => use == TypeUse.Result || use == TypeUse.Local;

    TypeId ReadTuple(Place at, TupleType tuple, TypeUse use)
    {
        // The caret can stand in one of them before it is known what the tuple is for, and before the parts have their names.
        if (Contents.Caret != null)
            foreach (var element in tuple.Elements) _ = Read(element.Type, TypeUse.Argument);
        if (!AllowsTuple(use)) return Wrong(at, "a tuple stands only as a result, as a local and in the < > of a call; declare a record struct");
        List<string> names = [];
        foreach (var element in tuple.Elements)
        {
            if (Reserved.IsTuplePart(element.Name.Text)) return Wrong(element.Name.At, $"{element.Name.Text} is a name that C# gives by itself; take another one");
            if (names.Contains(element.Name.Text)) return Wrong(element.Name.At, $"there are two parts {element.Name.Text}");
            names.Add(element.Name.Text);
        }
        return Contents.Table.MakeTuple(tuple.Elements.Select(element => Read(element.Type, TypeUse.Argument)), names);
    }
}
