using Common;
using Il;
using Shapes;

namespace Bind;

// What Bind writes for each type that is asked for it: whether two values are the same, the hash of one, which of two comes first, and the text
// of one. The library has the answers for numbers, strings and objects (src/tcs-system/tcs); values with parts go through these.
class Answers
{
    public required EntryWriter To;

    // The answer as an expression. Each value is evaluated once, in their order.
    public Expression Ask(Ability ability, TypeId type, List<Expression> values, Place at) => Answer(ability, type, values, at, To.Contents.NoAnswer(ability, type));

    // About a part of a value. Whoever asks about the value has asked about all that stands in it, so this asks about the part alone. It has to: when an edit
    // takes the answer away, the function here may be written again before the one who asks.
    Expression AskPart(Ability ability, TypeId type, List<Expression> values) => Answer(ability, type, values, Nowhere, To.Contents.NoOwnAnswer(ability, type));

    Expression Answer(Ability ability, TypeId type, List<Expression> values, Place at, string? whyNot)
    {
        if (whyNot is { } why)
        {
            To.Wrong(at, why);
            return Writer.Broken;
        }
        return ability switch
        {
            Ability.Same => Same(type, values, at),
            Ability.Hash => Hash(type, values, at),
            Ability.Order => Order(type, values, at),
            Ability.Text => Text(type, values, at),
        };
    }

    Expression Library(string type, string name, List<TypeId> arguments, List<Expression> values, TypeId result, Place at) =>
        To.Call(To.Contents.Helper(type, name), arguments, values, result, at);

    Expression Primitive(string name, List<Expression> values, TypeId result, Place at) => Library("Primitives", name, [], values, result, at);

    static List<Expression> AsInts(List<Expression> values) => values.Select(value => AsInt(value));
    static Expression AsInt(Expression value) => new Convert(NumberKind.Byte, NumberKind.Int, value);
    static List<Expression> Numbered(List<Expression> values) => values.Select(value => NumberOf(value));
    static Expression NumberOf(Expression value) => new EnumNumber(value);

    Expression Same(TypeId type, List<Expression> values, Place at) => To.Contents.Table.Of(type) switch
    {
        Plain x => x switch
        {
            Plain.Byte => IsEqual(NumberKind.Int, AsInts(values)),
            Plain.Int => IsEqual(NumberKind.Int, values),
            Plain.Long => IsEqual(NumberKind.Long, values),
            Plain.Float => Primitive("SameFloat", values, Types.Bool, at),
            Plain.Double => Primitive("SameDouble", values, Types.Bool, at),
            Plain.Bool or Plain.String or Plain.None => AreSame(values),
        },
        _ => HasInside(type) ? new Call(To.Answer(Ability.Same, type, at), values, Types.Bool) : AreSame(values),
    };

    static Expression IsEqual(NumberKind kind, List<Expression> values) => new Compare(Relation.Equal, kind, values[0], values[1]);
    static Expression AreSame(List<Expression> values) => new Equal(values[0], values[1]);

    // A value with something in it, for which a function is written.
    bool HasInside(TypeId type) => To.Contents.PartsOf(type) != null || To.Contents.CasesOf(type) != null || To.Contents.Table.InMaybe(type) != null;

    Expression Hash(TypeId type, List<Expression> values, Place at) => To.Contents.Table.Of(type) switch
    {
        Plain x => x switch
        {
            Plain.Byte => Primitive("HashInt", AsInts(values), Types.Int, at),
            Plain.Int => Primitive("HashInt", values, Types.Int, at),
            Plain.Long => Primitive("HashLong", values, Types.Int, at),
            Plain.Float => Primitive("HashFloat", values, Types.Int, at),
            Plain.Double => Primitive("HashDouble", values, Types.Int, at),
            Plain.Bool => Primitive("HashBool", values, Types.Int, at),
            Plain.String or Plain.None => Primitive("HashString", values, Types.Int, at),
        },
        _ => HasInside(type) ? new Call(To.Answer(Ability.Hash, type, at), values, Types.Int)
            : To.Contents.IsEnum(type) ? Primitive("HashInt", Numbered(values), Types.Int, at)
            : Library("Primitives", "HashObject", [type], values, Types.Int, at),
    };

    Expression Order(TypeId type, List<Expression> values, Place at) => To.Contents.Table.Of(type) switch
    {
        Plain x => x switch
        {
            Plain.Byte => Primitive("OrderInt", AsInts(values), Types.Int, at),
            Plain.Int => Primitive("OrderInt", values, Types.Int, at),
            Plain.Long => Primitive("OrderLong", values, Types.Int, at),
            Plain.Float => Primitive("OrderFloat", values, Types.Int, at),
            Plain.Double => Primitive("OrderDouble", values, Types.Int, at),
            Plain.Bool => Primitive("OrderBool", values, Types.Int, at),
            Plain.String or Plain.None => Primitive("OrderString", values, Types.Int, at),
        },
        _ => Primitive("OrderInt", Numbered(values), Types.Int, at),
    };

    Expression Text(TypeId type, List<Expression> values, Place at) => To.Contents.Table.Of(type) switch
    {
        Plain x => x switch
        {
            Plain.Byte => Shown("Int", AsInts(values), at),
            Plain.Int => Shown("Int", values, at),
            Plain.Long => Shown("Long", values, at),
            Plain.Float => Shown("Float", values, at),
            Plain.Double => Shown("Double", values, at),
            Plain.Bool => Shown("Bool", values, at),
            Plain.String or Plain.None => values[0],
        },
        _ => new Call(To.Answer(Ability.Text, type, at), values, Types.String),
    };

