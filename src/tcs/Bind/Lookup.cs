using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What a name in an expression means (docs/tcs/language.md, chapter 4): a local, a member of the own type, then a type.
static class Lookup
{
    public const string OnlyValues = "Enum has only Enum.GetValues<E>()";

    public static bool IsMemberOrLocal(BodyReader body, string name) => body.HasLocal(name) || OwnMember(body, name) != null;

    // Whether it is a method with so many T's of its own. C# reads such a name with < > behind it as the method, and not as a type.
    public static bool IsMethodWith(BodyReader body, string name, int count) => OwnMember(body, name) is MethodMember x && x.Methods.Any(method => method.OwnVariables == count);

    // What the name means in the type to which the body belongs.
    public static Member? OwnMember(BodyReader body, string name) => body.Where().IsHead ? null : body.Contents.MemberOf(body.Where().In, name);

    // That type itself, with its T's in their places.
    public static TypeId OwnType(BodyReader body) => body.Contents.HeadOf(body.Where().In) is { } head ? head.Self : TypeTable.Unknown;

    // Whether this body may use what is declared with this access in the type.
    public static bool CanSee(BodyReader body, Access access, TypeNumber type) => access switch
    {
        Access.Public => true,
        Access.Private => body.Where().In == type,
        Access.Internal => body.Where().Scope.IsLibrary,
    };

    // What the name means behind a value of the type, or behind the type itself. What a library has for itself is not there for a game, which can
    // not know its name.
    public static Member? MemberIn(BodyReader body, TypeId type, string name)
    {
        if (body.Table().Of(type) is not Declared declared || body.Contents.MemberOf(declared.Type, name) is not { } member) return null;
        if (CanSee(body, AccessOf(member), declared.Type)) return member;
        return !body.Where().Scope.IsLibrary && body.Contents.HeadOf(declared.Type) is { } head && head.IsLibrary ? null : member;
    }

    static Access AccessOf(Member member) => member switch
    {
        FieldMember x => x.Access,
        StaticMember x => x.Access,
        ConstMember x => x.Access,
        MethodMember x => x.Methods[0].Access,
        PartMember or EnumNameMember => Access.Public,
    };

    // What the name means as a type here.
    public static TypeByName TypeNamed(BodyReader body, string name) => body.Contents.TypeNamed(body.Where().Scope, name);

    // ---- What stands in front of a point

    // The whole, with the point, begins at `start`. When that is in front of the name, the name stands in ( ), where C# takes no type.
    public static Owner ReadOwner(BodyReader body, int start, ExpressionSyntax syntax)
    {
        if (syntax.Form is CharacterSyntax) return body.Fail(syntax.At, "a character has no type by itself; write (int) in front, and ( ) around both");
        if (syntax.Form is not NameSyntax name) return Expressions.Read(body, syntax);
        var isBare = syntax.At.Start == start;
        if (name.TypeArguments.Count == 0 && body.TypeOfLocal(name.Name) is { } type)
            return isBare && IsNamed(body, type, name.Name) ? new EitherOwner(type, syntax) : Expressions.ReadHanded(body, syntax);
        if (!isBare) return Expressions.Read(body, syntax);
        if (name.TypeArguments.Count == 0 && TypeReader.PlainNamed(name.Name) is { } plain) return new TypeOwner(plain);
        if (name.Name == Known.Enum && name.TypeArguments.Count == 0 && OwnMember(body, name.Name) == null)
        {
            body.UseElsewhere(name.Name);
            return new EnumOwner();
        }
        if (name.TypeArguments.Count == 0 && OwnMember(body, name.Name) is { } member)
        {
            if (member is MethodMember) return body.Fail(syntax.At, WhyMethod(body, name.Name));
            var isStatic = member is StaticMember or ConstMember;
            if (TypeOfMember(member) is not { } known || !IsNamed(body, known, name.Name)) return Expressions.Read(body, syntax);
            body.UseElsewhere(name.Name);
            return isStatic || body.HasThis() ? new EitherOwner(known, syntax) : new TypeOwner(known);
        }
        if (name.TypeArguments.Count > 0 && IsMethodWith(body, name.Name, name.TypeArguments.Count)) return body.Fail(syntax.At, WhyMethod(body, name.Name));
        body.UseElsewhere(name.Name);
        if (name.TypeArguments.Count == 0 && TypeNamed(body, name.Name) is NoType && !IsVariable(body, name.Name))
            return body.Fail(syntax.At, NoName(name.Name));
        var read = body.Reader.Read(new TypeSyntax(syntax.At, new NamedType(name.Name, name.TypeArguments)), TypeUse.Qualifier);
        return read == TypeTable.Unknown ? Operands.Fail(syntax.At) : new TypeOwner(read);
    }

