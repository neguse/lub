//---- 23.1, 23.5.1, 23.5.4: an attribute in a game
class Player { [Obsolete] public void Hit() { } } //! attribute
//---- 23.3, 23.5.4: an attribute with arguments
class Player { [Obsolete("no", error: true)] public void Hit() { } } //! attribute
//---- 23.3: an attribute with a type parameter
[Tag<int>] //! attribute
class Player { }
//---- 23.3: an attribute of a parameter, with a named value
class Player { void Hit([Range(Low = 1)] int amount) { } } //! attribute
//---- 23.3: attributes of the whole program
[assembly: Version(1)] //! attribute
class Player { }
//---- 23.3: attributes of the module
[module: Unsafe] //! attribute
class Player { }
//---- 23.3: attributes that say what they belong to
[type: Slow] //! attribute
class Player
{
    [method: Slow] void Step() { } //! attribute
    void Hurt([param: Slow] int amount) { } //! attribute
    static void Heal<[typevar: Slow] T>(T thing) { } //! attributes
}
//---- 23.5.1, 23.5.7.8: attributes that the C# compiler reads
class Player
{
    int hp = 3;
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(hp))] void Fill() { } //! attribute
    [System.Runtime.CompilerServices.ModuleInitializer] public static void Start() { } //! attribute
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)] void Hurt() { } //! attribute
}
//---- 23.2.1: an attribute of the own program
class SavedAttribute : System.Attribute { } //! one word
//---- 23.2.2, 23.5.2: where an attribute can stand
[System.AttributeUsage(System.AttributeTargets.Class)] //! there are no attributes
class SavedAttribute : System.Attribute { } //! one word
//---- 23.2.3, 23.2.4: the values that an attribute takes
class SavedAttribute(string name) : System.Attribute { public int Version = 1; } //! there are no constructors //! one word
[Saved("bat", Version = 2)] class Bat { } //! there are no attributes
//---- 23.3: [Initial] in a game
static class Rules { [Initial] static int Twice(int number) => number * 2; } //! there are no attributes
//---- 23.4.1, 23.4.3: the attributes of a type while the program runs
class Bat { }
static class Bats { static void Show() { var all = typeof(Bat).GetCustomAttributes(false); } } //! there is no typeof
//---- 23.4.2: an attribute as an object
class Saved : System.Attribute { public int Version = 1; } //! one word
[Saved(Version = 2)] class Bat { } //! there are no attributes
//---- 23.5.3.1, 23.5.3.2: a method that is called only while looking for bugs
class Bat { [System.Diagnostics.Conditional("DEBUG")] static void Log(string text) { } } //! there are no attributes
//---- 23.5.3.3: a method in a method that is called only while looking for bugs
class Bat
{
    static void Step()
    {
        [System.Diagnostics.Conditional("DEBUG")] static void Log() { } //! expected
        Log();
    }
}
//---- 23.5.3.4: an attribute that is there only while looking for bugs
[System.Diagnostics.Conditional("DEBUG")] class LoggedAttribute : System.Attribute { } //! there are no attributes //! one word
//---- 23.5.5: what makes the task of a method that waits
[System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(JobBuilder))] class Job { } //! there are no attributes
class JobBuilder { }
//---- 23.5.6.1, 23.5.6.2, 23.5.6.3, 23.5.6.4: where a call stands
class Log
{
    static void Line(
        string text,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0, //! there are no attributes
        [System.Runtime.CompilerServices.CallerFilePath] string file = "", //! there are no attributes
        [System.Runtime.CompilerServices.CallerMemberName] string method = "") { } //! there are no attributes
}
//---- 23.5.6.5: how an argument is written
class Log
{
    static void Check(
        bool isRight,
        [System.Runtime.CompilerServices.CallerArgumentExpression("isRight")] string text = "") { } //! there are no attributes
}
//---- 23.5.7.1, 23.5.7.2, 23.5.7.3: a parameter that may be null, and one that may not
class Bat
{
    static void Name([System.Diagnostics.CodeAnalysis.AllowNull] string name) { } //! there are no attributes
    static void Call([System.Diagnostics.CodeAnalysis.DisallowNull] string? name) { } //! there are no attributes
}
//---- 23.5.7.4: a method that never comes back
class Bat
{
    [System.Diagnostics.CodeAnalysis.DoesNotReturn] //! there are no attributes
    static void Stop() { throw new Exception("a bat"); }
}
//---- 23.5.7.5: a method that comes back only when something is true
class Bat { static void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool isRight) { } } //! there are no attributes
//---- 23.5.7.6, 23.5.7.10, 23.5.7.11: what is known of a result
class Bat
{
    [return: System.Diagnostics.CodeAnalysis.MaybeNull] //! there are no attributes
    static string First() => "bat";
    [return: System.Diagnostics.CodeAnalysis.NotNull] //! there are no attributes
    static string? Second() => "bat";
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull("name")] //! there are no attributes
    static string? Third(string? name) => name;
}
//---- 23.5.7.7, 23.5.7.12: what is known of a parameter when a method gives true
class Bat
{
    static bool IsNamed([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? name) => name != null; //! there are no attributes
    static bool IsFree([System.Diagnostics.CodeAnalysis.MaybeNullWhen(true)] string name) => name == "bat"; //! there are no attributes
}
//---- 23.5.7.9: what a field is when a method gives true
class Bat
{
    string? name = null;
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, "name")] //! there are no attributes
    bool IsNamed() => name != null;
}
//---- 23.5.8: a place of a value that goes out of its method
record struct Cell(int X, int Y)
{
    [System.Diagnostics.CodeAnalysis.UnscopedRef] int Sum() => X + Y; //! there are no attributes
}
//---- 23.5.9: what ends a walk that waits
class Dice
{
    static void Roll([System.Runtime.CompilerServices.EnumeratorCancellation] int end) { } //! there are no attributes
}
//---- 23.5.10.1.1: a type that takes the pieces of a string
[System.Runtime.CompilerServices.InterpolatedStringHandler] //! there are no attributes
class Pieces { public void AppendLiteral(string text) { } }
//---- 23.5.10.1.2: a type that does not want the pieces of a string
class Pieces { public Pieces(int size, int holes, out bool isWanted) { isWanted = false; } } //! there are no constructors
//---- 23.5.10.1.3: what a type for the pieces of a string is told
class Pieces { }
class Log
{
    void Line([System.Runtime.CompilerServices.InterpolatedStringHandlerArgument("")] Pieces text) { } //! there are no attributes
}
//---- 23.5.11.1: a constructor that sets every required field
class Bat
{
    public required int Hp;
    [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public Bat() { Hp = 3; } //! there are no attributes //! there are no constructors
}
//---- 23.5.11.2: a required field in the way of the compiler
class Bat { [System.Runtime.CompilerServices.RequiredMember] public int Hp = 3; } //! there are no attributes
//---- 23.6: the name of an indexer for other languages
class Bag { [System.Runtime.CompilerServices.IndexerName("Size")] public int this[int at] => at; } //! there are no attributes //! there are no indexers
