using Code;
using Common;
using Shapes;

namespace WriteC;

// One function as C: each register is a variable, and each instruction a line.
class CFunction
{
    public required CUnit Unit;
    public required CTypes Types;
    public required int Number;
    public required Routine Function;
    public required ListReads Reads;
    List<string> lines = [];
    // What has to be known at the top once all lines are there.
    HashSet<int> read = [];
    HashSet<int> written = [];
    List<string> funcs = [];
    // The registers that only ever hold an object or a list made by this call. The collector has not seen it, so a pointer can be put into it
    // without telling the heap.
    HashSet<int> isNew = [];
    // The instructions that others jump to.
    Dictionary<int, List<int>> targets = [];
    // The instruction that is being written.
    int at = 0;

    public static List<string> Lines(CUnit unit, int number)
    {
        var function = unit.FunctionOf(number);
        var writer = new CFunction { Unit = unit, Types = unit.Types, Number = number, Function = function, Reads = ListReads.Of(unit, function) };
        writer.FindNew();
        writer.WriteLines();
        return [$"// {function.Name}", $"{unit.HeadOf(number)} {{", .. writer.Variables(), .. writer.lines, "}"];
    }

    void FindNew()
    {
        HashSet<int> others = [];
        for (var i = 0; i < Function.ParameterCount; i++)
            if (i > 0 || !Unit.IsMaker(Number)) others.Add(i);
        foreach (var instruction in Function.Instructions)
            if (Registers.IntoOf(instruction) is { } into && !(instruction is NewObjectOp or NewListOp)) others.Add(into);
        for (var i = 0; i < Function.Registers.Count; i++)
            if (!others.Contains(i)) isNew.Add(i);
    }

    void WriteLines()
    {
        targets = Registers.JumpsTo(Function.Instructions);
        foreach (var list in Reads.AtStart) ReadAgain(list);
        for (var i = 0; i < Function.Instructions.Count; i++)
        {
            at = i;
            if (targets.ContainsKey(i)) lines.Add($"L{i}:;");
            Write(Function.Instructions[i]);
            foreach (var list in Reads.Behind[i]) ReadAgain(list);
        }
    }

    void ReadAgain(int list)
    {
        Say($"n{list} = {R(list)}->count;");
        if (Reads.WithItems.Contains(list)) Say($"i{list} = r{list}->items;");
    }

    // What stands at the top: the values that a lambda keeps, and all variables. A variable that nothing reads says so.
    List<string> Variables()
    {
        List<string> all = ["  (void)h;"];
        var keeps = Unit.KeptBy(Number);
        if (Unit.IsLambda(Number) && keeps == 0) all.Add("  (void)func;");
        for (var i = 0; i < Function.Registers.Count; i++)
        {
            var type = Function.Registers[i].Type;
            var isUsed = read.Contains(i) || written.Contains(i);
            if (i < keeps)
            {
                if (isUsed) all.Add($"  {Types.Name(type)} r{i} = (({KeepsName(Number)} *)(void *)func)->r{i};");
            }
            else if (i >= Function.ParameterCount && isUsed) all.Add($"  {Types.Name(type)} r{i};");
            if (!read.Contains(i) && (isUsed || i >= keeps && i < Function.ParameterCount)) all.Add($"  (void)r{i};");
        }
        foreach (var list in Reads.Lists.Items()) all.Add($"  int32_t n{list};");
        foreach (var list in Reads.WithItems.Items()) all.Add($"  {Types.Name(ItemOf(list))} *i{list};");
        return [.. all, .. funcs];
    }

    // ---- Names

    // As something to read, and as something to set.
    string R(int register)
    {
        read.Add(register);
        return $"r{register}";
    }

    string W(int register)
    {
        written.Add(register);
        return $"r{register}";
    }

    List<string> Rs(List<int> registers) => registers.Select(register => R(register));

