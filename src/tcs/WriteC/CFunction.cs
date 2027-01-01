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
    public required Reads Reads;
    public required Values Values;
    List<string> lines = [];
    // What has to be known at the top once all lines are there.
    HashSet<int> read = [];
    HashSet<int> written = [];
    List<string> funcs = [];
    // The registers that only ever hold an object or a list made by this call. The collector has not seen it, so a pointer can be put into it
    // without telling the heap.
    HashSet<int> isNew = [];
    // The instruction that is being written.
    int at = 0;

    public static List<string> Lines(CUnit unit, int number)
    {
        var function = unit.FunctionOf(number);
        var writer = new CFunction { Unit = unit, Types = unit.Types, Number = number, Function = function, Reads = Reads.Of(unit, function), Values = Values.Of(unit.Types, function) };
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
            if (Registers.IntoOf(instruction) is { } into && !(instruction is NewObjectOp or NewListOp or NewFilledOp)) others.Add(into);
        for (var i = 0; i < Function.Registers.Count; i++)
            if (!others.Contains(i)) isNew.Add(i);
    }

    void WriteLines()
    {
        var targets = Registers.JumpsTo(Function.Instructions);
        foreach (var holder in Reads.AtStart) ReadAgain(holder);
        for (var i = 0; i < Function.Instructions.Count; i++)
        {
            at = i;
            if (targets.ContainsKey(i)) lines.Add($"L{i}:;");
            Write(Function.Instructions[i]);
            foreach (var holder in Reads.Behind[i]) ReadAgain(holder);
        }
        // A function that gives something and never ends: C wants a `return` in it all the same.
        if (!Types.IsNone(Function.Result) && !Types.IsLarge(Function.Result) && !Function.Instructions.Any(instruction => instruction is ReturnOp))
            Say($"return ({Types.Name(Function.Result)}){{0}};");
    }

    void ReadAgain(int holder)
    {
        if (Reads.Funcs.Contains(holder)) Say($"c{holder} = (F{TypeOf(holder).Number})((TcsCode *)(void *){R(holder)})->code;");
        if (Reads.Lists.Contains(holder)) Say($"n{holder} = {R(holder)}->count;");
        if (Reads.WithItems.Contains(holder)) Say($"i{holder} = r{holder}->items;");
    }

    // What stands at the top: the values that a lambda keeps, and all variables. A variable that nothing reads says so.
    List<string> Variables()
    {
        List<string> all = ["  (void)h;"];
        var keeps = Unit.KeptBy(Number);
        if (Unit.IsLambda(Number)) all.Add("  (void)func;");
        if (Types.IsLarge(Function.Result)) all.Add("  (void)to;");
        for (var i = 0; i < Function.Registers.Count; i++)
        {
            var type = Function.Registers[i].Type;
            var isParameter = i < Function.ParameterCount;
            if (!isParameter && !read.Contains(i) && !written.Contains(i) || Values.Result == i) continue;
            var isElsewhere = IsReadInPlace(i);
            if (i < keeps)
            {
                if (read.Contains(i) && !isElsewhere) all.Add($"  {Types.Name(type)} r{i} = {Kept(i)};");
                continue;
            }
            if (!isParameter) all.Add($"  {Types.Name(type)} r{i};");
            else if (Types.IsLarge(type) && !isElsewhere) all.Add($"  {Types.Name(type)} r{i} = *a{i};");
            // To C a variable that has no value yet may not be read, not even for this. Its address may.
            if (!read.Contains(i)) all.Add($"  (void){(isElsewhere ? "a" : isParameter ? "r" : "&r")}{i};");
        }
        foreach (var func in Reads.Funcs.Items()) all.Add($"  F{TypeOf(func).Number} c{func};");
        foreach (var list in Reads.Lists.Items()) all.Add($"  int32_t n{list};");
        foreach (var list in Reads.WithItems.Items()) all.Add($"  {Types.Name(ItemOf(list))} *i{list};");
        return [.. all, .. funcs];
    }

    // ---- Names

    // As something to read, and as something to set.
    string R(int register)
    {
        if (Values.NameOrNull(register) is { } from) return PartOf(from);
        read.Add(register);
        return NameOf(register);
    }

    string W(int register)
    {
        written.Add(register);
        return NameOf(register);
    }

    string NameOf(int register)
    {
        if (register == Values.Result) return "(*to)";
        if (!IsReadInPlace(register)) return $"r{register}";
        return register < Unit.KeptBy(Number) ? Kept(register) : $"(*a{register})";
    }

    string Kept(int register) => $"(({KeepsName(Number)} *)(void *)func)->r{register}";

    // A large value that the function was handed and leaves alone.
    bool IsReadInPlace(int register) => register < Function.ParameterCount && Types.IsLarge(TypeOf(register)) && Values.IsSetOnce(register);

    string PartOf(Instruction instruction) => instruction switch
    {
        LoadPartOp x => $"{R(x.Value)}.p{x.Part}",
        LoadCaseOp x => Content(x),
        _ => throw new Exception("not a part of a value"),
    };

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
        if (Values.IsMadeElsewhere(at) || Registers.IntoOf(instruction) is { } into && Values.NameOrNull(into) != null) return;
        switch (instruction)
        {
            case IntOp x: Set(x.Into, Types.IsBool(TypeOf(x.Into)) ? x.Value == 0 ? "false" : "true" : CText.OfInt(x.Value)); break;
            case LongOp x: Set(x.Into, CText.OfLong(x.Value)); break;
            case FloatOp x: Set(x.Into, CText.OfFloat(x.Value)); break;
            case DoubleOp x: Set(x.Into, CText.OfDouble(x.Value)); break;
            case StringOp x: Set(x.Into, Unit.StringOf(x.Value)); break;
            case CopyOp x:
                if (x.Into != x.From) Put(W(x.Into), x.From);
                break;
            case LoadStaticOp x: Set(x.Into, $"((Statics *)(void *)h->statics)->s{x.Static}"); break;
            case StoreStaticOp x: Put($"((Statics *)(void *)h->statics)->s{x.Static}", x.From); break;
            case LoadFieldOp x: Set(x.Into, $"{R(x.Object)}->f{x.Field}"); break;
            case StoreFieldOp x:
                Put($"{R(x.Object)}->f{x.Field}", x.From);
                TellHeap(x.Object, TypeOf(x.From));
                break;
            case LoadPartOp x: Set(x.Into, PartOf(x)); break;
            case LoadItemOp x:
                CheckIndex(x.List, x.At);
                Set(x.Into, $"i{x.List}[{R(x.At)}]");
                break;
            case StoreItemOp x:
                CheckIndex(x.List, x.At);
                Put($"i{x.List}[{R(x.At)}]", x.From);
                TellHeap(x.List, TypeOf(x.From));
                break;
            case LoadCountOp x: Set(x.Into, $"n{x.List}"); break;
            case LoadCaseOp x: Set(x.Into, PartOf(x)); break;
            case AddItemOp x:
                Say($"tcs_room(h, {R(x.List)}, {Place()});");
                PutItem(x.List, $"&(({Types.Name(ItemOf(x.List))} *)r{x.List}->items)[r{x.List}->count++]", x.From);
                TellHeap(x.List, TypeOf(x.From));
                break;
            case AddItemsOp x:
                Say($"h->place = {Place()};");
                Say($"tcs_list_append(h, {R(x.List)}, {R(x.From)});");
                break;
            case AddMemoryOp x:
                Say($"h->place = {Place()};");
                Say($"tcs_list_append_memory(h, {R(x.List)}, {R(x.From)});");
                break;
            case InsertItemOp x:
                Say($"if (TCS_UNLIKELY((uint32_t){R(x.At)} > (uint32_t){R(x.List)}->count)) tcs_stop_outside(h, {Place()}, r{x.At}, r{x.List}->count);");
                Say($"h->place = {Place()};");
                PutItem(x.List, $"({Types.Name(ItemOf(x.List))} *)tcs_list_gap(h, r{x.List}, r{x.At})", x.From);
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
            case NewValueOp x: WriteValue(W(x.Into), x); break;
            case NewCaseOp x: WriteCase(W(x.Into), x); break;
            case NewObjectOp x:
                Set(x.Into, $"tcs_new(h, {TypeData(x.Into)}, sizeof(T{TypeOf(x.Into).Number}), {Place()})");
                if (Types.ShapeOf(TypeOf(x.Into)) is ClassShape made) Say($"{Unit.NameOf(made.Maker)}(h, {R(x.Into)});");
                break;
            case NewListOp x: WriteList(x); break;
            case NewFilledOp x:
                Say($"h->place = {Place()};");
                Set(x.Into, $"tcs_list_filled(h, {TypeData(x.Into)}, ({Types.Name(TypeOf(x.Item))}[]){{{R(x.Item)}}}, {R(x.Count)})");
                break;
            case NewStringOp x: WriteString(x); break;
            case NewFuncOp x: WriteFunc(x); break;
            case IsCaseOp x: Set(x.Into, IsCase(x)); break;
            case EnumNumberOp x: Set(x.Into, R(x.Of)); break;
            case AsInterfaceOp x: Set(x.Into, R(x.Object)); break;
            case CallOp x: Call(Unit.NameOf(x.Function), ["h"], x.Into, x.Arguments); break;
            case CallExternalOp x: WriteExternal(x); break;
            case CallInterfaceOp x:
                var method = new MethodKey(TypeOf(x.Object), x.Method);
                Unit.Methods.Add(method);
                Call(CWriter.MethodName(method), ["h"], x.Into, [x.Object, .. x.Arguments]);
                break;
            case CallFuncOp x:
                Call($"c{x.Func}", ["h", R(x.Func)], x.Into, x.Arguments);
                break;
            case JumpOp x: Say($"goto L{x.To};"); break;
            case JumpIfOp x: Say($"if ({(x.Wanted ? "" : "!")}{R(x.Condition)}) goto L{x.To};"); break;
            case SwitchOp x: WriteSwitch(x); break;
            case ReturnOp x: WriteReturn(x); break;
            case StopOp x: Say($"tcs_stop_text(h, {Place()}, {R(x.Text)});"); break;
        }
    }

    // What the register holds goes to the place. If nothing has made it yet, it is made there.
    void Put(string place, int from)
    {
        if (Values.MadeFor(at, from) is not { } made)
        {
            Say($"{place} = {R(from)};");
            return;
        }
        var outer = at;
        at = made;
        if (Function.Instructions[made] is NewValueOp value) WriteValue(place, value);
        if (Function.Instructions[made] is NewCaseOp one) WriteCase(place, one);
        at = outer;
    }

    // To find the place changes the list, so it is done once.
    void PutItem(int list, string place, int from)
    {
        Say($"{{ {Types.Name(ItemOf(list))} *item = {place};");
        Put("(*item)", from);
        Say("}");
    }

    void WriteReturn(ReturnOp x)
    {
        if (Types.IsNone(Function.Result))
        {
            Say("return;");
            return;
        }
        var isLarge = Types.IsLarge(Function.Result);
        // Where the register is the place, there is nothing to put.
        if (Values.MadeFor(at, x.Value) != null) Put(isLarge ? "(*to)" : W(x.Value), x.Value);
        else if (isLarge && x.Value != Values.Result) Put("(*to)", x.Value);
        Say(isLarge ? "return;" : $"return {R(x.Value)};");
    }

    // A call of a function that tcs writes.
    void Call(string function, List<string> first, int into, List<int> arguments)
    {
        var handed = arguments.Select(register => Types.IsLarge(TypeOf(register)) ? $"&{R(register)}" : R(register));
        var isLarge = Types.IsLarge(TypeOf(into));
        // A function that wrote right into what it also reads would find it changed.
        var isApart = isLarge && arguments.Contains(into);
        List<string> all = [.. first];
        if (isLarge) all.Add(isApart ? "&into" : $"&{W(into)}");
        var call = $"{function}({all.Join(", ")}{handed.Select(one => $", {one}").Join("")})";
        if (isApart) Say($"{{ {CTypeOf(into)} into; {call}; {W(into)} = into; }}");
        else if (isLarge) Say($"{call};");
        else SetResult(into, call);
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
    void WriteValue(string place, NewValueOp x)
    {
        for (var i = 0; i < x.Parts.Count; i++) Put($"{place}.p{i}", x.Parts[i]);
        if (x.Parts.Count == 0) Say($"{place}.unused = 0;");
    }

    void WriteCase(string place, NewCaseOp x)
    {
        var type = TypeOf(x.Into);
        if (Types.ShapeOf(type) is MaybeShape)
        {
            if (Types.IsPointer(type)) Say($"{place} = {(x.Case == 0 ? "NULL" : R(x.Of))};");
            else if (x.Case == 0) Say($"{place} = (T{type.Number}){{0}};");
            else
            {
                Say($"{place}.has = 1;");
                Put($"{place}.value", x.Of);
            }
            return;
        }
        var one = UnionOf(x.Into).Cases[x.Case];
        Say($"{place}.which = {x.Case};");
        if (one.IsBoxed) Say($"{place}.of.c{x.Case} = tcs_new(h, &types[{one.Type.Number}], sizeof({Types.Name(one.Type)}), {Place()});");
        Put(one.IsBoxed ? $"(*{place}.of.c{x.Case})" : $"{place}.of.c{x.Case}", x.Of);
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
        var content = $"{R(x.Union)}.of.c{x.Case}";
        return UnionOf(x.Union).Cases[x.Case].IsBoxed ? $"(*{content})" : content;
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
        for (var i = 0; i < x.Items.Count; i++) Put($"(({Types.Name(ItemOf(x.Into))} *)r{x.Into}->items)[{i}]", x.Items[i]);
        Say($"r{x.Into}->count = {x.Items.Count};");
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
            values.Add($"{CTypeOf(x.Arguments[i])} v{i} = {R(x.Arguments[i])}; ");
            places.Add($"&v{i}");
        }
        var isNone = Types.IsNone(external.Result);
        var into = isNone ? "" : $"{Types.Name(external.Result)} into; ";
        var arguments = places.Count == 0 ? "NULL" : $"(void *const[]){{{places.Join(", ")}}}";
        Say($"{{ {values.Join("")}{into}h->place = {Place()}; {external.Name}(h, {(isNone ? "NULL" : "&into")}, {arguments}, &x{x.External});");
        if (external.Parameters.Any(type => Unit.IsFunc(type))) Say("if (TCS_UNLIKELY(h->stopping)) tcs_stop_on(h);");
        Say(isNone ? "}" : $"{W(x.Into)} = into; }}");
    }
}
