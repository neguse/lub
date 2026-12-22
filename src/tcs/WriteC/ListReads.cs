using Code;
using Common;

namespace WriteC;

// A function reads the count of a list and the place of its items into two C variables of its own, since the C compiler cannot know that
// writing an item changes neither. This finds where they have to be read again: behind each instruction that can change them, and only if
// something reads them before the next such instruction.
class ListReads
{
    public required CUnit Unit;
    public required Routine Function;
    // The registers whose count or items this function reads.
    public HashSet<int> Lists = [];
    // The ones among them of which it reads or writes an item.
    public HashSet<int> WithItems = [];
    // The lists among them that are needed at the start of the function.
    public List<int> AtStart = [];
    // For each instruction the lists to read again behind it.
    public List<List<int>> Behind = [];
    Dictionary<int, List<int>> jumpsTo = [];
    List<int> seen = [];

    public static ListReads Of(CUnit unit, Routine function)
    {
        var reads = new ListReads { Unit = unit, Function = function, jumpsTo = Registers.JumpsTo(function.Instructions) };
        for (var i = 0; i < function.Instructions.Count; i++)
        {
            reads.Behind.Add([]);
            reads.seen.Add(-1);
        }
        for (var i = 0; i < function.Instructions.Count; i++)
            if (ListOf(function.Instructions[i]) is { } list)
            {
                reads.Lists.Add(list);
                if (function.Instructions[i] is not LoadCountOp) reads.WithItems.Add(list);
            }
        foreach (var list in reads.Lists.Items()) reads.Find(list);
        return reads;
    }

    static int? ListOf(Instruction instruction) => instruction switch
    {
        LoadItemOp x => x.List,
        StoreItemOp x => x.List,
        LoadCountOp x => x.List,
        _ => null,
    };

    void Find(int list)
    {
        List<int> open = [];
        for (var i = 0; i < Function.Instructions.Count; i++)
            if (ListOf(Function.Instructions[i]) == list) open.Add(i);
        // Against the order, from each instruction that reads them to the ones that change them.
        while (open.Count > 0)
        {
            var at = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            while (seen[at] != list)
            {
                seen[at] = list;
                if (jumpsTo.GetOrNull(at) is { } jumps)
                    foreach (var jump in jumps) open.Add(jump);
                if (at == 0 && !AtStart.Contains(list)) AtStart.Add(list);
                if (at == 0 || !Registers.GoesOn(Function.Instructions[at - 1])) break;
                at--;
                if (IsChanged(at, list)) break;
            }
        }
    }

    bool IsChanged(int at, int list)
    {
        var instruction = Function.Instructions[at];
        if (Registers.IntoOf(instruction) != list && !Unit.Calls.Changes(Function, instruction, Function.Registers[list].Type)) return false;
        if (!Behind[at].Contains(list)) Behind[at].Add(list);
        return true;
    }
}
