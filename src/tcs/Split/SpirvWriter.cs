using Il;
using Shapes;

namespace Split;

enum Known { Void, Bool, Int, Float, Two, Four, Image, Sampled, Pointer, Array, Struct, Function, IntValue, FloatValue, True, False, Uint, Word, Picture, Three, Ints, Numbers, List, Made, Slots, Places }
record struct KnownKey(Known Kind, int A, int B);

// Where a Break and a Continue go. A construct can only be left for the one around it, so one that goes further sets a flag and leaves the inner
// one first.
class OpenLoop
{
    public required int Loop;
    public required int Break; // labels
    public required int Continue;
    public List<Onward> Further = [];
}
record struct Onward(int Loop, bool IsBreak, int Flag);

// Writes one stage as SPIR-V, straight from its statements.
class SpirvWriter
{
    const int Uniform = 0;
    const int Input = 1;
    const int Block = 2;
    const int Output = 3;
    const int InFunction = 7;
    const int Storage = 12;

    public required Stage Stage;
    public required Found Found;

    List<int> names = [];
    List<int> decorations = [];
    List<int> globals = [];
    List<int> variables = [];
    List<int> code = [];
    List<int> interfaces = [];
    int next = 1;
    Dictionary<KnownKey, int> known = [];
    List<int> values = []; // of each local: its value, or the variable
    List<OpenLoop> exits = [];
    bool isReachable = true;
    int extended = 0;

    // ---- Instructions

    int New()
    {
        next++;
        return next - 1;
    }

    static void Put1(List<int> to, int operation, int a)
    {
        to.Add(2 << 16 | operation);
        to.Add(a);
    }

    static void Put2(List<int> to, int operation, int a, int b)
    {
        to.Add(3 << 16 | operation);
        to.Add(a);
        to.Add(b);
    }

    static void Put3(List<int> to, int operation, int a, int b, int c)
    {
        to.Add(4 << 16 | operation);
        to.Add(a);
        to.Add(b);
        to.Add(c);
    }

    static void Put4(List<int> to, int operation, int a, int b, int c, int d)
    {
        to.Add(5 << 16 | operation);
        to.Add(a);
        to.Add(b);
        to.Add(c);
        to.Add(d);
    }

    static void Put(List<int> to, int operation, List<int> operands)
    {
        to.Add(operands.Count + 1 << 16 | operation);
        foreach (var operand in operands) to.Add(operand);
    }

    static List<int> Text(string text)
    {
        List<int> words = [];
        var bytes = text.Utf8();
        for (var i = 0; i <= bytes.Count; i += 4)
        {
            var word = 0;
            for (var k = 0; k < 4; k++)
                if (i + k < bytes.Count) word |= bytes[i + k] << 8 * k;
            words.Add(word);
        }
        return words;
    }

    int Make1(int type, int operation, int a)
    {
        var id = New();
        Put3(code, operation, type, id, a);
        return id;
    }

    int Make2(int type, int operation, int a, int b)
    {
        var id = New();
        Put4(code, operation, type, id, a, b);
        return id;
    }

    int Make(int type, int operation, List<int> operands)
    {
        var id = New();
        Put(code, operation, [type, id, .. operands]);
        return id;
    }

    // ---- Types and constants

    int Keep(KnownKey key, int id)
    {
        known[key] = id;
        return id;
    }

