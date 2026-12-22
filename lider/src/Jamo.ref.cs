/// The kana-kanji conversion of the third_party/jamo library. The C is in src/jamo_extension.c, which lub links in with lider.
/// There is one session per process. Without an opened dictionary every function does nothing and gives false, 0, -1 or "".
/// Paths are paths of the game: relative to its project, or under a mount such as liderdata/.
/// Clauses and candidates count from 0, and places in the preedit count characters.
static partial class Jamo
{
    /// Starts to load the dictionary (mozc.dict) in the background, which takes a few seconds.
    public static partial void Preload(string dict);

    /// Loads the dictionary, or waits until Preload has it, and begins the session.
    /// False if there is no dictionary at that path.
    public static partial bool Open(string dict);

    /// What was learned from earlier choices.
    public static partial void LoadUserData(string path);
    public static partial void SaveUserData(string path);

    /// True while a candidate is chosen, false while kana are typed.
    public static partial bool Converting();

    /// Adds typed characters to the preedit. Romaji becomes kana.
    public static partial void Input(string text);

    /// Removes the character before the cursor of the preedit.
    public static partial void Backspace();

    /// Removes the character behind the cursor of the preedit.
    public static partial void DeleteForward();

    public static partial void MoveCursor(int characters);

    /// Rewrites the preedit, or the clause in focus while converting.
    /// kind is 0 for hiragana, 1 for katakana, 2 for half-width Latin letters, 3 for full-width ones.
    public static partial void Transform(int kind);

    /// The text that is not committed yet.
    public static partial string Preedit();

    /// Where the clause in focus is in the preedit, or the cursor while kana are typed.
    public static partial (int From, int Length) FocusedRange();

    /// Converts the preedit, with at most this many candidates for each clause.
    public static partial bool Convert(int candidates);

    public static partial int ClauseCount();
    public static partial int CandidateCount(int clause);
    public static partial string Candidate(int clause, int index);

    /// The number of the chosen candidate.
    public static partial int Selected(int clause);
    public static partial void Select(int clause, int index);

    /// The number of the clause in focus.
    public static partial int Focus();
    public static partial void SetFocus(int clause);

    /// Makes the clause in focus longer or shorter and converts again.
    public static partial void Resize(int characters, int candidates);

    /// Goes back from converting to typing kana.
    public static partial void Revert();

    /// Ends the input and returns its text.
    public static partial string Commit();

    /// Drops the preedit.
    public static partial void Reset();
}
