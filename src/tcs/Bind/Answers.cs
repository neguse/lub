using Common;
using Il;
using Shapes;

namespace Bind;

// What Bind writes for each type that is asked for it: whether two values are the same, the hash of one, which of two comes first, and the text
// of one. The library has the answers for numbers, strings and objects (src/tcs-system/tcs); values with parts go through these.
class Answers
{
    public required Gatherer To;

    // The answer as an expression. Each value is evaluated once, in their order.
    public Expression Ask(Ability ability, TypeId type, List<Expression> values, Place at)
    {
        if (To.Contents.NoAnswer(ability, type) is { } why)
        {
            To.Errors.Add(new Error(at, why));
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

    Expression Library(string type, string name, List<TypeId> arguments, List<Expression> values, TypeId result, Place at)
    {
        var method = Helpers.Find(To.Declarations, type, name);
        return To.Pieces.Methods[method.Number] == null
            ? new CallExternal(To.ExternalOf(method, arguments, at), values, result)
            : new Call(To.FunctionOf(method, arguments, at, null), values, result);
    }

    Expression Primitive(string name, List<Expression> values, TypeId result, Place at) => Library("Primitives", name, [], values, result, at);

    static List<Expression> AsInts(List<Expression> values) => values.Select(value => AsInt(value));
    static Expression AsInt(Expression value) => new Convert(NumberKind.Byte, NumberKind.Int, value);
    static List<Expression> Numbered(List<Expression> values) => values.Select(value => NumberOf(value));
    static Expression NumberOf(Expression value) => new EnumNumber(value);

    Expression Same(TypeId type, List<Expression> values, Place at) => To.Table.Of(type) switch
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
        _ => HasInside(type) ? new Call(To.AnswerOf(Ability.Same, type, at), values, Types.Bool) : AreSame(values),
    };

    static Expression IsEqual(NumberKind kind, List<Expression> values) => new Compare(Relation.Equal, kind, values[0], values[1]);
    static Expression AreSame(List<Expression> values) => new Equal(values[0], values[1]);

    // A value with something in it, for which a function is written.
    bool HasInside(TypeId type) => To.Contents.PartsOf(type) != null || To.Contents.CasesOf(type) != null || To.Table.InMaybe(type) != null;

    Expression Hash(TypeId type, List<Expression> values, Place at) => To.Table.Of(type) switch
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
        _ => HasInside(type) ? new Call(To.AnswerOf(Ability.Hash, type, at), values, Types.Int)
            : To.Contents.EnumOf(type) != null ? Primitive("HashInt", Numbered(values), Types.Int, at)
            : Library("Primitives", "HashObject", [type], values, Types.Int, at),
    };

    Expression Order(TypeId type, List<Expression> values, Place at) => To.Table.Of(type) switch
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

