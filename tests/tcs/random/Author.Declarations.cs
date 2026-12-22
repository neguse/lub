namespace RandomTests;

// What the program declares, and the program as a whole.
sealed partial class Author
{
    static readonly string[] Animals = ["Ant", "Bat", "Cat", "Dog", "Elk", "Fox", "Gnu"];

    Declared game = null!;

    string WriteAll()
    {
        DeclareTypes();
        DeclareMethods();
        WriteBodies();
        return Print();
    }

    // ---- Types

    Declared Declare(Kind kind, string name, int variables = 0, bool isStatic = false)
    {
        var one = new Declared(kind, name, declared.Count, [.. Enumerable.Range(1, variables).Select(number => types.Variable($"T{name}{(variables == 1 ? "" : number)}"))], isStatic);
        declared.Add(one);
        return one;
    }

    void DeclareTypes()
    {
        for (var left = chance.From(1, 2); left > 0; left--)
        {
            var one = Declare(Kind.Enum, $"E{left}");
            one.Names.AddRange(chance.Mixed(Animals).Take(chance.From(1, 6)));
            constants.UnionWith([one.Name, .. one.Names]);
        }
        List<Declared> interfaces = [];
        for (var left = chance.From(0, 2); left > 0; left--) interfaces.Add(Declare(Kind.Interface, $"I{left}"));
        List<(Kind Kind, int Variables)> all =
        [
            .. Enumerable.Repeat((Kind.Value, 0), chance.From(2, 5)),
            .. Enumerable.Repeat((Kind.Union, 0), chance.From(1, 2)),
            .. Enumerable.Repeat((Kind.Class, 0), chance.From(1, 3)),
        ];
        if (chance.Is(0.4)) all.Add((Kind.Value, chance.From(1, 2)));
        if (chance.Is(0.35)) all.Add((Kind.Class, 1));
        if (chance.Is(0.25)) all.Add((Kind.Union, 1));
        var number = 0;
        foreach (var (kind, variables) in chance.Mixed(all))
        {
            var one = Declare(kind, $"{kind.ToString()[0]}{++number}", variables);
            if (kind == Kind.Value) AddParts(one, chance.Weighted([4, 15, 25, 20, 9, 7, 5, 5, 5, 5]));
            if (kind == Kind.Union) AddCases(one);
            if (kind == Kind.Class && variables == 0)
                foreach (var asked in interfaces)
                    if (chance.Is(0.6)) one.Interfaces.Add(types.Of(asked));
            if (kind == Kind.Class) AddFields(one, chance.From(1, 6));
        }
        // A case can also be a value that holds the union again.
        foreach (var union in declared.Where(one => one.Kind == Kind.Union && one.Variables.Count == 0).ToArray())
            foreach (var type in declared.Where(one => one.Order > union.Order && one.Kind is Kind.Value or Kind.Class && one.Variables.Count == 0).ToArray())
                if (chance.Is(0.5) && union.Cases.Count < 6) AddCase(union, types.Of(type));
        hasAllTypes = true;
        // Nobody implements it.
        declared.RemoveAll(one => one.Kind == Kind.Interface && !ClassesOf(types.Of(one)).Any());
        for (var left = chance.From(1, 2); left > 0; left--) Declare(Kind.Class, $"S{left}", 0, true);
        game = Declare(Kind.Class, "Game");
        AddFields(game, chance.From(2, 6), true);
        foreach (var one in declared)
        {
            // Now all types are there, and values of them can be made.
            for (var i = 0; i < one.Parts.Count; i++)
                if (one.Parts[i].Initial == "") one.Parts[i] = one.Parts[i] with { Initial = Literal(one.Parts[i].Type, 2, one.Order).Text };
            if (one.Kind is Kind.Enum or Kind.Interface || one.Variables.Count > 0) continue;
            AddStatics(one, one.IsStatic ? chance.From(1, 5) : one.Kind == Kind.Class ? chance.Below(3) : 0);
        }
    }

    bool hasAllTypes = false;

