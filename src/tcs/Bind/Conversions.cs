using Common;
using Il;
using Shapes;

namespace Bind;

// All conversions that happen by themselves (docs/tcs/language.md, chapter 10), and nothing else is one.
static class Conversions
{
    // ---- Between types

    public static bool CanChange(Contents contents, TypeId from, TypeId to)
    {
        var table = contents.Table;
        // What is wrong with an unknown one is said elsewhere, and nothing about what it becomes.
        if (from == to || from == TypeTable.Unknown || to == TypeTable.Unknown) return true;
        if (Numbers.KindOf(from) is { } narrow && Numbers.KindOf(to) is { } wide) return narrow < wide;
        if (table.InMaybe(to) is { } inside) return CanChange(contents, from, inside);
        if (table.Of(to) is Tuple wanted) return table.Of(from) is Tuple given && !AreTooLong(table, from, to) && CanChangeAll(contents, given.Types, wanted.Types);
        if (contents.CasesOf(to) is { } cases) return cases.Contains(from);
        return contents.IsInterface(to) && contents.InterfacesOf(from) is { } interfaces && interfaces.Contains(to);
    }

    // Going through them part by part would have no end.
    static bool AreTooLong(TypeTable table, TypeId one, TypeId other) => table.IsTooLong(one) || table.IsTooLong(other);

    static bool CanChangeAll(Contents contents, List<TypeId> from, List<TypeId> to)
    {
        if (from.Count != to.Count) return false;
        for (var i = 0; i < from.Count; i++)
            if (!CanChange(contents, from[i], to[i])) return false;
        return true;
    }

    // The value as another type. Ask CanChange first.
    public static Expression Change(BodyReader body, Place at, Expression code, TypeId from, TypeId to)
    {
        var contents = body.Contents;
        if (from == to || from == TypeTable.Unknown || to == TypeTable.Unknown) return code;
        if (Numbers.KindOf(from) is { } narrow && Numbers.KindOf(to) is { } wide) return new Convert(narrow, wide, code);
        if (contents.Table.InMaybe(to) is { } inside) return new NewCase(1, Change(body, at, code, from, inside), to);
        if (contents.Table.Of(to) is Tuple wanted && contents.Table.Of(from) is Tuple given) return ChangeTuple(body, at, code, given.Types, wanted.Types, to);
        if (contents.CasesOf(to) is { } cases)
            for (var i = 0; i < cases.Count; i++)
                if (cases[i] == from) return new NewCase(i, code, to);
        return new AsInterface(code, to);
    }

    static Expression ChangeTuple(BodyReader body, Place at, Expression code, List<TypeId> from, List<TypeId> to, TypeId type)
    {
        List<Statement> first = [];
        var held = code is NewValue ? code : body.Hold(first, at, code);
        List<Expression> parts = [];
        for (var i = 0; i < from.Count; i++) parts.Add(Change(body, at, Part(held, i, from[i]), from[i], to[i]));
        return Writer.After(first, new NewValue(parts, type));
    }

    // A part of a value that can be read again and again, or that is only being put together and gives each part once, in their order.
    public static Expression Part(Expression value, int part, TypeId type) => value is NewValue made ? made.Parts[part] : new LoadPart(value, part, type);

    // ---- From an expression, which knows more than its type does

    public static bool Can(BodyReader body, Operand operand, TypeId to)
    {
        if (to == TypeTable.Unknown) return true;
        var table = body.Table();
        switch (operand.Form)
        {
            case Failed: return true;
            case NoResult: return false;
            case NullOperand: return table.InMaybe(to) != null;
            case Typed typed: return IsSmall(typed, table.InMaybe(to) ?? to) || CanChange(body.Contents, typed.Type, to);
            case CharacterOperand: return Numbers.KindOf(table.InMaybe(to) ?? to) is { } kind && kind != NumberKind.Byte;
            case TupleOperand tuple: return table.Of(table.InMaybe(to) ?? to) is Tuple wanted && CanAll(body, tuple.Elements, wanted.Types);
            case ListOperand list: return CanList(body, list, table.InMaybe(to) ?? to);
            case ChoiceOperand choice: return CanBranch(body, choice.Then, to) && CanBranch(body, choice.Else, to);
            case SwitchOperand choice: return choice.IsSmall && CanChange(body.Contents, Types.Int, to) || choice.Branches.All(branch => CanBranch(body, branch, to));
        }
        throw new Exception("a form of operand that nobody converts");
    }

    // A constant of the kind int that fits becomes a byte.
    static bool IsSmall(Typed typed, TypeId to) =>
        to == Types.Byte && typed.Type == Types.Int && typed.Constant is { } value && Numbers.Fits(value, NumberKind.Byte);

