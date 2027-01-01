namespace Code;

// Which registers and which instructions an instruction names, for the layers that ask this of every instruction in the same way.
static class Registers
{
    // The register that the instruction sets. It reads all others before.
    public static int? IntoOf(Instruction instruction) => instruction switch
    {
        IntOp x => x.Into,
        LongOp x => x.Into,
        FloatOp x => x.Into,
        DoubleOp x => x.Into,
        StringOp x => x.Into,
        CopyOp x => x.Into,
        LoadStaticOp x => x.Into,
        LoadFieldOp x => x.Into,
        LoadPartOp x => x.Into,
        LoadItemOp x => x.Into,
        LoadCountOp x => x.Into,
        LoadCaseOp x => x.Into,
        ArithmeticOp x => x.Into,
        NegateOp x => x.Into,
        ConvertOp x => x.Into,
        CompareOp x => x.Into,
        EqualOp x => x.Into,
        NotOp x => x.Into,
        NewValueOp x => x.Into,
        NewCaseOp x => x.Into,
        NewObjectOp x => x.Into,
        NewListOp x => x.Into,
        NewFilledOp x => x.Into,
        NewStringOp x => x.Into,
        NewFuncOp x => x.Into,
        IsCaseOp x => x.Into,
        EnumNumberOp x => x.Into,
        AsInterfaceOp x => x.Into,
        CallOp x => x.Into,
        CallExternalOp x => x.Into,
        CallInterfaceOp x => x.Into,
        CallFuncOp x => x.Into,
        StoreStaticOp or StoreFieldOp or StoreItemOp or AddItemOp or AddItemsOp or AddMemoryOp or InsertItemOp or RemoveItemOp or ClearListOp => null,
        JumpOp or JumpIfOp or SwitchOp or ReturnOp or StopOp => null,
    };

    public static List<int> ReadsOf(Instruction instruction) => instruction switch
    {
        IntOp or LongOp or FloatOp or DoubleOp or StringOp or LoadStaticOp or NewObjectOp or JumpOp => [],
        CopyOp x => [x.From],
        StoreStaticOp x => [x.From],
        LoadFieldOp x => [x.Object],
        StoreFieldOp x => [x.Object, x.From],
        LoadPartOp x => [x.Value],
        LoadItemOp x => [x.List, x.At],
        StoreItemOp x => [x.List, x.At, x.From],
        LoadCountOp x => [x.List],
        LoadCaseOp x => [x.Union],
        AddItemOp x => [x.List, x.From],
        AddItemsOp x => [x.List, x.From],
        AddMemoryOp x => [x.List, x.From],
        InsertItemOp x => [x.List, x.At, x.From],
        RemoveItemOp x => [x.List, x.At],
        ClearListOp x => [x.List],
        ArithmeticOp x => [x.Left, x.Right],
        NegateOp x => [x.Of],
        ConvertOp x => [x.Of],
        CompareOp x => [x.Left, x.Right],
        EqualOp x => [x.Left, x.Right],
        NotOp x => [x.Of],
        NewValueOp x => x.Parts,
        NewCaseOp x => [x.Of],
        NewListOp x => x.Items,
        NewFilledOp x => [x.Item, x.Count],
        NewStringOp x => x.Pieces,
        NewFuncOp x => x.Keeps,
        IsCaseOp x => [x.Union],
        EnumNumberOp x => [x.Of],
        AsInterfaceOp x => [x.Object],
        CallOp x => x.Arguments,
        CallExternalOp x => x.Arguments,
        CallInterfaceOp x => [x.Object, .. x.Arguments],
        CallFuncOp x => [x.Func, .. x.Arguments],
        JumpIfOp x => [x.Condition],
        SwitchOp x => [x.On],
        ReturnOp x => [x.Value],
        StopOp x => [x.Text],
    };

    // The instructions that can come next, for the instruction number `at`.
    public static List<int> NextOf(Instruction instruction, int at) => instruction switch
    {
        JumpOp x => [x.To],
        JumpIfOp x => [x.To, at + 1],
        SwitchOp x => [.. x.Targets.Select(target => target.To), x.Else],
        ReturnOp or StopOp => [],
        _ => [at + 1],
    };

    // Whether the program can come from the instruction to the one behind it without a jump.
    public static bool GoesOn(Instruction instruction) => !(instruction is JumpOp or SwitchOp or ReturnOp or StopOp);

    // For each instruction that is jumped to, the ones that do.
    public static Dictionary<int, List<int>> JumpsTo(List<Instruction> instructions)
    {
        Dictionary<int, List<int>> jumps = [];
        for (var i = 0; i < instructions.Count; i++)
        {
            if (GoesOn(instructions[i]) && instructions[i] is not JumpIfOp) continue;
            var next = NextOf(instructions[i], i);
            // The way of a JumpIf that is not a jump comes last.
            foreach (var to in instructions[i] is JumpIfOp ? next.Take(1) : next)
            {
                if (!jumps.ContainsKey(to)) jumps[to] = [];
                var from = jumps[to];
                if (from.Count == 0 || from[from.Count - 1] != i) from.Add(i);
            }
        }
        return jumps;
    }

