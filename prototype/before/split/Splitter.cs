// Throwaway. Takes a call of Gpu.Draw apart: what follows from the values around the functions is calculated once, on the CPU, before the draw;
// what differs from corner to corner and from pixel to pixel becomes a shader. Nobody writes where the cut goes: it follows from what depends on what.
using System.Globalization;
using System.Linq;
using System.Text;
using Il;
using Shapes;
using Exprs = TinySystem.List<Il.Expression>;
using Stats = TinySystem.List<Il.Statement>;
using Texts = System.Collections.Generic.List<string>;

namespace Splitting;

public sealed class Refused(string why, System.Collections.Generic.List<(int Function, int Start)>? path = null) : System.Exception(why) { public readonly System.Collections.Generic.List<(int Function, int Start)> Path = path ?? new(); }

// A value while a body is walked.
abstract record V;
sealed record Once(Expression E, Expression? When = null) : V; // known before the draw. When: the condition under which it may be calculated
sealed record Each(string Text, TypeId Type) : V; // one number in the shader
sealed record Parts(V[] Of, TypeId Type) : V; // a record struct or a tuple
sealed record OneOf(V Case, V?[] Of, TypeId Type) : V; // a union or a T?
sealed record Row(Listed List, string At, System.Func<Expression, Expression> Path, System.Func<Expression, Expression?> When, TypeId Type) : V; // something in an item of a list that the CPU has
sealed record Fun(int Function, V[] Keeps) : V;

// A list that the shader reads by a number it calculates. Only what it reads of an item goes over: the columns.
sealed class Listed { public required Expression E; public required int Number, Offset, Count; public System.Collections.Generic.List<(string Key, System.Func<Expression, Expression> Word)> Columns = new(); }

sealed class Splitter(Program p, bool lift, bool clamp, int native)
{
    // ---- the CPU side: what is calculated once, and the words that go over
    public System.Collections.Generic.List<Local> HostLocals = new(); public System.Collections.Generic.List<(int Local, Expression Value)> Lets = new(); readonly System.Collections.Generic.Dictionary<string, int> lets = new();
    public System.Collections.Generic.List<Expression> Slots = new(); readonly System.Collections.Generic.Dictionary<string, int> slots = new();
    public System.Collections.Generic.List<Listed> Lists = new(); readonly System.Collections.Generic.Dictionary<string, Listed> lists = new(); public System.Collections.Generic.List<Expression> Textures = new(); readonly System.Collections.Generic.Dictionary<string, int> textures = new();
    readonly StringBuilder functions = new(), structs = new(); readonly System.Collections.Generic.HashSet<string> seen = new(); int next;

    Shape ShapeOf(TypeId t) => p.Types[t.Number].Shape; string NameOf(TypeId t) => p.Types[t.Number].Name;
    static readonly Expression Nothing = new NewValue([], Types.None), True = new BoolLiteral(true), False = new BoolLiteral(false);
    public int FunctionNamed(string name) { for (var i = 0; i < p.Functions.Count; i++) if (p.Functions[i].Name == name) return i; throw new Refused("the program has no " + name); }
    // Everything goes over as floats, four at a time.
    Expression Word(Expression e)
    {
        var t = Types.Of(e); if (t == Types.Float) return e; if (t == Types.Bool) return new Conditional(e, new FloatLiteral(1), new FloatLiteral(0)); if (t == Types.Byte) e = new Convert(NumberKind.Byte, NumberKind.Int, e); if (ShapeOf(t) is EnumShape) e = new EnumNumber(e);
        for (var i = 0; i < p.Externals.Count; i++) if (p.Externals[i].Name == "TinySystem_Bits_ToFloat") return new CallExternal(i, [e], Types.Float); throw new Refused("the program has no Bits.ToFloat");
    }
    static string FromWord(string w, TypeId t) => t == Types.Float ? w : t == Types.Bool ? $"({w} != 0.0)" : $"asint({w})";
    static string At(int k) => $"words[{k / 4}].{"xyzw"[k % 4]}";
    bool IsNumber(TypeId t) => t == Types.Float || t == Types.Int || t == Types.Bool || t == Types.Byte || ShapeOf(t) is EnumShape;
    static string Kind(TypeId t) => t == Types.Float ? "float" : t == Types.Bool ? "bool" : "int";

    // A key that is equal for equal expressions.
    public static string Key(Expression e) => e switch
    {
        IntLiteral x => "i" + x.Value,
        FloatLiteral x => "f" + System.BitConverter.SingleToInt32Bits(x.Value),
        BoolLiteral x => x.Value ? "T" : "F",
        StringLiteral x => "\"" + x.Value + "\"",
        EnumLiteral x => "e" + x.Number + ":" + x.Type.Number,
        LongLiteral x => "l" + x.Value,
        DoubleLiteral x => "d" + x.Value.ToString("R", CultureInfo.InvariantCulture),
        LoadLocal x => "$" + x.Local,
        LoadStatic x => "@" + x.Static,
        LoadField x => Key(x.Object) + "." + x.Field,
        LoadPart x => Key(x.Value) + "'" + x.Part,
        LoadItem x => Key(x.List) + "[" + Key(x.At) + "]",
        LoadCount x => "#" + Key(x.List),
        LoadCase x => Key(x.Union) + "?" + x.Case,
        Arithmetic x => $"({Key(x.Left)} {x.Operator} {Key(x.Right)})",
        Negate x => $"(-{Key(x.Of)})",
        Convert x => $"({x.From}>{x.To} {Key(x.Of)})",
        Compare x => $"({Key(x.Left)} {x.Relation} {Key(x.Right)})",
        Equal x => $"({Key(x.Left)} == {Key(x.Right)})",
        Not x => $"!{Key(x.Of)}",
        And x => $"({Key(x.Left)}&{Key(x.Right)})",
        Or x => $"({Key(x.Left)}|{Key(x.Right)})",
        Conditional x => $"({Key(x.Condition)}?{Key(x.Then)}:{Key(x.Else)})",
        NewValue x => $"v{x.Type.Number}({Keys(x.Parts)})",
        NewCase x => $"c{x.Type.Number}.{x.Case}({Key(x.Of)})",
        NewList x => $"L{x.Type.Number}[{Keys(x.Items)}]",
        NewFilled x => $"L{x.Type.Number}[{Key(x.Item)}*{Key(x.Count)}]",
        IsCase x => $"({Key(x.Union)} is {x.Case})",
        EnumNumber x => $"n{Key(x.Of)}",
        Call x => $"{x.Function}({Keys(x.Arguments)})",
        CallExternal x => $"x{x.External}({Keys(x.Arguments)})",
        AsInterface x => Key(x.Object),
        _ => throw new Refused("no key for " + ((object)e).GetType().Name),
    };
    static string Keys(Exprs l) => string.Join(",", l.Select(Key));
    static Expression? Both(Expression? a, Expression? b) => a is not { } x ? b : b is not { } y ? a : Key(x) == Key(y) ? a : new And(x, y);
    static string KeyOf(Expression? e) => e is { } x ? Key(x) : "";