    // A type for something that is held by what has this order, or by nothing that is declared.
    Type AnyType(int depth, int before)
    {
        if (depth > 0 && chance.Is(0.4))
        {
            Type Inside(int limit) => AnyType(depth - 1, limit);
            switch (chance.Weighted([3, 3, 1, 0.6, 0.5, 0.5]))
            {
                case 0:
                    var of = Inside(before);
                    return of.Kind == Kind.Maybe ? of : types.Maybe(of);
                case 1: return types.List(Inside(int.MaxValue));
                case 2: return types.Dictionary(KeyType(before), Inside(int.MaxValue));
                case 3: return types.HashSet(KeyType(before));
                case 4: return types.Queue(Inside(int.MaxValue));
                default:
                    var cell = Inside(before);
                    return types.Grid(cell);
            }
        }
        if (chance.Is(0.5))
        {
            Declared[] all = [.. declared.Where(one => !one.IsStatic && one != game && (one.Kind == Kind.Interface ? IsBefore(types.Of(one), before) : one.Order < before))];
            if (all.Length > 0)
            {
                var one = chance.Pick(all);
                return one.Variables.Count == 0 ? types.Of(one) : OfOther(one);
            }
        }
        return chance.Pick<Type>([types.Int, types.Int, types.Int, types.Bool, types.Byte, types.Long, types.Float, types.Float, types.Double, types.String, types.String]);
    }

    Type KeyType(int before)
    {
        for (var left = 5; left > 0; left--)
        {
            var type = AnyType(0, before);
            // A union gets more cases until all types are there.
            if (types.IsKey(type) && (hasAllTypes || !types.HoldsUnion(type))) return type;
        }
        return types.Int;
    }

    // What a T can stand for anywhere: also for a case of a union.
    Type SomeArgument() => chance.Below(4) switch
    {
        0 when declared.Where(one => one.Kind is Kind.Enum or Kind.Value && one.Variables.Count == 0).ToArray() is { Length: > 0 } values => types.Of(chance.Pick(values)),
        1 when declared.Where(one => one.Kind is Kind.Class && one.Variables.Count == 0 && !one.IsStatic && one != game).ToArray() is { Length: > 0 } classes => types.Of(chance.Pick(classes)),
        2 => types.List(chance.Pick<Type>([types.Int, types.String])),
        _ => chance.Pick<Type>([types.Int, types.String, types.Long, types.Double, types.Bool, types.Byte]),
    };

    // The generic type with something in the places of its variables. The order says that its own cases do not have it.
    Type OfOther(Declared one)
    {
        for (var left = 20; left > 0; left--)
        {
            var type = types.Of(one, [.. one.Variables.Select(_ => SomeArgument())]);
            if (type.Of.Any(argument => argument.Declared is { } inner && inner.Order > one.Order)) continue;
            if (HasOtherCases(type)) return type;
        }
        return types.Int;
    }

    // Whether all its cases can be cases, and no type is one twice: List<string?> is no other type than List<string>.
    bool HasOtherCases(Type type) => type.Kind != Kind.Union
        || types.CasesOf(type).All(one => one.Kind is not (Kind.Maybe or Kind.Interface)) && types.CasesOf(type).DistinctBy(one => one.ToString().Replace("?", "")).Count() == type.Declared!.Cases.Count;

    string PartName(Declared owner, Type type, int number)
    {
        // `E1.Bat` is a name of the enum also where E1 is a part.
        if (type.Declared is { } own && type.Of.Count == 0 && chance.Is(0.1) && own != owner && owner.Parts.All(part => part.Name != type.Name)) return type.Name;
        return $"{(char)('A' + number)}";
    }

    void AddParts(Declared one, int count)
    {
        foreach (var variable in one.Variables) one.Parts.Add(new($"{(char)('A' + one.Parts.Count)}", variable));
        while (one.Parts.Count < count)
        {
            // A union that is there already makes this one of its cases, or so.
            var unions = declared.Where(other => other.Kind == Kind.Union && other.Order < one.Order && other.Variables.Count == 0).ToArray();
            var type = unions.Length > 0 && chance.Is(0.15) ? types.Of(chance.Pick(unions))
                : one.Variables.Count > 0 && chance.Is(0.3) ? types.List(chance.Pick(one.Variables))
                : AnyType(1, one.Order);
            one.Parts.Add(new(PartName(one, type, one.Parts.Count), type));
        }
        for (var i = one.Parts.Count - 1; i >= 0 && chance.Is(0.3) && Default(one.Parts[i].Type) is { } text; i--) one.Parts[i] = one.Parts[i] with { Initial = text };
    }

