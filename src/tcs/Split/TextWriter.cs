using Il;
using Shapes;

namespace Split;

// A loop that is being written. What goes further than its end sets a flag and leaves it first.
class TextLoop
{
    public required int Loop;
    public required List<Statement> Step;
    public List<Onward> Further = [];
}

// Writes one stage as WGSL, straight from its statements. Everything means what it means in SpirvWriter.
//
// The first part goes through the stage and writes what looks the same in every language that looks like C. What does not is in the second part, one
// function for each such thing.
//
// The locals of the stage are variables at the top of its function, because what is set inside of a block may be read behind it.
class TextWriter
{
    public required Stage Stage;
    public required Found Found;

    List<string> variables = []; // that the stage does not have: flags, and literals that must not be constant
    List<string> code = [];
    int depth = 1;
    int flags = 0;
    HashSet<int> rows = []; // the locals that hold a row of the words
    List<TextLoop> loops = [];
    bool isReachable = true;
    bool divides = false; // what the module needs besides the stage
    bool takesRests = false;
    bool rounds = false;
    bool grows = false;

    public string Write()
    {
        All(Stage.Body);
        Finish();
        List<string> locals = [];
        // The first one stands for the words
        for (var i = 1; i < Stage.Locals.Count; i++) locals.Add($"  {Declared(NameOf(i), rows.Contains(i) ? FourOf(Types.Int) : TypeOf(Stage.Locals[i].Type), InputOrNull(i))}\n");
        List<string> pieces = [.. Rules(), .. Resources(), .. Structs(), .. Functions(), Head(), .. locals, .. variables, .. code, "}"];
        return pieces.Join("");
    }

    // ---- Lines

    void Line(string line) => code.Add($"{Lists.Repeat("  ", depth).Join("")}{line}\n");

    void Open(string head)
    {
        Line($"{head} {{");
        depth++;
    }

    void Close()
    {
        depth--;
        Line("}");
    }

    // ---- Expressions. One with operands stands in parentheses, so nobody has to know what binds closer.

    static string NameOf(int local) => $"v{local}";

    string Spell(Expression form)
    {
        switch (form)
        {
            case IntLiteral x: return Int(x.Value);
            case EnumLiteral x: return Int(x.Number);
            case FloatLiteral x: return Float(x.Value);
            case BoolLiteral x: return x.Value ? "true" : "false";
            case LoadLocal x: return NameOf(x.Local);
            case LoadPart x: return RowOrNull(x.Value) is { } row ? FloatOfBits($"{row}{Part(x.Part)}") : $"{Spell(x.Value)}{Part(x.Part)}";
            case Arithmetic x: return Calculated(x);
            case Negate x: return $"(-{Operands([x.Of])[0]})";
            case Convert x: return Converted(x);
            case Compare x: return Between(x.Left, SignOf(x.Relation), x.Right);
            case Equal x: return Between(x.Left, "==", x.Right);
            case Not x: return $"(!{Operands([x.Of])[0]})";
            case And x: return Between(x.Left, "&", x.Right);
            case Or x: return Between(x.Left, "|", x.Right);
            case Conditional x:
                var all = Operands([x.Condition, x.Then, x.Else]);
                return Choice(all[0], all[1], all[2]);
            case EnumNumber x: return Spell(x.Of);
            case CallExternal x: return Called(x);
            case Call x:
                if (x.Function == Found.ReadNumber) return $"{ListOf(WhichOf(x))}[{Spell(x.Arguments[1])}]";
                if (x.Function == Found.Ddx || x.Function == Found.Ddy)
                {
                    grows = true;
                    return Growth(x.Function == Found.Ddx, Operands([x.Arguments[0]])[0]);
                }
                return Sampled(TextureOf(WhichOf(x)), Spell(x.Arguments[1]), Spell(x.Arguments[2]));
            default: throw new Exception("this is not in a stage");
        }
    }

    // The operands of one operation. With literals alone the operation would be constant, and a constant one is refused when it overflows or gives no
    // number. So one of them is a variable then, and nothing but a literal is ever constant.
    List<string> Operands(List<Expression> operands)
    {
        var all = operands.Select(operand => Spell(operand));
        if (operands.All(operand => IsLiteral(operand))) all[0] = Variable(Types.Of(operands[0]), all[0]);
        return all;
    }

