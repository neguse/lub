namespace RandomTests;

// Statements, one on each line: where a bug stops the program is told by the line.
sealed partial class Author
{
    // Whether the program can come behind the statement.
    delegate bool? Statement();

    // So many statements and what they declare. Returns whether the program can come behind them.
    bool Statements(Body b, int count, int depth)
    {
        var first = b.Variables.Count;
        var goesOn = true;
        for (; count > 0 && goesOn; count--) goesOn = One(b, depth);
        // What was made here is seen before it is gone.
        if (goesOn && b.Variables.Count > first && chance.Is(0.7)) SayValues(b, [.. b.Variables.Skip(first).Where(one => CanSay(one.Type))]);
        b.Variables.RemoveRange(first, b.Variables.Count - first);
        return goesOn;
    }

    bool One(Body b, int depth)
    {
        b.Cost += b.Times;
        b.Near = chance.Is(0.25) ? SomeSet(b) : null;
        if (b.Cost > b.Most) return Simple(b);
        List<(string Name, double Weight, Statement Write)> forms =
        [
            ("local", 3, () => Local(b)),
            ("assign", 4, () => Assign(b)),
            ("compound", 2.5, () => Compound(b)),
            ("change a list", 2.5, () => ChangeItems(b)),
            ("call statement", 1.5, () => CallStatement(b)),
            ("say", 1.2, () => Say(b)),
            ("early out", 0.8, () => EarlyOut(b)),
            ("divide a tuple", 0.8, () => Divide(b)),
        ];
        if (depth > 0)
            forms.AddRange(
            [
                ("if", 2, () => If(b, depth)),
                ("switch statement", 1, () => SwitchStatement(b, depth)),
                ("for", 1, () => For(b, depth)),
                ("while", 0.8, () => While(b, depth)),
                ("foreach", 1.2, () => ForEach(b, depth)),
                ("block", 0.2, () => Nested(b, "", () => Statements(b, chance.From(1, 3), depth - 1))),
            ]);
        double[] weights = [.. forms.Select(form => form.Weight * Mood(form.Name))];
        for (var left = 5; left > 0 && weights.Sum() > 0; left--)
        {
            var number = chance.Weighted(weights);
            if (forms[number].Write() is { } goesOn)
            {
                Used.AddOrUpdate(forms[number].Name, 1, (_, count) => count + 1);
                return goesOn;
            }
            weights[number] = 0;
        }
        return Simple(b);
    }

    bool Simple(Body b)
    {
        Say(b);
        return true;
    }

    static bool Nested(Body b, string head, Func<bool> inside)
    {
        if (head != "") b.Say(head);
        b.Say("{");
        b.Indent++;
        var goesOn = inside();
        b.Indent--;
        b.Say("}");
        return goesOn;
    }

    // ---- What sets something

    bool? Local(Body b)
    {
        var type = SomeType(b);
        // Before its name is known: it is not in scope on the right side.
        var made = Make(b, type, chance.From(1, 4));
        var name = b.NewName("a");
        b.Say($"{(made.Natural == type && chance.Is(0.75) ? "var" : type)} {name} = {made.Text};");
        b.Variables.Add(new(name, type, true));
        return true;
    }

    // Something that can be set: what stands in a variable, or a field or an item of what an expression gives.
    Found? Place(Body b, Func<Type, bool> isWanted)
    {
        var place = SomePlace(b, isWanted);
        if (place is { } found) b.Method?.Assigned.Add(found.Text[(found.Text.LastIndexOf('.') + 1)..]);
        return place;
    }

    Found? SomePlace(Body b, Func<Type, bool> isWanted)
    {
        if (b.Carried is { } carried && isWanted(carried.Type) && chance.Is(0.3)) return new(carried.Name, carried.Type, true);
        if (chance.Is(0.65) && Find(b, path => path.IsSettable && isWanted(path.Type)) is { } path) return path;
        switch (chance.Below(3))
        {
            case 0:
                var item = SomeType(b, isWanted);
                return isWanted(item) ? Item(b, item, 2) : null;
            case 1:
                if (Find(b, one => one.Type.Kind == Kind.Class && types.PartsOf(one.Type).Any(part => part.IsPublic && isWanted(part.Type))) is not { } thing) return null;
                var fields = types.PartsOf(thing.Type).Where(part => part.IsPublic && isWanted(part.Type)).ToArray();
                var field = chance.Pick(fields);
                return new($"{Receiver(Exactly(b, thing.Type, 2))}.{field.Name}", field.Type, true);
            default:
                if (Find(b, one => one.Type.Kind == Kind.Grid && isWanted(one.Type.Of[0])) is not { } grid) return null;
                return new($"{grid.Text}[{InGrid(b, grid.Text, 2)}]", grid.Type.Of[0], true);
        }
    }

