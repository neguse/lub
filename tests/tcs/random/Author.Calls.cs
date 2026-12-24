namespace RandomTests;

// Calls of the methods that the program has itself.
sealed partial class Author
{
    // How often a method may call itself.
    const int MostCalls = 2;

    // A call that gives this, or one that gives nothing.
    Ex? CallFor(Body b, Type? wanted, int depth)
    {
        List<(Method Method, Dictionary<Type, Type> Meanings)> all = [];
        foreach (var method in methods)
        {
            if (method.Kind == MethodKind.Operator || !CanCall(b, method)) continue;
            Dictionary<Type, Type> meanings = [];
            if (wanted == null ? method.Result == null : method.Result != null && Types.Fits(method.Result, wanted, meanings, [.. method.AllVariables])) all.Add((method, meanings));
        }
        if (all.Count == 0) return null;
        var (one, known) = all[chance.Weighted([.. all.Select(pair => WeightOf(pair.Method))])];
        return Call(b, one, known, depth);
    }

    // A call that sets what is read beside it.
    Ex? Changing(Body b, Type wanted, int depth)
    {
        if (b.Near is not { } near) return null;
        var root = RootOf(near);
        var all = methods.Where(one => one.Result != null && (one.Result == wanted || one.Result.IsNumber && wanted.IsNumber) && CanCall(b, one) && ComesTo(one).Any(own => own.Sets?.Name == root)).ToArray();
        if (all.Length == 0 || Call(b, all[chance.Weighted([.. all.Select(one => one.Kind == MethodKind.Asked ? 4.0 : 1)])], [], depth) is not { } call) return null;
        return call.Natural == wanted ? call : new($"({wanted}){call.Text}", Level.Unary, wanted);
    }

    // The static or the field that a path begins with.
    string RootOf(string path)
    {
        var words = path.Split('.', '[');
        var at = words[0] == "this" && words.Length > 1 ? 1 : 0;
        if (at + 1 < words.Length && declared.Any(one => one.Name == words[at])) at++;
        return words[at];
    }

    // The path to something that a call can set.
    string? SomeSet(Body b, Type? wanted = null)
    {
        var all = methods.Where(one => one.Sets != null && (wanted == null || one.Sets.Type == wanted) && CanCall(b, one) && (one.Owner == b.In || one.Owner.Statics.Any(field => field.Name == one.Sets.Name && field.IsPublic))).ToArray();
        if (all.Length == 0) return null;
        var set = chance.Pick(all);
        return set.Owner == b.In ? set.Sets!.Name : $"{set.Owner.Name}.{set.Sets!.Name}";
    }

    // A call of any method whose result nobody needs.
    Ex? AnyCall(Body b, int depth)
    {
        var all = methods.Where(method => method.Kind != MethodKind.Operator && CanCall(b, method)).ToArray();
        return all.Length == 0 ? null : Call(b, all[chance.Weighted([.. all.Select(WeightOf)])], [], depth);
    }

    readonly HashSet<Method> called = [];
    readonly HashSet<Method> calledFirst = [];

    // What nobody calls says nothing.
    double WeightOf(Method method) => called.Contains(method) ? 1 : 5;

    void AddCall(Body b, Method method)
    {
        called.Add(method);
        (b.Method?.Calls ?? calledFirst).Add(method);
        if (method.Cost is { } cost) b.Cost += b.Times * cost;
        else b.Calls++;
    }

    // Those that run when this one is called.
    IEnumerable<Method> ComesTo(Method method) => method.Kind == MethodKind.Asked ? methods.Where(one => one.Kind == MethodKind.Instance && one.Name == method.Name) : [method];

    // The methods that these can come to.
    HashSet<Method> ReachedFrom(IEnumerable<Method> first)
    {
        HashSet<Method> reached = [];
        Queue<Method> open = new(first);
        while (open.TryDequeue(out var method))
            if (reached.Add(method))
                foreach (var next in method.Kind == MethodKind.Asked ? ComesTo(method) : method.Calls) open.Enqueue(next);
        return reached;
    }

    bool CanCall(Body b, Method method)
    {
        if (!method.IsPublic && b.In != method.Owner) return false;
        if (method.Cost is { } cost) return b.Cost + b.Times * cost <= b.Most;
        // Only by itself, and then not often.
        return method == b.Method && method.IsRecursive && b.Times <= 1 && b.Calls < MostCalls;
    }

