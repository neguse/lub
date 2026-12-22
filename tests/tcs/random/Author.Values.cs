using System.Text.RegularExpressions;

namespace RandomTests;

// Values that are known without running the program, and the types of what is declared.
sealed partial class Author
{
    static readonly int[] Ints = [0, 1, 2, 3, 4, 5, 7, 8, 10, 15, 16, 31, 32, 33, 63, 64, 100, 127, 128, 255, 256, 1000, 65535, 65536, 16777217, 2147483646, int.MaxValue];
    static readonly long[] Longs = [0, 1, 2, 3, 5, 8, 63, 64, 255, 4294967295, 4294967296, 5000000000, 9007199254740993, long.MaxValue - 1, long.MaxValue];
    static readonly string[] Floats = ["0f", "1f", "0.5f", "1.5f", "2.5f", "0.1f", "3.75f", "100f", "1e-45f", "1.17549435e-38f", "3.4e38f", "16777216f", "2147483648f", "9.3e18f", "0.333f", "1e10f"];
    static readonly string[] Doubles = ["0.0", "1.0", "0.5", "1.5", "2.5", "0.1", "3.75", "100.0", "5e-324", "2.3e-308", "1.7e308", "9007199254740993.0", "2147483648.0", "1e19", "0.333", "1e-5"];
    static readonly string[] Texts = ["", "a", "b", "ab", "abc", "x y", "A", "é", "日本", "👍", "a👍b", "{", "}", "\\\\", "\\\"", "\\t", "\\u00e9", "0", "12", "-7", "1.5", "NaN", "zebra", "\\0"];

    // ---- Constants

    readonly record struct Constant(string Text, Level Level, long Value);

    Constant? named;

    // Beside an operator it is the number of the letter. Elsewhere it would be a char, which TinyC# does not have.
    Constant Letter()
    {
        var (text, value) = chance.Pick<(string, int)>([("a", 'a'), ("Z", 'Z'), ("0", '0'), (" ", ' '), ("\\n", '\n'), ("\\'", '\''), ("\"", '"'), ("é", 'é'), ("日", '日'), ("\\uffff", '\uffff')]);
        return new($"'{text}'", Level.Primary, value);
    }

    // A whole number that fits into the kind, with its value.
    Constant Whole(Type kind, int depth)
    {
        var (low, high) = kind.Kind switch { Kind.Byte => (0L, 255L), Kind.Int => (int.MinValue, int.MaxValue), _ => (long.MinValue, long.MaxValue) };
        for (var left = depth <= 0 ? 0 : 4; left > 0; left--)
        {
            if (kind.Kind == Kind.Byte)
            {
                var wide = Whole(types.Int, depth - 1);
                if (wide.Value is >= 0 and <= 255) return new($"(byte){In(wide.Text, wide.Level, Level.Unary)}", Level.Unary, wide.Value);
                continue;
            }
            var a = chance.Is(0.05) ? Letter() : Whole(kind, depth - 1);
            // Two letters make an int.
            var b = kind.Kind == Kind.Int && chance.Is(0.05) ? Letter() : Whole(kind, depth - 1);
            try
            {
                var (sign, level, value) = chance.Below(9) switch
                {
                    0 or 1 => ("+", Level.Additive, checked(a.Value + b.Value)),
                    2 => ("-", Level.Additive, checked(a.Value - b.Value)),
                    3 => ("*", Level.Multiplicative, checked(a.Value * b.Value)),
                    4 when b.Value is not (0 or -1) => ("/", Level.Multiplicative, a.Value / b.Value),
                    5 when b.Value is not (0 or -1) => ("%", Level.Multiplicative, a.Value % b.Value),
                    6 => ("&", Level.And, a.Value & b.Value),
                    7 => ("|", Level.Or, a.Value | b.Value),
                    _ => ("^", Level.Xor, a.Value ^ b.Value),
                };
                if (value < low || value > high) continue;
                return new($"{In(a.Text, a.Level, level)} {sign} {In(b.Text, b.Level, level + 1)}", level, value);
            }
            catch (OverflowException) { }
        }
        if (named is { } one && one.Value >= low && one.Value <= high && kind.Kind == Kind.Int && chance.Is(0.2)) return one;
        var number = kind.Kind switch
        {
            Kind.Byte => chance.Is(0.6) ? Ints[chance.Below(18)] : chance.Below(256),
            Kind.Int => chance.Is(0.85) ? chance.Is(0.6) ? chance.Below(10) : Ints[chance.Below(Ints.Length)] : (int)chance.Long(),
            _ => chance.Is(0.85) ? chance.Is(0.5) ? chance.Below(10) : Longs[chance.Below(Longs.Length)] : chance.Long(),
        };
        if (kind.Kind != Kind.Byte && chance.Is(0.2)) number = -number;
        if (kind.Kind == Kind.Byte) return new($"(byte){number}", Level.Unary, number);
        if (kind.Kind == Kind.Int && chance.Is(0.03)) return chance.Is(0.5) ? new("int.MinValue", Level.Primary, int.MinValue) : new("int.MaxValue", Level.Primary, int.MaxValue);
        if (kind.Kind == Kind.Long && chance.Is(0.04)) return chance.Is(0.5) ? new("long.MinValue", Level.Primary, long.MinValue) : new("long.MaxValue", Level.Primary, long.MaxValue);
        var end = kind.Kind == Kind.Long ? "L" : "";
        if (number > 9 && chance.Is(0.1)) return new($"0x{number:X}{end}", Level.Primary, number);
        return new($"{number}{end}", number < 0 ? Level.Unary : Level.Primary, number);
    }