    int Of(Known kind, int a = 0, int b = 0)
    {
        var key = new KnownKey(kind, a, b);
        if (known.GetOrNull(key) is { } there) return there;
        switch (kind)
        {
            case Known.Void: return Keep(key, Global(19, []));
            case Known.Bool: return Keep(key, Global(20, []));
            case Known.Int: return Keep(key, Global(21, [32, 1]));
            case Known.Uint: return Keep(key, Global(21, [32, 0]));
            case Known.Float: return Keep(key, Global(22, [32]));
            case Known.Two: return Keep(key, Global(23, [Of(Known.Float), 2]));
            case Known.Four: return Keep(key, Global(23, [Of(a == 1 ? Known.Int : Known.Float), 4]));
            case Known.Image: return Keep(key, Global(25, [Of(Known.Float), 1, 0, 0, 0, 1, 0]));
            case Known.Sampled: return Keep(key, Global(27, [Of(Known.Image)]));
            case Known.Pointer: return Keep(key, Global(32, [a, b]));
            case Known.Array: return Keep(key, Global(29, [Of(Known.Float)]));
            case Known.Struct: return Keep(key, Global(30, [Of(Known.Array)]));
            case Known.Function: return Keep(key, Global(33, [Of(Known.Void)]));
            case Known.IntValue: return Keep(key, Constant(Of(Known.Int), a));
            case Known.FloatValue: return Keep(key, Constant(Of(Known.Float), a));
            case Known.True: return Keep(key, Literal(41));
            case Known.False: return Keep(key, Literal(42));
            // The words that the CPU sent
            case Known.Word:
                Put(decorations, 71, [Of(Known.Array), 6, 4]);
                Put(decorations, 71, [Of(Known.Struct), 2]);
                Put(decorations, 72, [Of(Known.Struct), 0, 35, 0]);
                return Keep(key, Resource("words", Storage, Of(Known.Struct), Stage.Textures.Count));
            case Known.Picture: return Keep(key, Resource($"texture_{a}", Uniform, Of(Known.Sampled), a));
            case Known.Three: return Keep(key, Global(23, [Of(Known.Uint), 3]));
            case Known.Ints:
                var ints = Global(29, [Of(Known.Int)]);
                Put(decorations, 71, [ints, 6, 4]);
                return Keep(key, ints);
            // A list of the GPU: the numbers of its items, and behind the last item that has room how many there are
            case Known.Numbers:
                var numbers = Global(30, [Of(Known.Ints)]);
                Put(decorations, 71, [numbers, 2]);
                Put(decorations, 72, [numbers, 0, 35, 0]);
                return Keep(key, numbers);
            // They stand behind the words, which are always there then
            case Known.List: return Keep(key, Resource($"list_{a}", Storage, Of(Known.Numbers), Stage.Textures.Count + 1 + a));
            case Known.Made: return Keep(key, Resource("items", Storage, Of(Known.Numbers), 0, true));
            // So many of one type, for a list that the stage holds
            case Known.Places: return Keep(key, Global(28, [a, Int(b)]));
            // The slots that the CPU sent: rows of four, as a hand-written shader has its numbers
            case Known.Slots:
                var rows = Global(28, [Of(Known.Four), Int(Stage.Block())]);
                Put(decorations, 71, [rows, 6, 16]);
                var block = Global(30, [rows]);
                Put(decorations, 71, [block, 2]);
                Put(decorations, 72, [block, 0, 35, 0]);
                return Keep(key, Resource("slots", Block, block, 0));
        }
        throw new Exception("not known");
    }

    int Global(int operation, List<int> operands)
    {
        var id = New();
        Put(globals, operation, [id, .. operands]);
        return id;
    }

    int Constant(int type, int bits)
    {
        var id = New();
        Put3(globals, 43, type, id, bits);
        return id;
    }

    int Literal(int operation)
    {
        var type = Of(Known.Bool);
        var id = New();
        Put2(globals, operation, type, id);
        return id;
    }

    int Variable(int storage, int type)
    {
        var pointer = Of(Known.Pointer, storage, type);
        var id = New();
        Put3(globals, 59, pointer, id, storage);
        return id;
    }

    // The set and the binding are those of a stage of SDL_GPU: first the textures, then the buffers. The block of the slots has the set behind that.
    int Resource(string name, int storage, int type, int binding, bool isWritten = false)
    {
        var id = Variable(storage, type);
        var (whose, set) = Stage.Kind switch { StageKind.Corners => ("corner_", 0), StageKind.Pixels => ("pixel_", 2), StageKind.Items => (isWritten ? "" : "item_", isWritten ? 1 : 0) };
        Put(names, 5, [id, .. Text($"{whose}{name}")]);
        Put(decorations, 71, [id, 34, storage == Block ? set + 1 : set]);
        Put(decorations, 71, [id, 33, binding]);
        if (storage == Storage && !isWritten) Put(decorations, 71, [id, 24]);
        return id;
    }