    TypeId TypeOf(int register) => Function.Registers[register].Type;
    string CTypeOf(int register) => Types.Name(TypeOf(register));
    TypeId ItemOf(int list) => Types.ShapeOf(TypeOf(list)) is ListShape form ? form.Item : throw new Exception("not a list");
    TypeId ContentOf(int maybe) => Types.ShapeOf(TypeOf(maybe)) is MaybeShape form ? form.Of : throw new Exception("not a T?");
    UnionShape UnionOf(int register) => Types.ShapeOf(TypeOf(register)) is UnionShape form ? form : throw new Exception("not a union");
    static string KeepsName(int function) => $"K{function}";
    string Place() => $"{Unit.StopAt(Number, Function.Places[at])}";
    string TypeData(int register) => $"&types[{TypeOf(register).Number}]";

    void Say(string line) => lines.Add($"  {line}");
    void Set(int into, string value) => Say($"{W(into)} = {value};");

    // ---- Instructions

    void Write(Instruction instruction)
    {
        // Nothing sets a register without a value, except for calls, which are made all the same.
        if (Registers.IntoOf(instruction) is { } nothing && Types.IsNone(TypeOf(nothing)) && !(instruction is CallOp or CallExternalOp or CallInterfaceOp or CallFuncOp)) return;
        switch (instruction)
        {
            case IntOp x: Set(x.Into, Types.IsBool(TypeOf(x.Into)) ? x.Value == 0 ? "false" : "true" : CText.OfInt(x.Value)); break;
            case LongOp x: Set(x.Into, CText.OfLong(x.Value)); break;
            case FloatOp x: Set(x.Into, CText.OfFloat(x.Value)); break;
            case DoubleOp x: Set(x.Into, CText.OfDouble(x.Value)); break;
            case StringOp x: Set(x.Into, Unit.StringOf(x.Value)); break;
            case CopyOp x:
                if (x.Into != x.From) Set(x.Into, R(x.From));
                break;
            case LoadStaticOp x: Set(x.Into, $"((Statics *)(void *)h->statics)->s{x.Static}"); break;
            case StoreStaticOp x: Say($"((Statics *)(void *)h->statics)->s{x.Static} = {R(x.From)};"); break;
            case LoadFieldOp x: Set(x.Into, $"{R(x.Object)}->f{x.Field}"); break;
            case StoreFieldOp x:
                Say($"{R(x.Object)}->f{x.Field} = {R(x.From)};");
                TellHeap(x.Object, TypeOf(x.From));
                break;
            case LoadPartOp x: Set(x.Into, $"{R(x.Value)}.p{x.Part}"); break;
            case LoadItemOp x:
                CheckIndex(x.List, x.At);
                Set(x.Into, $"i{x.List}[{R(x.At)}]");
                break;
            case StoreItemOp x:
                CheckIndex(x.List, x.At);
                Say($"i{x.List}[{R(x.At)}] = {R(x.From)};");
                TellHeap(x.List, TypeOf(x.From));
                break;
            case LoadCountOp x: Set(x.Into, $"n{x.List}"); break;
            case LoadCaseOp x: Set(x.Into, Content(x)); break;
            case AddItemOp x:
                if (LoopThatOnlyAdds(x) is { } loop)
                {
                    AddAtOnce(x, loop);
                    break;
                }
                Say($"tcs_room(h, {R(x.List)}, {Place()});");
                Say($"(({Types.Name(ItemOf(x.List))} *)r{x.List}->items)[r{x.List}->count++] = {R(x.From)};");
                TellHeap(x.List, TypeOf(x.From));
                break;
            case AddItemsOp x:
                Say($"h->place = {Place()};");
                Say($"tcs_list_append(h, {R(x.List)}, {R(x.From)});");
                break;
            case InsertItemOp x:
                Say($"if (TCS_UNLIKELY((uint32_t){R(x.At)} > (uint32_t){R(x.List)}->count)) tcs_stop_outside(h, {Place()}, r{x.At}, r{x.List}->count);");
                Say($"h->place = {Place()};");
                Say($"*({Types.Name(ItemOf(x.List))} *)tcs_list_gap(h, r{x.List}, r{x.At}) = {R(x.From)};");
                TellHeap(x.List, TypeOf(x.From));
                break;
            case RemoveItemOp x:
                Say($"if (TCS_UNLIKELY((uint32_t){R(x.At)} >= (uint32_t){R(x.List)}->count)) tcs_stop_outside(h, {Place()}, r{x.At}, r{x.List}->count);");
                Say($"tcs_list_close(r{x.List}, r{x.At});");
                break;
            case ClearListOp x: Say($"{R(x.List)}->count = 0;"); break;
            case ArithmeticOp x: Set(x.Into, Calculated(x)); break;
            case NegateOp x: Set(x.Into, CText.IsReal(x.Number) ? $"-{R(x.Of)}" : $"tcs_negate_{CText.KindName(x.Number)}({R(x.Of)})"); break;
            case ConvertOp x: Set(x.Into, CText.Converted(x.From, x.To, R(x.Of))); break;
            case CompareOp x: Set(x.Into, CText.Compared(x.Relation, x.Number, R(x.Left), R(x.Right))); break;
            case EqualOp x:
                Set(x.Into, Types.IsString(TypeOf(x.Left)) ? $"tcs_same_string({R(x.Left)}, {R(x.Right)})" : CText.Compared(Relation.Equal, NumberKind.Int, R(x.Left), R(x.Right)));
                break;
            case NotOp x: Set(x.Into, $"!{R(x.Of)}"); break;
            case NewValueOp x: WriteValue(x); break;
            case NewCaseOp x: WriteCase(x); break;
            case NewObjectOp x:
                Set(x.Into, $"tcs_new(h, {TypeData(x.Into)}, sizeof(T{TypeOf(x.Into).Number}), {Place()})");
                if (Types.ShapeOf(TypeOf(x.Into)) is ClassShape made) Say($"{Unit.NameOf(made.Maker)}(h, {R(x.Into)});");
                break;
            case NewListOp x: WriteList(x); break;
            case NewStringOp x: WriteString(x); break;
            case NewFuncOp x: WriteFunc(x); break;
            case IsCaseOp x: Set(x.Into, IsCase(x)); break;
            case EnumNumberOp x: Set(x.Into, R(x.Of)); break;
            case AsInterfaceOp x: Set(x.Into, R(x.Object)); break;
            case CallOp x: SetResult(x.Into, $"{Unit.NameOf(x.Function)}({Handed(["h"], x.Arguments)})"); break;
            case CallExternalOp x: WriteExternal(x); break;
            case CallInterfaceOp x:
                var method = new MethodKey(TypeOf(x.Object), x.Method);
                Unit.Methods.Add(method);
                SetResult(x.Into, $"{CWriter.MethodName(method)}({Handed(["h", R(x.Object)], x.Arguments)})");
                break;
            case CallFuncOp x:
                SetResult(x.Into, $"((F{TypeOf(x.Func).Number})((TcsCode *)(void *){R(x.Func)})->code)({Handed(["h", R(x.Func)], x.Arguments)})");
                break;
            case JumpOp x: Say($"goto L{x.To};"); break;
            case JumpIfOp x: Say($"if ({(x.Wanted ? "" : "!")}{R(x.Condition)}) goto L{x.To};"); break;
            case SwitchOp x: WriteSwitch(x); break;
            case ReturnOp x: Say(Types.IsNone(Function.Result) ? "return;" : $"return {R(x.Value)};"); break;
            case StopOp x: Say($"tcs_stop_text(h, {Place()}, {R(x.Text)});"); break;
        }
    }