    // What can stand behind the = of a parameter.
    string? Default(Type type)
    {
        if (type.Kind is >= Kind.Bool and <= Kind.Enum) return Literal(type, 0).Text;
        if (type.Kind != Kind.Maybe) return null;
        return type.Of[0].Kind is >= Kind.Bool and <= Kind.Enum && chance.Is(0.5) ? Literal(type.Of[0], 0).Text : "null";
    }

    bool AddCase(Declared union, Type type)
    {
        string Plain(Type one) => one.Name.Replace("?", "");
        if (type.Kind is Kind.Maybe or Kind.Interface || type.Declared == union || union.Cases.Any(one => Plain(one) == Plain(type))) return false;
        // With something in the places of its T's that is another case, it could not be there itself.
        if (union.Variables.Count > 0 && type.Name.Contains($"{union.Name}<")) return false;
        union.Cases.Add(type);
        return true;
    }

    void AddCases(Declared union)
    {
        for (var count = chance.From(1, 4); union.Cases.Count < count || union.Cases.Count == 0;) AddCase(union, AnyType(1, union.Order));
        foreach (var variable in union.Variables) AddCase(union, variable);
        while (union.Cases.Count < 2) AddCase(union, AnyType(1, union.Order));
    }

    void AddFields(Declared one, int count, bool hasAllInitial = false)
    {
        foreach (var variable in one.Variables) one.Parts.Add(new($"{(char)('A' + one.Parts.Count)}", variable));
        count += one.Variables.Count;
        while (one.Parts.Count < count)
        {
            var type = one.Variables.Count > 0 && chance.Is(0.4) ? types.List(chance.Pick(one.Variables)) : AnyType(2, one.Order);
            // Another object of its own class, or of a later one.
            if (chance.Is(0.15) && one.Variables.Count == 0 && !hasAllInitial) type = types.Maybe(types.Of(one));
            var hasInitial = !type.IsOpen && (hasAllInitial || chance.Is(0.65));
            one.Parts.Add(new(PartName(one, type, one.Parts.Count), type, hasInitial ? "" : null, !hasInitial || one.Variables.Count > 0 || chance.Is(0.85)));
        }
    }

    void AddStatics(Declared one, int count)
    {
        for (var i = 0; i < count; i++)
        {
            // Rather one with methods, that may run while something sets it.
            Declared[] values = chance.Is(0.35) ? [.. declared.Where(one => one.Kind is Kind.Value or Kind.Union && one.Variables.Count == 0)] : [];
            var type = values.Length > 0 ? types.Of(chance.Pick(values)) : AnyType(2, int.MaxValue);
            var name = $"{one.Name}{(char)('a' + i)}";
            var isConst = type.Kind is >= Kind.Bool and <= Kind.Enum;
            var isReadonly = chance.Is(0.2);
            var text = Literal(type, 2);
            if (isReadonly && isConst && type.Kind == Kind.Int && chance.Is(0.8))
            {
                var whole = Whole(type, 2);
                one.Statics.Add(new(name, type, whole.Text, true, true));
                constants.UnionWith([one.Name, name]);
                named = new($"{one.Name}.{name}", Level.Primary, whole.Value);
                continue;
            }
            if (isReadonly && isConst) constants.UnionWith([one.Name, name]);
            one.Statics.Add(new(name, type, text.Text, isReadonly, chance.Is(0.8)));
        }
    }

    // ---- Methods

    int methodNumber;