    // Something that comes from the stage before or goes to the next one.
    int Between(int storage, int type, int decoration, int number)
    {
        var id = Variable(storage, type);
        interfaces.Add(id);
        Put(decorations, 71, [id, decoration, number]);
        return id;
    }

    int Int(int value) => Of(Known.IntValue, value);
    int Float(float value) => Of(Known.FloatValue, Bits.OfFloat(value));

    int TypeOf(TypeId type) => type == Types.Float ? Of(Known.Float) : type == Types.Bool ? Of(Known.Bool) : type == Found.Four ? Of(Known.Four) : Of(Known.Int);

    // ---- Expressions

    int Id(Expression form)
    {
        switch (form)
        {
            case IntLiteral x: return Int(x.Value);
            case EnumLiteral x: return Int(x.Number);
            case FloatLiteral x: return Float(x.Value);
            case BoolLiteral x: return Of(x.Value ? Known.True : Known.False);
            case LoadLocal x:
                var at = values[x.Local];
                return Stage.Locals[x.Local].IsOnce ? at : Make1(TypeOf(x.Type), 61, at);
            case LoadPart x: return x.Value is LoadLocal of && of.Local == 0 ? Make1(Of(Known.Float), 61, SlotAt(x.Part)) : Make2(Of(Known.Float), 81, Id(x.Value), x.Part);
            case LoadItem x: return Make1(TypeOf(x.Type), 61, Stage.IsWord(x) ? WordAt(Of(Known.Word), Id(x.At)) : ItemAt(x.List, x.At));
            case Arithmetic x: return Calculated(x);
            case Negate x: return x.Number == NumberKind.Float ? Make1(Of(Known.Float), 127, Id(x.Of)) : Make1(Of(Known.Int), 126, Id(x.Of));
            case Convert x: return Converted(x);
            case Compare x: return Compared(x);
            case Equal x:
                var isBool = Types.Of(x.Left) == Types.Bool;
                var left = Id(x.Left);
                return Make2(Of(Known.Bool), isBool ? 164 : 170, left, Id(x.Right));
            case Not x: return Make1(Of(Known.Bool), 168, Id(x.Of));
            case And x:
                var both = Id(x.Left);
                return Make2(Of(Known.Bool), 167, both, Id(x.Right));
            case Or x:
                var either = Id(x.Left);
                return Make2(Of(Known.Bool), 166, either, Id(x.Right));
            case Conditional x:
                var condition = Id(x.Condition);
                var then = Id(x.Then);
                return Make(TypeOf(Types.Of(x.Then)), 169, [condition, then, Id(x.Else)]);
            case EnumNumber x: return Id(x.Of);
            case CallExternal x: return Called(x);
            case Call x:
                if (x.Function == Found.ReadNumber) return Make1(Of(Known.Int), 61, NumberAt(Of(Known.List, WhichOf(x)), Id(x.Arguments[1])));
                if (x.Function == Found.Ddx) return Make1(Of(Known.Float), 207, Id(x.Arguments[0]));
                if (x.Function == Found.Ddy) return Make1(Of(Known.Float), 208, Id(x.Arguments[0]));
                return Sample(x);
            default: throw new Exception("this is not in a stage");
        }
    }

    // The pointer to one of the words.
    int WordAt(int words, int at) => Make(Of(Known.Pointer, Storage, Of(Known.Float)), 65, [words, Int(0), at]);

    // The pointer to an item of a list that the stage holds.
    int ItemAt(Expression list, Expression at) =>
        list is LoadLocal x ? Make(Of(Known.Pointer, InFunction, TypeOf(x.Type)), 65, [values[x.Local], Id(at)]) : throw new Exception("this is not in a stage");

