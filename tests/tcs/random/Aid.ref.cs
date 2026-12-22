namespace Help;

using TinySystem;

// What every random program uses.

interface IGame
{
    void Init();
    void Frame(float dt);
}

static class Aid
{
    static int lines = 0;
    static int sum = 0;
    // How often a frame began. What a program asks of it comes out in another way each time.
    public static int Round = 0;

    // Each frame begins with this.
    public static void Begin(string what)
    {
        Console.WriteLine(what);
        Round = what == "Init" ? 0 : Round + 1;
        lines = 0;
        sum = 0;
    }

    // Prints the line. Of a frame that says too much, the rest goes into one number, which End prints.
    public static void Say(string line)
    {
        lines++;
        if (lines <= 60) Console.WriteLine(line);
        else foreach (var unit in line.Utf8()) sum = sum * 31 + unit;
    }

    public static void End()
    {
        if (lines > 60) Console.WriteLine($"{lines} lines {sum}");
    }

    // Gives an expression that takes its type from where it stands the type T.
    [Initial]
    public static T Is<T>(T value) => value;

    // Says that it was asked, so that the order shows.
    public static T At<T>(int mark, T value)
    {
        Say($"#{mark}");
        return value;
    }

    // A place in a list of so many items. In an empty one there is none.
    public static int Place(int at, int count) => count == 0 ? 0 : (at & int.MaxValue) % count;

    // A value of a T where the program has none. The program stops there.
    public static T Never<T>() => throw new Exception("there is no such value here");

    // So that no text and no list grows without end.
    public static string Short(string text) => text.ByteCount() <= 40 ? text : text.Chars().Take(9).Join("");
    public static List<T> Few<T>(List<T> list) => list.Count <= 9 ? list : list.Take(9);
}
