using Il;
using Shapes;

namespace Bind;

// Whether two entries of a program say the same. The old one is handed on then, so that whoever has made something of it can keep that.
static class SameIl
{
    static bool IsAll<T>(List<T> ones, List<T> others, Func<T, T, bool> isSame) => Alike.All(ones, others, isSame);

    // ---- Types, statics and externals

    public static bool IsType(TypeInfo one, TypeInfo other) => one.Name == other.Name && (one.Shape, other.Shape) switch
    {
        (Plain a, Plain b) => a == b,
        (EnumShape a, EnumShape b) => IsAll(a.Names, b.Names, (x, y) => x == y),
        (ValueShape a, ValueShape b) => IsAll(a.Parts, b.Parts, (x, y) => x == y),
        (MaybeShape a, MaybeShape b) => a == b,
        (UnionShape a, UnionShape b) => IsAll(a.Cases, b.Cases, (x, y) => x == y),
        (ClassShape a, ClassShape b) => a.Maker == b.Maker && IsAll(a.Fields, b.Fields, (x, y) => x == y) && IsAll(a.Implements, b.Implements, (x, y) => x.Interface == y.Interface && IsNumbers(x.Functions, y.Functions)),
        (InterfaceShape a, InterfaceShape b) => IsAll(a.Methods, b.Methods, (x, y) => IsFunc(x, y)),
        (ListShape a, ListShape b) => a == b,
        (FuncShape a, FuncShape b) => IsFunc(a, b),
        _ => false,
    };

    static bool IsFunc(FuncShape one, FuncShape other) => one.Result == other.Result && Alike.Types(one.Parameters, other.Parameters);
    static bool IsNumbers(List<int> ones, List<int> others) => IsAll(ones, others, (x, y) => x == y);

    public static bool IsStatic(Static one, Static other) =>
        one.Name == other.Name && one.Type == other.Type && one.IsReadonly == other.IsReadonly && one.Initial == other.Initial && one.Written == other.Written && IsNumbers(one.Reads, other.Reads);

    public static bool IsExternal(External one, External other) =>
        one.Name == other.Name && one.IsRuntime == other.IsRuntime && one.Result == other.Result && Alike.Types(one.Parameters, other.Parameters);

    // ---- Functions

    public static bool IsFunction(Function one, Function other) =>
        one.Name == other.Name && one.ParameterCount == other.ParameterCount && one.Result == other.Result && IsAll(one.Locals, other.Locals, (x, y) => x == y) && IsStatements(one.Body, other.Body);

    static bool IsStatements(List<Statement> ones, List<Statement> others) => IsAll(ones, others, (x, y) => x.At == y.At && IsForm(x.Form, y.Form));

    static bool IsForm(StatementForm one, StatementForm other) => (one, other) switch
    {
        (StoreLocal a, StoreLocal b) => a.Local == b.Local && Is(a.Value, b.Value),
        (StoreStatic a, StoreStatic b) => a.Static == b.Static && Is(a.Value, b.Value),
        (StoreField a, StoreField b) => a.Field == b.Field && Is(a.Object, b.Object) && Is(a.Value, b.Value),
        (StoreItem a, StoreItem b) => Is(a.List, b.List) && Is(a.At, b.At) && Is(a.Value, b.Value),
        (AddItem a, AddItem b) => Is(a.List, b.List) && Is(a.Value, b.Value),
        (AddItems a, AddItems b) => Is(a.List, b.List) && Is(a.From, b.From),
        (AddMemory a, AddMemory b) => Is(a.List, b.List) && Is(a.From, b.From),
        (InsertItem a, InsertItem b) => Is(a.List, b.List) && Is(a.At, b.At) && Is(a.Value, b.Value),
        (RemoveItem a, RemoveItem b) => Is(a.List, b.List) && Is(a.At, b.At),
        (ClearList a, ClearList b) => Is(a.List, b.List),
        (Evaluate a, Evaluate b) => Is(a.Value, b.Value),
        (If a, If b) => Is(a.Condition, b.Condition) && IsStatements(a.Then, b.Then) && IsStatements(a.Else, b.Else),
        (Switch a, Switch b) => Is(a.On, b.On) && IsAll(a.Arms, b.Arms, (x, y) => IsNumbers(x.Numbers, y.Numbers) && IsStatements(x.Body, y.Body)) && IsRest(a.Else, b.Else),
        (Loop a, Loop b) => a.Number == b.Number && IsStatements(a.Body, b.Body) && IsStatements(a.Step, b.Step),
        (Break a, Break b) => a == b,
        (Continue a, Continue b) => a == b,
        (Return a, Return b) => Is(a.Value, b.Value),
        (Stop a, Stop b) => Is(a.Text, b.Text),
        _ => false,
    };

