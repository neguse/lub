using System.Text.RegularExpressions;

namespace RandomTests;

// Expressions, each made for the type that is wanted.
sealed partial class Author
{
    int Less(int depth) => Math.Max(0, depth - 1 - chance.Below(2));

    // An expression that can stand where a `wanted` has to stand. With isExact it has that type by itself.
    Ex Make(Body b, Type wanted, int depth, bool isExact = false)
    {
        var made = (depth <= 0 ? null : One(Forms(b, wanted, depth, isExact))) ?? Leaf(b, wanted);
        return isExact ? Exact(made, wanted) : made;
    }

    Ex Exactly(Body b, Type wanted, int depth) => Make(b, wanted, depth, true);

    Ex Leaf(Body b, Type wanted) =>
        (wanted.Kind == Kind.Variable || chance.Is(0.75) ? PathTo(b, wanted) : null)
        ?? (wanted.Kind == Kind.Variable ? new($"Aid.Never<{wanted}>()", Level.Primary, wanted) : LiteralIn(b, wanted));

    // A literal in a method, where a value can also hold what only the method has.
    Ex LiteralIn(Body b, Type wanted)
    {
        if (!wanted.IsOpen && wanted.Kind != Kind.Tuple) return Literal(wanted, chance.Is(0.2) ? 2 : 1);
        return wanted.Kind switch
        {
            Kind.Value => NewValue(wanted, part => Leaf(b, part.Type)),
            Kind.Class => NewObject(wanted, part => Leaf(b, part.Type), _ => false),
            Kind.Union => Exact(Leaf(b, types.CasesOf(wanted)[0]), types.CasesOf(wanted)[0]),
            Kind.Maybe => new("null", Level.Primary, null),
            Kind.Grid => new($"{wanted}.Make(1, 2, {Leaf(b, wanted.Of[0]).Text})", Level.Primary, wanted),
            Kind.Tuple => TupleOf(wanted, part => Exact(Leaf(b, part), part)),
            _ => new("[]", Level.Primary, null),
        };
    }

    static Ex TupleOf(Type type, Func<Type, Ex> make) => new($"({Commas(type.Of.Select(make))})", Level.Primary, null);

    // ---- What is there already

    readonly Dictionary<Type, List<Found>> reaches = [];

    // The parts and fields that a value of the type leads to.
    List<Found> Reach(Type type)
    {
        if (reaches.TryGetValue(type, out var known)) return known;
        List<Found> all = [];
        void Walk(Type at, string text, int depth)
        {
            foreach (var part in types.PartsOf(at))
            {
                if (!part.IsPublic) continue;
                all.Add(new($"{text}.{part.Name}", part.Type, at.Kind == Kind.Class));
                if (depth > 1) Walk(part.Type, $"{text}.{part.Name}", depth - 1);
            }
            if (at.Kind is Kind.List or Kind.Dictionary or Kind.HashSet or Kind.Queue) all.Add(new($"{text}.Count", types.Int, false));
        }
        Walk(type, "", 2);
        return reaches[type] = all;
    }

    List<Found> Paths(Body b)
    {
        List<Found> roots = [new("Aid.Round", types.Int, false)];
        for (var i = 0; i < b.Variables.Count; i++)
        {
            var one = b.Variables[i];
            if (one.Type.Kind != Kind.Func) roots.Add(new(one.Name, one.Type, one.IsSettable, i >= b.Variables.Count - 3 ? 5 : 2));
        }
        if (b.This is { } self)
        {
            roots.Add(new("this", self, false));
            foreach (var part in types.PartsOf(self)) roots.Add(new(chance.Is(0.15) ? $"this.{part.Name}" : part.Name, part.Type, self.Kind == Kind.Class));
        }
        foreach (var owner in declared)
            foreach (var one in owner.Statics)
                if (owner == b.In || one.IsPublic) roots.Add(new(owner == b.In ? one.Name : $"{owner.Name}.{one.Name}", one.Type, !one.IsReadonly));
        return roots;
    }

    Found? Find(Body b, Func<Found, bool> isWanted)
    {
        List<Found> all = [];
        List<double> weights = [];
        foreach (var root in Paths(b))
        {
            var weight = root.Text == b.Near ? 12 : root.Weight;
            if (isWanted(root))
            {
                all.Add(root);
                weights.Add(weight);
            }
            var before = all.Count;
            foreach (var step in Reach(root.Type))
                if (isWanted(step)) all.Add(step with { Text = root.Text + step.Text });
            for (var i = before; i < all.Count; i++) weights.Add(weight / (all.Count - before));
        }
        return all.Count == 0 ? null : all[chance.Weighted(weights)];
    }

    Ex? PathTo(Body b, Type wanted) => Find(b, path => path.Type == wanted) is { } path ? new Ex(path.Text, Level.Primary, wanted) : null;

    // Some type that a value can be asked for here. Rather one that is there already.
    Type SomeType(Body b, Func<Type, bool>? isGood = null)
    {
        for (var left = 10; left > 0; left--)
        {
            var type = b.Open.Count > 0 && chance.Is(0.25) && Find(b, path => path.Type.Kind == Kind.Variable) is { } open ? open.Type
                : chance.Is(0.6) && Find(b, path => isGood == null || isGood(path.Type)) is { } path ? path.Type
                : AnyType(1, int.MaxValue);
            if (type.Kind is not (Kind.Tuple or Kind.Func) && (isGood == null || isGood(type))) return type;
        }
        return types.Int;
    }

