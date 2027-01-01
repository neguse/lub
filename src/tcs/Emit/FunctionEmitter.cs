using Code;
using Common;
using Il;
using Shapes;

namespace Emit;

// Where the `continue` and the `break` of a loop go, as labels.
record struct LoopLabels(int Step, int Behind);

// The IL of one function to instructions. Each local has the register of its number. Each value on the way gets a new register, and
// RegisterPlanner puts them together afterwards.
class FunctionEmitter
{
    List<Local> registers = [];
    List<Instruction> instructions = [];
    List<Span> places = [];
    // For each label the instruction it stands before. Until the end a jump holds the number of its label.
    List<int> labels = [];
    // The labels that a jump goes to.
    HashSet<int> targets = [];
    Dictionary<int, LoopLabels> loops = [];
    // The one register for everything that has no value.
    int? none = null;
    Span at = new Span(0, 0);
    // Whether the program can come to the end of what is written. Where it can not, nothing is written.
    bool isReachable = true;

    public static Routine Emit(Function function)
    {
        var emitter = new FunctionEmitter { registers = [.. function.Locals] };
        emitter.WriteAll(function.Body);
        List<int> same = [];
        for (var i = 0; i < emitter.registers.Count; i++) same.Add(i);
        var instructions = emitter.instructions.Select(instruction => Registers.Renamed(instruction, same, emitter.labels));
        return new Routine
        {
            Name = function.Name,
            Registers = emitter.registers,
            ParameterCount = function.ParameterCount,
            Result = function.Result,
            Instructions = instructions,
            Places = emitter.places,
        };
    }

    // ---- Statements

    void WriteAll(List<Statement> statements)
    {
        var outer = at;
        foreach (var statement in statements)
            if (isReachable)
            {
                at = statement.At;
                Write(statement.Form);
            }
        at = outer;
    }

    void Write(StatementForm form)
    {
        switch (form)
        {
            case StoreLocal x: Put(x.Value, x.Local, false); break;
            case StoreStatic x: Add(new StoreStaticOp(x.Static, Value(x.Value))); break;
            case StoreField x:
                var target = Value(x.Object);
                Add(new StoreFieldOp(target, x.Field, Value(x.Value)));
                break;
            case StoreItem x:
                var stored = Value(x.List);
                var storedAt = Value(x.At);
                Add(new StoreItemOp(stored, storedAt, Value(x.Value)));
                break;
            case AddItem x:
                var grown = Value(x.List);
                Add(new AddItemOp(grown, Value(x.Value)));
                break;
            case AddItems x:
                var joined = Value(x.List);
                Add(new AddItemsOp(joined, Value(x.From)));
                break;
            case AddMemory x:
                var words = Value(x.List);
                Add(new AddMemoryOp(words, Value(x.From)));
                break;
            case InsertItem x:
                var opened = Value(x.List);
                var openedAt = Value(x.At);
                Add(new InsertItemOp(opened, openedAt, Value(x.Value)));
                break;
            case RemoveItem x:
                var closed = Value(x.List);
                Add(new RemoveItemOp(closed, Value(x.At)));
                break;
            case ClearList x: Add(new ClearListOp(Value(x.List))); break;
            case Evaluate x: _ = Value(x.Value); break;
            case If x: WriteIf(x); break;
            case Switch x: WriteSwitch(x); break;
            case Loop x: WriteLoop(x); break;
            case Break x: Jump(loops[x.Loop].Behind); break;
            case Continue x: Jump(loops[x.Loop].Step); break;
            case Return x:
                Add(new ReturnOp(Value(x.Value)));
                isReachable = false;
                break;
            case Stop x:
                Add(new StopOp(Value(x.Text)));
                isReachable = false;
                break;
        }
    }

    void WriteIf(If form)
    {
        if (form.Then.Count == 0 || GoesTo(form.Then) != null)
        {
            var behind = NewLabel();
            JumpWhen(form.Condition, true, GoesTo(form.Then) ?? behind);
            WriteAll(form.Else);
            Mark(behind);
            return;
        }
        var otherwise = NewLabel();
        JumpWhen(form.Condition, false, otherwise);
        WriteAll(form.Then);
        if (form.Else.Count == 0)
        {
            Mark(otherwise);
            return;
        }
        var end = NewLabel();
        Jump(end);
        Mark(otherwise);
        WriteAll(form.Else);
        Mark(end);
    }