    static string If(Found place) => place.Guard == "" ? "" : $"if ({place.Guard}) ";

    bool? Assign(Body b)
    {
        if (Place(b, type => type.Kind is not Kind.Func) is not { } place) return null;
        b.Near = place.Text;
        // The old value decides about the new one, on one of the two ways.
        var made = place.Type.Kind == Kind.Bool && !place.Text.Contains(" is ") && chance.Is(0.5) && chance.Pick<string>(["&&", "||"]) is var sign
            ? new Ex($"{In(Condition(b, 2).Ex, Level.AndAlso)} {sign} {(chance.Is(0.5) ? "!" : "")}{place.Text}", sign == "&&" ? Level.AndAlso : Level.OrElse, types.Bool)
            // A method that reads the old value where its result goes.
            : (place.Type.Kind is Kind.Value or Kind.Union && chance.Is(0.35) ? CallFor(b, place.Type, 2) : null) ?? Make(b, place.Type, chance.From(1, 4));
        b.Say($"{If(place)}{place.Text} = {made.Text};");
        return true;
    }

    bool? Compound(Body b)
    {
        if (chance.Is(0.2) && methods.Where(one => one.Kind == MethodKind.Operator && one.Parameters.Count == 2 && one.Result == one.Parameters[0].Type && CanCall(b, one)).ToArray() is { Length: > 0 } operators)
        {
            var one = chance.Pick(operators);
            if (Place(b, type => type == one.Result) is not { } value) return null;
            AddCall(b, one);
            b.Say($"{If(value)}{value.Text} {one.Name}= {Exactly(b, one.Parameters[1].Type, 2).Text};");
            return true;
        }
        if (Place(b, type => type.IsNumber || type.Kind == Kind.Bool) is not { } place) return null;
        var type = place.Type;
        b.Near = place.Text;
        if (type.Kind == Kind.Bool) b.Say($"{If(place)}{place.Text} {chance.Pick<string>(["&=", "|=", "^="])} {Make(b, type, 2).Text};");
        else if (chance.Is(0.25)) b.Say($"{If(place)}{place.Text}{chance.Pick<string>(["++", "--"])};");
        else if (type.IsWhole && chance.Is(0.2)) b.Say($"{If(place)}{place.Text} {chance.Pick<string>(["<<=", ">>=", ">>>="])} {Exactly(b, types.Int, 2).Text};");
        else
        {
            var sign = chance.Pick<string>(type.IsWhole ? ["+=", "-=", "*=", "/=", "%=", "&=", "|=", "^="] : ["+=", "-=", "*=", "/=", "%="]);
            var from = Exactly(b, chance.Pick(types.Numbers.Where(one => one.Kind <= type.Kind).ToArray()), chance.From(1, 3));
            var by = from.Text;
            // A byte by a byte is an int, but `b += x` takes it back.
            if (type.IsWhole && sign is "/=" or "%=") by = IsConstant(from) || type.Kind == Kind.Byte ? chance.Pick<string>(["1", "2", "3", "7", "10"]) : $"({In(from, Level.Or)} | 1)";
            b.Say($"{If(place)}{place.Text} {sign} {by};");
        }
        return true;
    }

