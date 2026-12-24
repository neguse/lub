// Runs 300 times.
namespace Kept;

// State that stays from one call of the host to the next: between two runs of Main everything out of use is given back. So what is old comes
// to hold what is new, by every way of storing something. Each run stores little, so that one that was not noticed shows.
record struct Point(int X, int Y);
record struct Named(string Name, Node? Of, int Number);
union Part(Point, Node, Named, Chain);
record struct Chain(Part First, Part Next);
interface IWalker
{
    int Walk(int steps);
}
class Node : IWalker
{
    public required int Value;
    public string Text = "";
    public Node? Next = null;
    public Named Name = new Named("", null, 0);
    public Part Part = new Point(0, 0);
    public List<Node> Children = [];
    public List<string> Words = [];
    public List<Named> Names = [];
    public List<int> Numbers = [];
    public IWalker? Walker = null;
    public int Walk(int steps) => steps == 0 || Next == null ? Value : Next is { } next ? next.Walk(steps - 1) + 1 : 0;
}
class Turner : IWalker
{
    public required IWalker Other;
    public int Walk(int steps) => -Other.Walk(steps);
}

static class Program
{
    static int run = 0;
    static Node root = new Node { Value = 1 };
    static List<Node> all = [];
    static Dictionary<string, Node> byName = [];
    static Part part = new Point(1, 1);
    static Named named = new Named("first", null, 1);
    static Part link = new Chain(new Point(1, 2), new Named("first", null, 3));
    static List<Part> links = [new Point(1, 2)];
    static string text = "";
    static Node? maybe = null;
    static List<List<string>> table = [];
    static Random random = new Random { Seed = 5 };

    static void Main()
    {
        run++;
        for (var i = 0; i < 2; i++) Step(random.Next(14), random.Next(1000));
        Link(run);
        Console.WriteLine($"{run}: {all.Count} {Sum(root, 6)} {OfPart(part, 5)} {named.Name} {(named.Of is { } of ? of.Value : -1)} {text.Utf8().Count} {maybe == null}");
        Console.WriteLine($"{byName.Pairs().Select(pair => $"{pair.Key}={pair.Value.Value}").Join(" ")}");
        Console.WriteLine($"{links.Select(one => $"{OfPart(one, 4)}").Join(" ")} {OfPart(link, 4)} {OfPart(links[0], 9)}");
        Console.WriteLine($"{table.Select(row => row.Join(",")).Join(";")}");
        Console.WriteLine($"{all.Take(6).Select(node => $"{node.Value}:{node.Text}:{node.Words.Join(",")}:{node.Children.Count}:{node.Names.Count}").Join(" ")}");
        if (table.Count > 6) table = [];
        if (all.Count > 12) all = all.Skip(6);
        if (run % 50 == 0) part = new Point(run, 1);
        if (text.Utf8().Count > 60) text = "";
    }

    static void Step(int what, int number)
    {
        var made = new Node { Value = number, Text = $"n{number}" };
        var old = all.Count == 0 ? root : all[number % all.Count];
        switch (what)
        {
            case 0: all.Add(made); break;
            case 1: all.Insert(number % (all.Count + 1), made); break;
            case 2:
                if (all.Count > 0) all[number % all.Count] = made;
                break;
            case 3:
                old.Next = made;
                made.Next = root;
                break;
            case 4:
                if (number % 2 == 0) old.Children.Add(made);
                else old.Children = [.. old.Children, made, old];
                break;
            case 5:
                if (number % 3 == 0) old.Words.Add($"w{number}");
                else if (number % 3 == 1) old.Words.Insert(0, $"i{number}");
                else
                {
                    old.Text = $"{old.Text}+";
                    old.Words.Add("constant");
                }
                break;
            case 6:
                old.Name = new Named($"name {number}", made, number);
                old.Names.Add(old.Name);
                named = old.Name with { Name = "other" };
                break;
            case 7:
                old.Part = new Chain(old.Part, new Chain(made, new Named("p", old, number)));
                if (number % 3 == 0) part = old.Part;
                break;
            case 8:
                byName[$"k{number % 7}"] = made;
                byName[$"k{number % 5}"] = old;
                break;
            case 9:
                table.Add([$"{number}", "t", old.Text]);
                table[number % table.Count].Add(made.Text);
                break;
            case 10:
                old.Walker = new Turner { Other = made };
                root.Walker = old.Walker;
                text = $"{text}{old.Walk(3)}{(old.Walker is { } walker ? walker.Walk(2) : 0)}";
                break;
            case 11:
                maybe = maybe == null ? made : null;
                root = maybe ?? root;
                break;
            case 12:
                if (all.Count > 0) all.RemoveAt(number % all.Count);
                old.Numbers.Add(number);
                break;
            default:
                foreach (var node in all) node.Value += number % 3;
                old.Names = old.Names.Where(name => name.Number % 2 == 0);
                break;
        }
    }

    // Everywhere a new value takes the place of one of another case.
    static void Link(int number)
    {
        link = new Point(number, number);
        links[0] = new Point(number, -1);
        root.Part = new Point(1, number);
        link = new Chain(new Point(number, 2), new Named("static", root, number));
        links[number % links.Count] = new Chain(new Point(number, 3), new Named("item", root, number));
        root.Part = new Chain(new Point(number, 4), new Named("field", null, number));
        links.Add(new Chain(new Point(number, 5), new Named("added", null, number)));
        links.Insert(1, new Chain(new Point(number, 6), new Named("inserted", null, number)));
        if (links.Count > 9) links = [new Chain(new Point(number, 7), new Named("listed", null, number)), links[1]];
    }

    static int Sum(Node node, int depth)
    {
        if (depth == 0) return node.Value;
        var sum = node.Value + node.Numbers.Sum(n => n) + node.Name.Number;
        foreach (var child in node.Children) sum += Sum(child, depth - 1);
        foreach (var name in node.Names) sum += name.Of is { } of ? of.Value : 0;
        return sum + OfPart(node.Part, depth - 1) + (node.Next is { } next ? Sum(next, depth - 1) : 0);
    }

    static int OfPart(Part part, int depth) => depth == 0 ? 0 : part switch
    {
        Point point => point.X + point.Y,
        Node node => node.Value,
        Named name => name.Number + (name.Of is { } of ? of.Value : 0),
        Chain chain => OfPart(chain.First, depth - 1) + OfPart(chain.Next, depth - 1),
    };
}
