using Code;
using Common;
using Shapes;

namespace Emit;

// The instructions of a loop, from the one that is jumped back to.
record struct Round(int First, int Last);

// Puts the nameless registers of a function together: a value that is copied into a new register is made there at once, and registers of one
// type whose lives do not meet become one. Parameters and the writer's locals stay what they are.
//
// A register lives from where it is first set to where it is last read, or to the end of a loop that it goes around with. That is enough because
// the instructions stand in the order in which they run, but for loops. Positions count twice: 2 * i is before instruction number i, 2 * i + 1
// behind it.
class RegisterPlanner
{
    public required Routine Function;
    public required List<int?> Into;
    public required List<List<int>> Reads;
    // For each register the first and the last position of its life, and the first instruction that names it.
    List<int> from = [];
    List<int> to = [];
    List<int> firstNamed = [];
    // For each register the one that it becomes.
    List<int> becomes = [];
    List<bool> isGone = [];

    public static Routine Plan(Routine function)
    {
        var instructions = function.Instructions;
        var planner = new RegisterPlanner
        {
            Function = function,
            Into = instructions.Select(instruction => Registers.IntoOf(instruction)),
            Reads = instructions.Select(instruction => Registers.ReadsOf(instruction)),
        };
        planner.FindLives();
        planner.JoinCopies();
        return planner.Finish();
    }

    void FindLives()
    {
        var instructions = Function.Instructions;
        for (var i = 0; i < Function.Registers.Count; i++)
        {
            from.Add(i < Function.ParameterCount ? -1 : int.MaxValue);
            to.Add(-1);
            firstNamed.Add(int.MaxValue);
            becomes.Add(i);
        }
        var lastOf = LoopsOf(instructions);
        // The loops that instruction number i stands in.
        List<Round> loops = [];
        for (var i = 0; i < instructions.Count; i++)
        {
            isGone.Add(instructions[i] is JumpOp jump && jump.To == i + 1);
            while (loops.Count > 0 && loops[loops.Count - 1].Last < i) loops.RemoveAt(loops.Count - 1);
            if (lastOf.GetOrNull(i) is { } last) loops.Add(new Round(i, last));
            foreach (var register in Reads[i])
            {
                firstNamed[register] = Math.Min(firstNamed[register], i);
                Widen(register, i * 2);
                // What was set in front of a loop is there for the next time around.
                foreach (var loop in loops)
                    if (from[register] < loop.First * 2) Widen(register, loop.Last * 2);
            }
            if (Into[i] is { } into)
            {
                firstNamed[into] = Math.Min(firstNamed[into], i);
                Widen(into, i * 2 + 1);
            }
        }
    }

    // For each instruction that begins a loop, the last one that jumps back to it.
    static Dictionary<int, int> LoopsOf(List<Instruction> instructions)
    {
        Dictionary<int, int> lastOf = [];
        for (var i = 0; i < instructions.Count; i++)
            if (instructions[i] is JumpOp or JumpIfOp or SwitchOp)
                foreach (var next in Registers.NextOf(instructions[i], i))
                    if (next <= i) lastOf[next] = i;
        return lastOf;
    }

    void Widen(int register, int position)
    {
        from[register] = Math.Min(from[register], position);
        to[register] = Math.Max(to[register], position);
    }

    bool IsNameless(int register) => register >= Function.ParameterCount && Function.Registers[register].Name == "";

    // A copy out of a nameless register that is not read any more, into one that begins there: both can be one from the start.
    void JoinCopies()
    {
        for (var i = 0; i < Function.Instructions.Count; i++)
            if (Function.Instructions[i] is CopyOp copy && IsNameless(copy.From) && to[copy.From] == i * 2 && firstNamed[copy.Into] == i && from[copy.Into] == i * 2 + 1)
            {
                becomes[copy.From] = copy.Into;
                from[copy.Into] = from[copy.From];
                firstNamed[copy.Into] = firstNamed[copy.From];
                isGone[i] = true;
            }
    }

    Routine Finish()
    {
        List<Local> registers = [];
        // For each old register its new number.
        var numbers = becomes.Select(register => -1);
        List<int> nameless = [];
        for (var i = 0; i < becomes.Count; i++)
        {
            if (becomes[i] != i || IsNameless(i))
            {
                if (becomes[i] == i && firstNamed[i] != int.MaxValue) nameless.Add(i);
                continue;
            }
            numbers[i] = registers.Count;
            registers.Add(Function.Registers[i]);
        }
        // For each type the new ones that nothing lives in.
        Dictionary<TypeId, List<int>> freeOf = [];
        foreach (var register in nameless) freeOf[Function.Registers[register].Type] = [];
        var ending = nameless.OrderBy(register => to[register]);
        var ended = 0;
        foreach (var register in nameless.OrderBy(register => from[register]))
        {
            // It stops at this register at the latest.
            while (to[ending[ended]] < from[register])
            {
                freeOf[Function.Registers[ending[ended]].Type].Add(numbers[ending[ended]]);
                ended++;
            }
            var free = freeOf[Function.Registers[register].Type];
            if (free.Count == 0)
            {
                free.Add(registers.Count);
                registers.Add(Function.Registers[register]);
            }
            numbers[register] = free[free.Count - 1];
            free.RemoveAt(free.Count - 1);
        }
        for (var i = 0; i < becomes.Count; i++)
            if (becomes[i] != i) numbers[i] = numbers[EndOf(i)];
        // For each old instruction the number of the first one that is left of it and those behind it.
        List<int> places = [];
        var left = 0;
        foreach (var gone in isGone)
        {
            places.Add(left);
            if (!gone) left++;
        }
        var targets = places.Select(place => place);
        for (var i = 0; i < targets.Count; i++) targets[i] = places[Destination(i)];
        List<Instruction> instructions = [];
        List<Span> at = [];
        for (var i = 0; i < isGone.Count; i++)
            if (!isGone[i])
            {
                instructions.Add(Registers.Renamed(Function.Instructions[i], numbers, targets));
                at.Add(Function.Places[i]);
            }
        return new Routine
        {
            Name = Function.Name,
            Registers = registers,
            ParameterCount = Function.ParameterCount,
            Result = Function.Result,
            Instructions = instructions,
            Places = at,
        };
    }

    int EndOf(int register)
    {
        var end = register;
        while (becomes[end] != end) end = becomes[end];
        return end;
    }

    // A jump to a jump goes where that one goes. A loop without anything in it would have no end.
    int Destination(int at)
    {
        var end = at;
        for (var step = 0; step < 8 && Function.Instructions[end] is JumpOp jump; step++) end = jump.To;
        return end;
    }
}
