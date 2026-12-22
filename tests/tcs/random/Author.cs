namespace RandomTests;

// How strongly an expression holds together, in the order of the grammar.
enum Level { Conditional, Coalesce, OrElse, AndAlso, Or, Xor, And, Equality, Relational, Shift, Additive, Multiplicative, Choice, Unary, Primary }

// An expression. Natural is the type that it has by itself, null when only the place where it stands gives it one.
readonly record struct Ex(string Text, Level Level, Type? Natural);

sealed record Variable(string Name, Type Type, bool IsSettable = false);

// A loop or a switch statement around the place that is written.
sealed class Around(string? name, bool isSwitch)
{
    public string? Name => name;
    public bool IsSwitch => isSwitch;
    // Whether a `break` leads out of it.
    public bool IsLeft;
}

// A way to a value that stands somewhere: `game.At.X`.
// Behind Guard, an `if` in front of the statement, it is there for certain.
readonly record struct Found(string Text, Type Type, bool IsSettable, double Weight = 1, string Guard = "");

// The place in the program that is written at the moment.
sealed class Body
{
    public required Declared? In;
    // The type of `this`, null where there is none.
    public required Type? This;
    public required Type? Result;
    public Method? Method;
    // The T's that have a meaning here.
    public IReadOnlyList<Type> Open = [];
    public List<Variable> Variables = [];
    public List<Around> Around = [];
    // How often this place runs in one call at most, how many statements the call has run so far, and how many it may.
    public double Times = 1;
    public double Cost = 1;
    public double Most = 300;
    // How often the method calls itself.
    public int Calls;
    public int Names;
    // What a loop around reads only at its top. The next round sees what was set anywhere in this one.
    public Variable? Carried;
    // What the statement sets, or a call in it: its value is likely to be made of what is there already.
    public string? Near;
    public List<string> Lines = [];
    public int Indent = 1;

    public bool IsOnce => Times <= 1 && Method == null;
    public string NewName(string begin) => $"{begin}{++Names}";
    public void Say(string line) => Lines.Add(new string(' ', Indent * 4) + line);
}

// Writes one program. All of it follows from the seed.
//
// The program is written by its types: the author knows what each name means, and asks for an expression by the type that it has to have. So
// tcs and C# take what comes out, and one of them that does not is as much of a find as two results that differ.
sealed partial class Author
{
    readonly Chance chance;
    readonly string space;
    readonly Types types = new();
    readonly List<Declared> declared = [];
    readonly List<Method> methods = [];
    // How much this program likes a form. Some it does without: what is rare beside everything else has room then.
    readonly Dictionary<string, double> moods = [];
    // How often each form was written, over all programs.
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Used = new();

    // Whether it has bugs. A bug ends the frame, and what stands behind it says nothing, so most programs have none.
    readonly bool isDaring;

    Author(long seed)
    {
        chance = new Chance(seed);
        isDaring = chance.Is(0.35);
        space = NameOf(seed);
    }

    public static string NameOf(long seed) => $"R{seed}";

    public static string Write(long seed) => new Author(seed).WriteAll();

    bool Dares(double often) => isDaring && chance.Is(often);

    double Mood(string form)
    {
        if (!moods.TryGetValue(form, out var mood)) moods[form] = mood = chance.Below(8) switch { 0 => 0, 1 => 0.2, 2 or 3 => 3, _ => 1 };
        return mood;
    }

    readonly record struct Form<T>(string Name, double Weight, Func<T?> Make) where T : struct;

    // One of the forms that is possible here, or null.
    T? One<T>(IReadOnlyList<Form<T>> forms) where T : struct
    {
        double[] weights = [.. forms.Select(form => form.Weight * Mood(form.Name))];
        for (var left = 6; left > 0 && weights.Sum() > 0; left--)
        {
            var number = chance.Weighted(weights);
            if (forms[number].Make() is { } made)
            {
                Used.AddOrUpdate(forms[number].Name, 1, (_, count) => count + 1);
                return made;
            }
            weights[number] = 0;
        }
        return null;
    }

    // Opens a scope for what `inside` declares.
    static void Scope(Body b, Action inside)
    {
        var count = b.Variables.Count;
        inside();
        b.Variables.RemoveRange(count, b.Variables.Count - count);
    }

    static T Scoped<T>(Body b, IEnumerable<Variable> with, Func<T> inside)
    {
        var count = b.Variables.Count;
        b.Variables.AddRange(with);
        var made = inside();
        b.Variables.RemoveRange(count, b.Variables.Count - count);
        return made;
    }

    // What runs so many times for each time that this place does.
    static T Often<T>(Body b, double times, Func<T> inside)
    {
        var outer = b.Times;
        b.Times *= times;
        var made = inside();
        b.Times = outer;
        return made;
    }
}
