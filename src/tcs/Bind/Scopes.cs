namespace Bind;

// The names of the locals that can be seen, by the rules of C#: a name stands for one local in a block and in all blocks inside of it, also in
// front of its declaration.
class Scopes
{
    Dictionary<string, int> seen = [];
    // Those that another section of the same switch has declared.
    HashSet<string> elsewhere = [];
    List<Scope> open = [];
    // When a name was last declared, and when it last meant something else than a local. Steps of `now`, not places.
    Dictionary<string, int> declared = [];
    Dictionary<string, int> used = [];
    int now = 0;

    public void Enter()
    {
        now++;
        open.Add(new Scope { Start = now });
    }

    public void Leave()
    {
        var scope = open[open.Count - 1];
        foreach (var name in scope.Names)
        {
            seen.Remove(name);
            elsewhere.Remove(name);
        }
        open.RemoveAt(open.Count - 1);
        if (scope.IsPassing)
            foreach (var name in open[open.Count - 1].Names) elsewhere.Add(name);
    }

    // What is declared from now on belongs to the block around this one: all sections of a switch are one block, but each has the names of its
    // own pattern.
    public void Pass()
    {
        open[open.Count - 1].IsPassing = true;
    }

    // The name of a loop. It is no local, so the two may be the same; the rules are.
    public bool DeclareLabel(string name)
    {
        now++;
        var scope = Own();
        // Nothing else has a name with a : in it.
        var label = $"{name}:";
        if (seen.ContainsKey(label) || HasBeen(declared, label, scope)) return false;
        seen[label] = 0;
        scope.Names.Add(label);
        declared[label] = now;
        return true;
    }

    // The innermost block. To C# the names that the pattern of a section gives have one of their own, in which the rest of the section stands.
    Scope Own()
    {
        var number = open.Count - 1;
        while (open[number].IsPassing) number--;
        return open[number];
    }

    // Whether it has been since the block began.
    static bool HasBeen(Dictionary<string, int> steps, string name, Scope scope) => steps.GetOrNull(name) is { } step && step >= scope.Start;

    public int? Find(string name) => seen.GetOrNull(name);

    // All that can be seen, the last one first.
    public List<string> Names()
    {
        List<string> names = [];
        for (var i = open.Count - 1; i >= 0; i--)
            for (var j = open[i].Names.Count - 1; j >= 0; j--)
                if (!open[i].Names[j].EndsWith(":") && !elsewhere.Contains(open[i].Names[j])) names.Add(open[i].Names[j]);
        return names;
    }

    public bool IsElsewhere(string name) => elsewhere.Contains(name);

    // The name means something else than a local here.
    public void Use(string name)
    {
        now++;
        used[name] = now;
    }

    // Says why there can be no local of this name in the innermost block.
    public string? Declare(string name, int local)
    {
        now++;
        var scope = Own();
        if (seen.ContainsKey(name))
        {
            // Who declares it again does not mean the one of the other section further down.
            elsewhere.Remove(name);
            return $"there is already {Words.A(name)} here";
        }
        var isInside = HasBeen(declared, name, scope);
        var isUsed = HasBeen(used, name, scope);
        // It is there also when something is wrong with it, so that nobody misses it further down.
        seen[name] = local;
        scope.Names.Add(name);
        declared[name] = now;
        if (isInside) return $"a block in here has {Words.A(name)} already; one name is one local in the whole block";
        return isUsed ? $"{name} already stands for something else further up in this block" : null;
    }
}

class Scope
{
    public required int Start; // the step at which the block began
    public List<string> Names = [];
    public bool IsPassing = false;
}