    static bool IsLiteral(Expression form) => form switch
    {
        IntLiteral or EnumLiteral or FloatLiteral or BoolLiteral => true,
        EnumNumber x => IsLiteral(x.Of),
        Convert x => IsSame(x) && IsLiteral(x.Of),
        _ => false,
    };

    string Variable(TypeId type, string value)
    {
        var name = $"k{variables.Count}";
        variables.Add($"  {Declared(name, TypeOf(type), value)}\n");
        return name;
    }

    string Between(Expression left, string sign, Expression right)
    {
        var sides = Operands([left, right]);
        return $"({sides[0]} {sign} {sides[1]})";
    }

    static string SignOf(Relation relation) => relation switch
    {
        Relation.Equal => "==",
        Relation.Unequal => "!=",
        Relation.Less => "<",
        Relation.LessOrEqual => "<=",
        Relation.Greater => ">",
        Relation.GreaterOrEqual => ">=",
    };

    static string Part(int number) => number switch { 0 => ".x", 1 => ".y", 2 => ".z", _ => ".w" };

    static int WhichOf(Call form) => form.Arguments[0] is IntLiteral x ? x.Value : 0;

    // Four ints, or null for four floats. The words are ints, and one becomes a float where it is read as one. The other way around an int that goes
    // over would be a float for a moment, one that is so small that a GPU may take it for 0.
    string? RowOrNull(Expression form) => form switch
    {
        LoadItem x => $"{Words()}[{Spell(x.At)}]",
        LoadLocal x => rows.Contains(x.Local) ? NameOf(x.Local) : null,
        _ => null,
    };

    string Calculated(Arithmetic form)
    {
        var sign = form.Operator switch
        {
            ArithmeticOperator.Add => "+",
            ArithmeticOperator.Subtract => "-",
            ArithmeticOperator.Multiply => "*",
            ArithmeticOperator.Divide => "/",
            ArithmeticOperator.Remainder => "%",
            ArithmeticOperator.And => "&",
            ArithmeticOperator.Or => "|",
            ArithmeticOperator.Xor => "^",
            _ => "",
        };
        if (sign == "") return Shifted(form);
        var isQuotient = form.Operator == ArithmeticOperator.Divide;
        var isRest = form.Operator == ArithmeticOperator.Remainder;
        if (form.Number == NumberKind.Float || !isQuotient && !isRest || form.Right is IntLiteral known && known.Value > 0) return Between(form.Left, sign, form.Right);
        divides = divides || isQuotient;
        takesRests = takesRests || isRest;
        return $"{(isQuotient ? "quotient" : "rest")}({Spell(form.Left)}, {Spell(form.Right)})";
    }

    // C# takes the last five bits of the places.
    string Shifted(Arithmetic form)
    {
        var sides = Operands([form.Left, form.Right]);
        var places = form.Right is IntLiteral known ? $"{known.Value & 31}u" : Unsigned($"{sides[1]} & 31i");
        return form.Operator switch
        {
            ArithmeticOperator.ShiftLeft => $"({sides[0]} << {places})",
            ArithmeticOperator.ShiftRight => $"({sides[0]} >> {places})",
            _ => Signed($"{Unsigned(sides[0])} >> {places}"),
        };
    }

    static bool IsSame(Convert form) => (form.From == NumberKind.Float) == (form.To == NumberKind.Float);

    string Converted(Convert form)
    {
        if (IsSame(form)) return Spell(form.Of);
        if (form.To == NumberKind.Float) return FloatOf(Operands([form.Of])[0]);
        rounds = true;
        return $"whole({Spell(form.Of)})";
    }

    string Called(CallExternal form)
    {
        var operation = Found.Operations[form.External];
        if (operation.Native == Native.Bits && form.Arguments[0] is LoadPart x && RowOrNull(x.Value) is { } row) return $"{row}{Part(x.Part)}";
        var arguments = Operands(form.Arguments);
        return operation.Native switch
        {
            Native.Bits => BitsOf(arguments[0]),
            Native.Floats => FloatOfBits(arguments[0]),
            _ => $"{NameOfOperation(operation.Number)}({arguments.Join(", ")})",
        };
    }

    // ---- Statements

    void All(List<Statement> statements)
    {
        foreach (var statement in statements)
        {
            if (!isReachable) return;
            One(statement.Form);
        }
    }

