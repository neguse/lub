namespace Machine;

static partial class Clock
{
    /// How many milliseconds have gone by since the program began.
    public static partial double Now();
    /// The memory that is in use between two calls of Main, in KiB.
    public static partial int Memory();
}