    void DeclareMethods()
    {
        foreach (var one in declared.ToArray())
        {
            var (least, most) = one.Kind switch { Kind.Enum => (0, 0), Kind.Interface => (1, 2), _ => one.IsStatic ? (1, 5) : (0, 2) };
            for (var left = chance.From(least, most); left > 0; left--) AddMethod(one);
            if (one.Kind == Kind.Value && one.Variables.Count == 0 && one.Parts.Count > 0)
                foreach (var sign in chance.Mixed<string>(["+", "-", "*", "/", "%"]).Take(chance.Is(0.5) ? 0 : chance.From(1, 3))) AddOperator(one, sign);
        }
        foreach (var one in declared.Where(one => one.Interfaces.Count > 0))
            foreach (var asked in one.Interfaces)
                foreach (var method in methods.Where(method => method.Owner == asked.Declared).ToArray())
                    Add(new Method { Name = method.Name, Kind = MethodKind.Instance, Owner = one, Parameters = [.. method.Parameters], Result = method.Result, Sets = chance.Is(0.5) ? SomeSet(one, true) : null });
    }

    Method Add(Method method)
    {
        methods.Add(method);
        method.Owner.Methods.Add(method);
        return method;
    }

    void AddMethod(Declared owner)
    {
        var name = $"F{++methodNumber}";
        var kind = owner.Kind == Kind.Interface ? MethodKind.Asked
            : owner.IsStatic ? chance.Is(0.25) ? MethodKind.Extension : MethodKind.Static
            : chance.Is(0.2) ? MethodKind.Static : MethodKind.Instance;
        IReadOnlyList<Type> own = kind != MethodKind.Asked && chance.Is(0.25) ? [.. Enumerable.Range(1, chance.From(1, 2)).Select(number => types.Variable($"T{name}{(number == 1 ? "" : "b")}"))] : [];
        var method = new Method { Name = name, Kind = kind, Owner = owner, Variables = own, Result = null, IsPublic = kind == MethodKind.Asked || chance.Is(0.85) };
        Type[] open = [.. method.AllVariables];
        Type AnyOpen() => open.Length == 0 || chance.Is(0.5) ? AnyType(1, int.MaxValue)
            : chance.Below(5) switch
            {
                0 or 1 => chance.Pick(open),
                2 => types.List(chance.Pick(open)),
                3 => types.Dictionary(types.Int, chance.Pick(open)),
                _ => declared.Where(one => one.Variables.Count > 0 && one.Kind == Kind.Value).ToArray() is { Length: > 0 } pairs && chance.Pick(pairs) is var pair
                    ? types.Of(pair, [.. pair.Variables.Select(_ => chance.Pick(open))]) : chance.Pick(open),
            };
        Part Next(Type type) => new($"p{method.Parameters.Count + 1}", type);
        method.Result = chance.Is(0.2) ? null : AnyOpen();
        if (kind != MethodKind.Asked && chance.Is(0.35)) method.Sets = SomeSet(owner, kind == MethodKind.Instance);
        if (method.Sets is { } set) method.Result = set.Type.IsNumber || chance.Is(0.5) ? set.Type : chance.Pick(types.Numbers);
        if (kind == MethodKind.Extension)
        {
            // No type that .NET knows a member of that name for: the names here are all new ones.
            var of = AnyOpen();
            method.Parameters.Add(Next(of.Kind == Kind.Variable ? types.List(of) : of));
        }
        else if (kind != MethodKind.Asked && chance.Is(0.15))
        {
            method.IsRecursive = true;
            method.Parameters.Add(new("deep", types.Int));
        }
        // Whatever needs a T can take this one.
        foreach (var variable in open) method.Parameters.Add(Next(variable));
        for (var left = chance.Weighted([3, 4, 3, 2, 1]); left > 0; left--)
            method.Parameters.Add(Next(kind != MethodKind.Asked && chance.Is(0.15) ? types.Func([.. Enumerable.Range(0, chance.From(1, 3)).Select(_ => AnyOpen())]) : AnyOpen()));
        if (kind is not MethodKind.Asked && method.Sets == null && chance.Is(0.12))
            method.Result = types.Tuple([.. Enumerable.Range(0, chance.From(2, 3)).Select(_ => AnyOpen())], ["Low", "High", "More"]) is var tuple && tuple.Of.Count == 3 ? tuple : types.Tuple(tuple.Of, ["Low", "High"]);
        if (kind != MethodKind.Asked)
            for (var i = method.Parameters.Count - 1; i > 0 && chance.Is(0.3) && Default(method.Parameters[i].Type) is { } text; i--) method.Parameters[i] = method.Parameters[i] with { Initial = text };
        Add(method);
    }

