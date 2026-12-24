// Types Japanese with jamo (src/Jamo.ref.cs).
// Kana mode is toggled with Ctrl+Space (a key on both US and JIS layouts).
// Romaji typed in kana mode goes into jamo, and the composing text goes inline at the text cursor (selected).
//   While inputting: Space converts, Return commits, Escape cancels, Backspace / Delete / left/right move within the composing text
//   While converting: Space and Down for the next candidate, Up for the previous candidate, 1-9 to choose, left/right to move between clauses, Shift+left/right to extend or shrink a clause,
//           Return commits, Escape and Backspace go back to kana. Typing any other character commits and starts the next
//   While inputting and converting: F6 for hiragana, F7 for katakana, F9 for full-width Latin, F10 for half-width Latin
// Pressing Ctrl commits (the composing text is already in the text, so Ctrl+S and the like work as is).
// Learning data is read on open and written on every commit, in jamo-user.dat of lider's data directory (the mount liderdata).
// jamo is the native extension in src/Jamo.ref.cs, which lub links for lub edit (native and web).
using LiderCore;

namespace LiderEditor;

// The composing text as it stands at the cursor. From and Length are the clause that is being converted (bytes)
record struct Preedit(string Text, int From, int Length);

class Ime
{
    const int NBest = 9;
    const int Page = 9;
    public const string UserPath = "liderdata/jamo-user.dat";

    // Kana mode
    public bool Enabled = false;
    // The dictionary, in the mount that lub edit gives
    const string Dict = "dict/mozc.dict";
    bool preloaded = false;
    bool opened = false;

    // Starts to load the dictionary in the background, when there is something to type into
    public void Preload()
    {
        if (preloaded)
            return;
        preloaded = true;
        Jamo.Preload(Dict);
        LogMode();
    }

    bool Open()
    {
        if (!opened)
        {
            opened = Jamo.Open(Dict);
            if (opened)
                Jamo.LoadUserData(UserPath);
        }
        return opened;
    }

    // The text that is being composed (null if there is none)
    public Preedit? Preedit()
    {
        var text = Jamo.Preedit();
        if (text == "")
            return null;
        var (from, length) = Jamo.FocusedRange();
        var start = from < 0 ? text.ByteCount() : ByteOf(text, from);
        return new Preedit(text, start, Math.Max(0, ByteOf(text, from + length) - start));
    }

    public bool Composing() => Jamo.Preedit() != "";

    // Byte position before character n (the end if beyond the character count)
    static int ByteOf(string text, int n)
    {
        var at = 0;
        for (var i = 0; i < n && at < text.ByteCount(); i++)
            at = text.NextAt(at);
        return at;
    }

    // Ends the composition and returns its text ("" if there was none)
    public string Commit()
    {
        if (!Composing())
            return "";
        var text = Jamo.Commit();
        Jamo.SaveUserData(UserPath);
        return text;
    }

    // Turns the kana mode on or off. Returns the text that this committed
    string Toggle()
    {
        var committed = Commit();
        Enabled = !Enabled && Open();
        LogMode();
        return committed;
    }

    // With --ime-log, when the dictionary begins to load and on every Ctrl+Space, writes the kana mode to standard output
    // as "lider_ime_mode on" or "lider_ime_mode off" (also when it did not change, so the recording tool knows the mode without test typing)
    void LogMode()
    {
        if (Options.ImeLog)
            Console.WriteLine($"lider_ime_mode {(Enabled ? "on" : "off")}");
    }

    // With --ime-log, when conversion starts and when a clause is moved, extended, or shrunk, writes
    // "lider_ime clause-count focused-clause candidate1<TAB>candidate2..." to standard output (so the recording tool can choose the candidate for the text it wants to type)
    static void LogCandidates()
    {
        if (!Options.ImeLog)
            return;
        var f = Jamo.Focus();
        List<string> list = [];
        for (var j = 0; j < Jamo.CandidateCount(f); j++)
            list.Add(Jamo.Candidate(f, j));
        Console.WriteLine($"lider_ime {Jamo.ClauseCount()} {f} {list.Join("\t")}");
    }

    // A key was pressed. null if it is not for the conversion, else the text that it committed ("" if none)
    public string? Key(string key, Mods mods)
    {
        if (key == "space" && mods.Ctrl)
            return Toggle();
        if (!Enabled || !Composing())
            return null;
        switch (key)
        {
            case "f6":
                Jamo.Transform(0);
                return "";
            case "f7":
                Jamo.Transform(1);
                return "";
            case "f9":
                Jamo.Transform(3);
                return "";
            case "f10":
                Jamo.Transform(2);
                return "";
            case "return":
                return Commit();
            default:
                return Jamo.Converting() ? KeyConverting(key, mods.Shift) : KeyTyping(key);
        }
    }