    // The pointer to a slot in its row of the block.
    int SlotAt(int slot) => Make(Of(Known.Pointer, Block, Of(Known.Float)), 65, [Of(Known.Slots), Int(0), Int(slot / 4), Int(slot % 4)]);

    static int WhichOf(Call form) => form.Arguments[0] is IntLiteral x ? x.Value : 0;

    // The pointer into a list of the GPU.
    int NumberAt(int list, int at) => Make(Of(Known.Pointer, Storage, Of(Known.Int)), 65, [list, Int(0), at]);

    int Calculated(Arithmetic form)
    {
        var a = Id(form.Left);
        var b = Id(form.Right);
        if (form.Number == NumberKind.Float)
            return Make2(Of(Known.Float), form.Operator switch
            {
                ArithmeticOperator.Add => 129,
                ArithmeticOperator.Subtract => 131,
                ArithmeticOperator.Multiply => 133,
                ArithmeticOperator.Divide => 136,
                _ => 140,
            }, a, b);
        var type = Of(Known.Int);
        switch (form.Operator)
        {
            case ArithmeticOperator.Add: return Make2(type, 128, a, b);
            case ArithmeticOperator.Subtract: return Make2(type, 130, a, b);
            case ArithmeticOperator.Multiply: return Make2(type, 132, a, b);
            case ArithmeticOperator.And: return Make2(type, 199, a, b);
            case ArithmeticOperator.Or: return Make2(type, 197, a, b);
            case ArithmeticOperator.Xor: return Make2(type, 198, a, b);
            case ArithmeticOperator.ShiftLeft: return Make2(type, 196, a, Make2(type, 199, b, Int(31)));
            case ArithmeticOperator.ShiftRight: return Make2(type, 195, a, Make2(type, 199, b, Int(31)));
            case ArithmeticOperator.ShiftRightUnsigned: return Make2(type, 194, a, Make2(type, 199, b, Int(31)));
            default: break;
        }
        // C# stops where there is no quotient. Here it is 0, and the remainder too.
        var isSafe = form.Right is IntLiteral known && known.Value > 0;
        var isNone = 0;
        if (!isSafe)
        {
            var isBool = Of(Known.Bool);
            var isEnd = Make2(isBool, 167, Make2(isBool, 170, b, Int(-1)), Make2(isBool, 170, a, Int(int.MinValue)));
            isNone = Make2(isBool, 166, Make2(isBool, 170, b, Int(0)), isEnd);
            b = Make(type, 169, [isNone, Int(1), b]);
        }
        var quotient = Make2(type, 135, a, b);
        var result = form.Operator == ArithmeticOperator.Divide ? quotient : Make2(type, 130, a, Make2(type, 132, quotient, b));
        return isSafe ? result : Make(type, 169, [isNone, Int(0), result]);
    }

    int Converted(Convert form)
    {
        var of = Id(form.Of);
        if (form.To == NumberKind.Float) return form.From == NumberKind.Float ? of : Make1(Of(Known.Float), 111, of);
        if (form.From != NumberKind.Float) return of;
        // Outside of the int it is the nearest one, and 0 for what is no number
        var number = Of(Known.Float);
        var type = Of(Known.Int);
        var condition = Of(Known.Bool);
        var low = Make(number, 12, [extended, 40, of, Float(-2147483648f)]);
        var isHigh = Make2(condition, 190, of, Float(2147483648f));
        var isNone = Make2(condition, 183, of, of);
        var inside = Make1(type, 110, Make(number, 169, [Make2(condition, 166, isHigh, isNone), Float(0), low]));
        return Make(type, 169, [isHigh, Int(int.MaxValue), inside]);
    }

    int Compared(Compare form)
    {
        var a = Id(form.Left);
        var b = Id(form.Right);
        return Make2(Of(Known.Bool), form.Number == NumberKind.Float ? form.Relation switch
        {
            Relation.Equal => 180,
            Relation.Unequal => 183,
            Relation.Less => 184,
            Relation.LessOrEqual => 188,
            Relation.Greater => 186,
            Relation.GreaterOrEqual => 190,
        } : form.Relation switch
        {
            Relation.Equal => 170,
            Relation.Unequal => 171,
            Relation.Less => 177,
            Relation.LessOrEqual => 179,
            Relation.Greater => 173,
            Relation.GreaterOrEqual => 175,
        }, a, b);
    }