    // The same instruction with register number i called registers[i], and a jump to instruction number i going to instructions[i].
    public static Instruction Renamed(Instruction instruction, List<int> registers, List<int> instructions) => instruction switch
    {
        IntOp x => x with { Into = registers[x.Into] },
        LongOp x => x with { Into = registers[x.Into] },
        FloatOp x => x with { Into = registers[x.Into] },
        DoubleOp x => x with { Into = registers[x.Into] },
        StringOp x => x with { Into = registers[x.Into] },
        CopyOp x => new CopyOp(registers[x.Into], registers[x.From]),
        LoadStaticOp x => x with { Into = registers[x.Into] },
        StoreStaticOp x => x with { From = registers[x.From] },
        LoadFieldOp x => x with { Into = registers[x.Into], Object = registers[x.Object] },
        StoreFieldOp x => x with { Object = registers[x.Object], From = registers[x.From] },
        LoadPartOp x => x with { Into = registers[x.Into], Value = registers[x.Value] },
        LoadItemOp x => new LoadItemOp(registers[x.Into], registers[x.List], registers[x.At]),
        StoreItemOp x => new StoreItemOp(registers[x.List], registers[x.At], registers[x.From]),
        LoadCountOp x => new LoadCountOp(registers[x.Into], registers[x.List]),
        LoadCaseOp x => x with { Into = registers[x.Into], Union = registers[x.Union] },
        AddItemOp x => new AddItemOp(registers[x.List], registers[x.From]),
        AddItemsOp x => new AddItemsOp(registers[x.List], registers[x.From]),
        AddMemoryOp x => new AddMemoryOp(registers[x.List], registers[x.From]),
        InsertItemOp x => new InsertItemOp(registers[x.List], registers[x.At], registers[x.From]),
        RemoveItemOp x => new RemoveItemOp(registers[x.List], registers[x.At]),
        ClearListOp x => new ClearListOp(registers[x.List]),
        ArithmeticOp x => x with { Into = registers[x.Into], Left = registers[x.Left], Right = registers[x.Right] },
        NegateOp x => x with { Into = registers[x.Into], Of = registers[x.Of] },
        ConvertOp x => x with { Into = registers[x.Into], Of = registers[x.Of] },
        CompareOp x => x with { Into = registers[x.Into], Left = registers[x.Left], Right = registers[x.Right] },
        EqualOp x => new EqualOp(registers[x.Into], registers[x.Left], registers[x.Right]),
        NotOp x => new NotOp(registers[x.Into], registers[x.Of]),
        NewValueOp x => new NewValueOp(registers[x.Into], Pick(registers, x.Parts)),
        NewCaseOp x => x with { Into = registers[x.Into], Of = registers[x.Of] },
        NewObjectOp x => new NewObjectOp(registers[x.Into]),
        NewListOp x => new NewListOp(registers[x.Into], Pick(registers, x.Items)),
        NewFilledOp x => new NewFilledOp(registers[x.Into], registers[x.Item], registers[x.Count]),
        NewStringOp x => new NewStringOp(registers[x.Into], Pick(registers, x.Pieces)),
        NewFuncOp x => x with { Into = registers[x.Into], Keeps = Pick(registers, x.Keeps) },
        IsCaseOp x => x with { Into = registers[x.Into], Union = registers[x.Union] },
        EnumNumberOp x => new EnumNumberOp(registers[x.Into], registers[x.Of]),
        AsInterfaceOp x => new AsInterfaceOp(registers[x.Into], registers[x.Object]),
        CallOp x => x with { Into = registers[x.Into], Arguments = Pick(registers, x.Arguments) },
        CallExternalOp x => x with { Into = registers[x.Into], Arguments = Pick(registers, x.Arguments) },
        CallInterfaceOp x => x with { Into = registers[x.Into], Object = registers[x.Object], Arguments = Pick(registers, x.Arguments) },
        CallFuncOp x => new CallFuncOp(registers[x.Into], registers[x.Func], Pick(registers, x.Arguments)),
        JumpOp x => new JumpOp(instructions[x.To]),
        JumpIfOp x => x with { Condition = registers[x.Condition], To = instructions[x.To] },
        SwitchOp x => new SwitchOp(registers[x.On], x.Targets.Select(target => target with { To = instructions[target.To] }), instructions[x.Else]),
        ReturnOp x => new ReturnOp(registers[x.Value]),
        StopOp x => new StopOp(registers[x.Text]),
    };

    static List<int> Pick(List<int> registers, List<int> numbers) => numbers.Select(number => registers[number]);
}