    public Expression Zero(TypeId t)
    {
        if (t == Types.Float) return new FloatLiteral(0); if (t == Types.Int) return new IntLiteral(0); if (t == Types.Bool) return False; if (t == Types.None) return Nothing;
        return ShapeOf(t) switch
        {
            EnumShape s => new EnumLiteral(s.Names[0].Number, t),
            MaybeShape => new NewCase(0, Nothing, t),
            UnionShape s => new NewCase(0, Zero(s.Cases[0].Type), t),
            ValueShape s => new NewValue([.. s.Parts.Select(x => Zero(x.Type))], t),
            _ => throw new Refused($"{NameOf(t)} has no value to stand for nothing"),
        };
    }
    static bool IsLiteral(Expression e) => e is IntLiteral or FloatLiteral or BoolLiteral or EnumLiteral;
    Expression Guarded(Once o) => o.When is { } w ? new Conditional(w, o.E, Zero(Types.Of(o.E))) : o.E;
    // Calculates e once and gives it a name.
    Once Let(Expression e, Expression? when)
    {
        var t = Types.Of(e); var hasZero = ShapeOf(t) is not (ClassShape or ListShape or InterfaceShape) && t != Types.String; if (when != null && !hasZero) return new Once(e, when);
        if (when is { } w) e = new Conditional(w, e, Zero(t)); var key = Key(e);
        if (!lets.TryGetValue(key, out var n)) { lets[key] = n = HostLocals.Count; HostLocals.Add(new Local("", t)); Lets.Add((n, e)); }
        return new Once(new LoadLocal(n, t));
    }
    int SlotOf(Expression word) { var k = Key(word); if (!slots.TryGetValue(k, out var n)) { slots[k] = n = Slots.Count; Slots.Add(word); } return n; }
    public static string Float(float f) => float.IsNaN(f) ? "asfloat(0x7FC00000)" : float.IsInfinity(f) ? f > 0 ? "asfloat(0x7F800000)" : "asfloat(0xFF800000)" : f.ToString("R", CultureInfo.InvariantCulture) is var s && (s.Contains('.') || s.Contains('E')) ? (f < 0 || 1 / f < 0 ? $"({s}f)" : s + "f") : f < 0 || 1 / f < 0 ? $"({s}.0f)" : s + ".0f";

    // The text of one number.
    string Text(V v)
    {
        switch (v)
        {
            case Each x: return x.Text;
            case Once { E: FloatLiteral f }: return Float(f.Value);
            case Once { E: IntLiteral i }: return i.Value == int.MinValue ? "int(0x80000000)" : i.Value < 0 ? $"({i.Value})" : i.Value.ToString();
            case Once { E: BoolLiteral b }: return b.Value ? "true" : "false";
            case Once { E: EnumLiteral n }: return n.Number.ToString();
            case Once o: { var t = Types.Of(o.E); if (!IsNumber(t)) throw new Refused($"a {NameOf(t)} cannot go to the GPU"); return FromWord(At(SlotOf(Word(Guarded(o)))), t); }
            case Row r:
                {
                    if (!IsNumber(r.Type)) throw new Refused($"a {NameOf(r.Type)} in a list cannot go to the GPU");
                    System.Func<Expression, Expression> word = x => Word(r.When(x) is { } w ? new Conditional(w, r.Path(x), Zero(r.Type)) : r.Path(x)); var key = Key(word(new LoadLocal(-1, Types.None))); var k = r.List.Columns.FindIndex(c => c.Key == key);
                    if (k < 0) { k = r.List.Columns.Count; r.List.Columns.Add((key, word)); }
                    return FromWord($"words[{r.At}{(k < 4 ? "" : $" + {k / 4}")}].{"xyzw"[k % 4]}", r.Type);
                }
            default: throw new Refused("not one number: " + v);
        }
    }
    TypeId TypeOf(V v) => v switch { Once o => Types.Of(o.E), Each x => x.Type, Parts x => x.Type, OneOf x => x.Type, Row x => x.Type, _ => throw new Refused("a function is not a value") };
    V Part(V v, int k, TypeId t) => v switch
    {
        Once { E: NewValue n } o => new Once(n.Parts[k], o.When),
        Once o => new Once(new LoadPart(o.E, k, t), o.When),
        Parts x => x.Of[k],
        Row r => r with { Path = x => new LoadPart(r.Path(x), k, t), Type = t },
        _ => throw new Refused("a part of " + v),
    };
    V CaseOf(V v, int c, TypeId t) => v switch
    {
        Once { E: NewCase n } o => new Once(n.Of, o.When),
        Once o => new Once(new LoadCase(o.E, c, t), Both(o.When, new IsCase(o.E, c))),
        OneOf x => x.Of[c] ?? new Once(Zero(t)),
        Row r => r with { Path = x => new LoadCase(r.Path(x), c, t), When = x => Both(r.When(x), new IsCase(r.Path(x), c)), Type = t },
        _ => throw new Refused("a case of " + v),
    };
    V IsCaseOf(V v, int c) => v switch
    {
        Once { E: NewCase n } => new Once(n.Case == c ? True : False),
        Once o => new Once(new IsCase(o.E, c), o.When),
        OneOf { Case: Once { E: IntLiteral n } } => new Once(n.Value == c ? True : False),
        OneOf x => new Each($"({Text(x.Case)} == {c})", Types.Bool),
        Row r => r with { Path = x => new IsCase(r.Path(x), c), Type = Types.Bool },
        _ => throw new Refused("a case of " + v),
    };
    System.Collections.Generic.List<TypeId> CasesOf(TypeId t) => ShapeOf(t) switch { MaybeShape m => new() { Types.None, m.Of }, UnionShape u => u.Cases.Select(c => c.Type).ToList(), _ => throw new Refused(NameOf(t) + " has no cases") };
    // The same value taken apart into numbers, each still known or not.
    V Open(V v)
    {
        if (v is Parts q) return q with { Of = q.Of.Select(Open).ToArray() }; if (v is OneOf w) return w with { Of = w.Of.Select(o => o == null ? null : Open(o)).ToArray() }; var t = TypeOf(v); if (v is Each || t == Types.None || IsNumber(t)) return v;
        if (ShapeOf(t) is ValueShape s) return new Parts(s.Parts.Select((x, k) => Open(Part(v, k, x.Type))).ToArray(), t);
        if (ShapeOf(t) is MaybeShape or UnionShape)
        {
            var cases = CasesOf(t); if (cases.Count == 2) { var one = IsCaseOf(v, 1); return new OneOf(one is Once { E: BoolLiteral b } ? new Once(new IntLiteral(b.Value ? 1 : 0)) : one is Once o ? new Once(new Conditional(o.E, new IntLiteral(1), new IntLiteral(0)), o.When) : new Each($"({Text(one)} ? 1 : 0)", Types.Int), cases.Select((c, k) => c == Types.None ? null : Open(CaseOf(v, k, c))).ToArray(), t); }
            V number = new Once(new IntLiteral(0)); for (var k = 1; k < cases.Count; k++) number = Choose(IsCaseOf(v, k), new Once(new IntLiteral(k)), number); return new OneOf(number, cases.Select((c, k) => c == Types.None ? null : Open(CaseOf(v, k, c))).ToArray(), t);
        }
        throw new Refused($"a {NameOf(t)} cannot go to the GPU");
    }
    V Choose(V c, V a, V b) => c is Once { E: BoolLiteral l } ? l.Value ? a : b : c is Once x && a is Once y && b is Once z ? new Once(new Conditional(x.E, Guarded(y), Guarded(z)), x.When) : new Each($"({Text(c)} ? {Text(a)} : {Text(b)})", TypeOf(a));
    // Puts another V in the place of every number of the shader.
    V Leaves(V v, System.Func<V, V> f) => v switch { Parts x => new Parts(x.Of.Select(o => Leaves(o, f)).ToArray(), x.Type), OneOf x => new OneOf(Leaves(x.Case, f), x.Of.Select(o => o == null ? null : Leaves(o, f)).ToArray(), x.Type), _ => TypeOf(v) == Types.None ? v : f(v) };
    // What two ways give: a number stays known where both know the same.
    V Join(V a, V b)
    {
        if (a is Once x && b is Once y && Key(x.E) == Key(y.E) && KeyOf(x.When) == KeyOf(y.When)) return a; if (IsNumber(TypeOf(a))) return new Each("", TypeOf(a)); if (TypeOf(a) == Types.None) return a;
        return (Open(a), Open(b)) switch { (Parts m, Parts n) => new Parts(m.Of.Select((o, k) => Join(o, n.Of[k])).ToArray(), m.Type), (OneOf m, OneOf n) => new OneOf(Join(m.Case, n.Case), m.Of.Select((o, k) => o == null ? null : Join(o, n.Of[k]!)).ToArray(), m.Type), _ => throw new Refused("two ways that give different things") };
    }
    static string Pattern(V v) => v switch { Once o => "O" + Key(o.E) + "/" + KeyOf(o.When), Each x => "E" + x.Type.Number, Parts x => "P" + x.Type.Number + "(" + string.Join(",", x.Of.Select(Pattern)) + ")", OneOf x => "U" + x.Type.Number + "(" + Pattern(x.Case) + ";" + string.Join(",", x.Of.Select(o => o == null ? "-" : Pattern(o))) + ")", Row r => "R" + r.List.Number + ":" + Key(r.Path(new LoadLocal(-1, Types.None))) + "/" + KeyOf(r.When(new LoadLocal(-1, Types.None))), Fun f => "F" + f.Function + "(" + string.Join(",", f.Keeps.Select(Pattern)) + ")", _ => "?" };

