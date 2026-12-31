using Il;
using Shapes;

namespace LiveTests;

// Whether two programs are the same but for their numbers. A number stands for a name, so for each number of the one there is the number that
// has the same name in the other, and everything else has to be equal.
sealed class Same
{
    readonly Il.Program one;
    readonly Il.Program other;
    readonly int[] types;
    readonly int[] functions;
    readonly int[] statics;
    readonly int[] externals;
    readonly int[]?[] fields;

    // Why they are not the same, or null.
    public static string? Difference(Il.Program one, Il.Program other)
    {
        var same = new Same(one, other);
        return same.Missing() ?? same.OfTypes() ?? same.OfStatics() ?? same.OfFunctions() ?? same.OfExternals() ?? same.OfRest();
    }

    // The same number in both, for two programs of one Binder. Only Is... may be asked of it.
    public static Same OfOneBinder(Il.Program before, Il.Program now) => new(before, now, 0);

    Same(Il.Program one, Il.Program other)
    {
        this.one = one;
        this.other = other;
        types = Pair(Names(one.Types, type => type.Name), Names(other.Types, type => type.Name));
        functions = Pair(Names(one.Functions, function => function.Name), Names(other.Functions, function => function.Name));
        statics = Pair(Names(one.Statics, field => field.Name), Names(other.Statics, field => field.Name));
        // One function of C stands there once for each set of types that it is used with.
        externals = Pair(Names(one.Externals, external => Whole(one, external)), Names(other.Externals, external => Whole(other, external)));
        fields = new int[]?[one.Types.Count];
        for (var i = 0; i < fields.Length; i++)
            if (one.Types[i].Shape is ClassShape own && types[i] >= 0 && other.Types[types[i]].Shape is ClassShape there)
                fields[i] = Pair(Names(own.Fields, field => field.Name), Names(there.Fields, field => field.Name));
    }

    Same(Il.Program one, Il.Program other, int _)
    {
        this.one = one;
        this.other = other;
        types = [.. Enumerable.Range(0, Math.Max(one.Types.Count, other.Types.Count))];
        functions = [.. Enumerable.Range(0, Math.Max(one.Functions.Count, other.Functions.Count))];
        statics = [.. Enumerable.Range(0, Math.Max(one.Statics.Count, other.Statics.Count))];
        externals = [.. Enumerable.Range(0, Math.Max(one.Externals.Count, other.Externals.Count))];
        fields = new int[]?[types.Length];
    }

    static string[] Names<T>(TinySystem.List<T> all, Func<T, string> name)
    {
        var names = new string[all.Count];
        for (var i = 0; i < names.Length; i++) names[i] = name(all[i]);
        return names;
    }

    static string Whole(Il.Program program, External external) =>
        external.Name == "" ? "" : $"{external.Name}({string.Join(", ", Names(external.Parameters, type => program.Types[type.Number].Name))}) {program.Types[external.Result.Number].Name}";

    // For each of the first names its number among the others: -1 when it is not there, and for a hole.
    static int[] Pair(string[] names, string[] others)
    {
        var numbers = new Dictionary<string, int>();
        for (var i = 0; i < others.Length; i++)
            if (others[i] != "") numbers[others[i]] = i;
        return [.. names.Select(name => name != "" && numbers.TryGetValue(name, out var number) ? number : -1)];
    }

    // ---- The parts of the program

    string? Missing() =>
        MissingIn("type", Names(one.Types, type => type.Name), Names(other.Types, type => type.Name))
        ?? MissingIn("function", Names(one.Functions, function => function.Name), Names(other.Functions, function => function.Name))
        ?? MissingIn("static", Names(one.Statics, field => field.Name), Names(other.Statics, field => field.Name))
        ?? MissingIn("external", Names(one.Externals, external => Whole(one, external)), Names(other.Externals, external => Whole(other, external)));

