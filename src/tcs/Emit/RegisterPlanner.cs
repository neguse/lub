using Code;
using Common;
using Shapes;

namespace Emit;

// Puts the nameless registers of a function together: a value that is copied into a new register is made there at once, and registers of one
// type whose lives do not meet become one. Parameters and the writer's locals stay what they are.
//
// A register lives from where it is set to the last instruction that can still read what was set there. Positions count twice: 2 * i is
// before instruction number i, 2 * i + 1 behind it.
class RegisterPlanner
{
    public required Routine Function;
    public required List<int?> Into;
    public required List<List<int>> Reads;
    // For an instruction that is jumped to, the ones that do.
    Dictionary<int, List<int>> jumpsTo = [];
    // For each register the first and the last position of its life, and the first instruction that names it.
    List<int> from = [];
    List<int> to = [];
    List<int> firstNamed = [];
    // For each instruction the last register whose life was seen there.
    List<int> seen = [];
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
        for (var i = 0; i < instructions.Count; i++)
        {
            seen.Add(-1);
            isGone.Add(instructions[i] is JumpOp jump && jump.To == i + 1);
            if (instructions[i] is JumpOp or JumpIfOp or SwitchOp)
                foreach (var next in Registers.NextOf(instructions[i], i))
                    if (next != i + 1 || instructions[i] is not JumpIfOp)
                    {
                        if (jumpsTo.GetOrNull(next) is { } others) others.Add(i);
                        else jumpsTo[next] = [i];
                    }
            if (Into[i] is { } into)
            {
                Widen(into, i * 2 + 1);
                firstNamed[into] = Math.Min(firstNamed[into], i);
            }
            foreach (var register in Reads[i]) firstNamed[register] = Math.Min(firstNamed[register], i);
        }
        List<List<int>> readsOf = Function.Registers.Select(register => NoReads());
        for (var i = 0; i < instructions.Count; i++)
            foreach (var register in Reads[i]) readsOf[register].Add(i);
        for (var register = 0; register < readsOf.Count; register++)
            foreach (var read in readsOf[register]) FollowBack(register, read);
    }

    static List<int> NoReads() => [];

    void Widen(int register, int position)
    {
        from[register] = Math.Min(from[register], position);
        to[register] = Math.Max(to[register], position);
    }

    // From an instruction that reads the register, against the order, to the ones that set it.
    void FollowBack(int register, int read)
    {
        List<int> open = [read];
        while (open.Count > 0)
        {
            var at = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            while (seen[at] != register)
            {
                seen[at] = register;
                Widen(register, at * 2);
                if (jumpsTo.GetOrNull(at) is { } jumps)
                    foreach (var jump in jumps) open.Add(jump);
                if (at == 0 || Function.Instructions[at - 1] is JumpOp or SwitchOp or ReturnOp or StopOp) break;
                at--;
                if (Into[at] == register) break;
            }
        }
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
        // For each old register its new number, and for each new nameless one the end of its last life.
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
        var busyUntil = registers.Select(register => int.MaxValue);
        Dictionary<TypeId, List<int>> ofType = [];
        foreach (var register in nameless.OrderBy(register => from[register]))
        {
            var type = Function.Registers[register].Type;
            if (!ofType.ContainsKey(type)) ofType[type] = [];
            var same = ofType[type];
            var free = same.FirstOrNull(other => busyUntil[other] < from[register]) ?? registers.Count;
            if (free == registers.Count)
            {
                registers.Add(Function.Registers[register]);
                same.Add(free);
                busyUntil.Add(0);
            }
            numbers[register] = free;
            busyUntil[free] = to[register];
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
        List<Place> at = [];
        for (var i = 0; i < isGone.Count; i++)
            if (!isGone[i])
            {
                instructions.Add(Registers.Renamed(Function.Instructions[i], numbers, targets));
                at.Add(Function.Places[i]);
            }
        return Function with { Registers = registers, Instructions = instructions, Places = at };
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