    void One(StatementForm form)
    {
        switch (form)
        {
            case StoreLocal x:
                var row = RowOrNull(x.Value);
                if (row != null) rows.Add(x.Local);
                Line($"{NameOf(x.Local)} = {row ?? Spell(x.Value)};");
                break;
            case If x: WriteIf(x); break;
            case Loop x: WriteLoop(x); break;
            case Break x: Leave(x.Loop, true); break;
            case Continue x: Leave(x.Loop, false); break;
            default: throw new Exception("this is not in a stage");
        }
    }

    void WriteIf(If form)
    {
        if (form.Condition is BoolLiteral known)
        {
            All(known.Value ? form.Then : form.Else);
            return;
        }
        Open($"if ({Spell(form.Condition)})");
        All(form.Then);
        Close();
        var reaches = isReachable || form.Else.Count == 0;
        isReachable = true;
        if (form.Else.Count > 0)
        {
            Open("else");
            All(form.Else);
            Close();
        }
        isReachable = reaches || isReachable;
    }

    // The step stands behind the body, and in front of every `continue` of this loop.
    void WriteLoop(Loop form)
    {
        var loop = new TextLoop { Loop = form.Number, Step = form.Step };
        loops.Add(loop);
        Open(Endless());
        All(form.Body);
        All(form.Step);
        Close();
        loops.RemoveAt(loops.Count - 1);
        isReachable = true;
        // What wanted to go further goes on from here
        foreach (var onward in loop.Further)
        {
            Open($"if ({FlagOf(onward)})");
            Line($"{FlagOf(onward)} = false;");
            Leave(onward.Loop, onward.IsBreak);
            Close();
            isReachable = true;
        }
    }

    static string FlagOf(Onward onward) => $"flag{onward.Flag}";

    void Leave(int loop, bool isBreak)
    {
        var inner = loops[loops.Count - 1];
        if (inner.Loop == loop)
        {
            if (!isBreak) All(inner.Step);
            Line(isBreak ? "break;" : "continue;");
        }
        else
        {
            var onward = inner.Further.FirstOrNull(one => one.Loop == loop && one.IsBreak == isBreak) ?? NewOnward(inner, loop, isBreak);
            Line($"{FlagOf(onward)} = true;");
            Line("break;");
        }
        isReachable = false;
    }

    Onward NewOnward(TextLoop inner, int loop, bool isBreak)
    {
        var onward = new Onward(loop, isBreak, flags);
        flags++;
        variables.Add($"  {Declared(FlagOf(onward), TypeOf(Types.Bool), "false")}\n");
        inner.Further.Add(onward);
        return onward;
    }

    // What the stage gives away.
    void Finish()
    {
        if (Stage.IsForItems())
        {
            AddItem();
            return;
        }
        if (Stage.IsDrawn is { } isDrawn)
        {
            Open($"if (!{Spell(isDrawn)})");
            Line(Drop());
            Close();
        }
        if (!HasOutput()) return;
        Line(Declared("given", "Given", null));
        if (Stage.IsForCorners())
        {
            Line($"given.at = {FourOf(Types.Float)}({Stage.Result.Select(number => Spell(number)).Join(", ")});");
            Give("mixed", Types.Float, Stage.Mixed);
            Give("whole", Types.Int, Stage.Whole);
        }
        else if (Stage.HasColor) Give("color", Types.Float, Stage.Result);
        if (Stage.Depth is { } depth) Line($"given.depth = {Spell(depth)};");
        Line("return given;");
    }

    bool HasOutput() => Stage.IsForCorners() || Stage.HasColor || Stage.Depth != null;

    void Give(string name, TypeId type, List<Expression> numbers)
    {
        for (var i = 0; i < numbers.Count; i += 4)
        {
            List<string> parts = [];
            for (var k = i; k < i + 4; k++) parts.Add(k < numbers.Count ? Spell(numbers[k]) : type == Types.Float ? Float(0) : Int(0));
            Line($"given.{name}{i / 4} = {FourOf(type)}({parts.Join(", ")});");
        }
    }

    // Puts the item into the list: at its own place, or behind those that are already there.
    void AddItem()
    {
        var isThere = $"{NameOf(1)} < {Spell(Stage.Count ?? new IntLiteral(0))}";
        Open($"if ({(Stage.IsDrawn is { } isDrawn ? $"({isThere}) & {Spell(isDrawn)}" : isThere)})");
        var size = Int(Stage.Result.Count);
        if (Stage.Most is { } most)
        {
            Line(Declared("room", TypeOf(Types.Int), Spell(most)));
            Line(Declared("place", TypeOf(Types.Int), CountedOn($"items[room * {size}]")));
            Open("if (place < room)");
            Line(Declared("start", TypeOf(Types.Int), $"place * {size}"));
        }
        else Line(Declared("start", TypeOf(Types.Int), $"{NameOf(1)} * {size}"));
        for (var i = 0; i < Stage.Result.Count; i++) Line(Stored($"items[start + {Int(i)}]", Spell(Stage.Result[i])));
        if (Stage.Most != null) Close();
        Close();
    }

