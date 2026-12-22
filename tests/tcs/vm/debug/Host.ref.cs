namespace Host;

// What the C of debug.c does while the program calls it.
static partial class Debugger
{
    // So many microseconds go by.
    public static partial void Tick(int microseconds);
    // Somebody asks for a pause.
    public static partial void Pause();
    // Somebody wants the call to end.
    public static partial void Interrupt();
    // Calls `one` back.
    public static partial int Call(Func<int, int> one, int value);
    // Calls `one` with 1, 2, 3 up to `count`, whatever comes of it, and gives the sum.
    public static partial int Sum(Func<int, int> one, int count);
    // Writes down who is under way.
    public static partial void Stack();
}