    // ---- The forms

    List<Form<Ex>> Forms(Body b, Type wanted, int depth, bool isExact)
    {
        List<Form<Ex>> forms =
        [
            new("path", 4, () => PathTo(b, wanted)),
            new("literal", 0.8, () => wanted.Kind == Kind.Variable ? null : LiteralIn(b, wanted)),
            new("conditional", 1.2, () => Conditional(b, wanted, depth)),
            new("switch expression", 0.8, () => SwitchExpression(b, wanted, depth)),
            new("call", 3, () => CallFor(b, wanted, depth)),
            new("call a Func", 5, () => CallFunc(b, wanted, depth)),
            new("change it on the way", 4, () => Changing(b, wanted, depth)),
        ];
        if (wanted.Kind is not (Kind.Maybe or Kind.Tuple or Kind.Variable))
        {
            forms.Add(new("??", 1, () => Coalesced(b, wanted, depth)));
            forms.Add(new("first or null", 0.4, () => new Ex($"{Receiver(Exactly(b, types.List(wanted), Less(depth)))}.FirstOrNull({Lambda(b, [wanted], types.Bool, depth)}) ?? {In(Exactly(b, wanted, Less(depth)), Level.Coalesce)}", Level.Coalesce, wanted)));
            forms.Add(new("value of a key", 0.6, () => ValueOfKey(b, wanted, depth)));
        }
        if (wanted.Kind != Kind.Tuple)
        {
            forms.Add(new("ask in order", 0.6, () =>
            {
                var value = Exactly(b, wanted, Less(depth));
                return new Ex($"Aid.At{(LosesMaybe(wanted) && !IsMade(value) ? $"<{wanted}>" : "")}({chance.Below(100)}, {value.Text})", Level.Primary, wanted);
            }));
            forms.Add(new("item", 1.4, () => ItemOf(b, wanted, depth)));
            forms.Add(new("item of a grid", 0.4, () => Find(b, path => path.Type == types.Grid(wanted)) is { } grid ? new Ex($"{grid.Text}[{InGrid(b, grid.Text, depth)}]", Level.Primary, wanted) : null));
            forms.Add(new("from a queue", 0.3, () => Find(b, path => path.Type == types.Queue(wanted)) is { } queue
                ? new Ex($"{queue.Text}.Count > 0 ? {queue.Text}.{chance.Pick<string>(["Dequeue", "Peek"])}() : {Exactly(b, wanted, Less(depth)).Text}", Level.Conditional, wanted) : null));
        }
        forms.AddRange(wanted.Kind switch
        {
            Kind.Bool => OfBool(b, depth),
            Kind.Byte => [new("to byte", 3, () => new Ex($"(byte){In(NotConstant(Exactly(b, chance.Pick(types.Numbers), Less(depth))), Level.Unary)}", Level.Unary, wanted))],
            Kind.Int or Kind.Long or Kind.Float or Kind.Double => OfNumber(b, wanted, depth),
            Kind.String => OfString(b, depth),
            Kind.Enum => [new("all names", 0.4, () => new Ex($"Enum.GetValues<{wanted}>()[{Index(b, $"{wanted.Declared!.Names.Count}", depth)}]", Level.Primary, wanted))],
            Kind.Value =>
            [
                new("new value", 3, () => NewValue(wanted, part => Make(b, part.Type, Less(depth)))),
                new("with", 3, () => With(b, wanted, depth)),
                new("operator", 2, () => WithOperator(b, wanted, depth)),
            ],
            Kind.Union => [new("case", 3, () => Exactly(b, chance.Pick(types.CasesOf(wanted)), Less(depth)))],
            Kind.Class => [new("new object", 2, () => NewObject(wanted, part => Make(b, part.Type, Less(depth)), part => part.IsPublic && chance.Is(0.3)))],
            Kind.Interface => [new("as an interface", 3, () => Make(b, types.Of(chance.Pick(declared.Where(one => one.Interfaces.Contains(wanted)).ToArray())), Less(depth)))],
            Kind.Maybe => OfMaybe(b, wanted, depth),
            Kind.List => OfList(b, wanted, depth),
            Kind.HashSet => [new("set", 2, () => new Ex($"[{Items(b, wanted.Of[0], depth, 4)}]", Level.Primary, null))],
            Kind.Dictionary =>
            [
                new("dictionary", 2, () => new Ex($"[{string.Join(", ", Enumerable.Range(0, chance.Below(4)).Select(_ => Pair(Make(b, wanted.Of[0], Less(depth)), Make(b, wanted.Of[1], Less(depth))).Text))}]", Level.Primary, null)),
            ],
            Kind.Grid => [new("grid", 2, () => new Ex($"{wanted}.Make({chance.From(1, 3)}, {chance.From(1, 3)}, {Make(b, wanted.Of[0], Less(depth)).Text})", Level.Primary, wanted))],
            Kind.Tuple => [new("tuple", 4, () => TupleOf(wanted, part => Make(b, part, Less(depth), isExact)))],
            _ => [],
        });
        return forms;
    }

    // ---- Of any type

