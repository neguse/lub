using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What a name in an expression means (docs/tcs/language.md, chapter 4): a local, a member of the own type, then a type.
static class Lookup
{
    public static bool IsMemberOrLocal(BodyReader body, string name) => body.HasLocal(name) || OwnMembers(body).ByName.ContainsKey(name);

    public static TypeMembers OwnMembers(BodyReader body) => MembersIn(body, body.Where().In);
    public static TypeMembers MembersIn(BodyReader body, TypeNumber type) => body.Declarations.Members[type.Number];

    // Whether this body may use what is declared with this access in the type.
    public static bool CanSee(BodyReader body, Access access, TypeNumber type) => access switch
    {
        Access.Public => true,
        Access.Private => body.Where().In == type,
        Access.Internal => body.Where().IsLibrary,
    };

    static string NameOf(BodyReader body, TypeNumber type) => body.Declarations.Names.Types[type.Number].Name;

    // ---- What stands in front of a point

    public static Owner ReadOwner(BodyReader body, ExpressionSyntax syntax)
    {
        if (syntax.Form is not NameSyntax name) return Expressions.Read(body, syntax);
        if (name.TypeArguments.Count == 0 && body.HasLocal(name.Name))
        {
            var local = Expressions.Read(body, syntax);
            return IsNamedLikeItsType(body, local, name.Name) ? new EitherOwner(TypeOf(local), local) : local;
        }
        if (name.TypeArguments.Count == 0 && TypeReader.PlainNamed(name.Name) is { } plain) return new TypeOwner(plain);
        if (name.Name == Known.Enum && name.TypeArguments.Count == 0 && !OwnMembers(body).ByName.ContainsKey(name.Name)) return new EnumOwner();
        if (name.TypeArguments.Count == 0 && OwnMembers(body).ByName.GetOrNull(name.Name) is { } member)
        {
            if (member is MethodMember) return body.Fail(syntax.At, $"{name.Name} is a method; it is called with ( )");
            var type = TypeOfMember(body, member);
            var isStatic = member is StaticMember or ConstMember;
            if (type is { } known && IsNamed(body, known, name.Name))
                return isStatic || body.HasThis() ? new EitherOwner(known, Expressions.Read(body, syntax)) : new TypeOwner(known);
            return Expressions.Read(body, syntax);
        }
        body.UseElsewhere(name.Name);
        if (name.TypeArguments.Count == 0 && NameTable.Find(body.Declarations.Names, body.Where().File, name.Name) is NoType && !IsVariable(body, name.Name))
            return body.Fail(syntax.At, $"there is no {name.Name} here");
        var read = body.Reader.Read(new TypeSyntax(syntax.At, new NamedType(name.Name, name.TypeArguments)), TypeUse.Qualifier);
        return read == TypeTable.Unknown ? Operands.Fail(syntax.At) : new TypeOwner(read);
    }

    public static bool IsVariable(BodyReader body, string name) => body.Where().Variables.Any(variable => body.Show(variable) == name);

    static TypeId TypeOf(Operand operand) => operand.Form is Typed typed ? typed.Type : TypeTable.Unknown;

    static bool IsNamedLikeItsType(BodyReader body, Operand operand, string name) => operand.Form is Typed typed && IsNamed(body, typed.Type, name);

    // `Kind Kind`: the name is that of the type which it means at this place.
    static bool IsNamed(BodyReader body, TypeId type, string name) =>
        body.Table().Of(type) is Declared x && NameTable.Find(body.Declarations.Names, body.Where().File, name) is TypeNumber found && found == x.Type;

    static TypeId? TypeOfMember(BodyReader body, Member member) => member switch
    {
        FieldMember x => OwnMembers(body).Content is ClassContent content ? content.Fields[x.Field].Type : null,
        PartMember x => OwnMembers(body).Content is ValueContent content ? content.Parts[x.Part].Type : null,
        StaticMember x => body.Declarations.Statics[x.Static.Number].Type,
        ConstMember x => body.Declarations.Consts[x.Const.Number].Type,
        EnumNameMember or MethodMember => null,
    };

    // ---- A name alone

    public static Operand ReadName(BodyReader body, Place at, NameSyntax syntax)
    {
        var name = syntax.Name;
        if (name == "") return Operands.Fail(at);
        if (syntax.TypeArguments.Count > 0) return body.Fail(at, $"{name}<...> is a type or a method, not a value");
        if (body.FindLocal(name, at) is { } local) return ReadLocal(body, at, local);
        if (OwnMembers(body).ByName.GetOrNull(name) is not { } member)
        {
            if (TypeReader.PlainNamed(name) == null && !IsVariable(body, name) && NameTable.Find(body.Declarations.Names, body.Where().File, name) is NoType)
                return body.Fail(at, $"there is no {name} here");
            body.UseElsewhere(name);
            return body.Fail(at, $"{name} is a type, not a value");
        }
        body.UseElsewhere(name);
        switch (member)
        {
            case MethodMember: return body.Fail(at, $"{name} is a method; it is called with ( ), and a lambda hands it over: x => {name}(x)");
            case StaticMember x: return ReadStatic(body, at, x.Static);
            case ConstMember x: return ReadConst(body, at, x.Const);
            case EnumNameMember: return Operands.Fail(at);
            case FieldMember or PartMember:
                if (body.LoadThis(at) is not { } self) return body.Fail(at, $"{name} belongs to an object, and there is no `this` here");
                return ReadMember(body, at, new Typed(OwnMembers(body).Self, self, null), new Name(at, name));
        }
        throw new Exception("a member that nobody reads");
    }

