namespace Bind;

// The names of the locals that can be seen, by the rules of C#: a name stands for one local in a block and in all blocks inside of it, also in
// front of its declaration.
class Scopes
{
    Dictionary<string, int> seen = [];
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
        foreach (var name in open[open.Count - 1].Names) seen.Remove(name);
        open.RemoveAt(open.Count - 1);
    }

    // What is declared from now on belongs to the block around this one: all sections of a switch are one block, but each has the names of its
    // own pattern.
    public void Pass()
    {
        open[open.Count - 1].IsPassing = true;
    }

    public bool IsPassing() => open[open.Count - 1].IsPassing;

    // The name of a loop. It is no local, so the two may be the same. One block has it once.
    public bool DeclareLabel(string name)
    {
        var scope = open[open.Count - 1];
        if (scope.Labels.Contains(name)) return false;
        scope.Labels.Add(name);
        return true;
    }

    public int? Find(string name) => seen.GetOrNull(name);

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
        var scope = open.Count - 1;
        while (open[scope].IsPassing) scope--;
        var start = open[scope].Start;
        if (seen.ContainsKey(name)) return $"there is already a {name} here";
        if (declared.GetOrNull(name) is { } inside && inside >= start) return $"a block in here has a {name} already; one name is one local in the whole block";
        if (used.GetOrNull(name) is { } before && before >= start) return $"{name} already stands for something else further up in this block";
        seen[name] = local;
        open[scope].Names.Add(name);
        declared[name] = now;
        return null;
    }
}

class Scope
{
    public required int Start; // the step at which the block began
    public List<string> Names = [];
    public List<string> Labels = [];
    public bool IsPassing = false;
}