    // Both sides of a choice have the wanted type by themselves, or it is the place that gives it to them. A tuple has none of its own, but its
    // parts have: where a null is one of them, C# would look for a type that both sides can be, and find another one.
    bool IsLoose(Type wanted) => chance.Is(0.25) && wanted.Kind is Kind.Int or Kind.Long or Kind.Float or Kind.Double or Kind.List or Kind.Interface or Kind.Tuple || wanted.Kind == Kind.Tuple;

    Ex Conditional(Body b, Type wanted, int depth)
    {
        var condition = Condition(b, Less(depth));
        var isLoose = IsLoose(wanted);
        string Side(IReadOnlyList<Variable> known) => Scoped(b, known, () => Make(b, wanted, Less(depth), !isLoose || wanted.Kind == Kind.Tuple)).Text;
        var (first, second) = (Side(condition.True), Side(condition.False));
        if (Dares(0.05)) (first, second) = chance.Is(0.5) ? (Thrown(b), second) : (first, Thrown(b));
        return new($"{In(condition.Ex, Level.Coalesce)} ? {first} : {second}", Level.Conditional, isLoose ? null : wanted);
    }

    string Thrown(Body b) => $"throw new Exception({Exactly(b, types.String, 1).Text})";

    Ex Coalesced(Body b, Type wanted, int depth)
    {
        var maybe = In(Exactly(b, types.Maybe(wanted), Less(depth)), Level.OrElse);
        // The way in for a value that is there after all: another T? and then the value.
        if (chance.Is(0.2)) maybe = $"{maybe} ?? {In(Exactly(b, types.Maybe(wanted), Less(depth)), Level.OrElse)}";
        var other = Dares(0.05) ? Thrown(b) : In(Exactly(b, wanted, Less(depth)), Level.Coalesce);
        return new($"{maybe} ?? {other}", Level.Coalesce, wanted);
    }

    Ex? CallFunc(Body b, Type wanted, int depth)
    {
        var all = b.Variables.Where(one => one.Type.Kind == Kind.Func && one.Type.Of[^1] == wanted).ToArray();
        if (all.Length == 0) return null;
        var func = chance.Pick(all);
        return new Ex($"{func.Name}({Commas(func.Type.Of.SkipLast(1).Select(type => Make(b, type, Less(depth))))})", Level.Primary, wanted);
    }

    // `x => ...`
    string Lambda(Body b, IReadOnlyList<Type> takes, Type gives, int depth)
    {
        string[] names = [.. takes.Select(_ => b.NewName("x"))];
        // What it sets, it sets while the method runs that it is handed to.
        var near = b.Near;
        if (chance.Is(0.5)) b.Near = SomeSet(b) ?? near;
        var made = InLambda(b, names.Zip(takes, (name, type) => new Variable(name, type)), () => Exactly(b, gives, Less(depth)));
        b.Near = near;
        return $"{(names.Length == 1 && chance.Is(0.9) ? names[0] : $"({string.Join(", ", names)})")} => {Commas([made])}";
    }

    // ---- Items

    // A number for one of `count` items, where there are any.
    string Index(Body b, string count, int depth)
    {
        if (Dares(0.05)) return $"{chance.Below(2)}";
        var at = Exactly(b, types.Int, Less(depth));
        if (Dares(0.02)) return at.Text;
        return chance.Is(0.5) ? $"Aid.Place({Commas([at, new(count, Level.Primary, types.Int)])})" : $"({In(at, Level.And)} & 7) % {count}";
    }

    string InGrid(Body b, string grid, int depth) => $"{Index(b, $"{grid}.Width()", depth)}, {Index(b, $"{grid}.Height()", depth)}";

    Ex? ItemOf(Body b, Type wanted, int depth)
    {
        if (Item(b, wanted, depth) is not { } item) return null;
        if (item.Guard == "") return new Ex(item.Text, Level.Primary, wanted);
        return new Ex($"{item.Guard} ? {item.Text} : {Exactly(b, wanted, Less(depth)).Text}", Level.Conditional, wanted);
    }

    // `xs[i]`, and mostly the question whether there is an item at all.
    Found? Item(Body b, Type wanted, int depth)
    {
        if (Find(b, path => path.Type == types.List(wanted)) is not { } list) return null;
        // The name of a loop that counts to the end of this list.
        var counter = b.Variables.LastOrDefault(one => one.Name.StartsWith($"{list.Text.Replace('.', '_')}_"));
        if (counter != null && chance.Is(0.6)) return new($"{list.Text}[{counter.Name}]", wanted, true, 1, isDaring ? "" : $"{counter.Name} < {list.Text}.Count");
        return new($"{list.Text}[{Index(b, $"{list.Text}.Count", depth)}]", wanted, true, 1, Dares(0.2) ? "" : $"{list.Text}.Count > 0");
    }

    Ex? ValueOfKey(Body b, Type wanted, int depth)
    {
        if (Find(b, path => path.Type.Kind == Kind.Dictionary && path.Type.Of[1] == wanted) is not { } map) return null;
        // Written twice, it must not declare anything.
        var isTwice = chance.Is(0.4);
        var key = isTwice ? Exact(Leaf(b, map.Type.Of[0]), map.Type.Of[0]) : Exactly(b, map.Type.Of[0], Less(depth));
        var other = Exactly(b, wanted, Less(depth));
        if (Dares(0.1)) return new Ex($"{map.Text}[{key.Text}]", Level.Primary, wanted);
        if (isTwice) return new Ex($"{map.Text}.ContainsKey({key.Text}) ? {map.Text}[{key.Text}] : {other.Text}", Level.Conditional, wanted);
        return new Ex($"{map.Text}.GetOrNull({key.Text}) ?? {In(other, Level.Coalesce)}", Level.Coalesce, wanted);
    }