    public static bool CanBranch(BodyReader body, Branch branch, TypeId to) => branch switch
    {
        Operand operand => Can(body, operand, to),
        StopBranch => true,
    };

    static bool CanAll(BodyReader body, List<Operand> operands, List<TypeId> to)
    {
        if (operands.Count != to.Count) return false;
        for (var i = 0; i < operands.Count; i++)
            if (!Can(body, operands[i], to[i])) return false;
        return true;
    }

    static bool CanList(BodyReader body, ListOperand list, TypeId to)
    {
        if (Listing.ItemOf(body.Contents, to) is not { } item) return body.Contents.ContainerOf(to) == ContainerKind.Queue && list.Parts.Count == 0;
        return list.Parts.All(part => part.IsSpread
            ? part.Value.Form is Typed typed && body.Table().InList(typed.Type) is { } from && CanChange(body.Contents, from, item)
            : Can(body, part.Value, item));
    }

    // The value as this type, or an error that says what is in the way.
    public static Expression To(BodyReader body, Operand operand, TypeId to)
    {
        if (to == TypeTable.Unknown) return Writer.Broken;
        body.NotePlace(operand.At, to);
        var table = body.Table();
        if (operand.Form is CharacterOperand or TupleOperand or ListOperand && table.InMaybe(to) is { } inside) return new NewCase(1, To(body, operand, inside), to);
        switch (operand.Form)
        {
            case Failed: return Writer.Broken;
            case NoResult none: return Wrong(body, operand.At, $"{none.Name} gives nothing");
            case NullOperand: return table.InMaybe(to) != null ? new NewCase(0, Writer.Nothing, to) : Wrong(body, operand.At, $"null is no {table.Show(to)}; only a type with a ? has it");
            case Typed typed: return ToFromTyped(body, operand, typed, to);
            case CharacterOperand character:
                return Can(body, operand, to) && Numbers.KindOf(to) is { } kind
                    ? Numbers.Literal(Numbers.Change(character.Number, kind), to)
                    : Wrong(body, operand.At, to == Types.Byte && !Numbers.Fits(character.Number, NumberKind.Byte)
                        ? "this character has a number that does not fit into a byte"
                        : $"a character is a whole number here, no {table.Show(to)}{(to == Types.Byte ? "; write (byte) in front" : "")}");
            case TupleOperand tuple: return ToTuple(body, operand.At, tuple, to);
            case ListOperand list: return Listing.Make(body, operand.At, list, to);
            case ChoiceOperand choice: return Choices.Finish(body, operand.At, choice, to);
            case SwitchOperand choice:
                return choice.IsSmall && to != Types.Int && (table.InMaybe(to) ?? to) != Types.Byte
                    ? ToFromTyped(body, operand, new Typed(Types.Int, Choices.FinishSwitch(body, operand.At, choice, Types.Int), null), to)
                    : Choices.FinishSwitch(body, operand.At, choice, to);
        }
        throw new Exception("a form of operand that nobody converts");
    }

    static Expression Wrong(BodyReader body, Place at, string text)
    {
        body.Wrong(at, text);
        return Writer.Broken;
    }

    static Expression ToFromTyped(BodyReader body, Operand operand, Typed typed, TypeId to)
    {
        var at = operand.At;
        var inside = body.Table().InMaybe(to) ?? to;
        // A constant is converted here and now, so that the program has the right literal at once.
        if (typed.Constant is { } value && Numbers.KindOf(typed.Type) is { } from && Numbers.KindOf(inside) is { } kind && (from <= kind || IsSmall(typed, inside)))
        {
            var literal = Numbers.Literal(Numbers.Change(value, kind), inside);
            return inside == to ? literal : new NewCase(1, literal, to);
        }
        if (CanChange(body.Contents, typed.Type, to)) return Change(body, at, typed.Code, typed.Type, to);
        if (TooLarge(operand with { Form = typed }, inside) is { } number) return Wrong(body, number, $"this number does not fit into {body.A(inside)}");
        if (operand.Writing == Writing.Number && inside == Types.Float && typed.Type == Types.Double) return Wrong(body, at, "a double does not become a float by itself; write f behind the number");
        return Wrong(body, at, WhyNot(body, operand.Writing, typed.Type, to));
    }

    // Where a number stands that is none of this type however it is written: the value itself, or one of those that a choice has taken it from.
    static Place? TooLarge(Operand operand, TypeId to)
    {
        if (operand.Form is not Typed typed || Numbers.KindOf(typed.Type) == null || Numbers.KindOf(to) is not { } kind) return null;
        if (typed.Constant is { } value) return Numbers.Fits(value, kind) && !(operand.Writing == Writing.Number && kind == NumberKind.Float && IsPastFloat(value)) ? null : operand.At;
        foreach (var side in typed.Sides ?? [])
            if (TooLarge(side, to) is { } at) return at;
        return null;
    }

