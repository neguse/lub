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

// Writes one stage as WGSL, MSL or HLSL, straight from its statements. Everything means what it means in SpirvWriter.
//
// The first part goes through the stage and writes what looks the same in every form that is a language like C. What does not is in the second part,
// one function for each such thing.
//
// The locals of the stage are variables at the top of its function, because what is set inside of a block may be read behind it.
class TextWriter
{
    public required Form Form;
    public required Stage Stage;
    public required Found Found;

    List<string> variables = []; // that the stage does not have: flags, and literals that must not be constant
    List<string> code = [];
    int depth = 1;
    int flags = 0;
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
        for (var i = 1; i < Stage.Locals.Count; i++)
        {
            var type = TypeOf(Stage.Locals[i].Type);
            locals.Add($"  {(Stage.Locals[i].Places is { } places ? DeclaredList(NameOf(i), type, places) : Declared(NameOf(i), type, InputOrNull(i)))}\n");
        }
        List<string> pieces = [.. Start(), .. Structs(), .. Functions(), Head(), .. locals, .. variables, .. code, "}"];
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
            case LoadPart x: return IsSlot(x) ? FloatOfBits(SlotAt(x.Part)) : $"{Spell(x.Value)}{Part(x.Part)}";
            case LoadItem x: return Stage.IsWord(x) ? FloatOfBits(WordAt(x)) : ItemAt(x.List, x.At);
            case Arithmetic x: return Calculated(x);
            case Negate x: return x.Number == NumberKind.Float ? $"(-{Operands([x.Of])[0]})" : Opposite(x.Of);
            case Convert x: return Converted(x);
            // What is no number differs from every float. The `!=` of WGSL says of it that it does not, and its `==` says the same as that of C#
            case Compare x: return x.Number == NumberKind.Float && x.Relation == Relation.Unequal ? $"(!{Between(x.Left, "==", x.Right)})" : Between(x.Left, SignOf(x.Relation), x.Right);
            case Equal x: return Between(x.Left, "==", x.Right);
            case Not x: return $"(!{Operands([x.Of])[0]})";
            case And x:
                var both = Operands([x.Left, x.Right]);
                return $"({Both(both[0], both[1])})";
            case Or x:
                var either = Operands([x.Left, x.Right]);
                return $"({Either(either[0], either[1])})";
            case Conditional x:
                var all = Operands([x.Condition, x.Then, x.Else]);
                return Choice(all[0], all[1], all[2]);
            case EnumNumber x: return Spell(x.Of);
            case CallExternal x: return Called(x);
            case Call x:
                if (x.Function == Found.ReadNumber) return $"{Stage.ListName(WhichOf(x))}[{Spell(x.Arguments[1])}]";
                if (x.Function == Found.Ddx || x.Function == Found.Ddy)
                {
                    grows = true;
                    return Growth(x.Function == Found.Ddx, Operands([x.Arguments[0]])[0]);
                }
                return Sampled(Stage.TextureName(WhichOf(x)), Spell(x.Arguments[1]), Spell(x.Arguments[2]));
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

    // The words are ints, and one becomes a float where it is read as one. The other way around an int that goes over would be a float for a moment, one
    // that is so small that a GPU may take it for 0.
    string WordAt(LoadItem form) => $"{Stage.WordsName()}[{Spell(form.At)}]";

    string ItemAt(Expression list, Expression at) => $"{Spell(list)}[{Spell(at)}]";

    // A slot is a part of what the CPU sent, the first local: an int in a row of four.
    static bool IsSlot(LoadPart form) => form.Value is LoadLocal of && of.Local == 0;
    string SlotAt(int slot) => $"{Stage.SlotsName()}[{Int(slot / 4)}]{Part(slot % 4)}";

