using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Where a type is written. Tuples and functions can not stand everywhere.
enum TypeUse { Field, Case, Parameter, Result, Local, Argument, Qualifier }

// A type with arguments, where it is written or comes out. Whether the arguments fit, only the whole table of declarations can say.
record struct Mention(TypeId Type, Place At);

// Types as they are written, turned into numbers.
class TypeReader
{
    public required Names Names;
    public required TypeTable Table;
    public required Site Site;
    public required List<Error> Errors;
    public List<Mention> Mentions = [];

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
        Errors.Add(new Error(at, text));
        return TypeTable.Unknown;
    }

    TypeId ReadNamed(Place at, NamedType named, TypeUse use)
    {
        if (PlainNamed(named.Name) is { } plain) return plain;
        if (named.Name == "void") return Wrong(at, "void stands only in front of a method");
        if (named.Name == Known.Func) return ReadFunc(at, named.Arguments, use);
        if (named.Name == Known.Exception) return Wrong(at, "Exception stands only in `throw new Exception(text)`");
        if (named.Name == Known.Enum) return Wrong(at, "Enum stands only in `Enum.GetValues<E>()`");
        if (Site.Variables.FirstOrNull(variable => IsNamed(variable, named.Name)) is { } variable)
            return named.Arguments.Count == 0 ? variable : Wrong(at, $"{named.Name} takes no types");
        var found = NameTable.Find(Names, Site.File, named.Name);
        switch (found)
        {
            case TypeNumber type: return ReadDeclared(at, type, named, use);
            case NoType: return Wrong(at, $"there is no type {named.Name}");
            case UnclearType unclear: return Wrong(at, unclear.Why);
        }
        throw new Exception("a type that is neither there nor missing");
    }

    bool IsNamed(TypeId variable, string name) => Table.Of(variable) is Variable x && x.Name == name;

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
        var declared = Names.Types[type.Number];
        if (use != TypeUse.Qualifier && declared.Declaration is ClassDeclaration x && x.IsStatic)
            return Wrong(at, $"{named.Name} is a static class; there are no values of it");
        var wanted = declared.Heading.Parameters.Count;
        if (named.Arguments.Count != wanted) return Wrong(at, $"{named.Name} takes {Counted(wanted, "type")}, not {named.Arguments.Count}");
        // Only a List may hold tuples, and only where a tuple may stand itself.
        var inside = type == Names.Library.List && AllowsTuple(use) ? use : TypeUse.Argument;
        var made = Table.MakeDeclared(type, named.Arguments.Select(argument => Read(argument, inside)));
        if (wanted > 0 && made != TypeTable.Unknown) Mentions.Add(new Mention(made, at));
        return made;
    }

    public static string Counted(int count, string what) => count == 0 ? $"no {what}" : count == 1 ? $"1 {what}" : $"{count} {what}s";

    TypeId ReadFunc(Place at, List<TypeSyntax> arguments, TypeUse use)
    {
        if (use != TypeUse.Parameter) return Wrong(at, "a Func stands only as the type of a parameter; keep data instead, or an object with an interface");
        if (arguments.Count == 0) return Wrong(at, "a Func names at least the type of its result");
        if (arguments.Count > 5) return Wrong(at, "a Func takes at most 4 values");
        var types = arguments.Select(argument => Read(argument, TypeUse.Argument));
        return Table.MakeCallable(types.Take(types.Count - 1), types[types.Count - 1]);
    }

    TypeId ReadMaybe(Place at, MaybeType maybe, TypeUse use)
    {
        var of = Read(maybe.Of, use);
        switch (Table.Of(of))
        {
            case Variable x:
                if (x.Constraint == Constraint.None) return Wrong(at, $"{x.Name} can stand for a T? itself, so there is no {x.Name}?");
                break;
            case Maybe: return Wrong(at, $"{Table.Show(of)} may be null already");
            case Callable:
                if (!Site.IsLibrary) return Wrong(at, "a Func is always there; leave the ? out");
                break;
            default: break;
        }
        return Table.MakeMaybe(of);
    }

    static bool AllowsTuple(TypeUse use) => use == TypeUse.Result || use == TypeUse.Local;

    TypeId ReadTuple(Place at, TupleType tuple, TypeUse use)
    {
        if (!AllowsTuple(use)) return Wrong(at, "a tuple stands only as a result or a local; declare a record struct");
        List<string> names = [];
        foreach (var element in tuple.Elements)
        {
            if (Reserved.IsTuplePart(element.Name.Text)) return Wrong(element.Name.At, $"{element.Name.Text} is a name that C# gives by itself; take another one");
            if (names.Contains(element.Name.Text)) return Wrong(element.Name.At, $"there are two parts {element.Name.Text}");
            names.Add(element.Name.Text);
        }
        return Table.MakeTuple(tuple.Elements.Select(element => Read(element.Type, TypeUse.Argument)), names);
    }
}