    static Operand ReadLocal(BodyReader body, Place at, int local)
    {
        var type = body.Locals[local].Type;
        // Any other place would keep the function, or ask it something.
        return Operands.Of(at, type, body.Load(local));
    }

    static Operand ReadConst(BodyReader body, Place at, ConstNumber number)
    {
        var type = body.Declarations.Consts[number.Number].Type;
        return Constants.Read(body.Declarations, number) is { } value && type != TypeTable.Unknown ? Operands.Known(at, type, value) : Operands.Fail(at);
    }

    static Operand ReadStatic(BodyReader body, Place at, StaticNumber number)
    {
        var field = body.Declarations.Statics[number.Number];
        if (body.Purpose == Purpose.Initial && WhyNotInitial(body, number, field) is { } why) return body.Fail(at, why);
        return Operands.Of(at, field.Type, new LoadStatic(number.Number, field.Type));
    }

    // An initial value does not depend on when it is read, so it reads only what never changes and has its value already.
    static string? WhyNotInitial(BodyReader body, StaticNumber number, StaticField field)
    {
        if (!field.IsReadonly) return $"{field.Name.Text} changes while the program runs; an initial value reads only const and static readonly";
        if (field.Type != TypeTable.Unknown && !body.Contents.IsOnlyValues(field.Type)) return $"{field.Name.Text} holds an object that can change; an initial value reads only what is made of values";
        if (body.Initial is { } own && field.In == body.Where().In && number.Number >= own.Number)
            return number == own ? $"{field.Name.Text} needs its own value" : $"{field.Name.Text} stands further down and has no value yet; put it above";
        return null;
    }

    // ---- What stands behind a point

    public static Operand ReadOf(BodyReader body, Place at, MemberSyntax syntax)
    {
        var name = syntax.Name;
        var owner = ReadOwner(body, syntax.Of);
        if (name.Text == "" || owner is Operand failed && failed.Form is Failed) return Operands.Fail(at);
        if (syntax.TypeArguments.Count > 0) return body.Fail(name.At, $"{name.Text}<...> is a method; it is called with ( )");
        switch (owner)
        {
            case Operand value: return Conversions.Settle(body, value) is { } typed ? ReadMember(body, at, typed, name) : Operands.Fail(at);
            case TypeOwner x: return ReadStaticMember(body, at, x.Type, name);
            case EnumOwner: return body.Fail(name.At, "Enum has only Enum.GetValues<E>()");
            case EitherOwner x:
                // The member decides: one of the type itself, or one of the value.
                var isOfType = body.Contents.MembersOf(x.Type) is { } members && members.ByName.GetOrNull(name.Text) is { } member && member is StaticMember or ConstMember or EnumNameMember;
                if (isOfType) return ReadStaticMember(body, at, x.Type, name);
                return x.Value.Form is Typed held ? ReadMember(body, at, held, name) : Operands.Fail(at);
        }
        throw new Exception("an owner that nobody reads");
    }

    // A field of an object or a part of a value.
    public static Operand ReadMember(BodyReader body, Place at, Typed owner, Name name)
    {
        var table = body.Table();
        var contents = body.Contents;
        if (owner.Type == TypeTable.Unknown) return Operands.Fail(at);
        if (table.InMaybe(owner.Type) is { } inside) return body.Fail(name.At, WhyMaybe(body, inside));
        if (table.Of(owner.Type) is Tuple tuple)
            return tuple.Names.IndexOrNull(part => part == name.Text) is { } found
                ? Operands.Of(at, tuple.Types[found], Conversions.Part(owner.Code, found, tuple.Types[found]))
                : body.Fail(name.At, tuple.Names[0] == "" ? "the parts of this tuple have no names; write var (a, b) = ..." : $"{body.Show(owner.Type)} has no part {name.Text}");
        if (name.Text == "Count" && contents.ContainerOf(owner.Type) != ContainerKind.None) return ReadCount(body, at, owner, name);
        if (contents.MembersOf(owner.Type) is not { } members || table.Of(owner.Type) is not Declared declared)
            return body.Fail(name.At, $"{body.A(owner.Type)} has no {name.Text}{HintFor(owner.Type, name.Text)}");
        if (members.ByName.GetOrNull(name.Text) is not { } member) return body.Fail(name.At, $"{body.Show(owner.Type)} has no {name.Text}");
        switch (member)
        {
            case MethodMember: return body.Fail(name.At, $"{name.Text} is a method; it is called with ( )");
            case StaticMember or ConstMember or EnumNameMember: return body.Fail(name.At, $"{name.Text} belongs to the type; write {NameOf(body, declared.Type)}.{name.Text}");
            case PartMember x:
                if (members.Content is not ValueContent value) return Operands.Fail(at);
                var part = table.Fill(value.Parts[x.Part].Type, declared.Arguments);
                return Operands.Of(at, part, Conversions.Part(owner.Code, x.Part, part));
            case FieldMember x:
                if (members.Content is not ClassContent content) return Operands.Fail(at);
                if (body.Purpose == Purpose.Initial) return body.Fail(name.At, "an initial value does not look into an object");
                var field = content.Fields[x.Field];
                if (!CanSee(body, field.Access, declared.Type)) return body.Fail(name.At, WhyHidden(body, name.Text, declared.Type));
                var type = table.Fill(field.Type, declared.Arguments);
                return Operands.Of(at, type, new LoadField(owner.Code, x.Field, type));
        }
        throw new Exception("a member that nobody reads");
    }