    // Whether a name with so many types in < > behind it can mean a type there, as ReadOwner decides it.
    public static bool CanMeanType(BodyReader body, string name, int count)
    {
        if (IsVariable(body, name)) return false;
        if (count > 0) return !IsMethodWith(body, name, count);
        if (body.TypeOfLocal(name) is { } type) return IsNamed(body, type, name);
        return OwnMember(body, name) is not { } member || TypeOfMember(member) is { } known && IsNamed(body, known, name);
    }

    public static bool IsVariable(BodyReader body, string name) => body.Where().Variables.Any(variable => body.Show(variable) == name);

    // `Kind Kind`: the name is that of the type which it means at this place. A name alone never means a type with arguments.
    static bool IsNamed(BodyReader body, TypeId type, string name) =>
        body.Table().Of(type) is Declared x && x.Arguments.Count == 0 && TypeNamed(body, name) is TypeNumber found && found == x.Type;

    static TypeId? TypeOfMember(Member member) => member switch
    {
        FieldMember x => x.Type,
        PartMember x => x.Type,
        StaticMember x => x.Type,
        ConstMember x => x.Type,
        EnumNameMember or MethodMember => null,
    };

    // ---- A name alone

    public static Operand ReadName(BodyReader body, Place at, NameSyntax syntax)
    {
        var name = syntax.Name;
        if (body.Contents.Caret is { } caret && caret.Reach(new Name(at, name), at))
        {
            Offers.OfValue(body, caret);
            return Operands.Fail(at);
        }
        if (name == "") return Operands.Fail(at);
        if (syntax.TypeArguments.Count > 0) return ReadCallTypes(body, at, syntax.TypeArguments, TypeUse.Local);
        if (body.FindLocal(name, at) is { } local) return Operands.Of(at, body.Locals[local].Type, body.Load(local));
        if (OwnMember(body, name) is not { } member)
        {
            if (TypeReader.PlainNamed(name) == null && !IsVariable(body, name) && TypeNamed(body, name) is NoType)
                return body.Fail(at, body.Where().IsHead && body.Contents.MemberOf(body.Where().In, name) is { } own ? WhyNotInHead(body, name, own) : NoName(name));
            body.UseElsewhere(name);
            return body.Fail(at, $"{name} is a type, not a value");
        }
        body.UseElsewhere(name);
        switch (member)
        {
            case MethodMember x: return body.Fail(at, $"{name} is a method; it is called with ( ), and a lambda hands it over: {HandedOver(name, x.Methods[0].Parameters.Count)}");
            case StaticMember x: return ReadStatic(body, at, name, body.Where().In, x);
            case ConstMember x: return ReadConst(body, at, name, x);
            case EnumNameMember: return Operands.Fail(at);
            case FieldMember or PartMember:
                if (body.LoadThis(at) is not { } self) return body.Fail(at, $"{name} belongs to an object, and there is no `this` here");
                return ReadMember(body, at, new Typed(OwnType(body), self, null), new Name(at, name));
        }
        throw new Exception("a member that nobody reads");
    }

    // The types of a call that has not been written further than the caret.
    static Operand ReadCallTypes(BodyReader body, Place at, List<TypeSyntax> types, TypeUse use)
    {
        if (body.Contents.Caret == null) throw new Exception("a value with type arguments that nobody reads");
        foreach (var type in types) _ = body.Reader.Read(type, use);
        return Operands.Fail(at);
    }

    // To Parse `List<B` is a comparison as long as it goes no further. Where no value stands in front of the <, it is the first type of a List.
    public static bool IsFirstType(BodyReader body, BinarySyntax syntax, Operand left) =>
        body.Contents.Caret is { } caret && left.Form is Failed && syntax.Operator == BinaryOperator.Less && syntax.Right.Form is NameSyntax
        && syntax.Right.At.Start == caret.At && syntax.Left.At.End + 1 == caret.At;