    // The label, when all that the statements do is to go to one.
    int? GoesTo(List<Statement> statements)
    {
        if (statements.Count != 1) return null;
        return statements[0].Form switch
        {
            Break x => loops[x.Loop].Behind,
            Continue x => loops[x.Loop].Step,
            _ => null,
        };
    }

    void WriteSwitch(Switch form)
    {
        var on = Value(form.On);
        var end = NewLabel();
        var starts = form.Arms.Select(arm => NewLabel());
        // Without an Else the last arm also takes its place, so that every way leads into an arm.
        var rest = form.Else ?? [];
        var otherwise = form.Else == null ? starts[starts.Count - 1] : rest.Count == 0 ? end : NewLabel();
        List<SwitchTarget> to = [];
        for (var i = 0; i < form.Arms.Count; i++)
            if (starts[i] != otherwise)
                foreach (var number in form.Arms[i].Numbers) to.Add(new SwitchTarget(number, starts[i]));
        if (!isReachable) return;
        Add(new SwitchOp(on, to, otherwise));
        foreach (var start in starts) targets.Add(start);
        targets.Add(otherwise);
        isReachable = false;
        for (var i = 0; i < form.Arms.Count; i++)
        {
            Mark(starts[i]);
            WriteAll(form.Arms[i].Body);
            if (i < form.Arms.Count - 1 || rest.Count > 0) Jump(end);
        }
        if (rest.Count > 0)
        {
            Mark(otherwise);
            WriteAll(rest);
        }
        Mark(end);
    }

    // A loop that begins with a test gets it twice: in front, where it may lead past the loop, and at the end, where one jump is enough for the test
    // and the way back. So what the test says is known in the whole body, and a C compiler can use it there.
    void WriteLoop(Loop form)
    {
        if (form.Body.Count > 0 && form.Body[0].Form is If first && WayOut(first, form.Number) is { } leavesWhen)
        {
            var tested = new LoopLabels(NewLabel(), NewLabel());
            loops[form.Number] = tested;
            WriteTest(form.Body[0].At, first.Condition, leavesWhen, tested.Behind);
            var top = StartOfLoop();
            WriteAll(form.Body.Skip(1));
            Mark(tested.Step);
            WriteAll(form.Step);
            WriteTest(form.Body[0].At, first.Condition, !leavesWhen, top);
            Mark(tested.Behind);
            return;
        }
        var again = StartOfLoop();
        var labelsOf = new LoopLabels(NewLabel(), NewLabel());
        loops[form.Number] = labelsOf;
        WriteAll(form.Body);
        Mark(labelsOf.Step);
        WriteAll(form.Step);
        Jump(again);
        Mark(labelsOf.Behind);
    }

    void WriteTest(Span place, Expression condition, bool wanted, int label)
    {
        var outer = at;
        at = place;
        JumpWhen(condition, wanted, label);
        at = outer;
    }

    // Whether the loop is left when the condition is true or when it is false, for an `if` that does nothing else.
    static bool? WayOut(If form, int loop)
    {
        if (form.Then.Count == 0 && IsBreak(form.Else, loop)) return false;
        if (form.Else.Count == 0 && IsBreak(form.Then, loop)) return true;
        return null;
    }

    static bool IsBreak(List<Statement> statements, int loop) => statements.Count == 1 && statements[0].Form is Break left && left.Loop == loop;

    // The jump to this label stands behind it, so it has to be taken for granted here.
    int StartOfLoop()
    {
        var label = NewLabel();
        targets.Add(label);
        Mark(label);
        return label;
    }

    // ---- Expressions

    // The register that holds the value. What is evaluated later in the same expression sets no local that is read here, so a local is its
    // own register.
    int Value(Expression e)
    {
        if (e is LoadLocal local) return local.Local;
        if (e is Sequence sequence)
        {
            WriteAll(sequence.First);
            return Value(sequence.Then);
        }
        var into = NewRegister(Types.Of(e));
        Put(e, into, true);
        return into;
    }

    List<int> Values(List<Expression> all) => all.Select(e => Value(e));