    // Rather a number: two values of it are seldom the same. Or what has methods: they may run on it.
    Part? SomeSet(Declared owner, bool hasThis)
    {
        List<Part> all = [.. owner.Statics.Where(one => !one.IsReadonly).Select(one => new Part(one.Name, one.Type))];
        if (hasThis && owner.Kind == Kind.Class) all.AddRange(owner.Parts.Where(one => !one.Type.IsOpen));
        return all.Count == 0 ? null : all[chance.Weighted([.. all.Select(one => one.Type.IsNumber || one.Type.Kind is Kind.Value or Kind.Union ? 3.0 : 1)])];
    }

    void AddOperator(Declared owner, string sign)
    {
        var self = types.Of(owner);
        List<Part> parameters = sign == "-" && chance.Is(0.4) ? [new("a", self)]
            : chance.Below(4) switch
            {
                0 => [new("a", self), new("b", chance.Pick(types.Numbers))],
                1 => [new("a", chance.Pick(types.Numbers)), new("b", self)],
                _ => [new("a", self), new("b", self)],
            };
        Add(new Method { Name = sign, Kind = MethodKind.Operator, Owner = owner, Parameters = parameters, Result = chance.Is(0.85) ? self : AnyType(1, int.MaxValue) });
    }

    // ---- Bodies

    void WriteBodies()
    {
        foreach (var method in chance.Mixed(methods.Where(one => one.Kind != MethodKind.Asked)))
        {
            WriteBody(method);
            foreach (var asked in methods.Where(one => one.Kind == MethodKind.Asked && one.Cost == null).ToArray())
            {
                var all = methods.Where(one => one.Kind == MethodKind.Instance && one.Name == asked.Name).ToArray();
                if (all.All(one => one.Cost != null)) asked.Cost = all.Max(one => one.Cost);
            }
        }
        Entry("Init", chance.From(1, 4), "void Init()", []);
        Entry("Frame", chance.From(3, 8), "void Frame(float dt)", [new("dt", types.Float)]);
    }

    void WriteBody(Method method)
    {
        var b = new Body
        {
            In = method.Owner,
            This = method.HasThis ? types.Of(method.Owner) : null,
            Result = method.Result,
            Method = method,
            Open = [.. method.AllVariables],
            Most = chance.Pick<double>([20, 60, 150, 400]),
        };
        foreach (var part in method.Parameters) b.Variables.Add(new(part.Name, part.Type, part.Type.Kind != Kind.Func && part.Name != "deep"));
        var isStatic = !method.HasThis;
        var head = $"    {(method.IsPublic ? "public " : "")}{(isStatic ? "static " : "")}{(object?)method.Result ?? "void"} {(method.Kind == MethodKind.Operator ? $"operator {method.Name}" : method.Name)}"
            + $"{(method.Variables.Count == 0 ? "" : $"<{string.Join(", ", method.Variables)}>")}({(method.Kind == MethodKind.Extension ? "this " : "")}{Parameters(method.Parameters)})";
        if (!method.IsRecursive && method.Sets == null && chance.Is(0.3) && (method.Result == null ? CallFor(b, null, 3) : Make(b, method.Result, chance.From(2, 4))) is { } short_)
        {
            method.Lines.Add($"{head} => {short_.Text};");
            method.Cost = b.Cost;
            return;
        }
        method.Lines.Add(head);
        method.Lines.Add("    {");
        b.Indent = 2;
        b.Lines = method.Lines;
        if (method.IsRecursive)
        {
            // Here it must not call itself.
            b.Calls = MostCalls;
            b.Say($"if (deep <= 0) return{(method.Result == null ? "" : $" {Make(b, method.Result, 1).Text}")};");
            b.Calls = 0;
        }
        if (method.Sets is { } set)
        {
            b.Near = set.Name;
            method.Assigned.Add(set.Name);
            if (set.Type.IsNumber && set.Type.Kind != Kind.Byte && chance.Is(0.5)) b.Say($"{set.Name} {chance.Pick<string>(["+=", "-=", "*="])} {Exactly(b, set.Type, 2).Text};");
            else b.Say($"{set.Name} = {Make(b, set.Type, 3).Text};");
        }
        var goesOn = Statements(b, chance.From(1, 6), 3);
        // What stands in the place of a value may have changed on the way.
        if (goesOn && method.HasThis && method.Owner.Kind != Kind.Class && CanSay(types.Of(method.Owner)) && chance.Is(0.5)) SayValues(b, [new("this", types.Of(method.Owner))]);
        if (goesOn && method.Result != null) b.Say($"return {Make(b, method.Result, chance.From(1, 4)).Text};");
        method.Lines.Add("    }");
        method.Cost = b.Cost * (b.Calls == 0 ? 1 : b.Calls == 1 ? 4 : 12);
    }