    // ---- what a function does besides giving its value
    readonly System.Collections.Generic.Dictionary<int, (bool Quiet, bool Stops)> does = new();
    static readonly System.Collections.Generic.HashSet<string> Asks = new() { "Lub_Gfx_Size" }; // functions of the engine that change nothing
    (bool Quiet, bool Stops) Does(int number)
    {
        if (does.TryGetValue(number, out var known)) return known; does[number] = (true, true); var f = p.Functions[number]; bool quiet = true, stops = false; var own = new System.Collections.Generic.HashSet<int>();
        Walk.All(f.Body, s => { if (s is StoreLocal { Value: NewList or NewFilled } l && l.Local >= f.ParameterCount) own.Add(l.Local); }, _ => { });
        bool Own(Expression list) => list is LoadLocal l && own.Contains(l.Local);
        Walk.All(f.Body, s =>
        {
            switch (s) { case StoreStatic or StoreField: quiet = false; break; case StoreItem x: stops = true; quiet &= Own(x.List); break; case InsertItem x: stops = true; quiet &= Own(x.List); break; case RemoveItem x: stops = true; quiet &= Own(x.List); break; case AddItem x: quiet &= Own(x.List); break; case AddItems x: quiet &= Own(x.List); break; case ClearList x: quiet &= Own(x.List); break; case Stop: stops = true; break; }
        }, e =>
        {
            switch (e)
            {
                case LoadItem: stops = true; break;
                case Arithmetic { Operator: ArithmeticOperator.Divide or ArithmeticOperator.Remainder, Number: NumberKind.Int or NumberKind.Long, Right: not IntLiteral }: stops = true; break;
                case CallInterface or CallFunc: quiet = false; stops = true; break;
                case CallExternal x: { var ex = p.Externals[x.External]; if (!ex.IsRuntime && !Asks.Contains(ex.Name)) quiet = false; break; }
                case Call x: { var (q, st) = Does(x.Function); quiet &= q; stops |= st; break; }
            }
        });
        return does[number] = (quiet, stops);
    }

    // ---- one function of the shader
    sealed record Made(string Name, V Result, int Outs);
    readonly System.Collections.Generic.Dictionary<string, Made> made = new(); readonly System.Collections.Generic.List<int> open = new();
    static readonly System.Collections.Generic.Dictionary<string, string> Native = new() { ["Sin"] = "sin", ["Cos"] = "cos", ["Tan"] = "tan", ["Atan2"] = "atan2", ["Pow"] = "pow", ["Exp"] = "exp", ["Log"] = "log", ["Sqrt_float"] = "sqrt", ["Floor_float"] = "floor", ["Ceiling_float"] = "ceil", ["Round_float"] = "round", ["Abs_float"] = "abs", ["Min_float"] = "min", ["Max_float"] = "max", ["Min_int"] = "min", ["Max_int"] = "max" };

    sealed class Body { public required Function F; public StringBuilder Vars = new(), Code = new(); public int Margin = 1; public V?[] Env = []; public int[] Stores = []; public bool Maybe; public Expression? Guard; public System.Collections.Generic.List<(string Mark, int Margin, V Value)> Returns = new(); public System.Collections.Generic.List<OpenLoop> Loops = new(); }
    sealed class OpenLoop { public required int Number; public required Stats Step; public string? Leave, Again; }
    Body b = null!;
    void Line(string s) => b.Code.Append(' ', b.Margin * 2).Append(s).Append('\n');
    string Clean(string n) => new(n.Where(c => char.IsAsciiLetterOrDigit(c)).ToArray());
    string NewVar(string name, TypeId t, string? init) { var n = $"{(Clean(name) is "" ? "t" : Clean(name))}_{next++}"; b.Vars.Append($"  {Kind(t)} {n};\n"); if (init != null) Line($"{n} = {init};"); return n; }
    // The value in variables of its own: the ones that a shader number needs.
    V Keep(string name, V v) => v switch { Fun or Once => v, Row r when !IsNumber(r.Type) => r with { At = NewVar(name + "At", Types.Int, r.At) }, Row r => new Each(NewVar(name, r.Type, Text(r)), r.Type), Each x => new Each(NewVar(name, x.Type, x.Text), x.Type), _ => Leaves(v, o => o is Parts or OneOf ? o : Keep(name, o)) };
    V Fresh(string name, V v) => Leaves(Open(v), o => new Each(NewVar(name, TypeOf(o), null), TypeOf(o)));
    void Store(V to, V from)
    {
        switch (to, Open(from)) { case (Each x, var y): if (TypeOf(y) != Types.None) Line($"{x.Text} = {Text(y)};"); break; case (Parts x, Parts y): for (var k = 0; k < x.Of.Length; k++) Store(x.Of[k], y.Of[k]); break; case (OneOf x, OneOf y): Store(x.Case, y.Case); for (var k = 0; k < x.Of.Length; k++) if (x.Of[k] is { } o && y.Of[k] is { } q) Store(o, q); break; case (Once, _): break; default: throw new Refused("cannot store"); }
    }