    // A cast makes it infinite, but there is no such number with an f.
    static bool IsPastFloat(Constant value) => value is double x && !float.IsFinite((float)x);

    static string WhyNot(BodyReader body, Writing writing, TypeId from, TypeId to)
    {
        var table = body.Table();
        var given = table.Show(from);
        var wanted = table.Show(to);
        // Of the name of such a type too little is shown to say what is different.
        if (AreTooLong(table, from, to) && (given == wanted || table.Of(from) is Tuple && table.Of(to) is Tuple)) return table.WhyTooLong(table.IsTooLong(from) ? from : to);
        if (table.InMaybe(from) is { } inside && CanChange(body.Contents, inside, to)) return $"this is {Words.A(given)} and may be null; take the {table.Show(inside)} out with `is {{ }} x` or ??";
        if (Numbers.KindOf(from) != null && Numbers.KindOf(to) != null) return $"{Words.A(given)} does not become {Words.A(wanted)} by itself; write ({wanted}){(writing == Writing.Loose ? "( ) around it" : " in front")}";
        if (table.InList(from) is { } some && table.InList(to) is { } other && CanChange(body.Contents, some, other)) return $"{Words.A(given)} is no {wanted}; write [.. xs] for a new list of these items";
        return $"this is {Words.A(given)}, not {Words.A(wanted)}";
    }

    static Expression ToTuple(BodyReader body, Place at, TupleOperand tuple, TypeId to)
    {
        if (body.Table().Of(to) is not Tuple wanted) return Wrong(body, at, $"a tuple is no {body.Show(to)}");
        if (wanted.Types.Count != tuple.Elements.Count) return Wrong(body, at, $"{tuple.Elements.Count} values for the {wanted.Types.Count} parts of {body.Show(to)}");
        List<Expression> parts = [];
        for (var i = 0; i < tuple.Elements.Count; i++) parts.Add(To(body, tuple.Elements[i], wanted.Types[i]));
        return new NewValue(parts, to);
    }

    // ---- The type of an expression by itself

    // null when only the place where it stands can give it one.
    public static TypeId? TypeOf(BodyReader body, Operand operand)
    {
        if (operand.Form is Typed typed) return typed.Type;
        if (operand.Form is SwitchOperand choice && choice.IsSmall) return Types.Int;
        if (operand.Form is not TupleOperand tuple) return null;
        List<TypeId> types = [];
        foreach (var element in tuple.Elements)
        {
            if (TypeOf(body, element) is not { } type) return null;
            types.Add(type);
        }
        return body.Table().MakeTuple(types, types.Select(type => ""));
    }

    // With the type it has by itself, or an error that says what to do instead. Gives nothing only when that or something before it was said.
    public static Typed? Settle(BodyReader body, Operand operand, string? instead = null)
    {
        if (operand.Form is Typed typed) return typed;
        if (operand.Form is Failed) return null;
        if (TypeOf(body, operand) is { } type && type != TypeTable.Unknown) return new Typed(type, To(body, operand, type), null);
        body.Wrong(operand.At, WhyNoType(operand.Form, instead ?? (operand.Form is NullOperand
            ? "nothing is calculated, compared or written with it, and whether a variable has a value is asked with == null"
            : "put it into a local with its type first")));
        return null;
    }

    public static string WhyNoType(OperandForm form, string instead) => form switch
    {
        NoResult x => $"{x.Name} gives nothing",
        NullOperand => $"null has no type by itself; {instead}",
        CharacterOperand => "a character has no type by itself; write (int) in front",
        ListOperand => $"[ ] has no type by itself; {instead}",
        ChoiceOperand => $"the two sides are of different types; {instead}",
        SwitchOperand => $"the arms are of different types; {instead}",
        Typed or TupleOperand or Failed => $"a part of the tuple has no type by itself; {instead}",
    };

    // The one type among those of the operands that all of them become. null when there is none.
    public static TypeId? Common(BodyReader body, List<Operand> operands)
    {
        TypeId? found = null;
        List<TypeId> types = [];
        foreach (var operand in operands)
            if (TypeOf(body, operand) is { } type)
            {
                types.Add(type);
                if (found is not { } sofar || CanChange(body.Contents, sofar, type)) found = type;
            }
        if (found is not { } best) return null;
        foreach (var type in types)
            if (type != best && (!CanChange(body.Contents, type, best) || CanChange(body.Contents, best, type))) return null;
        return operands.All(operand => Can(body, operand, best)) ? best : null;
    }
}
