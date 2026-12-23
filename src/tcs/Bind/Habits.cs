namespace Bind;

// Names of .NET that whoever knows C# writes first, and what TinyC# has in their place (docs/tcs/language.md, chapter 20.1).
// An error about a name that is not there ends with it.
static class Habits
{
    const string AsList = "write List<T>";
    const string AsMap = "write Dictionary<K, V>";
    const string AsSet = "write HashSet<T>";
    const string AsData = "give back what happened as data";
    const string First = "write xs.FirstOrNull(x => ...)";
    const string Only = "write xs[0], or xs.FirstOrNull(x => ...)";
    const string Last = "write xs[xs.Count - 1]";
    const string Greatest = "write xs.MaxByOrNull(x => ...)";
    const string Least = "write xs.MinByOrNull(x => ...)";
    const string Copied = "leave it out: Where and Select give a List, and [.. xs] copies one";
    const string Sorted = "write xs = xs.OrderBy(x => ...)";
    const string Joined = "write xs = [.. xs, .. others]";
    const string Pairs = "write d.Pairs(), which gives (key, value)";
    const string Read = "write s.ToIntOrNull(), s.ToFloatOrNull() and so on";
    const string Low = "write s.ToLowerAscii()";
    const string High = "write s.ToUpperAscii()";
    const string Spaces = "write Lists.Repeat(\" \", Math.Max(0, n - s.Chars().Count)).Join(\"\") for the spaces";

    // With ( ) behind it, what is said when a call gives no value for a parameter that has to have one.
    public static readonly Dictionary<string, string> Ways = [
        // A List, with what System.Linq adds to it
        ("First", Only), ("Single", Only), ("FirstOrDefault", First), ("SingleOrDefault", First), ("Find", First),
        ("Last", Last), ("LastOrDefault", Last), ("ElementAt", "write xs[i]"),
        ("IndexOf", "write IndexOrNull"), ("FindIndex", "write IndexOrNull"), ("LastIndexOf", "write LastIndexOrNull"),
        ("FindAll", "write xs.Where(x => ...)"), ("ConvertAll", "write xs.Select(x => ...)"),
        ("Exists", "write xs.Any(x => ...)"), ("TrueForAll", "write xs.All(x => ...)"),
        ("Max", Greatest), ("MaxBy", Greatest), ("Min", Least), ("MinBy", Least),
        ("Average", "write xs.Sum(x => ...) / xs.Count"), ("Aggregate", "write foreach and a variable"),
        ("Count()", "xs.Count without ( ) is how many there are"), ("Any()", "write xs.Count > 0"), ("Sum()", "write xs.Sum(x => x)"),
        ("ToList", Copied), ("ToArray", Copied), ("Sort", Sorted), ("Order", Sorted), ("ThenBy", "OrderBy keeps the order of equal ones, so order by the second key first"),
        ("AddRange", Joined), ("Concat", Joined), ("RemoveAll", "write xs = xs.Where(x => ...) with what stays"),
        ("GetRange", "write xs.Skip(from).Take(count)"), ("Reverse", "write for (var i = xs.Count - 1; i >= 0; i--)"),
        ("ForEach", "write foreach (var x in xs)"), ("SelectMany", "write foreach and Add"), ("Zip", "write for, with xs[i] and ys[i]"),
        ("Distinct", AsSet), ("ToHashSet", AsSet), ("GroupBy", AsMap), ("ToDictionary", AsMap), ("Enumerable", "write for, or Lists.Repeat(x, count)"),
        // A Dictionary and a Queue
        ("Add", "write d[key] = value; a Queue has Enqueue"), ("TryAdd", "write if (!d.ContainsKey(key)) d[key] = value"),
        ("TryGetValue", "write if (d.GetOrNull(key) is { } value)"), ("GetValueOrDefault", "write d.GetOrNull(key) ?? 0"),
        ("Keys", Pairs), ("Values", Pairs), ("TryDequeue", "ask q.Count > 0"), ("TryPeek", "ask q.Count > 0"),
        // A string, and what is read from one
        ("Length", "a List has Count, and s.Chars().Count counts the characters of a string"), ("Count", "s.Chars().Count counts the characters of a string"),
        ("Substring", "write s.Slice(from, count), which counts bytes"), ("Split", "write s.SplitBy(mark)"), ("ToCharArray", "write s.Chars()"),
        ("ToLower", Low), ("ToLowerInvariant", Low), ("ToUpper", High), ("ToUpperInvariant", High), ("TrimStart", "write s.Trim()"), ("TrimEnd", "write s.Trim()"),
        ("PadLeft", Spaces), ("PadRight", Spaces), ("Parse", Read), ("TryParse", Read), ("Convert", $"write (int)x for a number; for a string, {Read}"),
        ("StringBuilder", "write List<string> and Join"),
        // What every value has
        ("ToString", "write $\"{x}\""), ("Equals", "write =="), ("CompareTo", "write <, or OrderBy"), ("GetHashCode", "a key needs none"), ("GetType", "write a union and a switch"),
        // Classes with static methods
        ("Write", "write WriteLine with the whole line"), ("MathF", "write Math"), ("Atan", "write Math.Atan2(x, 1)"),
        ("Asin", "write Math.Atan2(x, Math.Sqrt(1 - x * x))"), ("Acos", "write Math.Atan2(Math.Sqrt(1 - x * x), x)"),
        ("Log2", "write Math.Log(x) / Math.Log(2)"), ("Log10", "write Math.Log(x) / Math.Log(10)"), ("Truncate", "write (int)x"),
        ("Shared", "keep a new Random { Seed = 1 } in a field"),
        // Types
        ("Array", AsList), ("IEnumerable", AsList), ("IList", AsList), ("ICollection", AsList), ("IReadOnlyList", AsList), ("Span", AsList), ("LinkedList", AsList),
        ("Stack", "write List<T>, with Add and RemoveAt(xs.Count - 1)"), ("PriorityQueue", "write List<T> and MinByOrNull"),
        ("IDictionary", AsMap), ("SortedDictionary", AsMap), ("ISet", AsSet), ("SortedSet", AsSet),
        ("KeyValuePair", "write a record struct"), ("Tuple", "write a record struct"), ("Nullable", "write T?"),
        ("Action", AsData), ("EventHandler", AsData), ("Predicate", "write Func<T, bool>"), ("Task", "keep how far it got in a field"),
    ];

    public static string Instead(string name) => Ways.GetOrNull(name) is { } way ? $"; {way}" : "";
}