    string Handed(List<string> first, List<int> arguments)
    {
        List<string> all = [.. first, .. Rs(arguments)];
        return all.Join(", ");
    }

    void SetResult(int into, string call) => Say(Types.IsNone(TypeOf(into)) ? $"{call};" : $"{W(into)} = {call};");

    // After a pointer was put into an object or a list.
    void TellHeap(int thing, TypeId what)
    {
        if (Types.HasPointers(what) && !isNew.Contains(thing)) Say($"tcs_wrote(h, r{thing});");
    }

    void CheckIndex(int list, int index)
    {
        Say($"if (TCS_UNLIKELY((uint32_t){R(index)} >= (uint32_t)n{list})) tcs_stop_outside(h, {Place()}, r{index}, n{list});");
    }

    string Calculated(ArithmeticOp x)
    {
        var left = R(x.Left);
        var right = R(x.Right);
        if (CText.IsReal(x.Number))
            return x.Operator switch
            {
                ArithmeticOperator.Add => $"{left} + {right}",
                ArithmeticOperator.Subtract => $"{left} - {right}",
                ArithmeticOperator.Multiply => $"{left} * {right}",
                ArithmeticOperator.Divide => $"{left} / {right}",
                ArithmeticOperator.Remainder => $"{(x.Number == NumberKind.Float ? "fmodf" : "fmod")}({left}, {right})",
                _ => throw new Exception("bits of a real number"),
            };
        var kind = CText.KindName(x.Number);
        return x.Operator switch
        {
            ArithmeticOperator.Add => $"tcs_add_{kind}({left}, {right})",
            ArithmeticOperator.Subtract => $"tcs_subtract_{kind}({left}, {right})",
            ArithmeticOperator.Multiply => $"tcs_multiply_{kind}({left}, {right})",
            ArithmeticOperator.Divide => $"tcs_divide_{kind}(h, {Place()}, {left}, {right})",
            ArithmeticOperator.Remainder => $"tcs_remainder_{kind}(h, {Place()}, {left}, {right})",
            ArithmeticOperator.And => $"{left} & {right}",
            ArithmeticOperator.Or => $"{left} | {right}",
            ArithmeticOperator.Xor => $"{left} ^ {right}",
            ArithmeticOperator.ShiftLeft => $"tcs_shift_left_{kind}({left}, {right})",
            ArithmeticOperator.ShiftRight => $"tcs_shift_right_{kind}({left}, {right})",
            ArithmeticOperator.ShiftRightUnsigned => $"tcs_shift_right_unsigned_{kind}({left}, {right})",
        };
    }