    // What stands between [ and ].
    string Items(Body b, Type of, int depth, int most)
    {
        List<string> items = [];
        // `$"{F(G([(a, b) switch { (1, 2) => 3 }]))}"` is a syntax error to C#: it takes the item for an attribute of a lambda.
        static string Item(Ex e) => e.Text.Contains("switch { (") ? $"({e.Text})" : Commas([e]);
        for (var left = chance.Below(most); left > 0; left--)
            items.Add(chance.Is(0.2) ? $".. {Item(Exactly(b, types.List(of), Less(depth)))}" : Item(Make(b, of, Less(depth))));
        return string.Join(", ", items) + (items.Count > 0 && chance.Is(0.1) ? "," : "");
    }

    // ---- bool

    readonly record struct Asked(Ex Ex, IReadOnlyList<Variable> True, IReadOnlyList<Variable> False);

    // A condition, and the variables that have a value where it is true, and where it is false.
    Asked Condition(Body b, int depth)
    {
        // Behind a constant C# sees a place where nobody comes, and takes every variable there for one that holds something.
        Asked Plain(int depth) => new(NotConstant(Make(b, types.Bool, depth)), [], []);
        if (depth <= 0) return Plain(0);
        return One<Asked>(
        [
            new("plain condition", 4, () => Plain(depth)),
            new("this time", 1.5, () => new Asked(OfRound(), [], [])),
            new("is there", 2.5, () => IsThere(b, depth)),
            new("is a case", 2.5, () => IsCase(b, depth)),
            new("not", 0.4, () => Condition(b, depth - 1) is var one ? new Asked(new($"!({one.Ex.Text})", Level.Unary, types.Bool), one.False, one.True) : null),
            new("both", 1.2, () =>
            {
                var left = Condition(b, depth - 1);
                var right = Scoped(b, left.True, () => Condition(b, depth - 1));
                return new Asked(new($"{In(left.Ex, Level.AndAlso)} && {In(right.Ex, Level.Or)}", Level.AndAlso, types.Bool), [.. left.True, .. right.True], []);
            }),
            new("either", 1, () =>
            {
                var left = Condition(b, depth - 1);
                var right = Scoped(b, left.False, () => Condition(b, depth - 1));
                return new Asked(new($"{In(left.Ex, Level.OrElse)} || {In(right.Ex, Level.AndAlso)}", Level.OrElse, types.Bool), [], [.. left.False, .. right.False]);
            }),
        ]) ?? Plain(0);
    }

    Ex OfRound()
    {
        if (chance.Is(0.3)) return new($"Aid.Round {chance.Pick<string>(["<", ">", "==", "!=", ">="])} {chance.From(2, 4)}", Level.Equality, types.Bool);
        var every = chance.From(2, 3);
        return new($"Aid.Round % {every} {chance.Pick<string>(["==", "!="])} {chance.Below(every)}", Level.Equality, types.Bool);
    }

    Asked IsThere(Body b, int depth)
    {
        var type = SomeType(b, one => one.Kind == Kind.Maybe && !one.IsOpen || CanBeMissing(one));
        var maybe = type.Kind == Kind.Maybe ? type : types.Maybe(type);
        var e = In(Exactly(b, maybe, Less(depth)), Level.Shift);
        var name = new Variable(b.NewName("v"), maybe.Of[0]);
        return chance.Is(0.7)
            ? new(new($"{e} is {{ }} {name.Name}", Level.Relational, types.Bool), [name], [])
            : new(new($"{e} is not {{ }} {name.Name}", Level.Relational, types.Bool), [], [name]);
    }

    Asked? IsCase(Body b, int depth)
    {
        if (SomeUnion(b) is not { } union) return null;
        var one = chance.Pick(types.CasesOf(union));
        var asked = chance.Is(0.2) ? types.Maybe(union) : union;
        var e = In(Exactly(b, asked, Less(depth)), Level.Shift);
        if (chance.Is(0.25)) return new(new($"{e} is {(chance.Is(0.3) && !IsHidden(b, one) ? "not " : "")}{one}", Level.Relational, types.Bool), [], []);
        var name = new Variable(b.NewName("v"), one);
        return chance.Is(0.7)
            ? new(new($"{e} is {one} {name.Name}", Level.Relational, types.Bool), [name], [])
            : new(new($"{e} is not {one} {name.Name}", Level.Relational, types.Bool), [], [name]);
    }

    Type? SomeUnion(Body b)
    {
        if (chance.Is(0.6) && Find(b, path => path.Type.Kind == Kind.Union) is { } path) return path.Type;
        var all = declared.Where(one => one.Kind == Kind.Union && one.Variables.Count == 0).ToArray();
        return all.Length == 0 ? null : types.Of(chance.Pick(all));
    }

    static bool CanBeMissing(Type type) => type.Kind is not (Kind.Maybe or Kind.Func or Kind.Variable or Kind.Tuple);