    // null when the types that it is asked for do not go together.
    Ex? Call(Body b, Method method, Dictionary<Type, Type> meanings, int depth)
    {
        // With other types in the places of its T's, it would need ever more of them.
        if (method == b.Method && method.AllVariables.Any(variable => !meanings.TryAdd(variable, variable) && meanings[variable] != variable)) return null;
        var self = types.Of(method.Owner);
        if (self.IsOpen)
        {
            // An object of this type may be there already.
            if (method.HasThis && Find(b, path => path.Type.Declared == method.Owner && Agrees(method.Owner.Variables, path.Type.Of, meanings)) is { } there)
                foreach (var (variable, type) in method.Owner.Variables.Zip(there.Type.Of)) meanings[variable] = type;
            foreach (var (variable, other) in method.Owner.Variables.Zip(OfOther(method.Owner).Of)) meanings.TryAdd(variable, other);
            self = types.With(self, meanings);
            // Nobody could say later what the T's of this method must not be.
            var isOther = self.Kind == Kind.Union && self.IsOpen && self != types.Of(b.In!);
            if (self.Declared == null || isOther || !HasOtherCases(self)) return null;
        }
        AddCall(b, method);
        foreach (var variable in method.Variables) meanings.TryAdd(variable, chance.Is(0.2) && Find(b, path => path.Type.Kind == Kind.Variable) is { } open ? open.Type : SomeArgument());

        // Without type arguments, what is handed over has to say what they are.
        var isInferred = method.Variables.Count > 0 && method.Variables.All(variable => method.Parameters.Any(part => Says(part.Type, variable))) && !method.Variables.Any(variable => LosesMaybe(meanings[variable])) && chance.Is(0.6);
        var typeArguments = method.Variables.Count == 0 || isInferred ? "" : $"<{string.Join(", ", method.Variables.Select(variable => meanings[variable]))}>";
        // Whether an argument may set what the method is called on.
        var setsThis = false;
        Ex Argument(Part part)
        {
            var type = types.With(part.Type, meanings);
            if (method.IsRecursive && part == method.Parameters[0])
                return method == b.Method ? new($"{part.Name} - 1", Level.Additive, types.Int) : new($"{chance.Below(4)}", Level.Primary, types.Int);
            if (type.Kind == Kind.Func) return FuncFor(b, type, depth);
            if (setsThis && chance.Is(0.7) && Changing(b, type, Less(depth)) is { } changing) return changing;
            return Make(b, type, Less(depth), isInferred);
        }

        IReadOnlyList<Part> parameters = method.Parameters;
        string begin;
        string? given = null;
        if (method.HasThis && b.This == self && chance.Is(0.6)) begin = chance.Is(0.2) ? "this." : "";
        else if (method.HasThis)
        {
            var near = b.Near;
            setsThis = method.Owner.Kind != Kind.Class;
            if (setsThis) b.Near = SomeSet(b, self) ?? near;
            var receiver = Receiver(Exactly(b, self, Less(depth)));
            if (setsThis) b.Near = receiver;
            given = Arguments(parameters, Argument);
            b.Near = near;
            begin = $"{(CanBeSet(method, receiver, given) ? Compiler.MaySet : "")}{receiver}.";
        }
        else if (method.Kind == MethodKind.Extension && chance.Is(0.7))
        {
            begin = $"{Receiver(Exact(Argument(parameters[0]), types.With(parameters[0].Type, meanings)))}.";
            parameters = method.Parameters[1..];
        }
        else begin = b.In == method.Owner && !self.IsOpen && self.Of.Count == 0 && chance.Is(0.7) ? "" : $"{self}.";
        return new($"{begin}{method.Name}{typeArguments}({given ?? Arguments(parameters, Argument)})", Level.Primary, method.Result == null ? null : types.With(method.Result, meanings));
    }

    // Whether something may set the place that the method is called on before the method is done. tcs refuses that, and has to refuse nothing else.
    // What the arguments call is not known here.
    bool CanBeSet(Method method, string receiver, string arguments)
    {
        if (method.Owner.Kind == Kind.Class || !char.IsLetterOrDigit(receiver[^1])) return false;
        var words = Words().Matches(receiver).Select(word => word.Value).ToHashSet();
        return arguments.Any(one => !char.IsLetterOrDigit(one) && one != '.') || method.Parameters.Any(part => part.Type.Kind == Kind.Func) || ReachedFrom([method]).Any(one => one.Assigned.Overlaps(words));
    }

    static bool Agrees(IReadOnlyList<Type> variables, IReadOnlyList<Type> of, Dictionary<Type, Type> meanings) =>
        variables.Zip(of).All(pair => !meanings.TryGetValue(pair.First, out var meaning) || meaning == pair.Second);

    // Whether an argument for a parameter of this type says what the variable is.
    static bool Says(Type type, Type variable) => type == variable || (type.Kind == Kind.Func ? type.Of[^1] == variable : type.Of.Any(one => Says(one, variable)));

    Ex FuncFor(Body b, Type type, int depth)
    {
        var same = b.Variables.Where(one => one.Type == type).ToArray();
        if (same.Length > 0 && chance.Is(0.6)) return new(chance.Pick(same).Name, Level.Primary, type);
        return new(Lambda(b, [.. type.Of.SkipLast(1)], type.Of[^1], depth), Level.Primary, type);
    }

    Ex? WithOperator(Body b, Type wanted, int depth)
    {
        var all = methods.Where(method => method.Kind == MethodKind.Operator && method.Result == wanted && CanCall(b, method)).ToArray();
        if (all.Length == 0) return null;
        var one = chance.Pick(all);
        AddCall(b, one);
        if (one.Parameters.Count == 1) return new Ex($"-{Negated(In(Exactly(b, one.Parameters[0].Type, Less(depth)), Level.Unary))}", Level.Unary, wanted);
        var level = one.Name is "+" or "-" ? Level.Additive : Level.Multiplicative;
        return new Ex($"{In(Exactly(b, one.Parameters[0].Type, Less(depth)), level)} {one.Name} {In(Exactly(b, one.Parameters[1].Type, Less(depth)), level + 1)}", level, wanted);
    }
}