    // ---- From here on it is WGSL

    static string TypeOf(TypeId type) => type == Types.Float ? "f32" : type == Types.Bool ? "bool" : type == Types.Int ? "i32" : "vec4<f32>";

    static string FourOf(TypeId type) => $"vec4<{TypeOf(type)}>";

    static string Declared(string name, string type, string? value) => value is { } first ? $"var {name} : {type} = {first};" : $"var {name} : {type};";

    static string Int(int value) => value == int.MinValue ? "i32(-2147483648)" : value < 0 ? $"({value}i)" : $"{value}i";

    // A decimal number may become either of the two floats beside it. A hexadecimal one is exact, and so is a whole one that is not large.
    string Float(float value)
    {
        var bits = Bits.OfFloat(value);
        var exponent = bits >>> 23 & 255;
        // No literal is infinite or no number, and no constant may be
        if (exponent == 255) return FloatOfBits(Variable(Types.Int, Int(bits)));
        var size = Math.Abs(value);
        var text = size < 16777216 && (int)size == size ? $"{(int)size}.0f" : $"0x{(exponent == 0 ? 0 : 1)}.{Hexadecimal(bits << 9)}p{Math.Max(exponent, 1) - 127}f";
        return bits < 0 ? $"(-{text})" : text;
    }

    // Without the zeros at the end.
    static string Hexadecimal(int bits)
    {
        List<string> digits = [];
        while (digits.Count == 0 || bits != 0)
        {
            digits.Add("0123456789abcdef".Chars()[bits >>> 28]);
            bits <<= 4;
        }
        return digits.Join("");
    }

    static string FloatOf(string number) => $"f32({number})";
    static string Unsigned(string number) => $"u32({number})";
    static string Signed(string number) => $"i32({number})";
    static string BitsOf(string number) => $"bitcast<i32>({number})";
    static string FloatOfBits(string bits) => $"bitcast<f32>({bits})";
    static string Choice(string condition, string then, string otherwise) => $"select({otherwise}, {then}, {condition})";
    static string Endless() => "loop";
    static string Drop() => "discard;";
    static string Growth(bool isToTheRight, string number) => $"{(isToTheRight ? "dpdx" : "dpdy")}({number})";

    // By the number of the instruction in GLSL.std.450.
    static string NameOfOperation(int number) => number switch
    {
        2 => "round", // to the even one of two that are equally near
        4 => "abs",
        8 => "floor",
        9 => "ceil",
        13 => "sin",
        14 => "cos",
        15 => "tan",
        16 => "asin",
        17 => "acos",
        18 => "atan",
        25 => "atan2",
        26 => "pow",
        27 => "exp",
        28 => "log",
        31 => "sqrt",
        37 or 39 => "min",
        40 or 42 => "max",
        _ => throw new Exception("not known"),
    };

    // The textures of lub have one level, so the level is always the first.
    static string Sampled(string texture, string u, string v) => $"textureSampleLevel({texture}_texture, {texture}_sampler, vec2<f32>({u}, {v}), 0.0f)";

    // A list whose items are counted holds nothing but atomic numbers.
    static string CountedOn(string place) => $"atomicAdd(&{place}, 1i)";

    string Stored(string place, string value) => Stage.Most != null ? $"atomicStore(&{place}, {value});" : $"{place} = {value};";

    string Whose() => Stage.Kind switch { StageKind.Corners => "corner", StageKind.Pixels => "pixel", StageKind.Items => "item" };
    string Words() => $"{Whose()}_words";
    string TextureOf(int number) => $"{Whose()}_texture_{number}";
    string ListOf(int number) => $"{Whose()}_list_{number}";

    // WGSL refuses a derivative where it can not see that all pixels come by together. The stage takes it all the same, as the other forms do.
    List<string> Rules() => grows ? ["diagnostic(off, derivative_uniformity);\n"] : [];