    // The function for arguments of this pattern: numbers of the shader come as parameters, what is known is written into the body.
    V CallShader(int number, V[] arguments, TypeId result)
    {
        var f = p.Functions[number]; if (open.Contains(number)) throw new Refused($"{f.Name} calls itself, which a GPU cannot do");
        for (var i = 0; i < arguments.Length; i++) if (arguments[i] is not (Fun or Once or Row)) arguments[i] = Open(arguments[i]);
        var given = new Texts(); var kinds = new Texts(); var names = new Texts(); var n = 0;
        V Take(V v) => v switch { Fun x => x with { Keeps = x.Keeps.Select(Take).ToArray() }, Once => v, Row r => r with { At = Param(r.At, Types.Int) }, Each x => new Each(Param(x.Text, x.Type), x.Type), _ => Leaves(v, o => o is Parts or OneOf ? o : Take(o)) };
        string Param(string text, TypeId t) { given.Add(text); kinds.Add(Kind(t)); names.Add($"p{n++}"); return names[^1]; }
        var inside = arguments.Select(Take).ToArray(); var key = number + (b?.Maybe == true ? "?" : "!") + KeyOf(b?.Guard) + string.Join("|", arguments.Select(Pattern));
        if (!made.TryGetValue(key, out var m))
        {
            var outer = b; b = new Body { F = f, Env = new V?[f.Locals.Count], Stores = new int[f.Locals.Count], Maybe = outer?.Maybe ?? false, Guard = outer?.Guard }; open.Add(number);
            Walk.All(f.Body, s => { if (s is StoreLocal l) b.Stores[l.Local]++; }, _ => { });
            for (var i = 0; i < f.ParameterCount; i++) { b.Env[i] = inside[i]; if (b.Stores[i] > 0) { var var = Fresh(f.Locals[i].Name, inside[i]); Store(var, inside[i]); b.Env[i] = var; } }
            Run(f.Body); if (b.Returns.Count == 0) throw new Refused($"{f.Name} never gives a value");
            var shape = b.Returns[0].Value; foreach (var r in b.Returns.Skip(1)) shape = Join(shape, r.Value); if (shape is not Once) shape = Open(shape); if (shape is Row or Once && shape is Row) shape = new Each("", TypeOf(shape));
            var outs = new System.Collections.Generic.List<TypeId>(); shape = Leaves(shape, o => { if (o is Once) return o; outs.Add(TypeOf(o)); return new Each($"a{outs.Count - 1}", TypeOf(o)); });
            var type = outs.Count == 0 ? "void" : outs.Count == 1 ? Kind(outs[0]) : "R" + string.Concat(outs.Select(o => Kind(o)[0])); if (outs.Count > 1 && seen.Add(type)) structs.Append($"struct {type} {{ {string.Concat(outs.Select((o, k) => $"{Kind(o)} a{k}; "))}}};\n");
            var name = $"f{made.Count}_{Clean(f.Name.Split('(')[0].Split('.')[^1])}"; var code = b.Code.ToString();
            foreach (var r in b.Returns)
            {
                var texts = new Texts(); Pick(shape, r.Value is Once && shape is not Once ? Open(r.Value) : r.Value, texts); var pad = new string(' ', r.Margin * 2);
                code = code.Replace(r.Mark, outs.Count == 0 ? pad + "return;\n" : outs.Count == 1 ? $"{pad}return {texts[0]};\n" : $"{pad}{{ {type} r; {string.Concat(texts.Select((t, k) => $"r.a{k} = {t}; "))}return r; }}\n");
            }
            functions.Append($"// {f.Name}\n{type} {name}({string.Join(", ", kinds.Zip(names, (k, q) => k + " " + q))}) {{\n{b.Vars}{code}}}\n");
            made[key] = m = new(name, shape, outs.Count); b = outer!; open.RemoveAt(open.Count - 1);
        }
        if (m.Outs == 0) return m.Result; var call = $"{m.Name}({string.Join(", ", given)})"; if (m.Outs == 1) { var one = $"t_{next++}"; var t = Types.None; Leaves(m.Result, o => { if (o is Each x) t = x.Type; return o; }); Line($"{Kind(t)} {one} = {call};"); return Leaves(m.Result, o => o is Each x ? x with { Text = one } : o); }
        var types = new System.Collections.Generic.List<TypeId>(); Leaves(m.Result, o => { if (o is Each x) types.Add(x.Type); return o; }); var temp = $"t_{next++}"; Line($"R{string.Concat(types.Select(t => Kind(t)[0]))} {temp} = {call};"); return Leaves(m.Result, o => o is Each x ? x with { Text = temp + "." + x.Text } : o);
    }
    void Pick(V shape, V value, Texts into)
    {
        switch (shape) { case Once: return; case Each x when x.Type != Types.None: into.Add(Text(value)); return; case Parts x: { var y = (Parts)Open(value); for (var k = 0; k < x.Of.Length; k++) Pick(x.Of[k], y.Of[k], into); return; } case OneOf x: { var y = (OneOf)Open(value); Pick(x.Case, y.Case, into); for (var k = 0; k < x.Of.Length; k++) if (x.Of[k] is { } o) Pick(o, y.Of[k]!, into); return; } }
    }