    // The value goes into the register. Where that is not a new one, the expression may still read what stands there, so it is set last.
    void Put(Expression e, int into, bool isNew)
    {
        switch (e)
        {
            case IntLiteral x: Add(new IntOp(into, x.Value)); break;
            case LongLiteral x: Add(new LongOp(into, x.Value)); break;
            case FloatLiteral x: Add(new FloatOp(into, x.Value)); break;
            case DoubleLiteral x: Add(new DoubleOp(into, x.Value)); break;
            case BoolLiteral x: Add(new IntOp(into, x.Value ? 1 : 0)); break;
            case StringLiteral x: Add(new StringOp(into, x.Value)); break;
            case EnumLiteral x: Add(new IntOp(into, x.Number)); break;
            case LoadLocal x: Add(new CopyOp(into, x.Local)); break;
            case LoadStatic x: Add(new LoadStaticOp(into, x.Static)); break;
            case LoadField x: Add(new LoadFieldOp(into, Value(x.Object), x.Field)); break;
            case LoadPart x: Add(new LoadPartOp(into, Value(x.Value), x.Part)); break;
            case LoadItem x:
                var list = Value(x.List);
                Add(new LoadItemOp(into, list, Value(x.At)));
                break;
            case LoadCount x: Add(new LoadCountOp(into, Value(x.List))); break;
            case LoadCase x: Add(new LoadCaseOp(into, Value(x.Union), x.Case)); break;
            case Arithmetic x:
                var first = Value(x.Left);
                Add(new ArithmeticOp(into, x.Operator, x.Number, first, Value(x.Right)));
                break;
            case Negate x: Add(new NegateOp(into, x.Number, Value(x.Of))); break;
            case Convert x: Add(new ConvertOp(into, x.From, x.To, Value(x.Of))); break;
            case Compare x:
                var left = Value(x.Left);
                Add(new CompareOp(into, x.Relation, x.Number, left, Value(x.Right)));
                break;
            case Equal x:
                var one = Value(x.Left);
                Add(new EqualOp(into, one, Value(x.Right)));
                break;
            case Not x:
                if (HasWays(x.Of)) PutByWays(e, into);
                else Add(new NotOp(into, Value(x.Of)));
                break;
            case And x:
                if (HasWays(x.Left)) PutByWays(e, into);
                else PutBoth(x.Left, x.Right, true, into, isNew);
                break;
            case Or x:
                if (HasWays(x.Left)) PutByWays(e, into);
                else PutBoth(x.Left, x.Right, false, into, isNew);
                break;
            case Conditional x: PutConditional(x, into, isNew); break;
            case NewValue x:
                if (x.Type != Types.None) Add(new NewValueOp(into, Values(x.Parts)));
                break;
            case NewCase x: Add(new NewCaseOp(into, x.Case, Value(x.Of))); break;
            case NewObject x: PutObject(x, into, isNew); break;
            case NewList x: PutList(x, into, isNew); break;
            case NewFilled x:
                var item = Value(x.Item);
                Add(new NewFilledOp(into, item, Value(x.Count)));
                break;
            case NewString x:
                if (x.Pieces.Count == 1) Put(x.Pieces[0], into, isNew);
                else Add(new NewStringOp(into, Values(x.Pieces)));
                break;
            case NewFunc x: Add(new NewFuncOp(into, x.Function, Values(x.Keeps))); break;
            case IsCase x: Add(new IsCaseOp(into, Value(x.Union), x.Case)); break;
            case EnumNumber x: Add(new EnumNumberOp(into, Value(x.Of))); break;
            case AsInterface x: Add(new AsInterfaceOp(into, Value(x.Object))); break;
            case Call x: Add(new CallOp(into, x.Function, Values(x.Arguments))); break;
            case CallExternal x: Add(new CallExternalOp(into, x.External, Values(x.Arguments))); break;
            case CallInterface x:
                var receiver = Value(x.Object);
                Add(new CallInterfaceOp(into, receiver, x.Method, Values(x.Arguments)));
                break;
            case CallFunc x:
                var func = Value(x.Func);
                Add(new CallFuncOp(into, func, Values(x.Arguments)));
                break;
            case Sequence x:
                WriteAll(x.First);
                Put(x.Then, into, isNew);
                break;
        }
    }

    // The Maker first, then the fields in their order.
    void PutObject(NewObject form, int into, bool isNew)
    {
        var made = isNew ? into : NewRegister(form.Type);
        Add(new NewObjectOp(made));
        foreach (var field in form.Fields) Add(new StoreFieldOp(made, field.Field, Value(field.Value)));
        if (made != into) Add(new CopyOp(into, made));
    }

    // The items that a list is made with all live at once. A longer one is made in parts, so that no frame is as large as a table.
    const int MostAtOnce = 256;