    static string? MissingIn(string what, string[] names, string[] others)
    {
        var all = names.Where(name => name != "").ToArray();
        if (all.Distinct().Count() != all.Length) return $"the {what} {all.GroupBy(name => name).First(group => group.Count() > 1).Key} is there twice";
        if (all.Except(others).FirstOrDefault() is { } more) return $"the {what} {more} is there only after the edits";
        return others.Where(name => name != "").Except(names).FirstOrDefault() is { } less ? $"the {what} {less} is missing after the edits" : null;
    }

    string? OfTypes()
    {
        for (var i = 0; i < one.Types.Count; i++)
            if (types[i] >= 0 && !IsType(one.Types[i], other.Types[types[i]], i)) return $"the type {one.Types[i].Name} has another shape\n{Show.Shape(one, i)}\n{Show.Shape(other, types[i])}";
        return null;
    }

    string? OfStatics()
    {
        for (var i = 0; i < one.Statics.Count; i++)
            if (statics[i] >= 0 && !IsStatic(one.Statics[i], other.Statics[statics[i]])) return $"the static {one.Statics[i].Name} is another one\n{Show.Static(one, i)}\n{Show.Static(other, statics[i])}";
        return null;
    }

    string? OfFunctions()
    {
        for (var i = 0; i < one.Functions.Count; i++)
        {
            if (functions[i] < 0) continue;
            if (!IsFunction(one.Functions[i], other.Functions[functions[i]])) return $"the function {one.Functions[i].Name} is another one\n{Show.Function(one, i)}\n{Show.Function(other, functions[i])}";
            if (one.Homes[i] != other.Homes[functions[i]]) return $"the function {one.Functions[i].Name} stands at {one.Homes[i]} and not at {other.Homes[functions[i]]}";
        }
        return null;
    }

    string? OfExternals()
    {
        for (var i = 0; i < one.Externals.Count; i++)
            if (externals[i] >= 0 && !IsExternal(one.Externals[i], other.Externals[externals[i]])) return $"the external {one.Externals[i].Name} is another one";
        return null;
    }

    string? OfRest()
    {
        if (one.Files.Count != other.Files.Count) return "there are not as many files";
        for (var i = 0; i < one.Files.Count; i++)
            if (one.Files[i] != other.Files[i]) return $"the file {other.Files[i].Path} is another one";
        // Where nothing says which comes first, a new Binder takes the order of the source, and so has every other.
        if (!Names(one.StaticOrder, number => one.Statics[number].Name).SequenceEqual(Names(other.StaticOrder, number => other.Statics[number].Name)))
            return $"the statics are in another order\n  {string.Join(" ", Names(one.StaticOrder, number => one.Statics[number].Name))}\n  {string.Join(" ", Names(other.StaticOrder, number => other.Statics[number].Name))}";
        if (!All(one.Games, other.Games, (a, b) => a.Name == b.Name && functions[a.Make] == b.Make && functions[a.Init] == b.Init && functions[a.Frame] == b.Frame)) return "the games are others";
        return (one.Main is { } main ? functions[main] : null) == other.Main ? null : "Main is another function";
    }

    // ---- One of them

    static bool All<T>(TinySystem.List<T> ones, TinySystem.List<T> others, Func<T, T, bool> isSame)
    {
        if (ones.Count != others.Count) return false;
        for (var i = 0; i < ones.Count; i++)
            if (!isSame(ones[i], others[i])) return false;
        return true;
    }

    bool Type(TypeId a, TypeId b) => types[a.Number] == b.Number;
    bool Function(int a, int b) => functions[a] == b;

    // `number` is that of the type in the first program.
    public bool IsType(TypeInfo a, TypeInfo b, int number) => a.Name == b.Name && (a.Shape, b.Shape) switch
    {
        (Plain x, Plain y) => x == y,
        (EnumShape x, EnumShape y) => All(x.Names, y.Names, (p, q) => p == q),
        (ValueShape x, ValueShape y) => All(x.Parts, y.Parts, (p, q) => p.Name == q.Name && Type(p.Type, q.Type) && (p.Default is { } d ? functions[d] : null) == q.Default),
        (MaybeShape x, MaybeShape y) => Type(x.Of, y.Of),
        (UnionShape x, UnionShape y) => All(x.Cases, y.Cases, (p, q) => Type(p.Type, q.Type) && p.IsBoxed == q.IsBoxed),
        (ClassShape x, ClassShape y) => IsClass(x, y, fields[number]),
        (InterfaceShape x, InterfaceShape y) => All(x.Methods, y.Methods, IsFunc),
        (ListShape x, ListShape y) => Type(x.Item, y.Item),
        (FuncShape x, FuncShape y) => IsFunc(x, y),
        _ => false,
    };