    // ---- statements
    bool dead;
    void Run(Stats all) { foreach (var s in all) { var here = b; try { One(s.Form); } catch (Refused r) { var n = -1; for (var i = 0; i < p.Functions.Count; i++) if (p.Functions[i] == here.F) n = i; if (r.Path.Count == 0 || r.Path[^1].Function != n) r.Path.Add((n, s.At.Start)); throw; } if (dead) { dead = false; return; } } }
    static bool LeavesOut(Stats all) { var r = false; Walk.All(all, s => r |= s is Return or Break or Continue or Stop, _ => { }); return r; }
    void One(StatementForm form)
    {
        switch (form)
        {
            case StoreLocal x:
                {
                    var v = Eval(x.Value); if (b.Stores[x.Local] == 1) { b.Env[x.Local] = Keep(b.F.Locals[x.Local].Name, v); break; }
                    b.Env[x.Local] ??= Fresh(b.F.Locals[x.Local].Name, new Once(Zero(b.F.Locals[x.Local].Type))); Store(b.Env[x.Local]!, v); break;
                }
            case If x: Branch(Eval(x.Condition), () => Run(x.Then), () => Run(x.Else), x.Else.Count > 0, LeavesOut(x.Then) || LeavesOut(x.Else)); break;
            case Switch x:
                {
                    var on = Eval(x.On); var number = ShapeOf(TypeOf(on)) is MaybeShape or UnionShape ? null : on is Once or Each ? on : new Each(Text(on), Types.Int); if (number is Each e) number = new Each(NewVar("on", Types.Int, e.Text), Types.Int);
                    V Is(int k) => number == null ? IsCaseOf(on, k) : number is Once o ? new Once(new Compare(Relation.Equal, NumberKind.Int, Types.Of(o.E) == Types.Int ? o.E : new EnumNumber(o.E), new IntLiteral(k)), o.When) : new Each($"({Text(number)} == {k})", Types.Bool);
                    void Arm(int k)
                    {
                        if (k == x.Arms.Count) { if (x.Else != null) Run(x.Else); return; }
                        if (k == x.Arms.Count - 1 && x.Else == null) { Run(x.Arms[k].Body); return; }
                        V c = Is(x.Arms[k].Numbers[0]); foreach (var q in x.Arms[k].Numbers.Skip(1)) c = Either(c, Is(q)); Branch(c, () => Run(x.Arms[k].Body), () => Arm(k + 1), true, true);
                    }
                    Arm(0); break;
                }
            case Loop x:
                {
                    var (maybe, loop) = (b.Maybe, new OpenLoop { Number = x.Number, Step = x.Step }); Declare(x.Body); b.Maybe = true; Line("for (;;) {"); b.Margin++; b.Loops.Add(loop); var before = b.Code.Length; Run(x.Body); Run(x.Step); b.Loops.RemoveAt(b.Loops.Count - 1); b.Margin--; Line("}"); b.Maybe = maybe || LeavesOut(x.Body);
                    if (loop.Leave != null || loop.Again != null) throw new Refused("leaving two loops at once is not written yet"); break;
                }
            case Break x: { if (b.Loops[^1].Number != x.Loop) throw new Refused("leaving two loops at once is not written yet"); Line("break;"); dead = true; break; }
            case Continue x: { if (b.Loops[^1].Number != x.Loop) throw new Refused("leaving two loops at once is not written yet"); Run(b.Loops[^1].Step); Line("continue;"); dead = true; break; }
            case Return x: { var v = b.F.Result == Types.None ? new Once(Nothing) : Eval(x.Value); if (v is not Once) v = Leaves(Open(v), o => o is Row ? new Each(Text(o), TypeOf(o)) : o); var mark = $"@R{next++}@\n"; b.Returns.Add((mark, b.Margin, v)); b.Code.Append(mark); dead = true; break; }
            case Stop: { var mark = $"@R{next++}@\n"; b.Returns.Add((mark, b.Margin, new Once(Zero(b.F.Result)))); b.Code.Append(mark); dead = true; break; }
            case Evaluate x: { if (Types.Of(x.Value) == Types.None && x.Value is not NewValue) throw new Refused("a call that gives nothing changes something, which a function on the GPU cannot do"); Eval(x.Value); break; }
            default: throw new Refused($"{form switch { StoreField => "changes a field", StoreStatic => "changes a static", _ => "changes a list" }}, which a function on the GPU cannot do");
        }
    }
    // A variable that a loop sets has to stand outside of it.
    void Declare(Stats all) => Walk.All(all, s => { if (s is StoreLocal x && b.Stores[x.Local] > 1) b.Env[x.Local] ??= Fresh(b.F.Locals[x.Local].Name, new Once(Zero(b.F.Locals[x.Local].Type))); }, _ => { });
    V Either(V x, V y) => x is Once { E: BoolLiteral a } ? a.Value ? x : y : y is Once { E: BoolLiteral c } ? c.Value ? y : x : x is Once m && y is Once n ? new Once(new Or(Guarded(m), Guarded(n))) : new Each($"({Text(x)} || {Text(y)})", Types.Bool);
    // Runs one of two pieces. A condition that is known keeps both pieces known as well: what they calculate on the CPU, they calculate under it.
    void Branch(V c, System.Action then, System.Action other, bool hasElse, bool leaves)
    {
        if (c is Once { E: BoolLiteral l }) { if (l.Value) then(); else if (hasElse) other(); return; }
        var (maybe, guard) = (b.Maybe, b.Guard); Declare2(c); Line($"if ({Text(c)}) {{"); b.Margin++; if (c is Once o) b.Guard = Both(guard, Guarded(o)); else b.Maybe = true; then(); var d1 = dead; dead = false; b.Margin--; b.Guard = guard;
        if (hasElse) { Line("} else {"); b.Margin++; if (c is Once q) b.Guard = Both(guard, new Not(Guarded(q))); other(); b.Margin--; b.Guard = guard; }
        var d2 = dead; Line("}"); dead = hasElse && d1 && d2; b.Maybe = maybe || leaves;
    }
    void Declare2(V c) { }

