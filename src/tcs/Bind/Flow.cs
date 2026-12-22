namespace Bind;

// Which of the names that patterns give have a value for certain, as a list of their locals. null where no way leads: there everything has one.
// The lists are never changed once they are made.
static class Flow
{
    // Where two ways meet.
    public static List<int>? Join(List<int>? one, List<int>? other)
    {
        if (one is not { } a) return other;
        if (other is not { } b) return one;
        return a.All(local => b.Contains(local)) ? one : a.Where(local => b.Contains(local));
    }

    public static List<int>? With(List<int>? set, int local) => set is { } known && !known.Contains(local) ? [.. known, local] : set;

    public static bool IsSet(List<int>? set, int local) => set is not { } known || known.Contains(local);
}

// A loop or a switch that can be left, and what is certain on all ways that leave it or go to its step.
class Exit
{
    public required string? Label;
    public required bool IsLoop;
    public required int Number;
    public List<int>? Behind = null;
    public List<int>? AtStep = null;
    public bool IsLeft = false; // by a jump, for a switch
}
