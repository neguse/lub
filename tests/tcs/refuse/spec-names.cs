//---- one item of a List
static class Bats
{
    static void Look(List<int> bats)
    {
        var a = bats.First(); //! no method First; write xs[0]
        var b = bats.FirstOrDefault(bat => bat > 0); //! write xs.FirstOrNull(x => ...)
        var c = bats.Find(bat => bat > 0); //! write xs.FirstOrNull(x => ...)
        var d = bats.Last(); //! write xs[xs.Count - 1]
        var e = bats.FindIndex(bat => bat > 0); //! write IndexOrNull
        var f = bats.IndexOf(3); //! write IndexOrNull
        var g = bats.Max(); //! write xs.MaxByOrNull(x => ...)
        var h = bats.MinBy(bat => bat); //! write xs.MinByOrNull(x => ...)
    }
}
//---- how many there are
static class Bats
{
    static void Look(List<int> bats)
    {
        var a = bats.Count(); //! Count needs a value for test; xs.Count without ( ) is how many there are
        var b = bats.Any(); //! Any needs a value for test; write xs.Count > 0
        var c = bats.Sum(); //! Sum needs a value for number; write xs.Sum(x => x)
        var d = bats.Length; //! no Length; a List has Count
        bats.Length = 0; //! no Length; a List has Count
        var e = bats.Average(); //! write xs.Sum(x => ...) / xs.Count
    }
}
//---- another List
static class Bats
{
    static void Look(List<int> bats)
    {
        var a = bats.Where(bat => bat > 0).ToList(); //! leave it out
        bats.Sort(); //! write xs = xs.OrderBy(x => ...)
        bats.AddRange([1, 2]); //! write xs = [.. xs, .. others]
        bats.RemoveAll(bat => bat > 0); //! write xs = xs.Where(x => ...)
        bats.ForEach(bat => Console.WriteLine($"{bat}")); //! write foreach (var x in xs)
        var b = bats.OrderBy(bat => bat).ThenBy(bat => -bat); //! order by the second key first
        var c = bats.Distinct(); //! write HashSet<T>
        var d = bats.Aggregate((a, b) => a + b); //! write foreach
        var e = Enumerable.Range(0, 3); //! write for
    }
}
//---- a Dictionary
static class Bats
{
    static void Look(Dictionary<string, int> bats)
    {
        bats.Add("a", 1); //! write d[key] = value
        var a = bats.TryGetValue("a", 1); //! write if (d.GetOrNull(key) is { } value)
        foreach (var name in bats.Keys) Console.WriteLine(name); //! write d.Pairs()
    }
}
//---- a Dictionary with its entries in { }
class Bats { Dictionary<string, int> hp = new Dictionary<string, int> { ["a"] = 1 }; } //! a Dictionary [(key, value)]
//---- a string
static class Bats
{
    static void Look(string bat)
    {
        var a = bat.Length; //! s.Chars().Count counts the characters of a string
        var b = bat.Substring(1, 2); //! write s.Slice(from, count)
        var c = bat.Split(","); //! write s.SplitBy(mark)
        var d = bat.ToUpper(); //! write s.ToUpperAscii()
        var e = bat.IndexOf("a"); //! write IndexOrNull
        var f = bat.PadLeft(5); //! write Lists.Repeat
    }
}
//---- the static methods of string
static class Bats
{
    static string Names(List<string> bats) => string.Join(", ", bats); //! no Join in string; write $"...", xs.Join(", ")
    static bool IsEmpty(string bat) => string.IsNullOrEmpty(bat); //! or s == ""
    static string Line(int hp) => string.Format("hp {0}", hp); //! write $"..."
}
//---- text and numbers
static class Bats
{
    static void Look(int hp)
    {
        var a = hp.ToString(); //! write $"{x}"
        var b = int.Parse("3"); //! write s.ToIntOrNull()
        var c = float.TryParse("3", 1); //! write s.ToIntOrNull(), s.ToFloatOrNull()
        Console.Write("hp"); //! write WriteLine
        var d = MathF.Sin(1); //! no MathF here; write Math
        var e = Math.Atan(1); //! write Math.Atan2(x, 1)
        var f = hp.Equals(3); //! write ==
    }
}
//---- types of .NET
class Bats
{
    Stack<int> a = []; //! no type Stack; write List<T>
    StringBuilder b = new StringBuilder { }; //! write List<string> and Join //! write List<string> and Join
    static void Look(IEnumerable<int> bats) { } //! write List<T>
    static void Call(Action done) { } //! no type Action; give back what happened as data
    static void Pick(Predicate<int> test) { } //! write Func<T, bool>
}
//---- the parts of a T? by the names of .NET
static class Bats
{
    static bool Has(int? hp) => hp.HasValue; //! may be null
    static int Hp(int? hp) => hp.Value; //! may be null
}
//---- what a union holds, by the name of .NET
union Outcome(int, string);
static class Outcomes { static bool Has(Outcome outcome) => outcome.Value != null; } //! Value
//---- a Func that is called by the name of .NET
static class Steps { static int Run(Func<int, int> step) => step.Invoke(3); } //! Invoke
//---- Equals for what can not be compared
union Drop(int, string);
static class Drops
{
    static bool A(Drop a, Drop b) => a.Equals(b); //! can not be compared; ask with is or switch
    static bool B(List<int> a, List<int> b) => a.Equals(b); //! can not be compared; compare what is in it
    static bool C<T>(T a, T b) => a.Equals(b); //! T can be a type that can not be compared
}