    string Calculated(Arithmetic form)
    {
        var isFloat = form.Number == NumberKind.Float;
        var isSafe = form.Right is IntLiteral known && known.Value > 0;
        switch (form.Operator)
        {
            case ArithmeticOperator.Add: return isFloat ? Between(form.Left, "+", form.Right) : Around(form.Left, "+", form.Right);
            case ArithmeticOperator.Subtract: return isFloat ? Between(form.Left, "-", form.Right) : Around(form.Left, "-", form.Right);
            case ArithmeticOperator.Multiply: return isFloat ? Between(form.Left, "*", form.Right) : Around(form.Left, "*", form.Right);
            case ArithmeticOperator.Divide:
                if (isFloat || isSafe) return Between(form.Left, "/", form.Right);
                divides = true;
                return $"quotient({Spell(form.Left)}, {Spell(form.Right)})";
            case ArithmeticOperator.Remainder:
                if (isFloat) return RestOfFloats(form.Left, form.Right);
                if (isSafe && HasRests()) return Between(form.Left, "%", form.Right);
                takesRests = true;
                return $"rest({Spell(form.Left)}, {Spell(form.Right)})";
            case ArithmeticOperator.And: return Between(form.Left, "&", form.Right);
            case ArithmeticOperator.Or: return Between(form.Left, "|", form.Right);
            case ArithmeticOperator.Xor: return Between(form.Left, "^", form.Right);
            default: return Shifted(form);
        }
    }

    // C# takes the last five bits of the places.
    string Shifted(Arithmetic form)
    {
        var sides = Operands([form.Left, form.Right]);
        var places = form.Right is IntLiteral known ? $"{known.Value & 31}u" : Unsigned($"{sides[1]} & {Int(31)}");
        return form.Operator switch
        {
            ArithmeticOperator.ShiftLeft => ShiftedLeft(sides[0], places),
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
        if (operation.Native == Native.Bits && form.Arguments[0] is LoadItem x && Stage.IsWord(x)) return WordAt(x);
        if (operation.Native == Native.Bits && form.Arguments[0] is LoadPart part && IsSlot(part)) return SlotAt(part.Part);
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
            case StoreLocal x: Line($"{NameOf(x.Local)} = {Spell(x.Value)};"); break;
            case StoreItem x: Line($"{ItemAt(x.List, x.At)} = {Spell(x.Value)};"); break;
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
        Line(Empty("given", "Given"));
        if (Stage.IsForCorners())
        {
            Line($"given.at = {FourOf(Types.Float)}({Stage.Result.Select(number => Spell(number)).Join(", ")});");
            Give("mixed", Types.Float, Stage.Mixed);
            Give("whole", Types.Int, Stage.Whole);
        }
        else Give("color", Types.Float, Stage.Result);
        if (Stage.Depth is { } depth) Line($"given.depth = {Spell(depth)};");
        Line("return given;");
    }

    bool HasOutput() => Stage.IsForCorners() || Stage.Result.Count > 0 || Stage.Depth != null;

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
        Open($"if ({(Stage.IsDrawn is { } isDrawn ? Both($"({isThere})", Spell(isDrawn)) : isThere)})");
        var size = Int(Stage.Result.Count);
        if (Stage.Most is { } most)
        {
            Line(Declared("room", TypeOf(Types.Int), Spell(most)));
            foreach (var line in Counted("place", $"items[room * {size}]")) Line(line);
            Open("if (place < room)");
            Line(Declared("start", TypeOf(Types.Int), $"place * {size}"));
        }
        else Line(Declared("start", TypeOf(Types.Int), $"{NameOf(1)} * {size}"));
        for (var i = 0; i < Stage.Result.Count; i++) Line(Stored($"items[start + {Int(i)}]", Spell(Stage.Result[i])));
        if (Stage.Most != null) Close();
        Close();
    }

    // ---- From here on the forms differ. MSL and HLSL are languages like C, and what they have in common stands beside WGSL.

    bool IsWgsl() => Form == Form.Wgsl;

    string TypeOf(TypeId type)
    {
        if (type == Types.Bool) return "bool";
        if (type == Types.Float) return IsWgsl() ? "f32" : "float";
        // So is the number of a name of an enum
        if (type == Types.Int || type != Found.Four) return IsWgsl() ? "i32" : "int";
        return FourOf(Types.Float);
    }

    string FourOf(TypeId type) => IsWgsl() ? $"vec4<{TypeOf(type)}>" : $"{TypeOf(type)}4";

    // Without a value it is 0. WGSL sees to that itself. In a language like C it would hold anything.
    string Declared(string name, string type, string? value) => IsWgsl() ? $"var {name} : {type}{(value is { } first ? $" = {first}" : "")};" : $"{type} {name} = {value ?? "0"};";

    // The stage sets every item before it reads one.
    // The compiler of Metal loses what a function sets in an array of its own, for some of the ways to set it. With volatile it keeps every one.
    string DeclaredList(string name, string type, int places) =>
        IsWgsl() ? $"var {name} : array<{type}, {places}>;" : Form == Form.Msl ? $"volatile {type} {name}[{places}] = {{}};" : $"{type} {name}[{places}];";

