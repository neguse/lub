using Code;
using Common;

namespace WriteC;

// A function reads the count of a list and the place of its items into C variables of its own, since the C compiler cannot know that writing an
// item changes neither. So it does with the code of a Func, which never changes. This finds where they have to be read again: behind each
// instruction that can change them, and only if something reads them before the next such instruction.
class Reads
{
    public required CUnit Unit;
    public required Routine Function;
    // The registers with a Func that this function calls.
    public HashSet<int> Funcs = [];
    // The registers whose count or items this function reads.
    public HashSet<int> Lists = [];
    // The ones among them of which it reads or writes an item.
    public HashSet<int> WithItems = [];
    // The ones of all of these that are needed at the start of the function.
    public List<int> AtStart = [];
    // For each instruction the ones to read again behind it.
    public List<List<int>> Behind = [];
    Dictionary<int, List<int>> jumpsTo = [];
    List<int> seen = [];

    public static Reads Of(CUnit unit, Routine function)
    {
        var reads = new Reads { Unit = unit, Function = function, jumpsTo = Registers.JumpsTo(function.Instructions) };
        for (var i = 0; i < function.Instructions.Count; i++)
        {
            reads.Behind.Add([]);
            reads.seen.Add(-1);
        }
        for (var i = 0; i < function.Instructions.Count; i++)
            if (HolderOf(function.Instructions[i]) is { } holder)
            {
                if (function.Instructions[i] is CallFuncOp) reads.Funcs.Add(holder);
                else reads.Lists.Add(holder);
                if (function.Instructions[i] is LoadItemOp or StoreItemOp) reads.WithItems.Add(holder);
            }
        foreach (var func in reads.Funcs.Items()) reads.Find(func);
        foreach (var list in reads.Lists.Items()) reads.Find(list);
        return reads;
    }

    static int? HolderOf(Instruction instruction) => instruction switch
    {
        LoadItemOp x => x.List,
        StoreItemOp x => x.List,
        LoadCountOp x => x.List,
        CallFuncOp x => x.Func,
        _ => null,
    };

    void Find(int holder)
    {
        List<int> open = [];
        for (var i = 0; i < Function.Instructions.Count; i++)
            if (HolderOf(Function.Instructions[i]) == holder) open.Add(i);
        // Against the order, from each instruction that reads them to the ones that change them.
        while (open.Count > 0)
        {
            var at = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            while (seen[at] != holder)
            {
                seen[at] = holder;
                if (jumpsTo.GetOrNull(at) is { } jumps)
                    foreach (var jump in jumps) open.Add(jump);
                if (at == 0 && !AtStart.Contains(holder)) AtStart.Add(holder);
                if (at == 0 || !Registers.GoesOn(Function.Instructions[at - 1])) break;
                at--;
                if (IsChanged(at, holder)) break;
            }
        }
    }

    bool IsChanged(int at, int holder)
    {
        var instruction = Function.Instructions[at];
        var isChanged = Lists.Contains(holder) && Unit.Calls.Changes(Function, instruction, Function.Registers[holder].Type);
        if (Registers.IntoOf(instruction) != holder && !isChanged) return false;
        if (!Behind[at].Contains(holder)) Behind[at].Add(holder);
        return true;
    }
}