    List<Form<Ex>> OfBool(Body b, int depth)
    {
        Ex Joined(string sign, Level level, bool isExact)
        {
            var left = Condition(b, Less(depth));
            var right = Scoped(b, sign == "&&" ? left.True : sign == "||" ? left.False : [], () => Make(b, types.Bool, Less(depth)));
            return new($"{In(left.Ex, level)} {sign} {In(right, level + 1)}", level, types.Bool);
        }
        return
        [
            new("compare", 3, () => Compared(b, depth)),
            new("equal", 2, () => Equal(b, depth)),
            new("is null", 0.7, () => new Ex($"{In(Exactly(b, types.Maybe(SomeType(b, CanBeMissing)), Less(depth)), Level.Relational)} {chance.Pick<string>(["==", "!="])} null", Level.Equality, types.Bool)),
            new("condition", 1.5, () => Condition(b, Less(depth)).Ex),
            new("&&", 1, () => Joined("&&", Level.AndAlso, false)),
            new("||", 1, () => Joined("||", Level.OrElse, false)),
            new("& | ^ of bool", 0.7, () => chance.Below(3) switch { 0 => Joined("&", Level.And, true), 1 => Joined("|", Level.Or, true), _ => Joined("^", Level.Xor, true) }),
            new("!", 0.8, () => new Ex($"!{In(Make(b, types.Bool, Less(depth)), Level.Unary)}", Level.Unary, types.Bool)),
            new("any and all", 0.7, () =>
            {
                var of = SomeType(b);
                return new Ex($"{Receiver(Exactly(b, types.List(of), Less(depth)))}.{chance.Pick<string>(["Any", "All"])}({Lambda(b, [of], types.Bool, depth)})", Level.Primary, types.Bool);
            }),
            new("contains", 0.8, () =>
            {
                var of = SomeType(b, type => !type.IsOpen && types.IsKey(type));
                if (!types.IsKey(of)) return null;
                var item = Exactly(b, of, Less(depth));
                return chance.Is(0.6) ? new Ex($"{Receiver(Exactly(b, types.List(of), Less(depth)))}.Contains({item.Text})", Level.Primary, types.Bool)
                    : new Ex($"{Receiver(Exactly(b, types.HashSet(of), Less(depth)))}.Contains({item.Text})", Level.Primary, types.Bool);
            }),
            new("ask a text", 0.4, () => new Ex($"{Receiver(Exactly(b, types.String, Less(depth)))}.{chance.Pick<string>(["Contains", "StartsWith", "EndsWith"])}({Make(b, types.String, Less(depth)).Text})", Level.Primary, types.Bool)),
        ];
    }

    Ex Compared(Body b, int depth)
    {
        var sign = chance.Pick<string>(["<", "<=", ">", ">="]);
        if (chance.Is(0.15) && declared.Where(one => one.Kind == Kind.Enum).ToArray() is { Length: > 0 } enums)
        {
            var type = types.Of(chance.Pick(enums));
            return new($"{In(Exactly(b, type, Less(depth)), Level.Shift)} {sign} {In(NotConstant(Exactly(b, type, Less(depth))), Level.Shift)}", Level.Relational, types.Bool);
        }
        // Beside NaN every one of them is false, and so `!(a < b)` is not `a >= b`.
        if (chance.Is(0.15))
        {
            var kind = chance.Pick<Type>([types.Float, types.Double]);
            string[] sides = [$"Aid.Is({kind}.NaN)", In(Exactly(b, kind, Less(depth)), Level.Shift)];
            var first = chance.Below(2);
            return new($"{sides[first]} {sign} {sides[1 - first]}", Level.Relational, types.Bool);
        }
        return new($"{In(Exactly(b, chance.Pick(types.Numbers), Less(depth)), Level.Shift)} {sign} {In(Exactly(b, chance.Pick(types.Numbers), Less(depth)), Level.Shift)}", Level.Relational, types.Bool);
    }

    Ex? Equal(Body b, int depth)
    {
        var ofParts = chance.Is(0.3);
        var type = SomeType(b, one => !one.IsOpen && types.HasEquals(one) && (!ofParts || one.Kind == Kind.Value));
        if (!types.HasEquals(type)) return null;
        var other = type.IsNumber && chance.Is(0.5) ? chance.Pick(types.Numbers)
            : type.Kind != Kind.Maybe && chance.Is(0.2) ? types.Maybe(type)
            : type.Kind == Kind.Maybe && chance.Is(0.3) ? type.Of[0]
            : type;
        // Two that differ in one part.
        if (type.Kind == Kind.Value && types.PartsOf(type) is { Count: > 0 } parts && chance.Is(0.5) && Find(b, path => path.Type == type) is { } one)
        {
            var part = chance.Is(0.5) ? parts[^1] : chance.Pick(parts);
            return new Ex($"{one.Text} {chance.Pick<string>(["==", "!="])} ({one.Text} with {{ {part.Name} = {Make(b, part.Type, Less(depth)).Text} }})", Level.Equality, types.Bool);
        }
        var left = In(Exactly(b, type, Less(depth)), Level.Relational);
        var right = In(NotConstant(Exactly(b, other, Less(depth))), Level.Relational);
        return new Ex($"{left} {chance.Pick<string>(["==", "!="])} {right}", Level.Equality, types.Bool);
    }

    // ---- Numbers

