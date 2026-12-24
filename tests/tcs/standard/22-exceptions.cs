//---- 22.1, 22.2, 22.3: a bug that stops
static class Rules
{
    static int Share(int gold, int players)
    {
        if (players < 0) throw new Exception($"there are {players} players");
        return gold / players;
    }
}
//---- 22.1, 22.4: a bug that somebody catches
static class Save
{
    static void Load()
    {
        try { Load(); } //! there is no try
        catch (Exception wrong) { }
    }
}
//---- 22.2: a constant that is divided by 0
static class Rules { static int Share() => 3 / 0; } //! a division by zero
//---- 22.3: an exception that is kept, and one that is handed over
static class Save
{
    static void Keep() { var bug = new System.Exception("no save"); } //! one word
    static void Take(System.Exception bug) { } //! one word
}
//---- 22.3: an exception without a text, and one around another
static class Save
{
    static void Stop() { throw new Exception(); } //! expected a value
    static void Wrap() { throw new Exception("no save", null); } //! expected )
}
//---- 22.4: what is done after a bug as well
static class Save { static void Load() { try { Load(); } finally { Load(); } } } //! there is no try
//---- 22.5: an exception of another kind
static class Save { static void Stop() { throw new System.InvalidOperationException("no save"); } } //! throw new Exception
//---- 22.5: a kind of exception of its own
class SaveException : System.Exception { } //! one word