    // Member by member: a register is never a part of a value of its own type, so the first one that is set harms none of those that follow.
    void WriteValue(NewValueOp x)
    {
        for (var i = 0; i < x.Parts.Count; i++) Say($"{W(x.Into)}.p{i} = {R(x.Parts[i])};");
        if (x.Parts.Count == 0) Say($"{W(x.Into)}.unused = 0;");
    }

    void WriteCase(NewCaseOp x)
    {
        var type = TypeOf(x.Into);
        if (Types.ShapeOf(type) is MaybeShape)
        {
            if (Types.IsPointer(type)) Set(x.Into, x.Case == 0 ? "NULL" : R(x.Of));
            else if (x.Case == 0) Set(x.Into, $"(T{type.Number}){{0}}");
            else
            {
                Say($"{W(x.Into)}.has = 1;");
                Say($"r{x.Into}.value = {R(x.Of)};");
            }
            return;
        }
        var one = UnionOf(x.Into).Cases[x.Case];
        Say($"{W(x.Into)}.which = {x.Case};");
        if (!one.IsBoxed)
        {
            Say($"r{x.Into}.of.c{x.Case} = {R(x.Of)};");
            return;
        }
        Say($"r{x.Into}.of.c{x.Case} = tcs_new(h, &types[{one.Type.Number}], sizeof({Types.Name(one.Type)}), {Place()});");
        Say($"*r{x.Into}.of.c{x.Case} = {R(x.Of)};");
    }

    string IsCase(IsCaseOp x)
    {
        var type = TypeOf(x.Union);
        if (Types.ShapeOf(type) is not MaybeShape) return $"{R(x.Union)}.which == {x.Case}";
        return $"{R(x.Union)}{(Types.IsPointer(type) ? "" : ".has")} {(x.Case == 0 ? "==" : "!=")} {(Types.IsPointer(type) ? "NULL" : "0")}";
    }