    // lub finds each by its name and gives it its place (wgsl_place_resources in src/shader.cpp), so the numbers here only have to differ.
    List<string> Resources()
    {
        List<string> all = [];
        for (var i = 0; i < Stage.Textures.Count; i++)
        {
            all.Add($"var {TextureOf(i)}_texture : texture_2d<f32>;");
            all.Add($"var {TextureOf(i)}_sampler : sampler;");
        }
        if (Stage.HasWords()) all.Add($"var<storage, read> {Words()} : array<vec4<i32>>;");
        for (var i = 0; i < Stage.Lists.Count; i++) all.Add($"var<storage, read> {ListOf(i)} : array<i32>;");
        if (Stage.IsForItems()) all.Add($"var<storage, read_write> items : array<{(Stage.Most != null ? "atomic<i32>" : "i32")}>;");
        for (var i = 0; i < all.Count; i++) all[i] = $"@binding({i}) @group(0) {all[i]}\n";
        return all;
    }

    // What comes from the corners, and what the stage gives.
    List<string> Structs()
    {
        if (Stage.IsForItems()) return [];
        List<string> passed = [];
        var floats = (Stage.Mixed.Count + 3) / 4;
        for (var i = 0; i < floats; i++) passed.Add($"  @location({i}) mixed{i} : {FourOf(Types.Float)},\n");
        for (var i = 0; i * 4 < Stage.Whole.Count; i++) passed.Add($"  @location({floats + i}) @interpolate(flat) whole{i} : {FourOf(Types.Int)},\n");
        if (Stage.IsForCorners()) return ["struct Given {\n", $"  @builtin(position) at : {FourOf(Types.Float)},\n", .. passed, "}\n"];
        List<string> given = [];
        for (var i = 0; Stage.HasColor && i * 4 < Stage.Result.Count; i++) given.Add($"  @location({i}) color{i} : {FourOf(Types.Float)},\n");
        if (Stage.Depth != null) given.Add("  @builtin(frag_depth) depth : f32,\n");
        List<string> all = [];
        if (passed.Count > 0) all = ["struct Passed {\n", .. passed, "}\n"];
        if (given.Count > 0) all = [.. all, "struct Given {\n", .. given, "}\n"];
        return all;
    }

    // C# stops where an int has no quotient, and gives the nearest int for a float outside of them. Here the first is 0, as is the rest, and so is the
    // int of what is no number.
    List<string> Functions()
    {
        var none = "  if (b == 0i || (b == -1i && a == i32(-2147483648))) {\n    return 0i;\n  }\n";
        List<string> all = [];
        if (divides) all.Add($"fn quotient(a : i32, b : i32) -> i32 {{\n{none}  return a / b;\n}}\n");
        if (takesRests) all.Add($"fn rest(a : i32, b : i32) -> i32 {{\n{none}  return a % b;\n}}\n");
        if (rounds) all.Add("fn whole(x : f32) -> i32 {\n  if ((bitcast<u32>(x) & 0x7fffffffu) > 0x7f800000u) {\n    return 0i;\n  }\n  if (x >= 2147483648.0f) {\n    return 2147483647i;\n  }\n  return i32(x);\n}\n");
        return all;
    }

    string Head() => Stage.Kind switch
    {
        StageKind.Corners => "@vertex\nfn vs_main(@builtin(vertex_index) corner : u32, @builtin(instance_index) which : u32) -> Given {\n",
        StageKind.Pixels => $"@fragment\nfn fs_main({(Stage.Mixed.Count + Stage.Whole.Count > 0 ? "passed : Passed" : "")}){(HasOutput() ? " -> Given" : "")} {{\n",
        StageKind.Items => $"@compute @workgroup_size({Stage.Group}, 1, 1)\nfn cs_main(@builtin(global_invocation_id) item : vec3<u32>) {{\n",
    };

    // What the local begins with, when it is one that the stage gets.
    string? InputOrNull(int local)
    {
        if (Stage.IsForCorners()) return local == 1 ? Signed("corner") : local == 2 ? Signed("which") : null;
        if (Stage.IsForItems()) return local == 1 ? $"{Signed("item.x")} + {Signed("item.y")} * {Int(Stage.Group * Stage.Row)}" : null;
        var number = local - 1;
        if (number < Stage.Mixed.Count) return $"passed.mixed{number / 4}{Part(number % 4)}";
        number -= Stage.Mixed.Count;
        return number < Stage.Whole.Count ? $"passed.whole{number / 4}{Part(number % 4)}" : null;
    }
}