    // Each part of it gets its value on the lines that follow.
    string Empty(string name, string type) => IsWgsl() ? $"var {name} : {type};" : $"{type} {name};";

    // A language like C has no literal below 0, only the opposite of one, and the lowest int is the opposite of none.
    string Int(int value)
    {
        if (value == int.MinValue) return IsWgsl() ? "i32(-2147483648)" : "(-2147483647 - 1)";
        var text = IsWgsl() ? $"{value}i" : $"{value}";
        return value < 0 ? $"({text})" : text;
    }

    // A decimal number may become either of the two floats beside it. A whole one that is not large is exact. For the others WGSL has hexadecimal ones,
    // and a language like C takes the bits. It takes them for -0 too, whose sign it may drop.
    string Float(float value)
    {
        var bits = Bits.OfFloat(value);
        var size = Math.Abs(value);
        if (size < 16777216 && (int)size == size && (IsWgsl() || bits != int.MinValue)) return bits < 0 ? $"(-{(int)size}.0f)" : $"{(int)size}.0f";
        if (!IsWgsl()) return FloatOfBits($"0x{Hexadecimal(bits, 8)}u");
        var exponent = bits >>> 23 & 255;
        // No literal is infinite or no number, and no constant may be
        if (exponent == 255) return FloatOfBits(Variable(Types.Int, Int(bits)));
        var text = $"0x{(exponent == 0 ? 0 : 1)}.{Hexadecimal(bits << 9, 1)}p{Math.Max(exponent, 1) - 127}f";
        return bits < 0 ? $"(-{text})" : text;
    }

    // The digits from the highest one on, at least so many of them, and then without the zeros at the end.
    static string Hexadecimal(int bits, int least)
    {
        List<string> digits = [];
        while (digits.Count < least || bits != 0)
        {
            digits.Add("0123456789abcdef".Chars()[bits >>> 28]);
            bits <<= 4;
        }
        return digits.Join("");
    }

    string FloatOf(string number) => $"{TypeOf(Types.Float)}({number})";
    string Unsigned(string number) => Form switch { Form.Msl => $"as_type<uint>({number})", Form.Hlsl => $"asuint({number})", _ => $"u32({number})" };
    string Signed(string number) => IsWgsl() ? $"i32({number})" : BitsOf(number);
    string BitsOf(string number) => Form switch { Form.Msl => $"as_type<int>({number})", Form.Hlsl => $"asint({number})", _ => $"bitcast<i32>({number})" };
    string FloatOfBits(string bits) => Form switch { Form.Msl => $"as_type<float>({bits})", Form.Hlsl => $"asfloat({bits})", _ => $"bitcast<f32>({bits})" };

    // An int of C# that gets too large goes on from the lowest one. That of WGSL does too. In a language like C only a uint does.
    string Around(Expression left, string sign, Expression right)
    {
        if (IsWgsl()) return Between(left, sign, right);
        var sides = Operands([left, right]);
        return Signed($"{Unsigned(sides[0])} {sign} {Unsigned(sides[1])}");
    }

    string Opposite(Expression of) => IsWgsl() ? $"(-{Operands([of])[0]})" : Around(new IntLiteral(0), "-", of);

    string ShiftedLeft(string number, string places) => IsWgsl() ? $"({number} << {places})" : Signed($"{Unsigned(number)} << {places}");

    // With the sign of the left one.
    string RestOfFloats(Expression left, Expression right)
    {
        if (IsWgsl()) return Between(left, "%", right);
        var sides = Operands([left, right]);
        return $"fmod({sides[0]}, {sides[1]})";
    }

    // Whether % has a meaning for an int below 0.
    bool HasRests() => IsWgsl();

    // Both sides are calculated, also when the left one decides, and so are both numbers of a choice: one of them may read how much something grows,
    // which all pixels have to do together.
    string Both(string left, string right) => Form switch { Form.Msl => $"bool({left} & {right})", Form.Hlsl => $"and({left}, {right})", _ => $"{left} & {right}" };
    string Either(string left, string right) => Form switch { Form.Msl => $"bool({left} | {right})", Form.Hlsl => $"or({left}, {right})", _ => $"{left} | {right}" };
    string Choice(string condition, string then, string otherwise) => Form == Form.Hlsl ? $"select({condition}, {then}, {otherwise})" : $"select({otherwise}, {then}, {condition})";