    // ---- expressions, in the order in which they run
    V Number(ArithmeticOperator op, NumberKind kind, V x, V y)
    {
        if (kind is NumberKind.Long or NumberKind.Double) throw new Refused($"a {kind} does not exist on a GPU"); var t = Types.OfNumber(kind); var whole = kind == NumberKind.Int && op is ArithmeticOperator.Divide or ArithmeticOperator.Remainder && kind == NumberKind.Int;
        if (x is Once m && y is Once n && (lift || IsLiteral(m.E) && IsLiteral(n.E)))
        {
            var when = Both(m.When, n.When); if (whole && n.E is not IntLiteral && b.Maybe) when = Both(when, new Compare(Relation.Greater, NumberKind.Int, n.E, new IntLiteral(0))); return new Once(new Arithmetic(op, kind, m.E, n.E), when ?? (whole && n.E is not IntLiteral ? b.Guard : null));
        }
        var (a, c) = (Text(x), Text(y));
        if (whole && y is not Once { E: IntLiteral { Value: > 0 } }) return new Each($"{(op == ArithmeticOperator.Divide ? "quotient" : "remainder")}({a}, {c})", t);
        return new Each(op switch { ArithmeticOperator.Remainder when kind == NumberKind.Float => $"fmod({a}, {c})", ArithmeticOperator.ShiftLeft => $"({a} << ({c} & 31))", ArithmeticOperator.ShiftRight => $"({a} >> ({c} & 31))", ArithmeticOperator.ShiftRightUnsigned => $"int(uint({a}) >> ({c} & 31))", _ => $"({a} {op switch { ArithmeticOperator.Add => "+", ArithmeticOperator.Subtract => "-", ArithmeticOperator.Multiply => "*", ArithmeticOperator.Divide => "/", ArithmeticOperator.Remainder => "%", ArithmeticOperator.And => "&", ArithmeticOperator.Or => "|", _ => "^" }} {c})" }, t);
    }
    Once? Known(V v) => v is Once o && (lift || IsLiteral(o.E)) ? o : null;
    V Eval(Expression e)
    {
        switch (e)
        {
            case IntLiteral or FloatLiteral or BoolLiteral or EnumLiteral or StringLiteral: return new Once(e);
            case LoadLocal x: return b.Env[x.Local] ?? throw new Refused("a local that is not set");
            case LoadStatic: return new Once(e);
            case LoadField x: return Eval(x.Object) switch { Once o => new Once(new LoadField(o.E, x.Field, x.Type), Types.Of(o.E) == Types.None ? null : o.When), Row r => r with { Path = q => new LoadField(r.Path(q), x.Field, x.Type), Type = x.Type }, _ => throw new Refused("a field of what is no object") };
            case LoadPart x: return Part(Eval(x.Value), x.Part, x.Type);
            case LoadCount x: return Eval(x.List) is Once counted ? new Once(new LoadCount(counted.E), counted.When) : throw new Refused("the length of a list inside of a list");
            case LoadItem x:
                {
                    var (l, i) = (Eval(x.List), Eval(x.At)); if (l is not Once list) throw new Refused("a list inside of a list cannot go to the GPU");
                    if (i is Once at) { var inside = new And(new Compare(Relation.GreaterOrEqual, NumberKind.Int, at.E, new IntLiteral(0)), new Compare(Relation.Less, NumberKind.Int, at.E, new LoadCount(list.E))); return new Once(new LoadItem(list.E, at.E, x.Type), Both(Both(list.When, at.When), b.Maybe ? inside : b.Guard)); }
                    if (list.When != null) throw new Refused("a list that is not always there"); var key = Key(list.E);
                    if (!lists.TryGetValue(key, out var one)) { var local = HostLocals.Count; HostLocals.Add(new Local("", Types.Of(list.E))); Lets.Add((local, list.E)); var known = new LoadLocal(local, Types.Of(list.E)); var (off, cnt) = (HostLocals.Count, 0); HostLocals.Add(new Local("", Types.Int)); cnt = SlotOf(Word(new LoadCount(known))); one = lists[key] = new Listed { E = known, Number = Lists.Count, Offset = off, Count = cnt }; Lists.Add(one); }
                    var start = SlotOf(Word(new LoadLocal(one.Offset, Types.Int))); var row = clamp ? $"int(min(uint({Text(i)}), uint(max(asint({At(one.Count)}), 1) - 1)))" : Text(i); return new Row(one, $"(asint({At(start)}) + {row} * @S{one.Number}@)", q => q, _ => null, x.Type);
                }
            case LoadCase x: return CaseOf(Eval(x.Union), x.Case, x.Type);
            case IsCase x: return IsCaseOf(Eval(x.Union), x.Case);
            case EnumNumber x: return Eval(x.Of) switch { Once { E: EnumLiteral n } => new Once(new IntLiteral(n.Number)), Once o => new Once(new EnumNumber(o.E), o.When), var v => new Each(Text(v), Types.Int) };
            case Arithmetic x: { var l = Eval(x.Left); return Number(x.Operator, x.Number, l, Eval(x.Right)); }
            case Negate x: { var v = Eval(x.Of); return Known(v) is { } o ? new Once(new Negate(x.Number, o.E), o.When) : new Each($"(-{Text(v)})", Types.OfNumber(x.Number)); }
            case Convert x:
                {
                    var v = Eval(x.Of); if (Known(v) is { } o) return new Once(new Convert(x.From, x.To, o.E), o.When);
                    return (x.From, x.To) switch { (NumberKind.Int or NumberKind.Byte, NumberKind.Float) => new Each($"float({Text(v)})", Types.Float), (NumberKind.Float, NumberKind.Int) => new Each($"whole({Text(v)})", Types.Int), (NumberKind.Byte, NumberKind.Int) => new Each(Text(v), Types.Int), _ => throw new Refused($"{x.From} to {x.To} does not exist on a GPU") };
                }
            case Compare x:
                {
                    var l = Eval(x.Left); var r = Eval(x.Right); if (l is Once m && r is Once n) { if (x.Number == NumberKind.Int && Key(m.E) == Key(n.E)) return new Once(x.Relation is Relation.Equal or Relation.LessOrEqual or Relation.GreaterOrEqual ? True : False); if (lift) return new Once(new Compare(x.Relation, x.Number, m.E, n.E), Both(m.When, n.When)); }
                    return new Each($"({Text(l)} {x.Relation switch { Relation.Equal => "==", Relation.Unequal => "!=", Relation.Less => "<", Relation.LessOrEqual => "<=", Relation.Greater => ">", _ => ">=" }} {Text(r)})", Types.Bool);
                }
            case Equal x: { var l = Eval(x.Left); var r = Eval(x.Right); return l is Once m && r is Once n ? new Once(new Equal(m.E, n.E), Both(m.When, n.When)) : new Each($"({Text(l)} == {Text(r)})", Types.Bool); }
            case Not x: return Eval(x.Of) switch { Once { E: BoolLiteral l } => new Once(l.Value ? False : True), Once o => new Once(new Not(o.E), o.When), var v => new Each($"(!{Text(v)})", Types.Bool) };
            case And x: return Short(Eval(x.Left), x.Right, true);
            case Or x: return Short(Eval(x.Left), x.Right, false);
            case Conditional x: return Pick2(Eval(x.Condition), x.Then, x.Else);
            case NewValue x: { var parts = x.Parts.Select(Eval).ToArray(); return parts.All(q => q is Once { When: null }) ? new Once(new NewValue([.. parts.Select(q => ((Once)q).E)], x.Type)) : new Parts(parts, x.Type); }
            case NewCase x: { var of = Eval(x.Of); if (of is Once { When: null } o) return new Once(new NewCase(x.Case, o.E, x.Type)); var cases = CasesOf(x.Type); return new OneOf(new Once(new IntLiteral(x.Case)), cases.Select((c, k) => c == Types.None ? null : k == x.Case ? Open(of) : Open(new Once(Zero(c)))).ToArray(), x.Type); }
            case NewList x: { var items = x.Items.Select(Eval).ToArray(); return items.All(q => q is Once { When: null }) ? new Once(new NewList([.. items.Select(q => ((Once)q).E)], x.Type)) : throw new Refused("a list that is made on the GPU"); }
            case NewFunc x: return new Fun(x.Function, x.Keeps.Select(Eval).ToArray());
            case CallFunc x: { var f = (Fun)Eval(x.Func); return Calls(f.Function, [.. f.Keeps, .. x.Arguments.Select(Eval)], x.Type); }
            case Call x: return Calls(x.Function, x.Arguments.Select(Eval).ToArray(), x.Type);
            case CallExternal x:
                {
                    var a = x.Arguments.Select(Eval).ToArray(); var ex = p.Externals[x.External]; if (a.All(q => q is Once) && (lift || !ex.IsRuntime) && (ex.IsRuntime || Asks.Contains(ex.Name))) return Let(new CallExternal(x.External, [.. a.Select(q => ((Once)q).E)], x.Type), a.Aggregate((Expression?)null, (w, q) => Both(w, ((Once)q).When)));
                    if (!ex.IsRuntime) throw new Refused($"{ex.Name} is a function of the engine, which the GPU does not have"); var n = ex.Name.Replace("TinySystem_Math_", ""); if (ex.Name == "TinySystem_Bits_OfFloat") return new Each($"asint({Text(a[0])})", Types.Int); if (ex.Name == "TinySystem_Bits_ToFloat") return new Each($"asfloat({Text(a[0])})", Types.Float);
                    return Native.TryGetValue(n, out var f) ? new Each($"{f}({string.Join(", ", a.Select(Text))})", x.Type) : throw new Refused($"{ex.Name} is not on the GPU");
                }
            case Sequence x: foreach (var s in x.First) One(s.Form); return Eval(x.Then);
            case NewObject: throw new Refused("an object that is made on the GPU");
            case CallInterface: throw new Refused("a call through an interface is not written yet");
            default: throw new Refused("not on a GPU: " + ((object)e).GetType().Name);
        }
    }
    // Runs a piece aside: gives its value and the lines it needed.
    (V Value, string Lines) Aside(System.Func<V> run) { var (code, margin) = (b.Code, b.Margin); b.Code = new(); b.Margin++; var v = run(); var lines = b.Code.ToString(); b.Code = code; b.Margin = margin; return (v, lines); }
    V Short(V left, Expression right, bool and)
    {
        if (left is Once { E: BoolLiteral l }) return l.Value == and ? Eval(right) : left; var (maybe, guard) = (b.Maybe, b.Guard); if (left is Once o) b.Guard = Both(guard, and ? Guarded(o) : new Not(Guarded(o))); else b.Maybe = true;
        var (r, lines) = Aside(() => Eval(right)); b.Maybe = maybe; b.Guard = guard; if (lines == "" && left is Once m && r is Once n) return new Once(and ? new And(m.E, Guarded(n)) : new Or(m.E, Guarded(n)), m.When);
        if (lines == "") return new Each($"({Text(left)} {(and ? "&&" : "||")} {Text(r)})", Types.Bool); var name = NewVar("both", Types.Bool, Text(left)); Line($"if ({(and ? "" : "!")}{name}) {{"); b.Code.Append(lines); b.Margin++; Line($"{name} = {Text(r)};"); b.Margin--; Line("}"); return new Each(name, Types.Bool);
    }
    V Pick2(V c, Expression then, Expression other)
    {
        if (c is Once { E: BoolLiteral l }) return Eval(l.Value ? then : other); var (maybe, guard) = (b.Maybe, b.Guard);
        if (c is Once o) b.Guard = Both(guard, Guarded(o)); else b.Maybe = true; var (x, before) = Aside(() => Eval(then)); if (c is Once q) b.Guard = Both(guard, new Not(Guarded(q))); var (y, after) = Aside(() => Eval(other)); b.Maybe = maybe; b.Guard = guard;
        if (c is Once k && x is Once m && y is Once n && before == "" && after == "") return new Once(new Conditional(k.E, Guarded(m), Guarded(n)), k.When); if (IsNumber(TypeOf(x)) && before == "" && after == "") return new Each($"({Text(c)} ? {Text(x)} : {Text(y)})", TypeOf(x));
        var shape = Open(Join(x, y)); var into = Leaves(shape, z => z is Once ? z : new Each(NewVar("either", TypeOf(z), null), TypeOf(z))); Line($"if ({Text(c)}) {{"); b.Code.Append(before); b.Margin++; Store(into, x); b.Margin--; Line("} else {"); b.Code.Append(after); b.Margin++; Store(into, y); b.Margin--; Line("}"); return into;
    }
    V Calls(int number, V[] a, TypeId result)
    {
        var f = p.Functions[number]; var name = f.Name.Split('(')[0];
        if (name == "Lub.Gpu.Sample") { if (a[0] is not Once t) throw new Refused("which texture it is has to be known before the draw"); var key = Key(t.E); if (!textures.TryGetValue(key, out var k)) { textures[key] = k = Textures.Count; Textures.Add(Guarded(t)); } var uv = (Parts)Open(a[1]); var s = $"t_{next++}"; Line($"float4 {s} = LUB_SAMPLE_LOD(picture{k}, float2({Text(uv.Of[0])}, {Text(uv.Of[1])}));"); return new Parts("xyzw".Select(c => (V)new Each($"{s}.{c}", Types.Float)).ToArray(), result); }
        var (quiet, stops) = Does(number); if (!quiet) throw new Refused($"{f.Name} changes something, which a function on the GPU cannot do");
        if (lift && a.All(q => q is Once)) { if (stops && b.Maybe) throw new Refused($"{f.Name} could stop, and is only asked for some corners or pixels"); return Let(new Call(number, [.. a.Select(q => ((Once)q).E)], result), Both(a.Aggregate((Expression?)null, (w, q) => Both(w, ((Once)q).When)), stops ? b.Guard : null)); }
        if (native > 0 && name == "Lub.Vec3.Normalize") { var v = ((Parts)Open(a[0])).Of.Select(Text).ToArray(); var u = $"t_{next++}"; Line(native == 1 ? $"float3 {u} = normalize(float3({string.Join(", ", v)}));" : $"float3 {u} = towards(float3({string.Join(", ", v)}));"); return new Parts("xyz".Select(c => (V)new Each($"{u}.{c}", Types.Float)).ToArray(), result); }
        return CallShader(number, a, result);
    }