    static string HintFor(TypeId type, string name) => type == Types.String && (name == "Length" || name == "Count") ? "; s.Chars().Count counts the characters" : "";

    public static string WhyMaybe(BodyReader body, TypeId inside) => $"this may be null; take the {body.Show(inside)} out with `is {{ }} x` or ??";

    public static string WhyHidden(BodyReader body, string name, TypeNumber type) => $"only {NameOf(body, type)} itself sees {name}; write public in front of it there";

    static Operand ReadCount(BodyReader body, Place at, Typed owner, Name name)
    {
        if (body.Purpose != Purpose.Run) return body.Fail(name.At, "an initial value does not look into an object");
        if (body.Table().InList(owner.Type) != null) return Operands.Of(at, Types.Int, new LoadCount(owner.Code));
        return body.Contents.ContainerOf(owner.Type) == ContainerKind.Grid
            ? body.Fail(name.At, "a Grid has Width() and Height()")
            : Operands.Of(at, Types.Int, Calls.OnObject(body, at, owner.Code, owner.Type, "Size", []));
    }

    // Kind.Bat, Limits.Max, int.MaxValue
    public static Operand ReadStaticMember(BodyReader body, Place at, TypeId type, Name name)
    {
        if (Numbers.KindOf(type) is { } kind)
            return LimitOf(kind, name.Text) is { } limit ? Operands.Known(at, type, limit) : body.Fail(name.At, $"{body.Show(type)} has no {name.Text}");
        if (body.Table().Of(type) is not Declared declared || body.Contents.MembersOf(type) is not { } members) return body.Fail(name.At, $"{body.Show(type)} has no {name.Text}");
        if (members.ByName.GetOrNull(name.Text) is not { } member) return body.Fail(name.At, $"{body.Show(type)} has no {name.Text}");
        switch (member)
        {
            case EnumNameMember x: return Operands.Known(at, type, new EnumConstant(x.Number, type));
            case StaticMember x:
                return CanSee(body, body.Declarations.Statics[x.Static.Number].Access, declared.Type) ? ReadStatic(body, at, x.Static) : body.Fail(name.At, WhyHidden(body, name.Text, declared.Type));
            case ConstMember x:
                return CanSee(body, body.Declarations.Consts[x.Const.Number].Access, declared.Type) ? ReadConst(body, at, x.Const) : body.Fail(name.At, WhyHidden(body, name.Text, declared.Type));
            case MethodMember: return body.Fail(name.At, $"{name.Text} is a method; it is called with ( )");
            case FieldMember or PartMember: return body.Fail(name.At, $"{name.Text} belongs to a value of the type {body.Show(type)}, not to the type");
        }
        throw new Exception("a member that nobody reads");
    }

    static Constant? LimitOf(NumberKind kind, string name) => kind switch
    {
        NumberKind.Byte => name switch { "MaxValue" => Whole(255), "MinValue" => Whole(0), _ => null },
        NumberKind.Int => name switch { "MaxValue" => Whole(int.MaxValue), "MinValue" => Whole(int.MinValue), _ => null },
        NumberKind.Long => name == "MaxValue" ? long.MaxValue : name == "MinValue" ? long.MinValue : null,
        NumberKind.Float => SingleLimit(name) is { } single ? single : null,
        NumberKind.Double => DoubleLimit(name) is { } real ? real : null,
    };

    static Constant? Whole(int number) => number;

    static float? SingleLimit(string name) => name switch
    {
        "MaxValue" => float.MaxValue,
        "MinValue" => float.MinValue,
        "PositiveInfinity" => float.PositiveInfinity,
        "NegativeInfinity" => float.NegativeInfinity,
        "NaN" => float.NaN,
        _ => null,
    };

    static double? DoubleLimit(string name) => name switch
    {
        "MaxValue" => double.MaxValue,
        "MinValue" => double.MinValue,
        "PositiveInfinity" => double.PositiveInfinity,
        "NegativeInfinity" => double.NegativeInfinity,
        "NaN" => double.NaN,
        _ => null,
    };
}

// What stands in front of a point: a value, a type, or a member that has the name of its type and can be read as either.
union Owner(Operand, TypeOwner, EitherOwner, EnumOwner);
record struct TypeOwner(TypeId Type);
record struct EitherOwner(TypeId Type, Operand Value);
record struct EnumOwner(); // Enum, in front of GetValues