    void PutList(NewList form, int into, bool isNew)
    {
        if (form.Items.Count <= MostAtOnce)
        {
            Add(new NewListOp(into, Values(form.Items)));
            return;
        }
        var made = isNew ? into : NewRegister(form.Type);
        for (var start = 0; start < form.Items.Count; start += MostAtOnce)
        {
            List<int> items = [];
            for (var i = start; i < form.Items.Count && i < start + MostAtOnce; i++) items.Add(Value(form.Items[i]));
            var part = start == 0 ? made : NewRegister(form.Type);
            Add(new NewListOp(part, items));
            if (part != made) Add(new AddItemsOp(made, part));
        }
        if (made != into) Add(new CopyOp(into, made));
    }

    void PutConditional(Conditional form, int into, bool isNew)
    {
        var otherwise = NewLabel();
        var end = NewLabel();
        JumpWhen(form.Condition, false, otherwise);
        Put(form.Then, into, isNew);
        Jump(end);
        Mark(otherwise);
        Put(form.Else, into, isNew);
        Mark(end);
    }

    // `left && right` is false as soon as left is; `left || right` is true as soon as left is. `both` is the outcome that needs both sides.
    void PutBoth(Expression left, Expression right, bool both, int into, bool isNew)
    {
        var made = isNew ? into : NewRegister(Types.Bool);
        var end = NewLabel();
        Put(left, made, true);
        JumpIf(made, !both, end);
        Put(right, made, true);
        Mark(end);
        if (made != into) Add(new CopyOp(into, made));
    }

    // Whether the expression can come out one way without having set what it sets on the other: `x is { } y`.
    static bool HasWays(Expression e) => e is And or Or or Not or Conditional or Sequence;

    // Every register is set on every way to where it is read. So a truth that such an expression decides is not first put into a register and
    // then asked for again.
    void PutByWays(Expression e, int into)
    {
        var otherwise = NewLabel();
        var end = NewLabel();
        JumpWhen(e, false, otherwise);
        Add(new IntOp(into, 1));
        Jump(end);
        Mark(otherwise);
        Add(new IntOp(into, 0));
        Mark(end);
    }

    // Goes to the label when the condition comes out as wanted, otherwise on to the next instruction.
    void JumpWhen(Expression condition, bool wanted, int label)
    {
        switch (condition)
        {
            case BoolLiteral x:
                if (x.Value == wanted) Jump(label);
                break;
            case Not x: JumpWhen(x.Of, !wanted, label); break;
            case And x: JumpWhenBoth(x.Left, x.Right, true, wanted, label); break;
            case Or x: JumpWhenBoth(x.Left, x.Right, false, wanted, label); break;
            case Sequence x:
                WriteAll(x.First);
                JumpWhen(x.Then, wanted, label);
                break;
            case Conditional x:
                var otherwise = NewLabel();
                var end = NewLabel();
                JumpWhen(x.Condition, false, otherwise);
                JumpWhen(x.Then, wanted, label);
                Jump(end);
                Mark(otherwise);
                JumpWhen(x.Else, wanted, label);
                Mark(end);
                break;
            default: JumpIf(Value(condition), wanted, label); break;
        }
    }

    void JumpWhenBoth(Expression left, Expression right, bool both, bool wanted, int label)
    {
        if (wanted != both)
        {
            JumpWhen(left, !both, label);
            JumpWhen(right, !both, label);
            return;
        }
        var skip = NewLabel();
        JumpWhen(left, !both, skip);
        JumpWhen(right, both, label);
        Mark(skip);
    }

    // ---- Registers, labels, instructions

    int NewRegister(TypeId type)
    {
        if (type == Types.None)
        {
            if (none is { } there) return there;
            none = registers.Count;
        }
        registers.Add(new Local("", type));
        return registers.Count - 1;
    }

    int NewLabel()
    {
        labels.Add(0);
        return labels.Count - 1;
    }

    void Mark(int label)
    {
        labels[label] = instructions.Count;
        if (targets.Contains(label)) isReachable = true;
    }

    void Jump(int label)
    {
        Add(new JumpOp(label));
        if (isReachable) targets.Add(label);
        isReachable = false;
    }

    void JumpIf(int condition, bool wanted, int label)
    {
        Add(new JumpIfOp(condition, wanted, label));
        if (isReachable) targets.Add(label);
    }

    void Add(Instruction instruction)
    {
        if (!isReachable) return;
        instructions.Add(instruction);
        places.Add(at);
    }
}