    Ex Real(Type kind, int depth)
    {
        if (depth > 0 && chance.Is(0.6))
        {
            var a = Real(kind, depth - 1);
            var b = Real(kind, depth - 1);
            var (sign, level) = chance.Pick<(string, Level)>([("+", Level.Additive), ("-", Level.Additive), ("*", Level.Multiplicative), ("/", Level.Multiplicative)]);
            return new($"{In(a, level)} {sign} {In(b, level + 1)}", level, kind);
        }
        if (chance.Is(0.05)) return new($"{kind}.{chance.Pick<string>(["NaN", "NaN", "NaN", "PositiveInfinity", "NegativeInfinity", "MaxValue", "MinValue"])}", Level.Primary, kind);
        if (chance.Is(0.1))
        {
            var whole = Whole(types.Int, 0);
            return new($"({kind}){In(whole.Text, whole.Level, Level.Unary)}", Level.Unary, kind);
        }
        var text = chance.Pick(kind.Kind == Kind.Float ? Floats : Doubles);
        return chance.Is(0.2) ? new($"-{text}", Level.Unary, kind) : new(text, Level.Primary, kind);
    }

    string Word() => chance.Is(0.06) ? $"\"\"\"{chance.Pick<string>(["a", "\\n", "a \"b\" c", "{0}", "é👍", " x "])}\"\"\"" : $"\"{chance.Pick(Texts)}\"";

    // Whether a value of the type can be made of what was declared before this.
    bool IsBefore(Type type, int before) => type.Kind switch
    {
        Kind.Interface => ClassesOf(type).Any(one => one.Order < before),
        Kind.Grid => IsBefore(type.Of[0], before),
        _ => type.Declared == null || type.Declared.Order < before,
    };

    IEnumerable<Declared> ClassesOf(Type type) => declared.Where(one => one.Interfaces.Contains(type));

    // A value that needs nothing from the program but its types: what may stand behind the = of a field. The fields of a class must not make
    // another object of it, or there would be no end.
    Ex Literal(Type type, int depth, int before = int.MaxValue)
    {
        Ex Item(Type of) => Literal(of, depth - 1, before);
        IEnumerable<Ex> Few(int most, Func<Ex> make) => Enumerable.Range(0, depth <= 0 || type.Of.Any(one => !IsBefore(one, before)) ? 0 : chance.Is(0.8) ? chance.Below(most) : most).Select(_ => make());
        switch (type.Kind)
        {
            case Kind.Bool:
                if (depth > 1 && chance.Is(0.3))
                {
                    var (a, b) = (Whole(types.Int, 1), Whole(types.Int, 1));
                    return new($"{In(a.Text, a.Level, Level.Shift)} < {In(b.Text, b.Level, Level.Shift)}", Level.Relational, type);
                }
                return new(chance.Is(0.5) ? "true" : "false", Level.Primary, type);
            case Kind.Byte or Kind.Int or Kind.Long:
                var whole = Whole(type, chance.Is(0.8) ? 0 : Math.Min(depth, 2));
                return new(whole.Text, whole.Level, type);
            case Kind.Float or Kind.Double: return Real(type, chance.Is(0.8) ? 0 : Math.Min(depth, 2));
            case Kind.String: return new(Word(), Level.Primary, type);
            case Kind.Enum: return new($"{type}.{chance.Pick(type.Declared!.Names)}", Level.Primary, type);
            case Kind.Value: return NewValue(type, part => Item(part.Type));
            case Kind.Union:
                var cases = types.CasesOf(type);
                var one = depth <= 0 ? cases[0] : chance.Pick([.. cases.Where(one => IsBefore(one, before))]);
                return Exact(Item(one), one);
            case Kind.Class: return NewObject(type, part => Item(part.Type), part => part.IsPublic && chance.Is(0.2));
            case Kind.Interface:
                Declared[] classes = [.. ClassesOf(type).Where(one => one.Order < before)];
                return Item(types.Of(depth <= 0 ? classes[0] : chance.Pick(classes)));
            case Kind.Maybe: return depth <= 0 || chance.Is(0.3) || !IsBefore(type.Of[0], before) ? new("null", Level.Primary, null) : Item(type.Of[0]);
            case Kind.List: return new($"[{Commas(Few(4, () => Item(type.Of[0])))}]", Level.Primary, null);
            case Kind.HashSet: return new($"[{Commas(Few(3, () => Item(type.Of[0])))}]", Level.Primary, null);
            case Kind.Dictionary: return new($"[{Commas(Few(3, () => Pair(Item(type.Of[0]), Item(type.Of[1]))))}]", Level.Primary, null);
            case Kind.Queue: return new("[]", Level.Primary, null);
            case Kind.Grid: return new($"{type}.Make({chance.From(1, 3)}, {chance.From(1, 3)}, {Item(type.Of[0]).Text})", Level.Primary, type);
            default: throw new InvalidOperationException($"no value of {type}");
        }
    }

    static Ex Pair(Ex key, Ex value) => new($"({Commas([key, value])})", Level.Primary, null);

    Ex NewValue(Type type, Func<Part, Ex> make) => new($"new {type}({Arguments(types.PartsOf(type), make, true)})", Level.Primary, type);

    Ex NewObject(Type type, Func<Part, Ex> make, Func<Part, bool> isSet)
    {
        var parts = types.PartsOf(type).Where(part => part.Initial == null || isSet(part));
        var settings = chance.Mixed(parts).Select(part => $"{part.Name} = {make(part).Text}").ToArray();
        return new($"new {type} {(settings.Length == 0 ? "{ }" : $"{{ {string.Join(", ", settings)} }}")}", Level.Primary, type);
    }

    // The arguments for these parameters: some by name and then in any order, and some left out that have a value already.
    string Arguments(IReadOnlyList<Part> parameters, Func<Part, Ex> make, bool needsOne = false)
    {
        var byName = chance.Is(0.15) ? chance.Below(parameters.Count + 1) : parameters.Count;
        List<Ex> all = [];
        for (var i = 0; i < parameters.Count; i++)
        {
            if (i >= byName) break;
            if (parameters.Skip(i).All(one => one.Initial != null) && chance.Is(0.4) && !(needsOne && i == 0))
            {
                byName = parameters.Count;
                break;
            }
            all.Add(make(parameters[i]));
        }
        var positional = Commas(all);
        List<string> texts = positional == "" ? [] : [positional];
        foreach (var one in chance.Mixed(parameters.Skip(byName)))
            if (one.Initial == null || chance.Is(0.6) || needsOne && texts.Count == 0) texts.Add($"{one.Name}: {make(one).Text}");
        return string.Join(", ", texts);
    }

    // ---- Putting expressions together

    static string In(string text, Level level, Level least) => level < least ? $"({text})" : text;

    string In(Ex e, Level least) => e.Level < least || chance.Is(0.03) ? $"({e.Text})" : e.Text;

    // Where commas divide expressions, `a < b, c > (d)` would be one call with two type arguments.
    static string Commas(IEnumerable<Ex> all) =>
        string.Join(", ", all.Select(one => one.Level <= Level.Relational && one.Text.Contains(" < ") ? $"({one.Text})" : one.Text));

    // In front of a point or of [.
    static string Receiver(Ex e) => e.Level == Level.Primary && (char.IsLetter(e.Text[0]) || e.Text[0] is '_' or '(' or '"' or '$') ? e.Text : $"({e.Text})";

    // The same expression with this type as its own.
    // A tuple can not be asked for one: only what a method gives back has it.
    Ex Exact(Ex e, Type type) => e.Natural == type || type.Kind == Kind.Tuple ? e : new($"Aid.Is<{type}>({e.Text})", Level.Primary, type);

    // Whether C# may leave the ? out of a T that nobody writes down, because it knows from the code in front that the value is there. tcs refuses that,
    // unless the ? comes from what a method gives back.
    static bool LosesMaybe(Type type) => type.Kind == Kind.Maybe && type.Of[0].Kind is Kind.String or Kind.List or Kind.Dictionary or Kind.HashSet or Kind.Queue or Kind.Grid or Kind.Class or Kind.Interface or Kind.Func;
    static bool IsMade(Ex e) => e.Level == Level.Primary && e.Text[^1] == ')' && e.Text[0] != '(';

    // What C# works out itself, it also refuses where nothing comes of it: 5 / 0, (byte)300.
    Ex NotConstant(Ex e) => IsConstant(e) ? new($"Aid.Is({e.Text})", Level.Primary, e.Natural) : e;

    // The words of constants, beside those of the declarations.
    readonly HashSet<string> constants = ["true", "false", "byte", "int", "long", "float", "double", "MinValue", "MaxValue", "NaN", "PositiveInfinity", "NegativeInfinity"];

    bool IsConstant(Ex e) => Words().Matches(e.Text).All(word => constants.Contains(word.Value));

    // Not the letters in 0x1F, 2.5f and 'a'.
    [GeneratedRegex(@"(?<![\w'\\])[A-Za-z_]\w*")]
    private static partial Regex Words();
}