    // ---- the whole of a draw
    public (string Vertex, string Fragment) Draw(Fun corner, Fun pixel, bool many)
    {
        b = null!; var numbers = many ? new V[] { new Each("int(corner)", Types.Int), new Each("int(one)", Types.Int) } : [new Each("int(corner)", Types.Int)]; b = new Body { F = p.Functions[corner.Function] };
        var made = (Parts)Open(CallShader(corner.Function, [.. corner.Keeps, .. numbers], p.Functions[corner.Function].Result)); var body = b.Code.ToString(); var floats = new Texts(); var wholes = new Texts();
        var at = (Parts)Open(made.Of[0]); var passed = Leaves(Open(made.Of[1]), o => { if (o is Once) return o; var t = TypeOf(o); var (l, n, r) = t == Types.Float ? (floats, "i.x", "") : (wholes, "i.y", ""); l.Add(t == Types.Bool ? $"({Text(o)} ? 1 : 0)" : Text(o)); var k = l.Count - 1; return new Each(t == Types.Bool ? $"({n}{k / 4}[{k % 4}] != 0)" : $"{n}{k / 4}[{k % 4}]", t); });
        static string Pack(Texts l, string type) => string.Concat(l.Chunk(4).Select((c, k) => $"  o.{(type == "float" ? "x" : "y")}{k} = {type}4({string.Join(", ", c.Concat(Enumerable.Repeat("0", 4 - c.Length)))});\n"));
        var io = string.Concat(floats.Chunk(4).Select((_, k) => $"  float4 x{k} : TEXCOORD{k};\n")) + string.Concat(wholes.Chunk(4).Select((_, k) => $"  nointerpolation int4 y{k} : TEXCOORD{floats.Chunk(4).Count() + k};\n"));
        var vertex = $"struct Out {{\n{io}  float4 at : SV_Position;\n}};\n[shader(\"vertex\")] Out vs_main(uint corner : LUB_VERTEX_ID{(many ? ", uint one : LUB_INSTANCE_ID" : "")}) {{\n{body}  Out o;\n{Pack(floats, "float")}{Pack(wholes, "int")}  o.at = float4({string.Join(", ", at.Of.Select(Text))});\n  return o;\n}}\n"; vertex = Take() + vertex;
        this.made.Clear(); seen.Clear(); b = new Body { F = p.Functions[pixel.Function] }; var color = (OneOf)Open(CallShader(pixel.Function, [.. pixel.Keeps, passed], p.Functions[pixel.Function].Result)); body = b.Code.ToString();
        var none = color.Case is Once { E: IntLiteral { Value: 1 } } ? "" : $"  if ({Text(color.Case)} == 0) discard;\n"; var fragment = $"{(io == "" ? "" : $"struct In {{\n{io}}};\n")}[shader(\"fragment\")] float4 fs_main({(io == "" ? "" : "In i")}) : SV_Target {{\n{body}{none}  return float4({string.Join(", ", ((Parts)Open(color.Of[1]!)).Of.Select(Text))});\n}}\n"; fragment = Take() + fragment;
        return (Close(vertex), Close(fragment));
    }
    string Take() { var s = structs.ToString() + functions; structs.Clear(); functions.Clear(); return s; }
    string Close(string code)
    {
        foreach (var l in Lists) code = code.Replace($"@S{l.Number}@", ((l.Columns.Count + 3) / 4).ToString()); var head = new StringBuilder(); if (code.Contains("words[")) head.Append("StructuredBuffer<float4> words;\n"); for (var i = 0; i < Textures.Count; i++) if (code.Contains($"(picture{i},")) head.Append($"LUB_TEXTURE2D(picture{i});\n");
        if (code.Contains("towards(")) head.Append("float3 towards(float3 v) { float l = dot(v, v); return v * (l > 0.0 ? rsqrt(l) : 0.0); }\n");
        if (code.Contains("whole(")) head.Append("int whole(float x) { return x != x ? 0 : x >= 2147483648.0 ? 2147483647 : int(max(x, -2147483648.0)); }\n");
        if (code.Contains("quotient(")) head.Append("int quotient(int a, int b) { return b == 0 || (b == -1 && a == int(0x80000000)) ? 0 : a / b; }\n"); if (code.Contains("remainder(")) head.Append("int remainder(int a, int b) { return b == 0 || b == -1 ? 0 : a % b; }\n"); return head + code;
    }
}

