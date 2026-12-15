// Declarations of the tcs compiler (not compiled; passed with tcs's --ref).
// The implementation is lub's src/tcs_extension.c, which the lider player links and registers (native/main.c, native and web).
// The request format is in lub's src/tcs/Cli/Sessions.cs.
// lider uses it as in src/Core/TcsSession.cs.
public static class Tcs
{
    /// <summary>Appends an argument to pass to the next Call.
    /// </summary>
    public static void Arg(string text) { }

    /// <summary>Processes one request made of the queued arguments, puts the response line in reply, and clears the arguments.
    /// Returns true if it was processed.
    /// </summary>
    public static bool Call(out string? reply)
    {
        reply = null;
        return false;
    }
}