    bool? ChangeItems(Body b)
    {
        if (Find(b, path => path.Type.Kind is Kind.List or Kind.Dictionary or Kind.HashSet or Kind.Queue or Kind.Grid) is not { } place) return null;
        var (text, type) = (place.Text, place.Type);
        var of = type.Of[0];
        // Nothing grows without end.
        var guard = b.IsOnce && chance.Is(0.5) ? "" : $"if ({text}.Count < 9) ";
        string New(Type wanted) => Make(b, wanted, chance.From(1, 3)).Text;
        switch (type.Kind)
        {
            case Kind.List:
                switch (chance.Below(8))
                {
                    case 0 or 1:
                        b.Say($"{guard}{text}.Add({New(of)});");
                        break;
                    case 2:
                        b.Say($"{guard}{text}.Insert({(chance.Is(0.5) ? "0" : $"Aid.Place({Exactly(b, types.Int, 1).Text}, {text}.Count + 1)")}, {New(of)});");
                        break;
                    case 3:
                        b.Say($"if ({text}.Count > 0) {text}.RemoveAt({Index(b, $"{text}.Count", 2)});");
                        break;
                    case 4 when !of.IsOpen && types.IsKey(of):
                        b.Say($"{text}.Remove({New(of)});");
                        break;
                    case 5 when chance.Is(0.3):
                        b.Say($"{text}.Clear();");
                        break;
                    default:
                        // The item may be made of the one that is there.
                        b.Near = text;
                        var at = Index(b, $"{text}.Count", 2);
                        b.Say($"{(Dares(0.2) ? "" : $"if ({text}.Count > 0) ")}{text}[{at}] = {New(of)};");
                        break;
                }
                break;
            case Kind.Dictionary:
                var isTwice = type.Of[1].IsNumber && chance.Is(0.3);
                var key = (isTwice ? Exact(Leaf(b, of), of) : Make(b, of, 2, true)).Text;
                if (chance.Is(0.25)) b.Say($"{text}.Remove({key});");
                else if (isTwice) b.Say($"if ({text}.ContainsKey({key})) {text}[{key}] += {(type.Of[1].Kind == Kind.Byte ? "1" : Exactly(b, type.Of[1], 2).Text)};");
                else if (chance.Is(0.05)) b.Say($"{text}.Clear();");
                else b.Say($"{guard}{text}[{key}] = {New(type.Of[1])};");
                break;
            case Kind.HashSet:
                b.Say(chance.Below(6) switch { 0 => $"{text}.Clear();", 1 or 2 => $"{text}.Remove({New(of)});", _ => $"{guard}{text}.Add({New(of)});" });
                break;
            case Kind.Queue:
                b.Say(chance.Below(7) switch { 0 => $"{text}.Clear();", 1 or 2 => $"if ({text}.Count > 0) _ = {text}.Dequeue();", _ => $"{guard}{text}.Enqueue({New(of)});" });
                break;
            default:
                b.Say($"{text}[{InGrid(b, text, 2)}] = {New(of)};");
                break;
        }
        return true;
    }

    // ---- Calls and what is said

    bool? CallStatement(Body b)
    {
        if ((chance.Is(0.6) ? CallFor(b, null, 3) : AnyCall(b, 3)) is not { } call) return null;
        b.Say($"{(call.Natural == null ? "" : "_ = ")}{call.Text};");
        return true;
    }

    bool? Divide(Body b)
    {
        var all = methods.Where(one => one.Result?.Kind == Kind.Tuple && CanCall(b, one)).ToArray();
        if (all.Length == 0) return null;
        if (Call(b, chance.Pick(all), [], 3) is not { } call) return null;
        if (chance.Is(0.3))
        {
            var whole = b.NewName("a");
            b.Say($"var {whole} = {call.Text};");
            b.Variables.Add(new(whole, call.Natural!, true));
            return true;
        }
        string[] names = [.. call.Natural!.Of.Select(_ => chance.Is(0.15) ? "_" : b.NewName("a"))];
        b.Say($"var ({string.Join(", ", names)}) = {call.Text};");
        b.Variables.AddRange(names.Zip(call.Natural.Of, (name, type) => new Variable(name, type, true)).Where(one => one.Name != "_"));
        return true;
    }

    static bool CanSay(Type type) => !type.IsOpen && type.Kind is not (Kind.Func or Kind.Tuple);

    bool? Say(Body b)
    {
        var pieces = Pieces(b, chance.From(1, 2), chance.From(1, 3));
        b.Say($"Aid.Say($\"{++marks} {pieces}\");");
        return true;
    }

    int marks;

    void SayValues(Body b, IReadOnlyList<Variable> all)
    {
        if (all.Count == 0) return;
        b.Say($"Aid.Say($\"{++marks} {string.Join(" ", all.TakeLast(4).Select(one => Piece(one.Type, new(one.Name, Level.Primary, one.Type))))}\");");
    }