    string Content(LoadCaseOp x)
    {
        var type = TypeOf(x.Union);
        if (Types.ShapeOf(type) is MaybeShape) return Types.IsPointer(type) ? R(x.Union) : $"{R(x.Union)}.value";
        return $"{(UnionOf(x.Union).Cases[x.Case].IsBoxed ? "*" : "")}{R(x.Union)}.of.c{x.Case}";
    }

    void WriteList(NewListOp x)
    {
        if (x.Items.Count == 0)
        {
            Set(x.Into, $"tcs_new_list(h, {TypeData(x.Into)}, {Place()})");
            return;
        }
        Say($"h->place = {Place()};");
        Set(x.Into, $"tcs_list_space(h, {TypeData(x.Into)}, {x.Items.Count})");
        for (var i = 0; i < x.Items.Count; i++) Say($"(({Types.Name(ItemOf(x.Into))} *)r{x.Into}->items)[{i}] = {R(x.Items[i])};");
        Say($"r{x.Into}->count = {x.Items.Count};");
    }

    // `for (…; i < end; i++) list.Add(item);`, how a program makes a list of a given length. Between the start of the loop and the jump back
    // to it stand only this instruction, the counting, the test, and what sets a register to a constant.
    Counting? LoopThatOnlyAdds(AddItemOp x)
    {
        var all = Function.Instructions;
        var start = at;
        while (start > 0 && !targets.ContainsKey(start) && IsConstant(all[start - 1])) start--;
        // The whole numbers that registers hold at this point of a round.
        Dictionary<int, int> numbers = [];
        HashSet<int> isSet = [];
        for (var i = start; i < at; i++) SetConstant(all[i], numbers, isSet);
        var isSteady = isSet.Contains(x.From);
        int? index = null;
        for (var i = at + 1; i + 1 < all.Count; i++)
        {
            if (IsConstant(all[i])) SetConstant(all[i], numbers, isSet);
            else if (index == null && IndexOrNull(all[i], numbers) is { } counted)
            {
                index = counted;
                isSet.Add(counted);
            }
            else
            {
                if (index is not { } up || all[i] is not CompareOp test || all[i + 1] is not JumpIfOp jump) return null;
                if (test.Relation != Relation.Less || test.Number != NumberKind.Int || !jump.Wanted || jump.To != start || jump.Condition != test.Into) return null;
                if (test.Left != up || test.Right == up || up == x.From || numbers.ContainsKey(up)) return null;
                if (!isSteady && (isSet.Contains(x.From) || test.Into == x.From)) return null;
                return new Counting(up, numbers.GetOrNull(test.Right) is { } end ? CText.OfInt(end) : R(test.Right));
            }
        }
        return null;
    }

    static bool IsConstant(Instruction instruction) => instruction is IntOp or LongOp or FloatOp or DoubleOp or StringOp;

    static void SetConstant(Instruction constant, Dictionary<int, int> numbers, HashSet<int> isSet)
    {
        if (Registers.IntoOf(constant) is not { } into) return;
        isSet.Add(into);
        if (constant is IntOp number) numbers[into] = number.Value;
        else numbers.Remove(into);
    }

    // The register that `i++` counts in.
    static int? IndexOrNull(Instruction instruction, Dictionary<int, int> numbers) =>
        instruction is ArithmeticOp add && add.Operator == ArithmeticOperator.Add && add.Number == NumberKind.Int && add.Left == add.Into && numbers.GetOrNull(add.Right) == 1
            ? add.Into
            : null;

    // The last round of the loop is left to the loop.
    void AddAtOnce(AddItemOp x, Counting loop)
    {
        var item = Types.Name(ItemOf(x.List));
        Say($"{{ int32_t more = tcs_rounds({R(loop.Index)}, {loop.End});");
        Say($"  tcs_room_for(h, {R(x.List)}, more, {Place()});");
        Say($"  {item} *to = ({item} *)r{x.List}->items + r{x.List}->count;");
        Say($"  for (int32_t i = 0; i < more; i++) to[i] = {R(x.From)};");
        Say($"  r{x.List}->count += more;");
        Say($"  {W(loop.Index)} += more - 1; }}");
        TellHeap(x.List, TypeOf(x.From));
    }

