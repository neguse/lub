using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Which types stand for the T's of a method when the call does not say it: the two phases of C# (docs/tcs/language.md, chapter 11).
class Inference
{
    public required BodyReader Body;
    // By the number of the T: those of the type first, which are known, then those of the method.
    public required List<TypeId?> Fixed;
    public required List<Bounds> Bounds;
    public required List<TypeId> Parameters; // for each argument the type of its parameter, with the T's in it

    // The types for all T's, or null. A lambda is read here once its parameters have their types; ReadLambda then finds it in its argument.
    public static List<TypeId>? Find(BodyReader body, Place at, Method method, List<TypeId> ofType, List<TypeId> parameters, List<CallArgument> arguments)
    {
        var inference = new Inference { Body = body, Fixed = Known(method, ofType), Bounds = NoBounds(method), Parameters = parameters };
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i].Value is { } value) inference.FromOperand(value, parameters[i]);
            if (arguments[i].Lambda is { } lambda && inference.FuncOf(parameters[i]) is { } wanted && !Lambdas.TakesAll(body, lambda.Syntax, wanted)) return null;
        }
        while (inference.Fixed.Any(type => type == null))
        {
            inference.ReadSome(arguments);
            if (!inference.FixSome(arguments)) return inference.Fail(at, method);
        }
        List<TypeId> types = [];
        foreach (var one in inference.Fixed)
            if (one is { } type) types.Add(type);
        if (types.IndexOrNull(type => body.Table().Of(type) is Callable) is { } func)
        {
            body.Wrong(at, $"{body.Show(method.Variables[func])} would stand for a Func; a Func is only called and handed on as a Func");
            return null;
        }
        for (var i = ofType.Count; i < types.Count; i++)
            if (!inference.Bounds[i].CanMiss && body.Table().InMaybe(types[i]) is { } inside && body.Contents.IsObject(inside))
            {
                var all = types.Skip(ofType.Count).Select(type => body.Show(type)).Join(", ");
                body.Wrong(at, $"{body.Show(method.Variables[i])} would be {body.Show(types[i])}, and in C# {body.Show(inside)} where it knows that the value is there; write {method.Name}<{all}>( )");
                return null;
            }
        return types;
    }

    static List<TypeId?> Known(Method method, List<TypeId> ofType)
    {
        List<TypeId?> known = [];
        for (var i = 0; i < method.Variables.Count; i++) known.Add(i < ofType.Count ? ofType[i] : null);
        return known;
    }

    static List<Bounds> NoBounds(Method method) => method.Variables.Select(variable => new Bounds { });

    // The types for the T's of an extension method when it extends this type, by its first parameter and the types that the call writes in < >. A T that only
    // the other arguments can tell stands for itself. null when it does not extend the type. C# looks for it without a glance at the ? of objects, and whether
    // the value fits is asked behind that. So is whether the call writes as many types as the method has.
    public static List<TypeId>? Extended(BodyReader body, Method method, TypeId type, List<TypeId> written)
    {
        var to = method.Parameters[0].Type;
        var given = written.Count == method.Variables.Count ? written : [];
        var inference = new Inference { Body = body, Fixed = Known(method, given), Bounds = NoBounds(method), Parameters = [to] };
        inference.Lower(type, to);
        foreach (var number in body.Table().VariablesIn(to)) inference.Fixed[number] = inference.Fixed[number] ?? inference.Best(inference.Bounds[number]);
        var filled = inference.FillKnown(to);
        if (filled == TypeTable.Unknown || !IsOne(body.Contents, type, filled)) return null;
        List<TypeId> types = [];
        for (var i = 0; i < method.Variables.Count; i++)
        {
            var known = inference.Fixed[i] ?? method.Variables[i];
            if (known != method.Variables[i] && !Fits(body, known, method.Variables[i])) return null;
            types.Add(known);
        }
        return types;
    }

    // Whether they are the same type, or a class and an interface that it has, without a glance at the ? of objects.
    static bool IsOne(Contents contents, TypeId type, TypeId other)
    {
        if (type == other) return true;
        var bare = contents.Bare(type);
        var wanted = contents.Bare(other);
        return bare == wanted || contents.IsInterface(wanted) && (contents.InterfacesOf(bare) ?? []).Any(one => contents.Bare(one) == wanted);
    }

    // Whether the type may stand for a T with a `where`, which only the library writes.
    public static bool Fits(BodyReader body, TypeId type, TypeId variable)
    {
        if (type == TypeTable.Unknown || body.Table().Of(variable) is not Variable wanted || wanted.Constraint == Constraint.None) return true;
        var isThing = body.Table().Of(type) switch
        {
            Plain x => x == Plain.String,
            Declared => body.Contents.IsClass(type) || body.Contents.IsInterface(type),
            Variable x => x.Constraint == Constraint.Class,
            Tuple => false,
            Maybe or Callable or Missing => wanted.Constraint != Constraint.Class, // neither
        };
        var isNeither = body.Table().Of(type) is Variable open && open.Constraint == Constraint.None;
        return !isNeither && isThing == (wanted.Constraint == Constraint.Class);
    }

    // It has been said already when an argument, a lambda or the type of a parameter is wrong.
    List<TypeId>? Fail(Place at, Method method)
    {
        var isSaid = Bounds.Any(bound => bound.IsLost) || Parameters.Any(type => type == TypeTable.Unknown);
        for (var i = 0; i < Fixed.Count; i++)
            if (Fixed[i] == null && !isSaid)
            {
                if (Bounds[i].Untyped is { } operand)
                {
                    Body.Wrong(operand.At, Conversions.WhyNoType(operand.Form, $"write {method.Name}<...>( )"));
                    return null;
                }
                Body.Wrong(at, $"the arguments do not say which type {Body.Show(method.Variables[i])} is; write {method.Name}<...>( )");
                return null;
            }
        return null;
    }

    // ---- Phase 1: from what an argument is

    void FromOperand(Operand operand, TypeId to)
    {
        if (!Table().IsOpen(to)) return;
        if (Conversions.TypeOf(Body, operand) is { } type)
        {
            FromValue(operand, type, to);
            return;
        }
        switch (operand.Form)
        {
            case Failed:
                // At a caret nothing is wrong yet, and the others can tell.
                if (Body.Contents.Caret == null) Lose(to);
                break;
            case NullOperand:
                if (NumberOf(to) is { } number) Bounds[number].CanMiss = true;
                Miss(operand, to);
                break;
            case TupleOperand tuple:
                if (Table().Of(to) is Tuple wanted && wanted.Types.Count == tuple.Elements.Count)
                    for (var i = 0; i < wanted.Types.Count; i++) FromOperand(tuple.Elements[i], wanted.Types[i]);
                break;
            case ListOperand list:
                if (Listing.ItemOf(Contents(), Table().InMaybe(to) ?? to) is not { } item)
                {
                    Miss(operand, to);
                    break;
                }
                foreach (var part in list.Parts)
                    if (!part.IsSpread) FromOperand(part.Value, item);
                    else if (part.Value.Form is Typed spread && Table().InList(spread.Type) is { } from) Lower(from, item);
                break;
            // They have no type by themselves, so they say nothing.
            case CharacterOperand or ChoiceOperand or SwitchOperand or NoResult or Typed: Miss(operand, to); break;
        }
    }

    void FromValue(Operand operand, TypeId type, TypeId to)
    {
        if (type != TypeTable.Unknown && operand.Form is Typed value && IsFollowed(value.Code) && NumberOf(to) is { } number) Bounds[number].Lower.Add(type);
        else Lower(type, to);
    }

    // Whether C# may know from the code in front of it that the value is there. The type of an object or a string has no ? for C# then.
    static bool IsFollowed(Expression value) => value switch
    {
        Call or CallExternal or CallInterface or CallFunc or LoadItem => false,
        NewCase x => x.Case == 1,
        Conditional x => IsFollowed(x.Then) && IsFollowed(x.Else),
        Sequence x => IsFollowed(x.Then),
        _ => true,
    };

    // What a lambda gives. C# looks at its type alone, so a [ ] says nothing here.
    void FromResult(Operand operand, TypeId to)
    {
        if (operand.Form is Failed) Lose(to);
        else if (Conversions.TypeOf(Body, operand) is { } type) FromValue(operand, type, to);
        else Miss(operand, to);
    }

    void Miss(Operand operand, TypeId to)
    {
        foreach (var number in Table().VariablesIn(to)) Bounds[number].Untyped = operand;
    }

    TypeTable Table() => Body.Table();
    Contents Contents() => Body.Contents;

    // The body may have T's of its own, which look the same. Those stand only in the types of the arguments, on the other side.
    int? NumberOf(TypeId type) => Table().Of(type) is Variable x ? x.Index : null;

    void Lose(TypeId to)
    {
        foreach (var number in Table().VariablesIn(to)) Bounds[number].IsLost = true;
    }

    // `from` becomes `to` by itself.
    void Lower(TypeId from, TypeId to)
    {
        if (from == TypeTable.Unknown)
        {
            Lose(to);
            return;
        }
        if (!Table().IsOpen(to)) return;
        if (NumberOf(to) is { } number)
        {
            Bounds[number].Lower.Add(from);
            Bounds[number].CanMiss = true;
            return;
        }
        switch (Table().Of(to))
        {
            case Maybe wanted:
                if (InsideFor(from, wanted) is { } inside) Lower(inside, wanted.Of);
                break;
            case Tuple wanted:
                if (Table().Of(from) is Tuple given && given.Types.Count == wanted.Types.Count)
                    for (var i = 0; i < given.Types.Count; i++) Lower(given.Types[i], wanted.Types[i]);
                break;
            case Declared or Callable: Exact(AsInterface(from, to), to); break;
            default: break;
        }
    }

    // An object has one type with and without its ?.
    TypeId? InsideFor(TypeId from, Maybe wanted) => Table().InMaybe(from) ?? (Contents().IsObject(wanted.Of) ? from : null);
    TypeId WithoutMark(TypeId type) => Table().InMaybe(type) is { } inside && Contents().IsObject(inside) ? inside : type;

    // A class as the interface that is wanted, when it implements that once.
    TypeId AsInterface(TypeId from, TypeId to)
    {
        if (!Contents().IsInterface(to) || Contents().InterfacesOf(WithoutMark(from)) is not { } all) return from;
        var fitting = all.Where(one => Table().Of(one) is Declared x && Table().Of(to) is Declared wanted && x.Type == wanted.Type);
        return fitting.Count == 1 ? fitting[0] : from;
    }

    // `from` is `to`.
    void Exact(TypeId from, TypeId to)
    {
        if (!Table().IsOpen(to)) return;
        if (NumberOf(to) is { } number)
        {
            Bounds[number].Exact.Add(from);
            Bounds[number].CanMiss = true;
            return;
        }
        switch (Table().Of(to))
        {
            case Maybe wanted:
                if (InsideFor(from, wanted) is { } inside) Exact(inside, wanted.Of);
                break;
            case Tuple wanted:
                if (Table().Of(from) is Tuple tuple && tuple.Types.Count == wanted.Types.Count) ExactAll(tuple.Types, wanted.Types);
                break;
            case Declared wanted:
                if (Table().Of(WithoutMark(from)) is Declared given && given.Type == wanted.Type) ExactAll(given.Arguments, wanted.Arguments);
                break;
            case Callable wanted:
                if (Table().Of(WithoutMark(from)) is Callable func && func.Parameters.Count == wanted.Parameters.Count)
                {
                    ExactAll(func.Parameters, wanted.Parameters);
                    Exact(func.Result, wanted.Result);
                }
                break;
            default: break;
        }
    }

    void ExactAll(List<TypeId> from, List<TypeId> to)
    {
        for (var i = 0; i < from.Count; i++) Exact(from[i], to[i]);
    }

    // ---- Phase 2: from what a lambda gives

    // The T's that something is known about and that wait for no other. When there are none, those that others wait for. False when one of them
    // does not fit all that is known about it, or when there are none.
    bool FixSome(List<CallArgument> arguments)
    {
        List<int> open = [];
        for (var i = 0; i < Fixed.Count; i++)
            if (Fixed[i] == null && Bounds[i].HasAny()) open.Add(i);
        var free = open.Where(number => !IsWaiting(number, arguments));
        if (free.Count == 0) free = open.Where(number => IsAwaited(number, arguments));
        foreach (var number in free)
        {
            if (Best(Bounds[number]) is not { } best) return false;
            Fixed[number] = best;
        }
        return free.Count > 0;
    }

    // A T in the result of a lambda waits for the T's in its parameters.
    bool IsWaiting(int number, List<CallArgument> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
            if (arguments[i].Lambda != null && FuncOf(Parameters[i]) is { } func && Table().VariablesIn(func.Result).Contains(number)
                && func.Parameters.Any(parameter => Table().VariablesIn(parameter).Any(other => Fixed[other] == null))) return true;
        return false;
    }

    bool IsAwaited(int number, List<CallArgument> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
            if (arguments[i].Lambda != null && FuncOf(Parameters[i]) is { } func && func.Parameters.Any(parameter => Table().VariablesIn(parameter).Contains(number))
                && Table().VariablesIn(func.Result).Any(other => Fixed[other] == null)) return true;
        return false;
    }

    public static Callable? FuncIn(TypeTable table, TypeId type) => table.Of(table.InMaybe(type) ?? type) is Callable func ? func : null;
    Callable? FuncOf(TypeId type) => FuncIn(Table(), type);

    // Reads the lambdas whose parameters are known now, and takes in what they give.
    void ReadSome(List<CallArgument> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            if (argument.Lambda is not { } lambda || argument.Read != null || FuncOf(Parameters[i]) is not { } func) continue;
            if (func.Parameters.Any(parameter => Table().VariablesIn(parameter).Any(number => Fixed[number] == null))) continue;
            var read = Lambdas.Read(Body, lambda, func.Parameters.Select(parameter => FillKnown(parameter)));
            argument.Read = read;
            FromResult(read.Value, func.Result);
        }
    }

    TypeId FillKnown(TypeId type) => Table().Fill(type, Fixed.Select(one => one ?? TypeTable.Unknown));

    // The one type that all others become and that itself fits every bound.
    TypeId? Best(Bounds bounds)
    {
        if (bounds.IsLost) return TypeTable.Unknown;
        List<TypeId> all = [.. bounds.Exact, .. bounds.Lower];
        var left = all.Where(type => bounds.Exact.All(exact => exact == type) && bounds.Lower.All(lower => Conversions.CanChange(Contents(), lower, type)));
        TypeId? best = null;
        foreach (var type in left)
            if (type != best && left.All(other => Conversions.CanChange(Contents(), other, type)))
            {
                if (best != null) return null;
                best = type;
            }
        return best;
    }
}

// What the arguments say about one T. IsLost: something was wrong, and it is said already.
class Bounds
{
    public List<TypeId> Exact = [];
    public List<TypeId> Lower = [];
    public bool IsLost = false;
    public bool CanMiss = false; // for C# too the type keeps its ?, if it has one
    public Operand? Untyped = null; // an argument that has no type by itself

    public bool HasAny() => IsLost || Exact.Count > 0 || Lower.Count > 0;
}