    // A key while kana are typed
    static string? KeyTyping(string key)
    {
        switch (key)
        {
            case "space":
                if (Jamo.Convert(NBest))
                    LogCandidates();
                return "";
            case "escape":
                Jamo.Reset();
                return "";
            case "backspace":
                Jamo.Backspace();
                return "";
            case "delete":
                Jamo.DeleteForward();
                return "";
            case "left":
                Jamo.MoveCursor(-1);
                return "";
            case "right":
                Jamo.MoveCursor(1);
                return "";
            case "up" or "down":
                return "";
            default:
                return null;
        }
    }

    // A key while candidates are chosen
    static string? KeyConverting(string key, bool shift)
    {
        switch (key)
        {
            case "space" or "down":
                MoveCandidate(1);
                return "";
            case "up":
                MoveCandidate(-1);
                return "";
            case "escape" or "backspace":
                Jamo.Revert();
                return "";
            case "left":
                MoveClause(-1, shift);
                return "";
            case "right":
                MoveClause(1, shift);
                return "";
            default:
                return key.ByteCount() == 1 && key.ToIntOrNull() is { } number && number > 0 ? Choose(number) : null;
        }
    }

    static void MoveCandidate(int by)
    {
        var f = Jamo.Focus();
        var n = Jamo.CandidateCount(f);
        if (n > 0)
            Jamo.Select(f, ((Math.Max(0, Jamo.Selected(f)) + by) % n + n) % n);
    }

    // Goes to another clause, or resizes the one in focus
    static void MoveClause(int by, bool resize)
    {
        if (resize)
            Jamo.Resize(by, NBest);
        else
            Jamo.SetFocus(Math.Clamp(Jamo.Focus() + by, 0, Jamo.ClauseCount() - 1));
        LogCandidates();
    }

    // Chooses the candidate with this number on the page that is shown
    static string Choose(int number)
    {
        var f = Jamo.Focus();
        var index = Math.Max(0, Jamo.Selected(f)) / Page * Page + number - 1;
        if (index < Jamo.CandidateCount(f))
            Jamo.Select(f, index);
        return "";
    }

    // Characters that start conversion (letters, digits, and symbols in the romaji table)
    static bool Starts(string text)
    {
        if (text.ByteCount() != 1)
            return false;
        var b = Str.Byte(text, 0);
        if ((b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z') || (b >= '0' && b <= '9'))
            return true;
        return ",.-?!/[]~".Contains(text);
    }

    // Whether candidates are chosen. Text that is typed now begins something new
    public bool Converting() => Jamo.Converting();

    // Text was typed. true if the conversion takes it. canStart tells whether a composition may begin where the text goes
    public bool Text(string text, bool canStart)
    {
        if (!Enabled || (!Composing() && !(canStart && Starts(text))))
            return false;
        Jamo.Input(text);
        return true;
    }

    // Changes with everything that is drawn of the conversion
    public string Signature()
    {
        if (!Composing())
            return Enabled ? "on" : "off";
        var f = Jamo.Focus();
        return $"{Jamo.Preedit()}|{Jamo.Converting()}|{f}|{Jamo.Selected(f)}";
    }

    // Draws the candidates of the clause that is being converted below its place (above if they do not fit into w x h px)
    public void DrawCandidates(DrawList list, Area place, float w, float h)
    {
        if (!Converting())
            return;
        var f = Jamo.Focus();
        var n = Jamo.CandidateCount(f);
        if (n < 2)
            return;
        var sel = Math.Max(0, Jamo.Selected(f));
        var before = sel / Page * Page;
        var lh = list.Metrics.LineH;
        List<string> texts = [];
        List<int> indices = [];
        var width = 0.0f;
        for (var j = before; j < Math.Min(n, before + Page); j++)
        {
            var t = $"{j - before + 1} {Jamo.Candidate(f, j)}";
            texts.Add(t);
            indices.Add(j);
            width = Math.Max(width, list.Metrics.Width(t));
        }
        width += Style.PaddingX * 2;
        var boxH = texts.Count * lh;
        var x = Math.Max(Math.Min(place.X, Math.Max(0, w - width)), 0);
        var y = place.Y + place.H;
        if (y + boxH > h)
            y = place.Y - boxH;
        list.Rect(x, y, width, boxH, Style.Background3);
        for (var i = 0; i < texts.Count; i++)
        {
            var iy = y + i * lh;
            var selected = indices[i] == sel;
            if (selected)
                list.Rect(x, iy, width, lh, Style.Selection);
            _ = list.Text(texts[i], x + Style.PaddingX, iy, selected ? Style.Accent : Style.Text);
        }
    }
}