    int Called(CallExternal form)
    {
        var operation = Found.Operations[form.External];
        List<int> arguments = [];
        foreach (var argument in form.Arguments) arguments.Add(Id(argument));
        switch (operation.Native)
        {
            case Native.Bits: return Make1(Of(Known.Int), 124, arguments[0]);
            case Native.Floats: return Make1(Of(Known.Float), 124, arguments[0]);
            default: return Make(TypeOf(form.Type), 12, [extended, operation.Number, .. arguments]);
        }
    }

    // The textures of lub have one level, so the level is always the first.
    int Sample(Call form)
    {
        var picture = WhichOf(form);
        var u = Id(form.Arguments[1]);
        var at = Make2(Of(Known.Two), 80, u, Id(form.Arguments[2]));
        var variable = Of(Known.Picture, picture);
        return Make(Of(Known.Four), 88, [Make1(Of(Known.Sampled), 61, variable), at, 2, Float(0)]);
    }

    // ---- Statements

    void Label(int id)
    {
        Put1(code, 248, id);
        isReachable = true;
    }

    void Go(int label)
    {
        if (isReachable) Put1(code, 249, label);
        isReachable = false;
    }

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
                var value = Id(x.Value);
                if (Stage.Locals[x.Local].IsOnce) values[x.Local] = value;
                else Put2(code, 62, values[x.Local], value);
                break;
            case StoreItem x:
                var number = Id(x.Value);
                Put2(code, 62, ItemAt(x.List, x.At), number);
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
        var condition = Id(form.Condition);
        var then = New();
        var end = New();
        var otherwise = form.Else.Count > 0 ? New() : end;
        Put2(code, 247, end, 0);
        Put3(code, 250, condition, then, otherwise);
        Label(then);
        All(form.Then);
        var reaches = isReachable;
        Go(end);
        if (form.Else.Count > 0)
        {
            Label(otherwise);
            All(form.Else);
            reaches = reaches || isReachable;
            Go(end);
        }
        else reaches = true;
        Label(end);
        if (reaches) return;
        code.Add(1 << 16 | 255);
        isReachable = false;
    }

    void WriteLoop(Loop form)
    {
        var head = New();
        var body = New();
        var exit = new OpenLoop { Loop = form.Number, Break = New(), Continue = New() };
        Go(head);
        Label(head);
        Put3(code, 246, exit.Break, exit.Continue, 0);
        Go(body);
        Label(body);
        exits.Add(exit);
        All(form.Body);
        Go(exit.Continue);
        Label(exit.Continue);
        All(form.Step);
        Go(head);
        exits.RemoveAt(exits.Count - 1);
        Label(exit.Break);
        // What wanted to go further goes on from here
        foreach (var onward in exit.Further)
        {
            var then = New();
            var end = New();
            var isSet = Make1(Of(Known.Bool), 61, onward.Flag);
            Put2(code, 62, onward.Flag, Of(Known.False));
            Put2(code, 247, end, 0);
            Put3(code, 250, isSet, then, end);
            Label(then);
            Leave(onward.Loop, onward.IsBreak);
            Label(end);
        }
    }

    void Leave(int loop, bool isBreak)
    {
        var inner = exits[exits.Count - 1];
        if (inner.Loop == loop)
        {
            Go(isBreak ? inner.Break : inner.Continue);
            return;
        }
        var there = inner.Further.FirstOrNull(one => one.Loop == loop && one.IsBreak == isBreak);
        var flag = there is { } known ? known.Flag : Flag();
        if (there == null) inner.Further.Add(new Onward(loop, isBreak, flag));
        Put2(code, 62, flag, Of(Known.True));
        Go(inner.Break);
    }

    int Flag()
    {
        var pointer = Of(Known.Pointer, InFunction, Of(Known.Bool));
        var no = Of(Known.False);
        var id = New();
        Put4(variables, 59, pointer, id, InFunction, no);
        return id;
    }

    // ---- The whole

    // The words of the module, in hexadecimal digits.
    public string Write()
    {
        extended = New();
        var main = New();
        Prepare();
        All(Stage.Body);
        Finish();
        List<int> all = [0x07230203, 0x00010300, 0, next, 0];
        Put1(all, 17, 1);
        Put(all, 11, [extended, .. Text("GLSL.std.450")]);
        Put2(all, 14, 0, 1);
        Put(all, 15, [Stage.Kind switch { StageKind.Corners => 0, StageKind.Pixels => 4, StageKind.Items => 5 }, main, .. Text("main"), .. interfaces]);
        if (Stage.Kind == StageKind.Pixels) Put2(all, 16, main, 7);
        if (Stage.IsForItems()) Put(all, 16, [main, 17, Stage.Group, 1, 1]);
        if (Stage.Depth != null) Put2(all, 16, main, 12);
        List<int> start = [];
        Put4(start, 54, Of(Known.Void), main, 0, Of(Known.Function));
        Put1(start, 248, New());
        all[3] = next;
        List<int> module = [.. all, .. names, .. decorations, .. globals, .. start, .. variables, .. code];
        return Digits(module);
    }

    void Prepare()
    {
        var inputs = Stage.Kind switch { StageKind.Corners => 3, StageKind.Pixels => 1 + Stage.Mixed.Count + Stage.Whole.Count, StageKind.Items => 2 };
        for (var i = 0; i < Stage.Locals.Count; i++) values.Add(0);
        if (Stage.Block() > 0) _ = Of(Known.Slots);
        if (Stage.HasWords()) _ = Of(Known.Word);
        for (var i = 0; i < Stage.Lists.Count; i++) _ = Of(Known.List, i);
        if (Stage.IsForItems())
        {
            var at = Make1(Of(Known.Three), 61, Between(Input, Of(Known.Three), 11, 28));
            var column = Make1(Of(Known.Int), 124, Make2(Of(Known.Uint), 81, at, 0));
            var row = Make1(Of(Known.Int), 124, Make2(Of(Known.Uint), 81, at, 1));
            values[1] = Make2(Of(Known.Int), 128, column, Make2(Of(Known.Int), 132, row, Int(Stage.Group * Stage.Row)));
        }
        else if (Stage.IsForCorners())
        {
            values[1] = Make1(Of(Known.Int), 61, Between(Input, Of(Known.Int), 11, 42));
            values[2] = Make1(Of(Known.Int), 61, Between(Input, Of(Known.Int), 11, 43));
        }
        else
        {
            for (var i = 0; i < Stage.Mixed.Count; i += 4) Take(i, Stage.Mixed.Count, 1, Of(Known.Four), Of(Known.Float), i / 4, false);
            var floats = (Stage.Mixed.Count + 3) / 4;
            for (var i = 0; i < Stage.Whole.Count; i += 4) Take(i, Stage.Whole.Count, 1 + Stage.Mixed.Count, Of(Known.Four, 1), Of(Known.Int), floats + i / 4, true);
        }
        for (var i = inputs; i < Stage.Locals.Count; i++)
        {
            if (Stage.Locals[i].IsOnce) continue;
            var type = TypeOf(Stage.Locals[i].Type);
            var pointer = Of(Known.Pointer, InFunction, Stage.Locals[i].Places is { } places ? Of(Known.Places, type, places) : type);
            values[i] = New();
            Put3(variables, 59, pointer, values[i], InFunction);
        }
    }

    // Four numbers that came from the corners.
    void Take(int from, int count, int local, int four, int one, int location, bool isFlat)
    {
        var id = Between(Input, four, 30, location);
        if (isFlat) Put(decorations, 71, [id, 14]);
        var value = Make1(four, 61, id);
        for (var i = from; i < from + 4 && i < count; i++) values[local + i] = Make2(one, 81, value, i - from);
    }

    void Give(List<Expression> numbers, int four, int none, int first, bool isFlat)
    {
        for (var i = 0; i < numbers.Count; i += 4)
        {
            List<int> parts = [];
            for (var k = i; k < i + 4; k++) parts.Add(k < numbers.Count ? Id(numbers[k]) : none);
            var id = Between(Output, four, 30, first + i / 4);
            if (isFlat) Put(decorations, 71, [id, 14]);
            Put2(code, 62, id, Make(four, 80, parts));
        }
    }

    // What follows runs only under the condition, up to the label that comes out.
    int BeginOnly(int condition)
    {
        var then = New();
        var end = New();
        Put2(code, 247, end, 0);
        Put3(code, 250, condition, then, end);
        Label(then);
        return end;
    }

    void EndOnly(int end)
    {
        Go(end);
        Label(end);
    }

    // Puts the item into the list: at its own place, or behind those that are already there.
    void AddItem()
    {
        var condition = Of(Known.Bool);
        var isThere = Make2(condition, 177, values[1], Id(Stage.Count ?? new IntLiteral(0)));
        if (Stage.IsDrawn is { } isDrawn) isThere = Make2(condition, 167, isThere, Id(isDrawn));
        List<int> numbers = [];
        foreach (var number in Stage.Result) numbers.Add(Id(number));
        var list = Of(Known.Made);
        var end = BeginOnly(isThere);
        if (Stage.Most is { } most)
        {
            var room = Id(most);
            var at = Make(Of(Known.Int), 234, [NumberAt(list, Make2(Of(Known.Int), 132, room, Int(numbers.Count))), Int(1), Int(0), Int(1)]);
            var full = BeginOnly(Make2(condition, 177, at, room));
            Store(numbers, list, at);
            EndOnly(full);
        }
        else Store(numbers, list, values[1]);
        EndOnly(end);
    }

    void Store(List<int> numbers, int list, int at)
    {
        var start = Make2(Of(Known.Int), 132, at, Int(numbers.Count));
        for (var i = 0; i < numbers.Count; i++) Put2(code, 62, NumberAt(list, i == 0 ? start : Make2(Of(Known.Int), 128, start, Int(i))), numbers[i]);
    }

    void Finish()
    {
        if (Stage.IsForItems())
        {
            AddItem();
            code.Add(1 << 16 | 253);
            code.Add(1 << 16 | 56);
            return;
        }
        if (Stage.IsDrawn is { } isDrawn)
        {
            var then = New();
            var end = New();
            var condition = Id(isDrawn);
            Put2(code, 247, end, 0);
            Put3(code, 250, condition, end, then);
            Label(then);
            code.Add(1 << 16 | 252);
            Label(end);
        }
        List<int> result = [];
        foreach (var number in Stage.Result) result.Add(Id(number));
        if (Stage.IsForCorners())
        {
            Give(Stage.Mixed, Of(Known.Four), Float(0), 0, false);
            Give(Stage.Whole, Of(Known.Four, 1), Int(0), (Stage.Mixed.Count + 3) / 4, true);
        }
        if (Stage.IsForCorners()) Put2(code, 62, Between(Output, Of(Known.Four), 11, 0), Make(Of(Known.Four), 80, result));
        else
        {
            // Four numbers for each target
            for (var target = 0; target * 4 < result.Count; target++)
                Put2(code, 62, Between(Output, Of(Known.Four), 30, target), Make(Of(Known.Four), 80, result.Skip(target * 4).Take(4)));
        }
        if (Stage.Depth is { } depth) Put2(code, 62, Between(Output, Of(Known.Float), 11, 22), Id(depth));
        code.Add(1 << 16 | 253);
        code.Add(1 << 16 | 56);
    }

    static string Digits(List<int> words)
    {
        List<byte> text = [];
        foreach (var word in words)
            for (var i = 28; i >= 0; i -= 4)
            {
                var digit = word >>> i & 15;
                text.Add((byte)(digit < 10 ? '0' + digit : 'a' - 10 + digit));
            }
        return text.ToTextOrNull() ?? "";
    }
}
