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
            if (!inference.FixSome(arguments) && !inference.ReadSome(arguments)) return inference.Fail(at, method);
            _ = inference.ReadSome(arguments);
        }
        List<TypeId> types = [];
        foreach (var one in inference.Fixed)
            if (one is { } type) types.Add(type);
        if (types.IndexOrNull(type => body.Table().Of(type) is Callable) is { } func)
        {
            body.Wrong(at, $"{body.Declarations.Table.Show(method.Variables[func])} would stand for a Func; a Func is only called and handed on as a Func");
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

    // Whether an extension method extends this type, by its first parameter alone. C# looks for it without a glance at the ? of objects, and
    // whether the value fits is asked behind that.
    public static bool Extends(BodyReader body, Method method, TypeId type)
    {
        var to = method.Parameters[0].Type;
        var inference = new Inference { Body = body, Fixed = Known(method, []), Bounds = NoBounds(method), Parameters = [to] };
        inference.Lower(type, to);
        foreach (var number in inference.In(to)) inference.Fixed[number] = inference.Best(inference.Bounds[number]);
        var filled = inference.FillKnown(to);
        if (filled == TypeTable.Unknown) return false;
        var table = body.Table();
        if (filled != type && table.Bare(filled) != table.Bare(type) && !(body.Contents.IsInterface(filled) && Conversions.CanChange(body.Contents, type, filled))) return false;
        for (var i = 0; i < method.Variables.Count; i++)
            if (inference.Fixed[i] is { } known && !Fits(body, known, method.Variables[i])) return false;
        return true;
    }

    // Whether the type may stand for a T with a `where`, which only the library writes.
    public static bool Fits(BodyReader body, TypeId type, TypeId variable)
    {
        if (type == TypeTable.Unknown || body.Declarations.Table.Of(variable) is not Variable wanted || wanted.Constraint == Constraint.None) return true;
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

    // It has been said already when an argument or a lambda is wrong.
    List<TypeId>? Fail(Place at, Method method)
    {
        var isSaid = Bounds.Any(bound => bound.IsLost);
        for (var i = 0; i < Fixed.Count; i++)
            if (Fixed[i] == null && !isSaid)
            {
                if (Bounds[i].Untyped is { } operand)
                {
                    Body.Wrong(operand.At, Conversions.WhyNoType(operand.Form));
                    return null;
                }
                Body.Wrong(at, $"the arguments do not say which type {Body.Declarations.Table.Show(method.Variables[i])} is; write {method.Name.Text}<...>( )");
                return null;
            }
        return null;
    }

    // ---- Phase 1: from what an argument is

    void FromOperand(Operand operand, TypeId to)
    {
        if (!Table().IsOpen(to)) return;
        switch (operand.Form)
        {
            case Typed typed: Lower(typed.Type, to); break;
            case Failed: Lose(to); break;
            case TupleOperand tuple:
                if (Conversions.TypeOf(Body, operand) is { } whole) Lower(whole, to);
                else if (Table().Of(to) is Tuple wanted && wanted.Types.Count == tuple.Elements.Count)
                    for (var i = 0; i < wanted.Types.Count; i++) FromOperand(tuple.Elements[i], wanted.Types[i]);
                break;
            case ListOperand list:
                if (Listing.ItemOf(Contents(), to) is not { } item)
                {
                    Miss(operand, to);
                    break;
                }
                foreach (var part in list.Parts)
                    if (!part.IsSpread) FromOperand(part.Value, item);
                    else if (part.Value.Form is Typed spread && Table().InList(spread.Type) is { } from) Lower(from, item);
                break;
            // They have no type by themselves, so they say nothing.
            case NullOperand or CharacterOperand or ChoiceOperand or SwitchOperand or NoResult: Miss(operand, to); break;
        }
    }

    void Miss(Operand operand, TypeId to)
    {
        foreach (var number in In(to)) Bounds[number].Untyped = operand;
    }

    // Parameters speak of T's in the table of the declarations; all types here are in that of the body, which stands on it.
    TypeTable Table() => Body.Table();
    Contents Contents() => Body.Contents;

    // The body may have T's of its own, which look the same. Those stand only in the types of the arguments, on the other side.
    int? NumberOf(TypeId type) => Table().Of(type) is Variable x ? x.Index : null;

    void Lose(TypeId to)
    {
        foreach (var number in In(to)) Bounds[number].IsLost = true;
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
            return;
        }
        switch (Table().Of(to))
        {
            case Maybe wanted:
                if (Table().InMaybe(from) is { } inside) Lower(inside, wanted.Of);
                break;
            case Tuple wanted:
                if (Table().Of(from) is Tuple given && given.Types.Count == wanted.Types.Count)
                    for (var i = 0; i < given.Types.Count; i++) Lower(given.Types[i], wanted.Types[i]);
                break;
            case Declared or Callable: Exact(from, to); break;
            default: break;
        }
    }

    // `from` is `to`.
    void Exact(TypeId from, TypeId to)
    {
        if (!Table().IsOpen(to)) return;
        if (NumberOf(to) is { } number)
        {
            Bounds[number].Exact.Add(from);
            return;
        }
        switch (Table().Of(to))
        {
            case Maybe wanted:
                if (Table().InMaybe(from) is { } inside) Exact(inside, wanted.Of);
                break;
            case Tuple wanted:
                if (Table().Of(from) is Tuple tuple && tuple.Types.Count == wanted.Types.Count) ExactAll(tuple.Types, wanted.Types);
                break;
            case Declared wanted:
                if (Table().Of(from) is Declared given && given.Type == wanted.Type) ExactAll(given.Arguments, wanted.Arguments);
                break;
            case Callable wanted:
                if (Table().Of(from) is Callable func && func.Parameters.Count == wanted.Parameters.Count)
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

    // The T's that are not known and that nothing else has to be known for. When there are none, those that others wait for.
    bool FixSome(List<CallArgument> arguments)
    {
        List<int> open = [];
        for (var i = 0; i < Fixed.Count; i++)
            if (Fixed[i] == null) open.Add(i);
        var free = open.Where(number => !IsWaiting(number, arguments));
        if (free.Count == 0) free = open.Where(number => Bounds[number].HasAny() && IsAwaited(number, arguments));
        var hasFixed = false;
        foreach (var number in free)
            if (Best(Bounds[number]) is { } best)
            {
                Fixed[number] = best;
                hasFixed = true;
            }
        return hasFixed;
    }

    // A T in the result of a lambda waits for the T's in its parameters.
    bool IsWaiting(int number, List<CallArgument> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
            if (arguments[i].Lambda != null && FuncOf(Parameters[i]) is { } func && In(func.Result).Contains(number)
                && func.Parameters.Any(parameter => In(parameter).Any(other => Fixed[other] == null))) return true;
        return false;
    }

    bool IsAwaited(int number, List<CallArgument> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
            if (arguments[i].Lambda != null && FuncOf(Parameters[i]) is { } func && func.Parameters.Any(parameter => In(parameter).Contains(number))
                && In(func.Result).Any(other => Fixed[other] == null)) return true;
        return false;
    }

    public static Callable? FuncIn(TypeTable table, TypeId type) => table.Of(table.InMaybe(type) ?? type) is Callable func ? func : null;
    Callable? FuncOf(TypeId type) => FuncIn(Table(), type);

    // Reads the lambdas whose parameters are known now, and takes in what they give.
    bool ReadSome(List<CallArgument> arguments)
    {
        var hasRead = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            if (argument.Lambda is not { } lambda || argument.Read != null || FuncOf(Parameters[i]) is not { } func) continue;
            if (func.Parameters.Any(parameter => In(parameter).Any(number => Fixed[number] == null))) continue;
            var read = Lambdas.Read(Body, lambda, func.Parameters.Select(parameter => FillKnown(parameter)));
            argument.Read = read;
            hasRead = true;
            FromOperand(read.Value, func.Result);
        }
        return hasRead;
    }

    TypeId FillKnown(TypeId type) => Table().Fill(type, Fixed.Select(one => one ?? TypeTable.Unknown));

    // The T's that stand in the type and are not known.
    List<int> In(TypeId type)
    {
        List<int> found = [];
        AddIn(found, type);
        return found;
    }

    void AddIn(List<int> found, TypeId type)
    {
        if (!Table().IsOpen(type)) return;
        switch (Table().Of(type))
        {
            case Variable x: found.Add(x.Index); break;
            case Declared x: AddAll(found, x.Arguments); break;
            case Maybe x: AddIn(found, x.Of); break;
            case Tuple x: AddAll(found, x.Types); break;
            case Callable x:
                AddAll(found, x.Parameters);
                AddIn(found, x.Result);
                break;
            case Plain or Missing: break;
        }
    }

    void AddAll(List<int> found, List<TypeId> types)
    {
        foreach (var type in types) AddIn(found, type);
    }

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
    public Operand? Untyped = null; // an argument that has no type by itself

    public bool HasAny() => IsLost || Exact.Count > 0 || Lower.Count > 0;
}