    bool IsFunc(FuncShape a, FuncShape b) => All(a.Parameters, b.Parameters, Type) && Type(a.Result, b.Result);

    bool IsClass(ClassShape a, ClassShape b, int[]? pairs)
    {
        bool isSame(Field p, Field q) => p.Name == q.Name && Type(p.Type, q.Type) && p.IsRequired == q.IsRequired;
        if (!Function(a.Maker, b.Maker)) return false;
        if (!All(a.Implements, b.Implements, (p, q) => Type(p.Interface, q.Interface) && All(p.Functions, q.Functions, Function))) return false;
        if (pairs == null) return All(a.Fields, b.Fields, isSame);
        // A field that is gone leaves a hole, and the number of a new one can be behind those that stand below it.
        for (var i = 0; i < a.Fields.Count; i++)
            if (a.Fields[i].Name != "" && (pairs[i] < 0 || !isSame(a.Fields[i], b.Fields[pairs[i]]))) return false;
        return a.Fields.Count(field => field.Name != "") == b.Fields.Count(field => field.Name != "");
    }

    public bool IsStatic(Static a, Static b) =>
        a.Name == b.Name && Type(a.Type, b.Type) && a.IsReadonly == b.IsReadonly && Function(a.Initial, b.Initial) && a.Written == b.Written
        && Names(a.Reads, read => one.Statics[read].Name).ToHashSet().SetEquals(Names(b.Reads, read => other.Statics[read].Name));

    public bool IsExternal(External a, External b) => a.Name == b.Name && a.IsRuntime == b.IsRuntime && All(a.Parameters, b.Parameters, Type) && Type(a.Result, b.Result);

    public bool IsFunction(Function a, Function b) =>
        a.Name == b.Name && a.ParameterCount == b.ParameterCount && Type(a.Result, b.Result)
        && All(a.Locals, b.Locals, (p, q) => p.Name == q.Name && Type(p.Type, q.Type)) && Every(a.Body, b.Body);

    bool Every(TinySystem.List<Statement> a, TinySystem.List<Statement> b) => All(a, b, (p, q) => p.At == q.At && Statement(p.Form, q.Form));
    bool Every(TinySystem.List<Expression> a, TinySystem.List<Expression> b) => All(a, b, Value);

    bool Field(Expression of, int a, int b) => FieldOf(Types.Of(of), a, b);
    bool FieldOf(TypeId type, int a, int b) => (fields[type.Number] is { } pairs ? pairs[a] : a) == b;

    bool Statement(StatementForm a, StatementForm b) => (a, b) switch
    {
        (StoreLocal x, StoreLocal y) => x.Local == y.Local && Value(x.Value, y.Value),
        (StoreStatic x, StoreStatic y) => statics[x.Static] == y.Static && Value(x.Value, y.Value),
        (StoreField x, StoreField y) => Value(x.Object, y.Object) && Field(x.Object, x.Field, y.Field) && Value(x.Value, y.Value),
        (StoreItem x, StoreItem y) => Value(x.List, y.List) && Value(x.At, y.At) && Value(x.Value, y.Value),
        (AddItem x, AddItem y) => Value(x.List, y.List) && Value(x.Value, y.Value),
        (AddItems x, AddItems y) => Value(x.List, y.List) && Value(x.From, y.From),
        (AddMemory x, AddMemory y) => Value(x.List, y.List) && Value(x.From, y.From),
        (InsertItem x, InsertItem y) => Value(x.List, y.List) && Value(x.At, y.At) && Value(x.Value, y.Value),
        (RemoveItem x, RemoveItem y) => Value(x.List, y.List) && Value(x.At, y.At),
        (ClearList x, ClearList y) => Value(x.List, y.List),
        (Evaluate x, Evaluate y) => Value(x.Value, y.Value),
        (If x, If y) => Value(x.Condition, y.Condition) && Every(x.Then, y.Then) && Every(x.Else, y.Else),
        (Switch x, Switch y) => Value(x.On, y.On) && All(x.Arms, y.Arms, (p, q) => All(p.Numbers, q.Numbers, (m, n) => m == n) && Every(p.Body, q.Body))
            && (x.Else is { } p ? y.Else is { } q && Every(p, q) : y.Else is null),
        (Loop x, Loop y) => x.Number == y.Number && Every(x.Body, y.Body) && Every(x.Step, y.Step),
        (Break x, Break y) => x == y,
        (Continue x, Continue y) => x == y,
        (Return x, Return y) => Value(x.Value, y.Value),
        (Stop x, Stop y) => Value(x.Text, y.Text),
        _ => false,
    };