    public static Operand ReadFirstType(BodyReader body, Place at, BinarySyntax syntax)
    {
        var isOfEnum = syntax.Left.Form is MemberSyntax of && of.Name.Text == "GetValues" && of.Of.Form is NameSyntax name && name.Name == Known.Enum;
        return ReadCallTypes(body, at, [new TypeSyntax(syntax.Right.At, new NamedType("x", []))], isOfEnum ? TypeUse.OfEnum : TypeUse.Local);
    }

    static string HandedOver(string name, int count)
    {
        if (count == 1) return $"x => {name}(x)";
        List<string> names = [];
        for (var i = 1; i <= count; i++) names.Add($"x{i}");
        return $"({names.Join(", ")}) => {name}({names.Join(", ")})";
    }

    // Between the ( ) of a record struct, behind a =.
    static string WhyNotInHead(BodyReader body, string name, Member member) => member switch
    {
        ConstMember => $"write {body.Show(OwnType(body))}.{name} between the ( )",
        PartMember => $"{name} is a part, and the value behind a = reads none; write a literal, a const, or a calculation with them",
        FieldMember or StaticMember or MethodMember or EnumNameMember => Constants.OnlyKnown,
    };

    static Operand ReadConst(BodyReader body, Place at, string name, ConstMember member)
    {
        if (body.Contents.ValueOf(member.Value) is not Constant value || member.Type == TypeTable.Unknown) return Operands.Fail(at);
        if (body.Purpose == Purpose.Initial) body.To.Consts.Add($"{name}={Constants.Show(value)}");
        return Operands.Known(at, member.Type, value);
    }

    static Operand ReadStatic(BodyReader body, Place at, string name, TypeNumber type, StaticMember member)
    {
        if (body.Purpose == Purpose.Initial && WhyNotInitial(body, name, type, member) is { } why) return body.Fail(at, why);
        return Operands.Of(at, member.Type, new LoadStatic(member.Static.Number, member.Type));
    }

    // An initial value does not depend on when it is read, so it reads only what never changes and has its value already.
    public static string? WhyNotInitial(BodyReader body, string name, TypeNumber type, StaticMember member)
    {
        if (!member.IsReadonly) return $"{name} changes while the program runs; an initial value reads only const and static readonly";
        if (member.Type != TypeTable.Unknown && !body.Contents.IsOnlyValues(member.Type)) return $"{name} holds an object that can change; an initial value reads only what is made of values";
        if (body.Initial is not { } own || type != body.Where().In) return null;
        if (member.Static == own) return $"{name} needs its own value";
        return body.Contents.IsAbove(type, member.Static, own) ? null : $"{name} stands further down and has no value yet; put it above";
    }

    // ---- What stands behind a point

