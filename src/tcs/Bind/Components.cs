namespace Bind;

// Which nodes of a graph can reach each other: those have the same number. A node has a number that is not smaller than those of all it
// reaches.
static class Components
{
    public static List<int> Find(List<List<int>> edges)
    {
        var search = new Search { Edges = edges, Found = Lists.Repeat(-1, edges.Count), Order = Lists.Repeat(-1, edges.Count), Low = Lists.Repeat(0, edges.Count) };
        for (var i = 0; i < edges.Count; i++)
            if (search.Order[i] < 0) search.From(i);
        return search.Found;
    }
}

// Tarjan's search, with a list in place of the calls so that a long chain is no problem.
class Search
{
    public required List<List<int>> Edges;
    public required List<int> Found;
    public required List<int> Order;
    public required List<int> Low;
    List<Step> path = [];
    List<int> open = [];
    int next = 0;
    int count = 0;

    public void From(int start)
    {
        Enter(start);
        while (path.Count > 0)
        {
            var step = path[path.Count - 1];
            if (step.Edge < Edges[step.Node].Count)
            {
                path[path.Count - 1] = step with { Edge = step.Edge + 1 };
                var to = Edges[step.Node][step.Edge];
                if (Order[to] < 0) Enter(to);
                else if (Found[to] < 0) Low[step.Node] = Math.Min(Low[step.Node], Order[to]);
                continue;
            }
            path.RemoveAt(path.Count - 1);
            if (path.Count > 0) Low[path[path.Count - 1].Node] = Math.Min(Low[path[path.Count - 1].Node], Low[step.Node]);
            if (Low[step.Node] == Order[step.Node]) Close(step.Node);
        }
    }

    void Enter(int node)
    {
        Order[node] = next;
        Low[node] = next;
        next++;
        path.Add(new Step(node, 0));
        open.Add(node);
    }

    void Close(int first)
    {
        while (Found[first] < 0)
        {
            Found[open[open.Count - 1]] = count;
            open.RemoveAt(open.Count - 1);
        }
        count++;
    }
}

record struct Step(int Node, int Edge);