    void WriteString(NewStringOp x)
    {
        if (x.Pieces.Count == 0) Set(x.Into, Unit.StringOf(""));
        else Set(x.Into, $"tcs_join(h, {Place()}, (TcsString *const[]){{{Rs(x.Pieces).Join(", ")}}}, {x.Pieces.Count})");
    }

    // Without values of its own to keep, one Func is enough for the whole program. With them it stands in this call, where whoever is handed it
    // can not outlive it.
    void WriteFunc(NewFuncOp x)
    {
        if (x.Keeps.Count == 0)
        {
            Set(x.Into, $"(TcsFunc *)(uintptr_t)&k{x.Function}.head");
            return;
        }
        funcs.Add($"  {KeepsName(x.Function)} func{at};");
        Say($"func{at}.code = {CWriter.CodeOf(Unit, x.Function, TypeOf(x.Into))};");
        for (var i = 0; i < x.Keeps.Count; i++) Say($"func{at}.r{i} = {R(x.Keeps[i])};");
        Set(x.Into, $"&func{at}.code.head");
    }

    void WriteSwitch(SwitchOp x)
    {
        var type = TypeOf(x.On);
        if (Types.ShapeOf(type) is MaybeShape)
        {
            var test = Types.IsPointer(type) ? R(x.On) : $"{R(x.On)}.has";
            Say($"if ({test}) goto L{TargetOf(x, 1)};");
            Say($"goto L{TargetOf(x, 0)};");
            return;
        }
        var on = Types.ShapeOf(type) is UnionShape ? $"{R(x.On)}.which" : R(x.On);
        Say($"switch ({on}) {{");
        foreach (var target in x.Targets) Say($"case {CText.OfInt(target.Number)}: goto L{target.To};");
        Say($"default: goto L{x.Else};");
        Say("}");
    }

    static int TargetOf(SwitchOp x, int number) => x.Targets.IndexOrNull(target => target.Number == number) is { } found ? x.Targets[found].To : x.Else;

    // ---- C that somebody wrote

    void WriteExternal(CallExternalOp x)
    {
        var external = Unit.ExternalOf(x.External);
        if (external.IsRuntime) WriteRuntime(x, external);
        else WriteEngine(x, external);
    }

    void WriteRuntime(CallExternalOp x, External external)
    {
        if (Types.IsStruct(external.Result))
        {
            Say($"{{ {Types.Name(external.Result)} into; {external.Name}({Handed(["h", "&into"], x.Arguments)}); {W(x.Into)} = into; }}");
            return;
        }
        List<string> first = Types.ShapeOf(external.Result) is ListShape ? ["h", $"&types[{external.Result.Number}]"] : ["h"];
        SetResult(x.Into, $"{external.Name}({Handed(first, x.Arguments)})");
    }

    // The arguments and the result get variables that live only here: an address of a register would keep it in memory for the whole function.
    void WriteEngine(CallExternalOp x, External external)
    {
        Unit.Externals.Add(x.External);
        List<string> values = [];
        List<string> places = [];
        for (var i = 0; i < x.Arguments.Count; i++)
        {
            values.Add($"{CTypeOf(x.Arguments[i])} a{i} = {R(x.Arguments[i])}; ");
            places.Add($"&a{i}");
        }
        var isNone = Types.IsNone(external.Result);
        var into = isNone ? "" : $"{Types.Name(external.Result)} into; ";
        var arguments = places.Count == 0 ? "NULL" : $"(void *const[]){{{places.Join(", ")}}}";
        Say($"{{ {values.Join("")}{into}h->place = {Place()}; {external.Name}(h, {(isNone ? "NULL" : "&into")}, {arguments}, &x{x.External});");
        if (external.Parameters.Any(type => Unit.IsFunc(type))) Say("if (TCS_UNLIKELY(h->stopping)) tcs_stop_on(h);");
        Say(isNone ? "}" : $"{W(x.Into)} = into; }}");
    }
}

// A loop that counts the register Index up to End, which is C.
record struct Counting(int Index, string End);