    bool Value(Expression a, Expression b) => (a, b) switch
    {
        (IntLiteral x, IntLiteral y) => x == y,
        (LongLiteral x, LongLiteral y) => x == y,
        (FloatLiteral x, FloatLiteral y) => BitConverter.SingleToInt32Bits(x.Value) == BitConverter.SingleToInt32Bits(y.Value),
        (DoubleLiteral x, DoubleLiteral y) => BitConverter.DoubleToInt64Bits(x.Value) == BitConverter.DoubleToInt64Bits(y.Value),
        (BoolLiteral x, BoolLiteral y) => x == y,
        (StringLiteral x, StringLiteral y) => x == y,
        (EnumLiteral x, EnumLiteral y) => x.Number == y.Number && Type(x.Type, y.Type),
        (LoadLocal x, LoadLocal y) => x.Local == y.Local && Type(x.Type, y.Type),
        (LoadStatic x, LoadStatic y) => statics[x.Static] == y.Static && Type(x.Type, y.Type),
        (LoadField x, LoadField y) => Value(x.Object, y.Object) && Field(x.Object, x.Field, y.Field) && Type(x.Type, y.Type),
        (LoadPart x, LoadPart y) => Value(x.Value, y.Value) && x.Part == y.Part && Type(x.Type, y.Type),
        (LoadItem x, LoadItem y) => Value(x.List, y.List) && Value(x.At, y.At) && Type(x.Type, y.Type),
        (LoadCount x, LoadCount y) => Value(x.List, y.List),
        (LoadCase x, LoadCase y) => Value(x.Union, y.Union) && x.Case == y.Case && Type(x.Type, y.Type),
        (Arithmetic x, Arithmetic y) => x.Operator == y.Operator && x.Number == y.Number && Value(x.Left, y.Left) && Value(x.Right, y.Right),
        (Negate x, Negate y) => x.Number == y.Number && Value(x.Of, y.Of),
        (Il.Convert x, Il.Convert y) => x.From == y.From && x.To == y.To && Value(x.Of, y.Of),
        (Compare x, Compare y) => x.Relation == y.Relation && x.Number == y.Number && Value(x.Left, y.Left) && Value(x.Right, y.Right),
        (Equal x, Equal y) => Value(x.Left, y.Left) && Value(x.Right, y.Right),
        (Not x, Not y) => Value(x.Of, y.Of),
        (And x, And y) => Value(x.Left, y.Left) && Value(x.Right, y.Right),
        (Or x, Or y) => Value(x.Left, y.Left) && Value(x.Right, y.Right),
        (Conditional x, Conditional y) => Value(x.Condition, y.Condition) && Value(x.Then, y.Then) && Value(x.Else, y.Else),
        (NewValue x, NewValue y) => Every(x.Parts, y.Parts) && Type(x.Type, y.Type),
        (NewCase x, NewCase y) => x.Case == y.Case && Value(x.Of, y.Of) && Type(x.Type, y.Type),
        (NewObject x, NewObject y) => Type(x.Type, y.Type) && All(x.Fields, y.Fields, (p, q) => FieldOf(x.Type, p.Field, q.Field) && Value(p.Value, q.Value)),
        (NewList x, NewList y) => Every(x.Items, y.Items) && Type(x.Type, y.Type),
        (NewFilled x, NewFilled y) => Value(x.Item, y.Item) && Value(x.Count, y.Count) && Type(x.Type, y.Type),
        (NewString x, NewString y) => Every(x.Pieces, y.Pieces),
        (NewFunc x, NewFunc y) => Function(x.Function, y.Function) && Every(x.Keeps, y.Keeps) && Type(x.Type, y.Type),
        (IsCase x, IsCase y) => Value(x.Union, y.Union) && x.Case == y.Case,
        (EnumNumber x, EnumNumber y) => Value(x.Of, y.Of),
        (AsInterface x, AsInterface y) => Value(x.Object, y.Object) && Type(x.Type, y.Type),
        (Call x, Call y) => Function(x.Function, y.Function) && Every(x.Arguments, y.Arguments) && Type(x.Type, y.Type),
        (CallExternal x, CallExternal y) => externals[x.External] == y.External && Every(x.Arguments, y.Arguments) && Type(x.Type, y.Type),
        (CallInterface x, CallInterface y) => Value(x.Object, y.Object) && x.Method == y.Method && Every(x.Arguments, y.Arguments) && Type(x.Type, y.Type),
        (CallFunc x, CallFunc y) => Value(x.Func, y.Func) && Every(x.Arguments, y.Arguments) && Type(x.Type, y.Type),
        (Sequence x, Sequence y) => Every(x.First, y.First) && Value(x.Then, y.Then),
        _ => false,
    };
}

