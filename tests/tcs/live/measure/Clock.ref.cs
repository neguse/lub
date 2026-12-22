namespace Machine;

static partial class Clock
{
    /// How many milliseconds of a processor the program has used. What else runs on the machine does not count.
    public static partial double Now();
    /// The memory that is in use between two calls of Main, in KiB.
    public static partial int Memory();
}