    string Endless() => IsWgsl() ? "loop" : "while (true)";
    string Drop() => Form == Form.Msl ? "discard_fragment();" : "discard;";
    string Growth(bool isToTheRight, string number) => $"{Form switch { Form.Msl => "dfd", Form.Hlsl => "dd", _ => "dpd" }}{(isToTheRight ? "x" : "y")}({number})";

    // By the number of the instruction in GLSL.std.450.
    string NameOfOperation(int number) => number switch
    {
        2 => Form == Form.Msl ? "rint" : "round", // to the even one of two that are equally near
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
    string Sampled(string texture, string u, string v) => Form switch
    {
        Form.Msl => $"{texture}_texture.sample({texture}_sampler, float2({u}, {v}), level(0.0f))",
        Form.Hlsl => $"{texture}_texture.SampleLevel({texture}_sampler, float2({u}, {v}), 0.0f)",
        _ => $"textureSampleLevel({texture}_texture, {texture}_sampler, vec2<f32>({u}, {v}), 0.0f)",
    };

    // Declares a number with what is at the place, and adds 1 there. In WGSL a list whose items are counted holds nothing but atomic numbers.
    List<string> Counted(string name, string place) => Form switch
    {
        Form.Msl => [Declared(name, TypeOf(Types.Int), $"atomic_fetch_add_explicit((device atomic_int*)&{place}, 1, memory_order_relaxed)")],
        Form.Hlsl => [Declared(name, TypeOf(Types.Int), null), $"InterlockedAdd({place}, 1, {name});"],
        _ => [Declared(name, TypeOf(Types.Int), $"atomicAdd(&{place}, 1i)")],
    };

    string Stored(string place, string value) => IsWgsl() && Stage.Most != null ? $"atomicStore(&{place}, {value});" : $"{place} = {value};";

    // What stands in front of all else. WGSL refuses a derivative where it can not see that all pixels come by together. The stage takes it all the same,
    // as the other forms do.
    List<string> Start()
    {
        if (Form == Form.Msl) return ["#include <metal_stdlib>\nusing namespace metal;\n"];
        var resources = Resources().Select(one => $"{one};\n");
        return IsWgsl() && grows ? ["diagnostic(off, derivative_uniformity);\n", .. resources] : resources;
    }

    // What the stage reads and writes: textures with their samplers, then the words, the lists, and the items or the slots.
    List<string> Resources()
    {
        List<string> all = [];
        for (var i = 0; i < Stage.Textures.Count; i++) all = [.. all, .. TextureAt(i)];
        var lists = Stage.HasWords() ? 1 : 0;
        if (Stage.HasWords()) all.Add(BufferAt(0, Stage.WordsName(), TypeOf(Types.Int), false));
        for (var i = 0; i < Stage.Lists.Count; i++) all.Add(BufferAt(lists + i, Stage.ListName(i), TypeOf(Types.Int), false));
        if (Stage.IsForItems()) all.Add(BufferAt(lists + Stage.Lists.Count, "items", IsWgsl() && Stage.Most != null ? "atomic<i32>" : TypeOf(Types.Int), true));
        if (Stage.Block() > 0) all.Add(BlockAt(lists + Stage.Lists.Count));
        return all;
    }

    // lub gives each of WGSL its place by its name (wgsl_place_resources in src/shader.cpp), so there the numbers only have to differ. In MSL each is an
    // argument of the function, and textures, samplers and buffers are counted apart. In HLSL t counts the textures and the buffers that are read, s the
    // samplers, u what is written and b the block of the slots. reflect_tcs_stage in src/shader.cpp has the same numbers for MSL and HLSL.
    List<string> TextureAt(int number)
    {
        var name = Stage.TextureName(number);
        return Form switch
        {
            Form.Msl => [$"texture2d<float> {name}_texture [[texture({number})]]", $"sampler {name}_sampler [[sampler({number})]]"],
            Form.Hlsl => [$"Texture2D<float4> {name}_texture : register(t{FirstT() + number})", $"SamplerState {name}_sampler : register(s{FirstS() + number})"],
            _ => [$"@binding({number * 2}) @group(0) var {name}_texture : texture_2d<f32>", $"@binding({number * 2 + 1}) @group(0) var {name}_sampler : sampler"],
        };
    }

    // The slots: rows of four ints, behind the buffers. In HLSL the pixels have b0 and the corners b1, as they see the same registers: b0 is where a
    // fragment shader that is compiled alone has its block, and Gfx.Pick draws the corners with one (src/pick.c).
    string BlockAt(int number) => Form switch
    {
        Form.Msl => $"const device {FourOf(Types.Int)}* {Stage.SlotsName()} [[buffer({number})]]",
        Form.Hlsl => $"cbuffer {Stage.SlotsName()}_block : register(b{(Stage.Kind == StageKind.Pixels ? 0 : 1)}) {{ {FourOf(Types.Int)} {Stage.SlotsName()}[{Stage.Block()}]; }}",
        _ => $"@binding({Stage.Textures.Count * 2 + number}) @group(0) var<uniform> {Stage.SlotsName()} : array<{FourOf(Types.Int)}, {Stage.Block()}>",
    };

    string BufferAt(int number, string name, string type, bool isWritten) => Form switch
    {
        Form.Msl => $"{(isWritten ? "" : "const ")}device {type}* {name} [[buffer({number})]]",
        Form.Hlsl => isWritten ? $"RWStructuredBuffer<{type}> {name} : register(u0)" : $"StructuredBuffer<{type}> {name} : register(t{FirstT() + Stage.Textures.Count + number})",
        _ => $"@binding({Stage.Textures.Count * 2 + number}) @group(0) var<storage, {(isWritten ? "read_write" : "read")}> {name} : array<{type}>",
    };

    // The corners and the pixels of a draw see the same registers of D3D12, and each is written without knowing the other one. So the pixels count from
    // behind all that corners may have. src/shader.h has the same two numbers, made of its limits (TCS_PIXEL_T, TCS_PIXEL_S).
    int FirstT() => Stage.Kind == StageKind.Pixels ? 12 : 0;
    int FirstS() => Stage.Kind == StageKind.Pixels ? 8 : 0;

    // What comes from the corners, and what the stage gives.
    List<string> Structs()
    {
        if (Stage.IsForItems()) return [];
        List<string> passed = [];
        var floats = (Stage.Mixed.Count + 3) / 4;
        for (var i = 0; i < floats; i++) passed.Add(Passed($"mixed{i}", i, Types.Float));
        for (var i = 0; i * 4 < Stage.Whole.Count; i++) passed.Add(Passed($"whole{i}", floats + i, Types.Int));
        if (Stage.IsForCorners())
        {
            var at = Field("at", FourOf(Types.Float), "builtin(position)", "position", "SV_Position");
            // D3D12 finds what belongs together by its register. The pixels do not have the place of the corner, so it takes one behind all others
            return Struct("Given", Form == Form.Hlsl ? [.. passed, at] : [at, .. passed]);
        }
        List<string> given = [];
        for (var i = 0; i * 4 < Stage.Result.Count; i++) given.Add(Field($"color{i}", FourOf(Types.Float), $"location({i})", $"color({i})", $"SV_Target{i}"));
        if (Stage.Depth != null) given.Add(Field("depth", TypeOf(Types.Float), "builtin(frag_depth)", "depth(any)", "SV_Depth"));
        return [.. Struct("Passed", passed), .. Struct("Given", given)];
    }

    List<string> Struct(string name, List<string> fields) => fields.Count == 0 ? [] : [$"struct {name} {{\n", .. fields, IsWgsl() ? "}\n" : "};\n"];

    string Field(string name, string type, string wgsl, string msl, string hlsl) => Form switch
    {
        Form.Msl => $"  {type} {name} [[{msl}]];\n",
        Form.Hlsl => $"  {type} {name} : {hlsl};\n",
        _ => $"  @{wgsl} {name} : {type},\n",
    };

    // WGSL finds what belongs together by its number, and MSL by its name. D3D12 finds it by its name and its register, which follows from the fields in
    // front of it. An int comes as the first corner of the triangle has it, which in MSL only the pixels say.
    string Passed(string name, int number, TypeId type)
    {
        var isFlat = type == Types.Int;
        return Form switch
        {
            Form.Msl => $"  {FourOf(type)} {name} [[user({name}){(isFlat && !Stage.IsForCorners() ? ", flat" : "")}]];\n",
            Form.Hlsl => $"  {(isFlat ? "nointerpolation " : "")}{FourOf(type)} {name} : {name};\n",
            _ => $"  @location({number}){(isFlat ? " @interpolate(flat)" : "")} {name} : {FourOf(type)},\n",
        };
    }

    // C# stops where an int has no quotient, and gives the nearest int for a float outside of them. Here the first is 0, as is the rest, and so is the
    // int of what is no number. A language like C may take it that there is no such float, so there the bits decide alone.
    List<string> Functions()
    {
        List<string> all = [];
        if (IsWgsl())
        {
            var none = "  if (b == 0i || (b == -1i && a == i32(-2147483648))) {\n    return 0i;\n  }\n";
            if (divides) all.Add($"fn quotient(a : i32, b : i32) -> i32 {{\n{none}  return a / b;\n}}\n");
            if (takesRests) all.Add($"fn rest(a : i32, b : i32) -> i32 {{\n{none}  return a % b;\n}}\n");
            if (rounds) all.Add("fn whole(x : f32) -> i32 {\n  if ((bitcast<u32>(x) & 0x7fffffffu) > 0x7f800000u) {\n    return 0i;\n  }\n  if (x >= 2147483648.0f) {\n    return 2147483647i;\n  }\n  return i32(x);\n}\n");
        }
        else
        {
            var none = $"  if (b == 0 || (b == -1 && a == {Int(int.MinValue)})) {{\n    return 0;\n  }}\n";
            if (divides) all.Add($"int quotient(int a, int b) {{\n{none}  return a / b;\n}}\n");
            if (takesRests) all.Add($"int rest(int a, int b) {{\n{none}  return a - a / b * b;\n}}\n");
            if (rounds) all.Add($"int whole(float x) {{\n  uint bits = {Unsigned("x")};\n  uint size = bits & 0x7fffffffu;\n  if (size > 0x7f800000u) {{\n    return 0;\n  }}\n  if (size >= 0x4f000000u) {{\n    return bits == size ? 2147483647 : {Int(int.MinValue)};\n  }}\n  return int(x);\n}}\n");
        }
        return all;
    }

    string Head()
    {
        var passes = Stage.Mixed.Count + Stage.Whole.Count > 0;
        if (IsWgsl())
        {
            return Stage.Kind switch
            {
                StageKind.Corners => "@vertex\nfn vs_main(@builtin(vertex_index) corner : u32, @builtin(instance_index) which : u32) -> Given {\n",
                StageKind.Pixels => $"@fragment\nfn fs_main({(passes ? "passed : Passed" : "")}){(HasOutput() ? " -> Given" : "")} {{\n",
                StageKind.Items => $"@compute @workgroup_size({Stage.Group}, 1, 1)\nfn cs_main(@builtin(global_invocation_id) item : vec3<u32>) {{\n",
            };
        }
        var isMsl = Form == Form.Msl;
        List<string> inputs = Stage.Kind switch
        {
            StageKind.Corners => isMsl ? ["uint corner [[vertex_id]]", "uint which [[instance_id]]"] : ["uint corner : SV_VertexID", "uint which : SV_InstanceID"],
            StageKind.Pixels => !passes ? [] : isMsl ? ["Passed passed [[stage_in]]"] : ["Passed passed"],
            StageKind.Items => isMsl ? ["uint3 item [[thread_position_in_grid]]"] : ["uint3 item : SV_DispatchThreadID"],
        };
        List<string> arguments = isMsl ? [.. Resources(), .. inputs] : inputs;
        var name = Stage.Kind switch
        {
            StageKind.Corners => $"{(isMsl ? "[[vertex]] " : "")}Given vs_main",
            StageKind.Pixels => $"{(isMsl ? "[[fragment]] " : "")}{(HasOutput() ? "Given" : "void")} fs_main",
            StageKind.Items => $"{(isMsl ? "[[kernel]]" : $"[numthreads({Stage.Group}, 1, 1)]")} void cs_main",
        };
        return $"{name}({arguments.Select(one => $"\n  {one}").Join(",")}) {{\n";
    }

    // What the local begins with, when it is one that the stage gets.
    string? InputOrNull(int local)
    {
        if (Stage.IsForCorners()) return local == 1 ? Signed("corner") : local == 2 ? Signed("which") : null;
        if (Stage.IsForItems())
        {
            if (local != 1) return null;
            return IsWgsl() ? $"i32(item.x) + i32(item.y) * {Stage.Group * Stage.Row}i" : Signed($"item.x + item.y * {Stage.Group * Stage.Row}u");
        }
        var number = local - 1;
        if (number < Stage.Mixed.Count) return $"passed.mixed{number / 4}{Part(number % 4)}";
        number -= Stage.Mixed.Count;
        return number < Stage.Whole.Count ? $"passed.whole{number / 4}{Part(number % 4)}" : null;
    }
}