    // ---- What divides the way

    void Branch(Body b, IReadOnlyList<Variable> known, int depth, out bool goesOn)
    {
        var at = false;
        Nested(b, "", () => at = Scoped(b, known, () => Statements(b, chance.From(1, 3), depth - 1)));
        goesOn = at;
    }

    bool? If(Body b, int depth)
    {
        var condition = Condition(b, chance.From(1, 3));
        b.Say($"if ({condition.Ex.Text})");
        Branch(b, condition.True, depth, out var goesOn);
        if (chance.Is(0.45))
        {
            // What the condition did not find is known behind the statement.
            if (!goesOn) b.Variables.AddRange(condition.False);
            return true;
        }
        if (chance.Is(0.3))
        {
            var other = Scoped(b, condition.False, () => Condition(b, 2));
            b.Say($"else if ({other.Ex.Text})");
            Branch(b, [.. condition.False, .. other.True], depth, out _);
            return true;
        }
        b.Say("else");
        Branch(b, condition.False, depth, out var otherGoesOn);
        if (goesOn && !otherGoesOn) b.Variables.AddRange(condition.True);
        if (!goesOn && otherGoesOn) b.Variables.AddRange(condition.False);
        return goesOn || otherGoesOn;
    }

    // One statement after which the program does not go on here.
    string Leaving(Body b)
    {
        if (b.Around.Count > 0 && chance.Is(0.75))
        {
            var inner = b.Around[^1];
            var loops = b.Around.Where(one => !one.IsSwitch).ToArray();
            var named = loops.Where(one => one.Name != null).ToArray();
            switch (chance.Below(5))
            {
                case 0 when loops.Length > 0: return "continue;";
                case 1 when named.Length > 0: return $"continue {chance.Pick(named).Name};";
                case 2 or 3 when named.Length > 0:
                    var one = chance.Pick(named);
                    one.IsLeft = true;
                    return $"break {one.Name};";
                default:
                    inner.IsLeft = true;
                    return "break;";
            }
        }
        if (Dares(0.1)) return $"{Thrown(b)};";
        return b.Result == null ? "return;" : $"return {Make(b, b.Result, 2).Text};";
    }

    // `if (x is not { } v) return;`: the variables of the condition stay for what follows.
    bool? EarlyOut(Body b)
    {
        var condition = Condition(b, chance.From(1, 3));
        // An out that nearly every program takes would leave nothing behind it to see.
        var narrow = condition.False.Count > 0 || chance.Is(0.3) ? In(condition.Ex, Level.AndAlso) : $"{In(condition.Ex, Level.AndAlso)} && {Compared(b, 1).Text}";
        var leaving = Scoped(b, condition.True, () => Leaving(b));
        b.Say($"if ({narrow}) {leaving}");
        b.Variables.AddRange(condition.False);
        return true;
    }

    // ---- Loops

    // `head` can have the name of the loop in front. The body begins with these lines.
    bool Loop(Body b, string head, double times, IReadOnlyList<Variable> known, int depth, params string[] first)
    {
        var name = chance.Is(0.5) ? b.NewName("loop") : null;
        var around = new Around(name, false);
        b.Around.Add(around);
        var outer = b.Carried;
        var carried = b.Variables.Where(one => one.IsSettable && CanSay(one.Type)).ToArray();
        Often(b, times, () => Nested(b, name == null ? head : $"{name}: {head}", () =>
        {
            if (carried.Length > 0 && chance.Is(0.4))
            {
                b.Carried = chance.Pick(carried);
                SayValues(b, [b.Carried]);
            }
            foreach (var line in first) b.Say(line);
            return Scoped(b, known, () => Statements(b, chance.From(1, 4), depth - 1));
        }));
        b.Carried = outer;
        b.Around.RemoveAt(b.Around.Count - 1);
        return around.IsLeft;
    }