// Parts of a program as text, for what a test says.
static class Show
{
    public static string Function(Il.Program program, int number)
    {
        var function = program.Functions[number];
        var places = new System.Text.StringBuilder();
        foreach (var statement in function.Body) places.Append($" {statement.At.Start}-{statement.At.End}");
        return $"  {string.Join("\n  ", IlText.Lines(program, function))}\n  locals {string.Join(", ", function.Locals.Select(local => $"{program.Types[local.Type.Number].Name} {local.Name}"))}\n  places{places}";
    }

    public static string Shape(Il.Program program, int number)
    {
        string of(TypeId type) => program.Types[type.Number].Name;
        var shape = program.Types[number].Shape switch
        {
            Plain x => $"{x}",
            EnumShape x => string.Join(", ", x.Names.Select(name => $"{name.Name} = {name.Number}")),
            ValueShape x => string.Join(", ", x.Parts.Select(part => $"{of(part.Type)} {part.Name} = {(part.Default is { } code ? program.Functions[code].Name : "nothing")}")),
            MaybeShape x => $"{of(x.Of)}?",
            UnionShape x => string.Join(" or ", x.Cases.Select(one => $"{of(one.Type)}{(one.IsBoxed ? " boxed" : "")}")),
            ClassShape x => string.Join(", ", x.Fields.Select(field => $"{(field.IsRequired ? "required " : "")}{of(field.Type)} {field.Name}"))
                + $" made by {program.Functions[x.Maker].Name} as {string.Join(", ", x.Implements.Select(does => $"{of(does.Interface)} with {string.Join(" ", does.Functions.Select(function => program.Functions[function].Name))}"))}",
            InterfaceShape x => string.Join(", ", x.Methods.Select(method => $"{of(method.Result)}({string.Join(", ", method.Parameters.Select(of))})")),
            ListShape x => $"a list of {of(x.Item)}",
            FuncShape x => $"{of(x.Result)}({string.Join(", ", x.Parameters.Select(of))})",
        };
        return $"  {program.Types[number].Name}: {shape}";
    }

    public static string Static(Il.Program program, int number)
    {
        var one = program.Statics[number];
        return $"  {program.Types[one.Type.Number].Name} {one.Name} = {one.Written} reads {string.Join(" ", one.Reads.Select(read => program.Statics[read].Name))}, initial {program.Functions[one.Initial].Name}, {(one.IsReadonly ? "readonly" : "changes")}";
    }
}