    public static Operand ReadOf(BodyReader body, Place at, MemberSyntax syntax)
    {
        var name = syntax.Name;
        var owner = ReadOwner(body, at.Start, syntax.Of);
        if (body.Contents.Caret is { } caret && caret.Reach(name, at))
        {
            Offers.Behind(body, caret, owner, syntax.Of.At);
            return Operands.Fail(at);
        }
        if (syntax.TypeArguments.Count > 0) return ReadCallTypes(body, at, syntax.TypeArguments, TypeUse.Local);
        if (name.Text == "" || owner is Operand failed && failed.Form is Failed) return Operands.Fail(at);
        switch (owner)
        {
            case Operand value: return Conversions.Settle(body, value) is { } typed ? ReadMember(body, at, typed, name) : Operands.Fail(at);
            case TypeOwner x: return ReadStaticMember(body, at, x.Type, name);
            case EnumOwner: return body.Fail(name.At, OnlyValues);
            case EitherOwner x:
                // The member decides: one of the type itself, or one of the value.
                var isOfType = MemberIn(body, x.Type, name.Text) is { } member && member is StaticMember or ConstMember or EnumNameMember;
                if (isOfType) return ReadStaticMember(body, at, x.Type, name);
                return Expressions.Read(body, x.Value).Form is Typed held ? ReadMember(body, at, held, name) : Operands.Fail(at);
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
                ? Operands.Of(at, tuple.Types[found], new LoadPart(owner.Code, found, tuple.Types[found]))
                : body.Fail(name.At, tuple.Names[0] == "" ? "the parts of this tuple have no names; write var (a, b) = ..." : $"{body.Show(owner.Type)} has no part {name.Text}");
        if (name.Text == "Count" && contents.ContainerOf(owner.Type) != ContainerKind.None) return ReadCount(body, at, owner, name);
        if (table.Of(owner.Type) is not Declared declared)
            return body.Fail(name.At, $"{body.A(owner.Type)} has no {name.Text}{Habits.Instead(name.Text)}");
        if (MemberIn(body, owner.Type, name.Text) is not { } member) return body.Fail(name.At, $"{body.Show(owner.Type)} has no {name.Text}{Habits.Instead(name.Text)}");
        switch (member)
        {
            case MethodMember: return body.Fail(name.At, $"{name.Text} is a method; it is called with ( )");
            case StaticMember or ConstMember or EnumNameMember: return body.Fail(name.At, $"{name.Text} belongs to the type; write {Words.Name(declared.Type)}.{name.Text}");
            case PartMember x:
                var part = table.Fill(x.Type, declared.Arguments);
                return Operands.Of(at, part, new LoadPart(owner.Code, x.Part, part));
            case FieldMember x:
                if (body.Purpose == Purpose.Initial) return body.Fail(name.At, "an initial value does not look into an object");
                if (!CanSee(body, x.Access, declared.Type)) return body.Fail(name.At, WhyHidden(name.Text, declared.Type));
                var type = table.Fill(x.Type, declared.Arguments);
                return Operands.Of(at, type, new LoadField(owner.Code, x.Field, type));
        }
        throw new Exception("a member that nobody reads");
    }

    // A method hides the type of its name, as in C#.
    static string WhyMethod(BodyReader body, string name) => TypeNamed(body, name) is TypeNumber
        ? $"{name} is a method here, which hides the type {name}; give the method another name"
        : $"{name} is a method; it is called with ( )";

    static string NoName(string name) => $"there is no {name} here{Habits.Instead(name)}";

    public static string WhyMaybe(BodyReader body, TypeId inside) => $"this may be null; take the {body.Show(inside)} out with `is {{ }} x` or ??";

    public static string WhyHidden(string name, TypeNumber type) => $"only {Words.Name(type)} itself sees {name}; write public in front of it there";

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
        if (body.Table().Of(type) is not Declared declared || MemberIn(body, type, name.Text) is not { } member) return body.Fail(name.At, $"{body.Show(type)} has no {name.Text}{Habits.Instead(name.Text)}");
        switch (member)
        {
            case EnumNameMember x: return Operands.Known(at, type, new EnumConstant(x.Number, type));
            case StaticMember x:
                return CanSee(body, x.Access, declared.Type) ? ReadStatic(body, at, name.Text, declared.Type, x) : body.Fail(name.At, WhyHidden(name.Text, declared.Type));
            case ConstMember x:
                return CanSee(body, x.Access, declared.Type) ? ReadConst(body, at, name.Text, x) : body.Fail(name.At, WhyHidden(name.Text, declared.Type));
            case MethodMember: return body.Fail(name.At, $"{name.Text} is a method; it is called with ( )");
            case FieldMember or PartMember: return body.Fail(name.At, NotOfType(body, type, name.Text));
        }
        throw new Exception("a member that nobody reads");
    }

    public static string NotOfType(BodyReader body, TypeId type, string name) => $"{name} belongs to a value of the type {body.Show(type)}, not to the type";

    // The whole numbers have the first two.
    public static readonly List<string> LimitNames = ["MaxValue", "MinValue", "PositiveInfinity", "NegativeInfinity", "NaN"];

    public static Constant? LimitOf(NumberKind kind, string name) => kind switch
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

// What stands in front of a point: a value, a type, or a member or local that has the name of its type and can be read as either. That one is
// read only when it is meant: reading it is using it.
union Owner(Operand, TypeOwner, EitherOwner, EnumOwner);
record struct TypeOwner(TypeId Type);
record struct EitherOwner(TypeId Type, ExpressionSyntax Value);
record struct EnumOwner(); // Enum, in front of GetValues