    List<Form<Ex>> OfNumber(Body b, Type wanted, int depth)
    {
        List<Form<Ex>> forms =
        [
            new("+ - *", 3, () => Calculated(b, wanted, depth, chance.Pick<(string, Level)>([("+", Level.Additive), ("-", Level.Additive), ("*", Level.Multiplicative)]))),
            new("/ %", 1.5, () => Divided(b, wanted, depth)),
            new("-", 0.5, () => new Ex($"-{Negated(In(NotConstant(Exactly(b, wanted, Less(depth))), Level.Unary))}", Level.Unary, wanted)),
            new("convert", 1.2, () => new Ex($"({wanted}){Unconverted()}", Level.Unary, wanted)),
            new("min and max", 0.5, () => new Ex($"Math.{chance.Pick<string>(["Min", "Max"])}({Commas([Exactly(b, wanted, Less(depth)), Make(b, wanted, Less(depth))])})", Level.Primary, wanted)),
            new("sum", 0.6, () =>
            {
                var of = SomeType(b);
                return new Ex($"{Receiver(Exactly(b, types.List(of), Less(depth)))}.Sum({Lambda(b, [of], wanted, depth)})", Level.Primary, wanted);
            }),
        ];
        // What does not fit into the new kind of number has to become the same everywhere.
        string Unconverted()
        {
            if (chance.Is(0.75)) return In(NotConstant(Exactly(b, chance.Pick(types.Numbers), Less(depth))), Level.Unary);
            var from = chance.Pick<Type>([types.Float, types.Double]);
            return $"Aid.Is({from}.{chance.Pick<string>(["NaN", "PositiveInfinity", "NegativeInfinity", "MaxValue", "MinValue"])})";
        }
        if (wanted.IsWhole)
        {
            forms.Add(new("& | ^ of numbers", 1.2, () => Calculated(b, wanted, depth, chance.Pick<(string, Level)>([("&", Level.And), ("|", Level.Or), ("^", Level.Xor)]))));
            forms.Add(new("shift", 1, () => new Ex($"{In(NotConstant(Exactly(b, wanted, Less(depth))), Level.Shift)} {chance.Pick<string>(["<<", ">>", ">>>"])} {ShiftedBy()}", Level.Shift, wanted)));
            // Only so many of the lowest bits count, also of a number below 0.
            string ShiftedBy() => chance.Is(0.4) ? $"{(chance.Is(0.5) ? "" : "-")}{chance.Below(70)}" : In(Exactly(b, chance.Is(0.8) ? types.Int : types.Byte, Less(depth)), Level.Additive);
            forms.Add(new("~", 0.4, () => new Ex($"~{In(Exactly(b, wanted, Less(depth)), Level.Unary)}", Level.Unary, wanted)));
        }
        else
        {
            forms.Add(new("math", 1, () => new Ex($"Math.{chance.Pick<string>(["Sqrt", "Floor", "Ceiling", "Round", "Abs"])}({Exactly(b, wanted, Less(depth)).Text})", Level.Primary, wanted)));
        }
        if (wanted.Kind == Kind.Float) forms.Add(new("float math", 0.6, () => chance.Is(0.6)
            ? new Ex($"Math.{chance.Pick<string>(["Sin", "Cos", "Tan", "Exp", "Log"])}({Exactly(b, wanted, Less(depth)).Text})", Level.Primary, wanted)
            : new Ex($"Math.{chance.Pick<string>(["Atan2", "Pow"])}({Commas([Exactly(b, wanted, Less(depth)), Exactly(b, wanted, Less(depth))])})", Level.Primary, wanted)));
        if (wanted.Kind == Kind.Int)
        {
            forms.Add(new("count", 1, () =>
            {
                var of = SomeType(b);
                var list = Receiver(Exactly(b, types.List(of), Less(depth)));
                return chance.Below(3) switch
                {
                    0 => new Ex($"{list}.Count", Level.Primary, wanted),
                    1 => new Ex($"{list}.Count({Lambda(b, [of], types.Bool, depth)})", Level.Primary, wanted),
                    _ => new Ex($"{list}.IndexOrNull({Lambda(b, [of], types.Bool, depth)}) ?? -1", Level.Coalesce, wanted),
                };
            }));
            forms.Add(new("bits", 0.3, () => new Ex($"Bits.OfFloat({Exactly(b, types.Float, Less(depth)).Text})", Level.Primary, wanted)));
            forms.Add(new("read a text", 0.4, () =>
            {
                var text = Receiver(Exactly(b, types.String, Less(depth)));
                return chance.Is(0.3) ? new Ex($"{text}.ToIntOrNull() ?? 0", Level.Coalesce, wanted)
                    : new Ex($"{text}.{chance.Pick<string>(["ByteCount()", "Chars().Count", "Utf8().Count"])}", Level.Primary, wanted);
            }));
        }
        if (wanted.Kind == Kind.Long) forms.Add(new("bits", 0.3, () => new Ex($"Bits.OfDouble({Exactly(b, types.Double, Less(depth)).Text})", Level.Primary, wanted)));
        return forms;
    }

    static string Negated(string text) => text[0] == '-' ? $"({text})" : text;