    static bool IsRest(List<Statement>? one, List<Statement>? other)
    {
        if (one is not { } a) return other == null;
        return other is { } b && IsStatements(a, b);
    }

    public static bool IsSame(Expression one, Expression other) => Is(one, other);

    static bool IsEvery(List<Expression> ones, List<Expression> others) => IsAll(ones, others, (x, y) => Is(x, y));

    static bool Is(Expression one, Expression other) => (one, other) switch
    {
        (IntLiteral a, IntLiteral b) => a == b,
        (LongLiteral a, LongLiteral b) => a == b,
        (FloatLiteral a, FloatLiteral b) => Bits.OfFloat(a.Value) == Bits.OfFloat(b.Value),
        (DoubleLiteral a, DoubleLiteral b) => Bits.OfDouble(a.Value) == Bits.OfDouble(b.Value),
        (BoolLiteral a, BoolLiteral b) => a == b,
        (StringLiteral a, StringLiteral b) => a == b,
        (EnumLiteral a, EnumLiteral b) => a == b,
        (LoadLocal a, LoadLocal b) => a == b,
        (LoadStatic a, LoadStatic b) => a == b,
        (LoadField a, LoadField b) => a.Field == b.Field && a.Type == b.Type && Is(a.Object, b.Object),
        (LoadPart a, LoadPart b) => a.Part == b.Part && a.Type == b.Type && Is(a.Value, b.Value),
        (LoadItem a, LoadItem b) => a.Type == b.Type && Is(a.List, b.List) && Is(a.At, b.At),
        (LoadCount a, LoadCount b) => Is(a.List, b.List),
        (LoadCase a, LoadCase b) => a.Case == b.Case && a.Type == b.Type && Is(a.Union, b.Union),
        (Arithmetic a, Arithmetic b) => a.Operator == b.Operator && a.Number == b.Number && Is(a.Left, b.Left) && Is(a.Right, b.Right),
        (Negate a, Negate b) => a.Number == b.Number && Is(a.Of, b.Of),
        (Convert a, Convert b) => a.From == b.From && a.To == b.To && Is(a.Of, b.Of),
        (Compare a, Compare b) => a.Relation == b.Relation && a.Number == b.Number && Is(a.Left, b.Left) && Is(a.Right, b.Right),
        (Equal a, Equal b) => Is(a.Left, b.Left) && Is(a.Right, b.Right),
        (Not a, Not b) => Is(a.Of, b.Of),
        (And a, And b) => Is(a.Left, b.Left) && Is(a.Right, b.Right),
        (Or a, Or b) => Is(a.Left, b.Left) && Is(a.Right, b.Right),
        (Conditional a, Conditional b) => Is(a.Condition, b.Condition) && Is(a.Then, b.Then) && Is(a.Else, b.Else),
        (NewValue a, NewValue b) => a.Type == b.Type && IsEvery(a.Parts, b.Parts),
        (NewCase a, NewCase b) => a.Case == b.Case && a.Type == b.Type && Is(a.Of, b.Of),
        (NewObject a, NewObject b) => a.Type == b.Type && IsAll(a.Fields, b.Fields, (x, y) => x.Field == y.Field && Is(x.Value, y.Value)),
        (NewList a, NewList b) => a.Type == b.Type && IsEvery(a.Items, b.Items),
        (NewFilled a, NewFilled b) => a.Type == b.Type && Is(a.Item, b.Item) && Is(a.Count, b.Count),
        (NewString a, NewString b) => IsEvery(a.Pieces, b.Pieces),
        (NewFunc a, NewFunc b) => a.Function == b.Function && a.Type == b.Type && IsEvery(a.Keeps, b.Keeps),
        (IsCase a, IsCase b) => a.Case == b.Case && Is(a.Union, b.Union),
        (EnumNumber a, EnumNumber b) => Is(a.Of, b.Of),
        (AsInterface a, AsInterface b) => a.Type == b.Type && Is(a.Object, b.Object),
        (Call a, Call b) => a.Function == b.Function && a.Type == b.Type && IsEvery(a.Arguments, b.Arguments),
        (CallExternal a, CallExternal b) => a.External == b.External && a.Type == b.Type && IsEvery(a.Arguments, b.Arguments),
        (CallInterface a, CallInterface b) => a.Method == b.Method && a.Type == b.Type && Is(a.Object, b.Object) && IsEvery(a.Arguments, b.Arguments),
        (CallFunc a, CallFunc b) => a.Type == b.Type && Is(a.Func, b.Func) && IsEvery(a.Arguments, b.Arguments),
        (Sequence a, Sequence b) => IsStatements(a.First, b.First) && Is(a.Then, b.Then),
        _ => false,
    };
}
