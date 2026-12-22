using Code;
using Shapes;

namespace WriteC;

// Where the structs of a function stand. A register is a variable in C, but going by that alone, a value would be copied from one variable into
// the next until it is where it belongs, and a C compiler takes few of these copies away again. So this finds
//
//   what is made only to be put somewhere else: it is made in that place
//   the registers that only ever hold a part or a case of another one that does not change: they are names for that place
//   the register that only ever holds the result: it is the place where the caller wants to have it
class Values
{
    public required CTypes Types;
    public required Routine Function;
    // For what an instruction reads from a register, the instruction that makes it there.
    Dictionary<Reading, int> made = [];
    HashSet<int> isMadeElsewhere = [];
    // For each register that is a name, the instruction that says for what.
    Dictionary<int, Instruction> names = [];
    // How many instructions set each register. A parameter is set once before all of them.
    List<int> sets = [];
    public int? Result = null;

    public static Values Of(CTypes types, Routine function)
    {
        var values = new Values { Types = types, Function = function, sets = Lists.Repeat(0, function.Registers.Count) };
        for (var i = 0; i < function.ParameterCount; i++) values.sets[i] = 1;
        foreach (var instruction in function.Instructions)
            if (Registers.IntoOf(instruction) is { } into) values.sets[into]++;
        values.FindNames();
        values.FindResult();
        values.FindMade();
        return values;
    }

    // The instruction that makes what this one reads from the register, when nothing has made it before.
    public int? MadeFor(int instruction, int register) => made.GetOrNull(new Reading(instruction, register));
    public bool IsMadeElsewhere(int instruction) => isMadeElsewhere.Contains(instruction);
    public Instruction? NameOrNull(int register) => names.GetOrNull(register);
    public bool IsSetOnce(int register) => sets[register] == 1;

    bool IsLarge(int register) => Types.IsLarge(Function.Registers[register].Type);

    // Every way to a place that reads a register sets it first. So where both are set by one instruction, what they hold belongs together.
    void FindNames()
    {
        foreach (var instruction in Function.Instructions)
        {
            if (Registers.IntoOf(instruction) is not { } into || !IsLarge(into) || !IsSetOnce(into)) continue;
            int? of = instruction switch
            {
                LoadPartOp x => x.Value,
                LoadCaseOp x => x.Union,
                _ => null,
            };
            if (of is { } whole && IsSetOnce(whole)) names[into] = instruction;
        }
    }

    void FindResult()
    {
        if (!Types.IsLarge(Function.Result)) return;
        HashSet<int> others = [];
        List<int> results = [];
        foreach (var instruction in Function.Instructions)
            if (instruction is ReturnOp x) results.Add(x.Value);
            else
                foreach (var register in Registers.ReadsOf(instruction)) others.Add(register);
        Result = results.IndexOrNull(register => register >= Function.ParameterCount && !others.Contains(register) && !names.ContainsKey(register)) is { } found ? results[found] : null;
    }

    // A piece begins at each instruction that is jumped to; inside of it one instruction follows the other, or the piece is left.
    void FindMade()
    {
        var targets = Registers.JumpsTo(Function.Instructions);
        var isInPieces = FindInPieces(targets);
        // For each register the instruction that set it last.
        var setBy = Lists.Repeat(-1, Function.Registers.Count);
        Dictionary<int, Making> open = [];
        for (var at = 0; at < Function.Instructions.Count; at++)
        {
            var instruction = Function.Instructions[at];
            if (targets.ContainsKey(at))
            {
                foreach (var (register, making) in open.Pairs()) Close(register, making);
                open = [];
            }
            // C has nothing for this one, so nothing can be made there.
            if (instruction is CopyOp same && same.Into == same.From) continue;
            foreach (var register in Registers.ReadsOf(instruction))
                if (open.GetOrNull(register) is { } making)
                    open[register] = making with { Reads = making.Reads + 1, Reader = at, IsFit = Takes(instruction, making.At, open) && IsStill(making.At, Registers.IntoOf(instruction), setBy, open) };
            if (Registers.IntoOf(instruction) is not { } into) continue;
            if (open.GetOrNull(into) is { } last)
            {
                Close(into, last);
                open.Remove(into);
            }
            if (instruction is NewValueOp or NewCaseOp && isInPieces[into] && Types.IsStruct(Function.Registers[into].Type)) open[into] = new Making(at, 0, 0, false);
            setBy[into] = at;
        }
        foreach (var (register, making) in open.Pairs()) Close(register, making);
    }

    void Close(int register, Making making)
    {
        if (making.Reads != 1 || !making.IsFit) return;
        made[new Reading(making.Reader, register)] = making.At;
        isMadeElsewhere.Add(making.At);
    }

    // For each register whether every piece that reads it has set it before. Then nobody reads it behind the piece.
    List<bool> FindInPieces(Dictionary<int, List<int>> targets)
    {
        var isInPieces = Lists.Repeat(true, Function.Registers.Count);
        var setBy = Lists.Repeat(-1, Function.Registers.Count);
        var start = 0;
        for (var at = 0; at < Function.Instructions.Count; at++)
        {
            if (targets.ContainsKey(at)) start = at;
            foreach (var register in Registers.ReadsOf(Function.Instructions[at]))
                if (setBy[register] < start) isInPieces[register] = false;
            if (Registers.IntoOf(Function.Instructions[at]) is { } into) setBy[into] = at;
        }
        return isInPieces;
    }

    // Whether the instruction only puts what the other one makes somewhere, to a place where it can be made. What the program holds beyond the
    // function is never half made: there may be no memory left for a box, and the state stays good when the program stops.
    bool Takes(Instruction instruction, int making, Dictionary<int, Making> open) => instruction switch
    {
        NewValueOp or NewCaseOp or CopyOp or ReturnOp or NewListOp => true,
        StoreStaticOp or StoreFieldOp or StoreItemOp or AddItemOp or InsertItemOp => !TakesMemory(making, open),
        _ => false,
    };

    bool TakesMemory(int instruction, Dictionary<int, Making> open)
    {
        if (Function.Instructions[instruction] is NewCaseOp x && Types.ShapeOf(Function.Registers[x.Into].Type) is UnionShape shape && shape.Cases[x.Case].IsBoxed) return true;
        return Registers.ReadsOf(Function.Instructions[instruction]).Any(register => InsideOf(instruction, register, open) is { } inside && TakesMemory(inside, open));
    }

    // Whether what the instruction makes can also be made later, by one that sets `into`: all that goes into it still stands where it stood, and
    // is not in the place where it is to be made.
    bool IsStill(int instruction, int? into, List<int> setBy, Dictionary<int, Making> open) =>
        Registers.ReadsOf(Function.Instructions[instruction]).All(register =>
            InsideOf(instruction, register, open) is { } inside ? IsStill(inside, into, setBy, open) : setBy[register] < instruction && register != into);

    // The instruction that makes what this one reads from the register, if it is made inside of what this one makes. While it is open it may
    // still be read a second time, but then the register has what was read here until then.
    int? InsideOf(int instruction, int register, Dictionary<int, Making> open)
    {
        if (MadeFor(instruction, register) is { } inside) return inside;
        return open.GetOrNull(register) is { } making && making.Reader == instruction && making.Reads == 1 && making.IsFit ? making.At : null;
    }
}

record struct Reading(int Instruction, int Register);

// What the instruction At makes, how often it has been read, where last, and whether it can be made there.
record struct Making(int At, int Reads, int Reader, bool IsFit);