    string Parameters(IReadOnlyList<Part> all) => string.Join(", ", all.Select(part => $"{part.Type} {part.Name}{(part.Initial == null ? "" : $" = {part.Initial}")}"));

    readonly List<string> entries = [];

    void Entry(string name, int count, string head, IReadOnlyList<Variable> variables)
    {
        var b = new Body { In = game, This = types.Of(game), Result = null, Most = 2500, Indent = 2, Lines = entries };
        b.Variables.AddRange(variables);
        entries.Add($"    public {head}");
        entries.Add("    {");
        b.Say($"Aid.Begin(\"{name}\");");
        if (name == "Frame")
        {
            // What the frame before has left, also when a bug ended it.
            foreach (var part in game.Parts) b.Say($"Aid.Say($\"{part.Name} {Piece(part.Type, new($"this.{part.Name}", Level.Primary, part.Type))}\");");
            foreach (var one in declared)
                if (one.Statics.Any(field => !field.IsReadonly)) b.Say($"{one.Name}.State();");
        }
        if (name == "Frame")
        {
            // A call that stands somewhere may never run. These do. The last ones were written with calls of those before them.
            foreach (var method in methods.Where(one => one.Kind != MethodKind.Operator).Reverse())
                if (CanCall(b, method) && Call(b, method, [], 2) is { } call) b.Say($"{(method.Result == null ? "" : "_ = ")}{call.Text};");
            b.Most *= 2;
        }
        Statements(b, count, 3);
        b.Say("Aid.End();");
        entries.Add("    }");
    }

    // ---- Showing values

    readonly Dictionary<Type, string> shows = [];
    readonly Queue<Type> notShown = [];

    // The function that makes a text of a value that has none.
    string Show(Type type)
    {
        if (!shows.TryGetValue(type, out var name))
        {
            name = string.Join("_", type.Name.Replace("?", " or null").Split([' ', '<', '>', ',', '(', ')'], StringSplitOptions.RemoveEmptyEntries)) + $"_{shows.Count}";
            shows[type] = name;
            notShown.Enqueue(type);
        }
        return $"Show.{name}";
    }

    string Inside(Type type, string e) => $"{{{(types.IsShown(type) ? e : $"{Show(type)}({e}, deep - 1)")}}}";

    string AsText(Type type, string e) => type.Kind == Kind.String ? e : types.IsShown(type) ? $"$\"{{{e}}}\"" : $"{Show(type)}({e}, deep - 1)";