    bool? For(Body b, int depth)
    {
        if (b.Times > 60) return null;
        string head;
        double times;
        Variable counter;
        switch (chance.Below(6))
        {
            case 0 when Find(b, path => path.Type.Kind == Kind.List) is { } list:
                var at = b.NewName($"{list.Text.Replace('.', '_')}_");
                counter = new(at, types.Int);
                (head, times) = ($"for (var {at} = 0; {at} < {list.Text}.Count; {at}++)", 6);
                break;
            case 1:
                var down = b.NewName("i");
                var from = chance.From(1, 9);
                counter = new(down, types.Int);
                (head, times) = ($"for (var {down} = {from}; {down} >= 0; {down} -= {chance.From(1, 3)})", from);
                break;
            case 2:
                var wrapped = b.NewName("i");
                var begin = chance.From(250, 254);
                counter = new(wrapped, types.Byte);
                (head, times) = ($"for (byte {wrapped} = {begin}; {wrapped} > 9; {wrapped}++)", 6);
                break;
            case 3:
                var real = b.NewName("i");
                var kind = chance.Pick<Type>([types.Float, types.Double, types.Long]);
                counter = new(real, kind);
                (head, times) = ($"for ({kind} {real} = 0; {real} < 3; {real} += {(kind == types.Long ? "1L" : kind == types.Float ? "0.7f" : "0.7")})", 5);
                break;
            case 4:
                var asked = b.NewName("i");
                counter = new(asked, types.Int);
                (head, times) = ($"for (var {asked} = 0; {asked} < Aid.Place({Exactly(b, types.Int, 2).Text}, 5); {asked}++)", 4);
                break;
            default:
                var up = b.NewName("i");
                var to = chance.From(1, 6);
                counter = new(up, types.Int);
                (head, times) = ($"for (var {up} = 0; {up} < {to}; {up}++)", to);
                break;
        }
        Loop(b, head, times, [counter], depth);
        return true;
    }

    bool? While(Body b, int depth)
    {
        if (b.Times > 60) return null;
        var counter = b.NewName("n");
        var most = chance.From(1, 6);
        var known = new Variable(counter, types.Int);
        // The test itself goes wrong, in the first round or in a later one. Each of the three parts has its own line.
        if (Dares(0.3) && Find(b, path => path.Type.Kind == Kind.List && !path.Type.Of[0].IsOpen && types.HasEquals(path.Type.Of[0])) is { } list)
        {
            var other = Often(b, most, () => In(NotConstant(Exactly(b, list.Type.Of[0], 1)), Level.Relational));
            Loop(b, $"for (var {counter} = 0;\n{list.Text}[{counter}] != {other};\n{counter}++)", most, [known], depth, $"if ({counter} > {most}) break;");
            return true;
        }
        b.Say($"var {counter} = 0;");
        if (chance.Is(0.3))
        {
            Loop(b, "while (true)", most, [known], depth, $"if ({counter} >= {most}) break;", $"{counter}++;");
            b.Variables.Add(known);
            return true;
        }
        var condition = Often(b, most, () => Condition(b, chance.From(1, 3)));
        Loop(b, $"while ({counter} < {most} && {In(condition.Ex, Level.Or)})", most, [known, .. condition.True], depth, $"{counter}++;");
        b.Variables.Add(known);
        return true;
    }

    bool? ForEach(Body b, int depth)
    {
        if (b.Times > 60) return null;
        if (chance.Is(0.2) && Find(b, path => path.Type.Kind == Kind.Dictionary) is { } map)
        {
            var (key, value) = (b.NewName("e"), b.NewName("e"));
            Loop(b, $"foreach (var ({key}, {value}) in {map.Text}.Pairs())", 6, [new(key, map.Type.Of[0]), new(value, map.Type.Of[1])], depth);
            return true;
        }
        var item = b.NewName("e");
        // The variable gets another list on the way. It is the first one that is walked through.
        if (chance.Is(0.25) && Find(b, path => path.IsSettable && path.Type.Kind == Kind.List && (!path.Text.Contains('.') || chance.Is(0.2))) is { } variable)
        {
            var other = Often(b, 6, () => Exactly(b, variable.Type, 2));
            Loop(b, $"foreach (var {item} in {variable.Text})", 6, [new(item, variable.Type.Of[0])], depth, $"{variable.Text} = {other.Text};");
            return true;
        }
        var of = SomeType(b);
        var list = Exactly(b, types.List(of), chance.From(0, 3));
        Loop(b, $"foreach (var {item} in {list.Text})", 6, [new(item, of)], depth);
        return true;
    }
}