    Expression Text(TypeId type, List<Expression> values, Place at) => To.Table.Of(type) switch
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
        _ => new Call(To.AnswerOf(Ability.Text, type, at), values, Types.String),
    };

    Expression Shown(string name, List<Expression> values, Place at) => Library("Show", name, [], values, Types.String, at);

    // ---- The functions

    public Function Write(AnswerJob job)
    {
        var type = To.Number(job.Type, job.At);
        var count = job.Ability == Ability.Same ? 2 : 1;
        List<Local> locals = [];
        List<Expression> given = [];
        for (var i = 0; i < count; i++)
        {
            locals.Add(new Local(i == 0 ? "a" : "b", type));
            given.Add(new LoadLocal(i, type));
        }
        var word = job.Ability switch { Ability.Same => "same", Ability.Hash => "hash", Ability.Order => "order", Ability.Text => "text" };
        var result = job.Ability switch { Ability.Same => Types.Bool, Ability.Hash or Ability.Order => Types.Int, Ability.Text => Types.String };
        var code = job.Ability switch
        {
            Ability.Same => SameBody(job, given),
            Ability.Hash => HashBody(job, given[0]),
            Ability.Text => TextBody(job, given[0]),
            Ability.Order => throw new Exception("what has an order needs no function for it"),
        };
        return new Function { Name = $"{word}({To.Table.Whole(job.Type)})", Locals = locals, ParameterCount = count, Result = result, Body = code };
    }

    static Statement Give(Place at, Expression value) => Writer.Make(at, new Return(value));

    List<Statement> SameBody(AnswerJob job, List<Expression> given)
    {
        var at = job.At;
        if (To.Contents.PartsOf(job.Type) is { } parts)
        {
            Expression? all = null;
            for (var i = 0; i < parts.Count; i++)
            {
                var type = To.Number(parts[i], at);
                var same = Ask(Ability.Same, parts[i], [new LoadPart(given[0], i, type), new LoadPart(given[1], i, type)], at);
                all = all is { } before ? new And(before, same) : same;
            }
            return [Give(at, all ?? new BoolLiteral(true))];
        }
        List<Arm> arms = [];
        var cases = CasesOf(job.Type);
        for (var i = 0; i < cases.Count; i++)
        {
            var isToo = new IsCase(given[1], i);
            Expression answer = isToo;
            if (cases[i] is { } one)
            {
                var type = To.Number(one, at);
                answer = new And(isToo, Ask(Ability.Same, one, [new LoadCase(given[0], i, type), new LoadCase(given[1], i, type)], at));
            }
            arms.Add(new Arm([i], [Give(at, answer)]));
        }
        return [Writer.Make(at, new Switch(given[0], arms, null))];
    }

    // The types behind the cases, with null for the case of a T? that holds nothing.
    List<TypeId?> CasesOf(TypeId type)
    {
        if (To.Table.InMaybe(type) is { } inside) return [null, inside];
        List<TypeId?> cases = [];
        foreach (var one in To.Contents.CasesOf(type) ?? []) cases.Add(one);
        return cases;
    }

    List<Statement> HashBody(AnswerJob job, Expression given)
    {
        var at = job.At;
        if (To.Contents.PartsOf(job.Type) is { } parts)
        {
            Expression all = new IntLiteral(0);
            for (var i = 0; i < parts.Count; i++)
                all = Primitive("HashWith", [all, Ask(Ability.Hash, parts[i], [new LoadPart(given, i, To.Number(parts[i], at))], at)], Types.Int, at);
            return [Give(at, all)];
        }
        List<Arm> arms = [];
        var cases = CasesOf(job.Type);
        for (var i = 0; i < cases.Count; i++)
            arms.Add(new Arm([i], [Give(at, cases[i] is { } one
                ? Primitive("HashWith", [new IntLiteral(i), Ask(Ability.Hash, one, [new LoadCase(given, i, To.Number(one, at))], at)], Types.Int, at)
                : new IntLiteral(0))]));
        return [Writer.Make(at, new Switch(given, arms, null))];
    }

    // As C# writes it: Cell { X = 1, Y = 2 }, and the name for an enum.
    List<Statement> TextBody(AnswerJob job, Expression given)
    {
        var at = job.At;
        if (To.Contents.EnumOf(job.Type) is { } names)
        {
            List<Arm> arms = [];
            HashSet<int> numbers = [];
            foreach (var name in names.Names)
            {
                if (numbers.Contains(name.Number)) continue;
                numbers.Add(name.Number);
                arms.Add(new Arm([name.Number], [Give(at, new StringLiteral(name.Name))]));
            }
            return [Writer.Make(at, new Switch(given, arms, null))];
        }
        if (To.Contents.ValueOf(job.Type) is not { } content || To.Table.Of(job.Type) is not Declared declared) throw new Exception("a type without a text");
        var types = To.Contents.PartsOf(job.Type) ?? [];
        List<Expression> pieces = [];
        var before = $"{To.Declarations.Names.Types[declared.Type.Number].Name} {{ ";
        for (var i = 0; i < types.Count; i++)
        {
            pieces.Add(new StringLiteral($"{before}{content.Parts[i].Name.Text} = "));
            pieces.Add(Ask(Ability.Text, types[i], [new LoadPart(given, i, To.Number(types[i], at))], at));
            before = ", ";
        }
        pieces.Add(new StringLiteral(types.Count == 0 ? $"{before}}}" : " }"));
        return [Give(at, new NewString(pieces))];
    }
}