    IEnumerable<string> ShowLines(Type type)
    {
        var head = $"    public static string {shows[type]}({type} x, int deep)";
        string Listed(string items, Type of) => $"$\"[{{{items}.Select(y => {AsText(of, "y")}).Join(\", \")}}]\"";
        string Parts(string of, IEnumerable<Part> parts) => $"$\"{type.Declared!.Name}({string.Join(", ", parts.Select(part => Inside(part.Type, $"{of}{part.Name}")))})\"";
        if (type.Kind == Kind.Grid)
            return
            [
                head, "    {", "        var text = \"\";",
                "        for (var y = 0; y < x.Height(); y++)", "        {",
                $"            for (var at = 0; at < x.Width(); at++) text = $\"{{text}} {Inside(type.Of[0], "x[at, y]")}\";", "        }",
                "        return text;", "    }",
            ];
        var made = type.Kind switch
        {
            Kind.List => Listed("x", type.Of[0]),
            Kind.HashSet or Kind.Queue => Listed("x.Items()", type.Of[0]),
            Kind.Dictionary => $"$\"[{{x.Pairs().Select(y => $\"{Inside(type.Of[0], "y.Key")}: {Inside(type.Of[1], "y.Value")}\").Join(\", \")}}]\"",
            Kind.Maybe => $"x is {{ }} y ? {AsText(type.Of[0], "y")} : \"-\"",
            Kind.Union => $"x switch {{ {string.Join(", ", types.CasesOf(type).Select((one, number) => $"{one} x{number} => $\"{number}:{Inside(one, $"x{number}")}\""))} }}",
            Kind.Interface => "x.Told(deep)",
            Kind.Class when type.Of.Count == 0 => "x.Told(deep)",
            _ => Parts("x.", types.PartsOf(type)),
        };
        return [$"{head} => deep <= 0 ? \"...\" : {made};"];
    }

    IEnumerable<string> ToldLines(Declared one) =>
        [$"    public string Told(int deep) => deep <= 0 ? \"...\" : $\"{one.Name}({string.Join(", ", one.Parts.Select(part => Inside(part.Type, $"this.{part.Name}")))})\";"];

    // ---- The program

    string Print()
    {
        List<string> lines = ["using Help;", "", $"namespace {space};", ""];
        // What an interface asks for has to be there.
        var kept = ReachedFrom([.. calledFirst, .. methods.Where(one => one.Owner.Interfaces.Count > 0)]);
        foreach (var one in declared)
        {
            var name = one.Variables.Count == 0 ? one.Name : $"{one.Name}<{string.Join(", ", one.Variables)}>";
            List<string> members = [];
            foreach (var field in one.Statics)
            {
                members.Add($"    {(field.IsPublic ? "public " : "")}{(field.IsConst ? "const" : field.IsReadonly ? "static readonly" : "static")} {field.Type} {field.Name} = {field.Text};");
            }
            if (one.Kind == Kind.Class)
                members.AddRange(one.Parts.Select(part => $"    {(part.IsPublic ? "public " : "")}{(part.Initial == null ? "required " : "")}{part.Type} {part.Name}{(part.Initial == null ? "" : $" = {part.Initial}")};"));
            if (one.Statics.Any(field => !field.IsReadonly))
                members.AddRange(["    public static void State()", "    {",
                    .. one.Statics.Where(field => !field.IsReadonly).Select(field => $"        Aid.Say($\"{field.Name} {Piece(field.Type, new(field.Name, Level.Primary, field.Type))}\");"), "    }"]);
            foreach (var method in one.Methods)
                if (method.Kind == MethodKind.Asked) members.Add($"    {(object?)method.Result ?? "void"} {method.Name}({Parameters(method.Parameters)});");
                else if (kept.Contains(method)) members.AddRange(method.Lines);
            if (one.Kind == Kind.Interface) members.Add("    string Told(int deep);");
            if (one == game) members.AddRange(entries);
            if (one.Kind == Kind.Class && !one.IsStatic && one.Variables.Count == 0) members.AddRange(ToldLines(one));
            var head = one.Kind switch
            {
                Kind.Enum => $"enum {name} {{ {string.Join(", ", one.Names)} }}",
                Kind.Interface => $"interface {name}",
                Kind.Value => $"record struct {name}({Parameters(one.Parts)})",
                Kind.Union => $"union {name}({string.Join(", ", one.Cases)})",
                _ when one.IsStatic => $"static class {name}",
                _ => $"class {name}{(one == game ? " : IGame" : one.Interfaces.Count == 0 ? "" : $" : {string.Join(", ", one.Interfaces)}")}",
            };
            if (one.Kind == Kind.Enum) lines.Add(head);
            else if (members.Count == 0 && one.Kind is Kind.Value or Kind.Union) lines.Add($"{head};");
            else lines.AddRange([head, "{", .. members, "}"]);
            lines.Add("");
        }
        lines.AddRange(["static class Show", "{"]);
        while (notShown.TryDequeue(out var type)) lines.AddRange(ShowLines(type));
        lines.Add("}");
        return string.Join("\n", lines) + "\n";
    }
}