    // Two numbers of which at least one has the wanted kind. Not both are constants: then the result could be one that is not there.
    (Ex Left, Ex Right) Sides(Body b, Type wanted, int depth)
    {
        var other = chance.Is(0.75) ? wanted : chance.Pick(types.Numbers.Where(kind => kind.Kind <= wanted.Kind).ToArray());
        // Two bytes make an int.
        var (left, right) = (Exactly(b, wanted, Less(depth)), Exactly(b, other, Less(depth)));
        if (IsConstant(left) && IsConstant(right)) left = NotConstant(left);
        return chance.Is(0.5) ? (left, right) : (right, left);
    }

    Ex Calculated(Body b, Type wanted, int depth, (string Sign, Level Level) form)
    {
        var (left, right) = Sides(b, wanted, depth);
        return new($"{In(left, form.Level)} {form.Sign} {In(right, form.Level + 1)}", form.Level, wanted);
    }

    Ex Divided(Body b, Type wanted, int depth)
    {
        var sign = chance.Pick<string>(["/", "%"]);
        var (left, right) = Sides(b, wanted, depth);
        left = NotConstant(left);
        // What is left of a negative number is negative.
        if (chance.Is(0.25)) left = new($"-{Negated(In(left, Level.Unary))}", Level.Unary, left.Natural);
        var by = In(right, Level.Unary);
        // Dividing by 0 is a bug. It should stay a rare one.
        if (wanted.IsWhole) by = IsConstant(right) || chance.Is(0.2) ? $"{chance.Pick<string>(["2", "3", "7", "-1", "-2", "-5", "10", "256", "2147483647"])}{(wanted.Kind == Kind.Long ? "L" : "")}"
            : Dares(0.05) ? by
            : chance.Is(0.5) ? $"(({In(right, Level.And)} & 15) + 1)" : $"({In(right, Level.Or)} | 1)";
        return new($"{In(left, Level.Multiplicative)} {sign} {by}", Level.Multiplicative, wanted);
    }

    // ---- string

    List<Form<Ex>> OfString(Body b, int depth)
    {
        // A text that holds texts can grow each time that this runs.
        Ex Bounded(string text) => b.IsOnce && chance.Is(0.3) ? new(text, Level.Primary, types.String) : new($"Aid.Short({text})", Level.Primary, types.String);
        string Text(int less) => Receiver(Exactly(b, types.String, less));
        return
        [
            new("$\"\"", 3, () => Bounded($"$\"{Pieces(b, chance.From(1, 3), Less(depth))}\"")),
            new("join", 0.6, () => Bounded($"{Receiver(Exactly(b, types.List(types.String), Less(depth)))}.Join({Make(b, types.String, 0).Text})")),
            new("change a text", 0.7, () => chance.Below(5) switch
            {
                0 => Bounded($"{Text(Less(depth))}.Replace(\"{chance.Pick<string>(["a", "é", "👍", " "])}\", {Make(b, types.String, Less(depth)).Text})"),
                1 => new Ex($"{Text(Less(depth))}.Trim()", Level.Primary, types.String),
                2 => new Ex($"{Text(Less(depth))}.ToUpperAscii()", Level.Primary, types.String),
                3 => new Ex($"Texts.CharOf(({In(Exactly(b, types.Int, Less(depth)), Level.And)} & 1023) + 32)", Level.Primary, types.String),
                _ => new Ex($"{Text(Less(depth))}.Chars().FirstOrNull({Lambda(b, [types.String], types.Bool, depth)}) ?? {In(Exactly(b, types.String, Less(depth)), Level.Coalesce)}", Level.Coalesce, types.String),
            }),
        ];
    }

    // The inside of a $"...".
    string Pieces(Body b, int count, int depth)
    {
        List<string> pieces = [];
        for (; count > 0; count--)
        {
            if (chance.Is(0.5)) pieces.Add(chance.Pick<string>([" ", ",", ":", "é", "日", "{{", "}}", "x="]));
            var type = SomeType(b, one => !one.IsOpen);
            if (type.IsNumber && chance.Is(0.3))
            {
                var format = type.IsWhole ? chance.Pick<string>(["D1", "D3", "X", "X2", "X8"]) : chance.Pick<string>(["F0", "F1", "F2", "F9"]);
                if (format == "X") format = "X1";
                pieces.Add($"{{{In(Exactly(b, type, depth), Level.Coalesce)}:{format}}}");
            }
            else pieces.Add(Piece(type, Exactly(b, type, depth)));
        }
        return string.Join("", pieces);
    }

    // The value in a $"...".
    string Piece(Type type, Ex e)
    {
        var text = types.IsShown(type) ? In(e, Level.Coalesce) : $"{Show(type)}({e.Text}, 3)";
        return $"{{{text}}}";
    }

    // ---- The rest

    Ex? With(Body b, Type wanted, int depth)
    {
        var parts = types.PartsOf(wanted);
        if (parts.Count == 0) return null;
        var settings = chance.Mixed(parts).Take(chance.From(1, Math.Min(parts.Count, 3))).Select(part => $"{part.Name} = {Make(b, part.Type, Less(depth)).Text}");
        // Right in front of `with` C# takes a name in ( ) for a type.
        var of = Exactly(b, wanted, Less(depth));
        return new Ex($"{(of.Level < Level.Choice || NameInBrackets().IsMatch(of.Text) ? $"({of.Text})" : of.Text)} with {{ {string.Join(", ", settings)} }}", Level.Choice, wanted);
    }

    [GeneratedRegex(@"(?<![\w>])\([\w.]+\)$")]
    private static partial Regex NameInBrackets();

