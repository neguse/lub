// The .NET half of lider/src/Jamo.ref.cs. The C of jamo is linked only into lub, so on .NET there is never a dictionary to open,
// and every function gives what the declarations say of a Jamo without one.
static partial class Jamo
{
    public static partial void Preload(string dict) { }
    public static partial bool Open(string dict) => false;
    public static partial void LoadUserData(string path) { }
    public static partial void SaveUserData(string path) { }
    public static partial bool Converting() => false;
    public static partial void Input(string text) { }
    public static partial void Backspace() { }
    public static partial void DeleteForward() { }
    public static partial void MoveCursor(int characters) { }
    public static partial void Transform(int kind) { }
    public static partial string Preedit() => "";
    public static partial (int From, int Length) FocusedRange() => (0, 0);
    public static partial bool Convert(int candidates) => false;
    public static partial int ClauseCount() => 0;
    public static partial int CandidateCount(int clause) => 0;
    public static partial string Candidate(int clause, int index) => "";
    public static partial int Selected(int clause) => -1;
    public static partial void Select(int clause, int index) { }
    public static partial int Focus() => -1;
    public static partial void SetFocus(int clause) { }
    public static partial void Resize(int characters, int candidates) { }
    public static partial void Revert() { }
    public static partial string Commit() => "";
    public static partial void Reset() { }
}