// Goes through statements and expressions.
static class Walk
{
    public static void All(Stats all, System.Action<StatementForm> s, System.Action<Expression> e) { foreach (var one in all) One(one.Form, s, e); }
    static void One(StatementForm f, System.Action<StatementForm> s, System.Action<Expression> e)
    {
        s(f);
        switch (f)
        {
            case StoreLocal x: In(x.Value, s, e); break;
            case StoreStatic x: In(x.Value, s, e); break;
            case StoreField x: In(x.Object, s, e); In(x.Value, s, e); break;
            case StoreItem x: In(x.List, s, e); In(x.At, s, e); In(x.Value, s, e); break;
            case AddItem x: In(x.List, s, e); In(x.Value, s, e); break;
            case AddItems x: In(x.List, s, e); In(x.From, s, e); break;
            case InsertItem x: In(x.List, s, e); In(x.At, s, e); In(x.Value, s, e); break;
            case RemoveItem x: In(x.List, s, e); In(x.At, s, e); break;
            case ClearList x: In(x.List, s, e); break;
            case Evaluate x: In(x.Value, s, e); break;
            case Return x: In(x.Value, s, e); break;
            case Stop x: In(x.Text, s, e); break;
            case If x: In(x.Condition, s, e); All(x.Then, s, e); All(x.Else, s, e); break;
            case Switch x: In(x.On, s, e); foreach (var a in x.Arms) All(a.Body, s, e); if (x.Else != null) All(x.Else, s, e); break;
            case Loop x: All(x.Body, s, e); All(x.Step, s, e); break;
        }
    }
    static void In(Expression x, System.Action<StatementForm> s, System.Action<Expression> e)
    {
        e(x); void Each(Exprs l) { foreach (var o in l) In(o, s, e); }
        switch (x)
        {
            case LoadField o: In(o.Object, s, e); break;
            case LoadPart o: In(o.Value, s, e); break;
            case LoadItem o: In(o.List, s, e); In(o.At, s, e); break;
            case LoadCount o: In(o.List, s, e); break;
            case LoadCase o: In(o.Union, s, e); break;
            case Arithmetic o: In(o.Left, s, e); In(o.Right, s, e); break;
            case Negate o: In(o.Of, s, e); break;
            case Convert o: In(o.Of, s, e); break;
            case Compare o: In(o.Left, s, e); In(o.Right, s, e); break;
            case Equal o: In(o.Left, s, e); In(o.Right, s, e); break;
            case Not o: In(o.Of, s, e); break;
            case And o: In(o.Left, s, e); In(o.Right, s, e); break;
            case Or o: In(o.Left, s, e); In(o.Right, s, e); break;
            case Conditional o: In(o.Condition, s, e); In(o.Then, s, e); In(o.Else, s, e); break;
            case NewValue o: Each(o.Parts); break;
            case NewCase o: In(o.Of, s, e); break;
            case NewObject o: foreach (var f in o.Fields) In(f.Value, s, e); break;
            case NewList o: Each(o.Items); break;
            case NewFilled o: In(o.Item, s, e); In(o.Count, s, e); break;
            case NewString o: Each(o.Pieces); break;
            case NewFunc o: Each(o.Keeps); break;
            case IsCase o: In(o.Union, s, e); break;
            case EnumNumber o: In(o.Of, s, e); break;
            case AsInterface o: In(o.Object, s, e); break;
            case Call o: Each(o.Arguments); break;
            case CallExternal o: Each(o.Arguments); break;
            case CallInterface o: In(o.Object, s, e); Each(o.Arguments); break;
            case CallFunc o: In(o.Func, s, e); Each(o.Arguments); break;
            case Sequence o: All(o.First, s, e); In(o.Then, s, e); break;
        }
    }
}