    List<Form<Ex>> OfMaybe(Body b, Type wanted, int depth)
    {
        var of = wanted.Of[0];
        List<Form<Ex>> forms =
        [
            new("null", 0.6, () => new Ex("null", Level.Primary, null)),
            new("there", 3, () => Make(b, of, Less(depth))),
            new("first or null", 0.7, () => new Ex($"{Receiver(Exactly(b, types.List(of), Less(depth)))}.FirstOrNull({Lambda(b, [of], types.Bool, depth)})", Level.Primary, wanted)),
            new("least or null", 0.7, () => new Ex($"{Receiver(Exactly(b, types.List(of), Less(depth)))}.{chance.Pick<string>(["MinByOrNull", "MaxByOrNull"])}({Lambda(b, [of], SomeOrdered(), depth)})", Level.Primary, wanted)),
            new("get or null", 0.7, () => Find(b, path => path.Type.Kind == Kind.Dictionary && path.Type.Of[1] == of) is { } map
                ? new Ex($"{map.Text}.GetOrNull({Exactly(b, map.Type.Of[0], Less(depth)).Text})", Level.Primary, wanted) : null),
        ];
        if (of.Kind == Kind.Int) forms.Add(new("read a text", 0.4, () => new Ex($"{Receiver(Exactly(b, types.String, Less(depth)))}.ToIntOrNull()", Level.Primary, wanted)));
        return forms;
    }

    Type SomeOrdered() => chance.Is(0.2) && declared.Where(one => one.Kind == Kind.Enum).ToArray() is { Length: > 0 } enums
        ? types.Of(chance.Pick(enums)) : chance.Pick<Type>([types.Int, types.Int, types.Long, types.Float, types.Double, types.Bool, types.String, types.Byte]);

    List<Form<Ex>> OfList(Body b, Type wanted, int depth)
    {
        var of = wanted.Of[0];
        string Same() => Receiver(Exactly(b, wanted, Less(depth)));
        // A list that takes in lists can grow each time that this runs.
        Ex Bounded(string text) => !text.Contains("..") || b.IsOnce && chance.Is(0.3) ? new(text, Level.Primary, null) : new($"Aid.Few<{of}>({text})", Level.Primary, wanted);
        List<Form<Ex>> forms =
        [
            new("list", 3, () => Bounded($"[{Items(b, of, depth, 5)}]")),
            new("where", 0.7, () => new Ex($"{Same()}.Where({Lambda(b, [of], types.Bool, depth)})", Level.Primary, wanted)),
            new("select", 1.2, () =>
            {
                var from = SomeType(b);
                return new Ex($"{Receiver(Exactly(b, types.List(from), Less(depth)))}.Select{(LosesMaybe(of) ? $"<{from}, {of}>" : "")}({Lambda(b, [from], of, depth)})", Level.Primary, wanted);
            }),
            new("order", 0.7, () => new Ex($"{Same()}.{chance.Pick<string>(["OrderBy", "OrderByDescending"])}({Lambda(b, [of], SomeOrdered(), depth)})", Level.Primary, wanted)),
            new("take and skip", 0.5, () => new Ex($"{Same()}.{chance.Pick<string>(["Take", "Skip"])}({Exactly(b, types.Int, Less(depth)).Text})", Level.Primary, wanted)),
            new("repeat", 0.5, () => new Ex($"Lists.Repeat{(LosesMaybe(of) ? $"<{of}>" : "")}({Exactly(b, of, Less(depth)).Text}, {chance.Below(4)})", Level.Primary, wanted)),
            new("items", 0.6, () => Find(b, path => path.Type.Kind is Kind.HashSet or Kind.Queue && path.Type.Of[0] == of) is { } from ? new Ex($"{from.Text}.Items()", Level.Primary, wanted) : null),
            new("pairs", 0.6, () =>
            {
                if (Find(b, path => path.Type.Kind == Kind.Dictionary) is not { } map) return null;
                var name = b.NewName("x");
                var made = InLambda(b, [new($"{name}.Key", map.Type.Of[0]), new($"{name}.Value", map.Type.Of[1])], () => Exactly(b, of, Less(depth)));
                var typeArguments = LosesMaybe(of) ? $"<({map.Type.Of[0]} Key, {map.Type.Of[1]} Value), {of}>" : "";
                return new Ex($"{map.Text}.Pairs().Select{typeArguments}({name} => {Commas([made])})", Level.Primary, wanted);
            }),
        ];
        if (of.Kind == Kind.Enum) forms.Add(new("all names", 0.5, () => new Ex($"Enum.GetValues<{of}>()", Level.Primary, wanted)));
        if (of.Kind == Kind.String) forms.Add(new("characters", 0.5, () => new Ex($"{Receiver(Exactly(b, types.String, Less(depth)))}.{chance.Pick<string>(["Chars()", "SplitBy(\" \")", "SplitBy(\"a\")"])}", Level.Primary, wanted)));
        return forms;
    }

    // It runs once for each item of a list, or so.
    static T InLambda<T>(Body b, IEnumerable<Variable> takes, Func<T> inside)
    {
        var self = b.This;
        // A lambda can not keep a value as `this`.
        if (self is { Kind: Kind.Value or Kind.Union }) b.This = null;
        var made = Often(b, 6, () => Scoped(b, takes, inside));
        b.This = self;
        return made;
    }
}