    Expression Shown(string name, List<Expression> values, Place at) => Library("Show", name, [], values, Types.String, at);

    // ---- The functions. No source says them, so they stand nowhere

    static readonly Place Nowhere = new Place(0, 0, 0);

    public static string NameOf(Ability ability) => ability switch { Ability.Same => "same", Ability.Hash => "hash", Ability.Order => "order", Ability.Text => "text" };

    public Function Write(string name, Ability ability, TypeId asked)
    {
        var type = To.Type(asked, Nowhere);
        var count = ability == Ability.Same ? 2 : 1;
        List<Local> locals = [];
        List<Expression> given = [];
        for (var i = 0; i < count; i++)
        {
            locals.Add(new Local(i == 0 ? "a" : "b", type));
            given.Add(new LoadLocal(i, type));
        }
        var result = ability switch { Ability.Same => Types.Bool, Ability.Hash or Ability.Order => Types.Int, Ability.Text => Types.String };
        var code = ability switch
        {
            Ability.Same => SameBody(asked, given),
            Ability.Hash => HashBody(asked, given[0]),
            Ability.Text => TextBody(asked, given[0]),
            Ability.Order => throw new Exception("what has an order needs no function for it"),
        };
        return new Function { Name = name, Locals = locals, ParameterCount = count, Result = result, Body = code };
    }

    static Statement Give(Expression value) => Writer.Make(Nowhere, new Return(value));

    List<Statement> SameBody(TypeId asked, List<Expression> given)
    {
        if (To.Contents.PartsOf(asked) is { } parts)
        {
            Expression? all = null;
            for (var i = 0; i < parts.Count; i++)
            {
                var type = To.Type(parts[i], Nowhere);
                var same = AskPart(Ability.Same, parts[i], [new LoadPart(given[0], i, type), new LoadPart(given[1], i, type)]);
                all = all is { } before ? new And(before, same) : same;
            }
            return [Give(all ?? new BoolLiteral(true))];
        }
        List<Arm> arms = [];
        var cases = CasesOf(asked);
        for (var i = 0; i < cases.Count; i++)
        {
            var isToo = new IsCase(given[1], i);
            Expression answer = isToo;
            if (cases[i] is { } one)
            {
                var type = To.Type(one, Nowhere);
                answer = new And(isToo, AskPart(Ability.Same, one, [new LoadCase(given[0], i, type), new LoadCase(given[1], i, type)]));
            }
            arms.Add(new Arm([i], [Give(answer)]));
        }
        return [Writer.Make(Nowhere, new Switch(given[0], arms, null))];
    }

    // The types behind the cases, with null for the case of a T? that holds nothing.
    List<TypeId?> CasesOf(TypeId type)
    {
        if (To.Contents.Table.InMaybe(type) is { } inside) return [null, inside];
        List<TypeId?> cases = [];
        foreach (var one in To.Contents.CasesOf(type) ?? []) cases.Add(one);
        return cases;
    }

    List<Statement> HashBody(TypeId asked, Expression given)
    {
        if (To.Contents.PartsOf(asked) is { } parts)
        {
            Expression all = new IntLiteral(0);
            for (var i = 0; i < parts.Count; i++)
                all = Primitive("HashWith", [all, AskPart(Ability.Hash, parts[i], [new LoadPart(given, i, To.Type(parts[i], Nowhere))])], Types.Int, Nowhere);
            return [Give(all)];
        }
        List<Arm> arms = [];
        var cases = CasesOf(asked);
        for (var i = 0; i < cases.Count; i++)
            arms.Add(new Arm([i], [Give(cases[i] is { } one
                ? Primitive("HashWith", [new IntLiteral(i), AskPart(Ability.Hash, one, [new LoadCase(given, i, To.Type(one, Nowhere))])], Types.Int, Nowhere)
                : new IntLiteral(0))]));
        return [Writer.Make(Nowhere, new Switch(given, arms, null))];
    }

    // As C# writes it: Cell { X = 1, Y = 2 }, and the name for an enum.
    List<Statement> TextBody(TypeId asked, Expression given)
    {
        if (To.Contents.EnumOf(asked) is { } names)
        {
            List<Arm> arms = [];
            HashSet<int> numbers = [];
            foreach (var name in names.Names)
            {
                if (numbers.Contains(name.Number)) continue;
                numbers.Add(name.Number);
                arms.Add(new Arm([name.Number], [Give(new StringLiteral(name.Name))]));
            }
            return [Writer.Make(Nowhere, new Switch(given, arms, null))];
        }
        if (To.Contents.ValueIn(asked) is not { } content || To.Contents.Table.Of(asked) is not Declared declared) throw new Exception("a type without a text");
        var types = To.Contents.PartsOf(asked) ?? [];
        List<Expression> pieces = [];
        var before = $"{To.Contents.Table.NameOf(declared.Type)} {{ ";
        for (var i = 0; i < types.Count; i++)
        {
            pieces.Add(new StringLiteral($"{before}{content.Parts[i].Name} = "));
            pieces.Add(AskPart(Ability.Text, types[i], [new LoadPart(given, i, To.Type(types[i], Nowhere))]));
            before = ", ";
        }
        pieces.Add(new StringLiteral(types.Count == 0 ? $"{before}}}" : " }"));
        return [Give(new NewString(pieces))];
    }
}
