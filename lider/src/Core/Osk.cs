// On-screen keyboard: pressing a key in the layout produces the same key events as a connected keyboard.
// Shift, Ctrl and Alt apply to the next keystroke when pressed (pressing again releases them).
// The layout is US, and every row is Units wide.
using Lub;

namespace LiderCore;

class OskKey
{
    // SDL scancode (0 for modifier keys)
    public int Key = 0;
    // For a modifier key, its bit (Keys.ModShift etc.)
    public int Mod = 0;
    // Label of a non-character key (empty for character keys, which show the US layout character)
    public string Name = "";
    // Width (1 = one character key)
    public float W = 1;
}

class Osk : IContent
{
    public const int Units = 15;
    public List<List<OskKey>> Rows = [];
    public bool Shown = false;
    // Modifier keys applied to the next keystroke (sum of Keys.Mod* bits)
    public int Mods = 0;
    // Pointed key (row and index within the row; -1 if none). Held per pointer (left hand 0, right hand or mouse 1)
    public List<int> HoverRow = [-1, -1];
    public List<int> HoverAt = [-1, -1];
    // The drawn picture (drawn by OskView)
    public TextureRef? Picture = null;

    public static Osk Make()
    {
        List<OskKey> top = [ Named(Keys.Escape, "Esc", 1.5f), Named(Keys.F1, "F1"), Named(Keys.F5, "F5"), Named(Keys.F6, "F6"), Named(Keys.F7, "F7"),
            Named(Keys.Home, "Home"), Named(Keys.End, "End"), Named(Keys.PageUp, "PgUp"), Named(Keys.PageDown, "PgDn"), Named(Keys.Delete, "Del", 1.5f),
            Named(Keys.Left, "←"), Named(Keys.Down, "↓"), Named(Keys.Up, "↑"), Named(Keys.Right, "→") ];
        var osk = new Osk { };
        osk.Rows.Add(top);
        // ` 1234567890 - =
        List<OskKey> digits = [Char(53)];
        for (var i = 0; i < 10; i++)
            digits.Add(Char(Keys.Digit1 + i));
        digits.Add(Char(Keys.Minus));
        digits.Add(Char(46));
        digits.Add(Named(Keys.Backspace, "BS", 2));
        osk.Rows.Add(digits);
        List<OskKey> upper = [Named(Keys.Tab, "Tab", 1.5f)];
        Letters(upper, ['q', 'w', 'e', 'r', 't', 'y', 'u', 'i', 'o', 'p']);
        upper.Add(Char(47));
        upper.Add(Char(48));
        upper.Add(new OskKey { Key = 49, W = 1.5f });
        osk.Rows.Add(upper);
        List<OskKey> home = [Modifier(Keys.ModCtrl, "Ctrl", 1.75f)];
        Letters(home, ['a', 's', 'd', 'f', 'g', 'h', 'j', 'k', 'l']);
        home.Add(Char(51));
        home.Add(Char(52));
        home.Add(Named(Keys.Return, "Enter", 2.25f));
        osk.Rows.Add(home);
        List<OskKey> lower = [Modifier(Keys.ModShift, "Shift", 2.25f)];
        Letters(lower, ['z', 'x', 'c', 'v', 'b', 'n', 'm']);
        lower.Add(Char(54));
        lower.Add(Char(55));
        lower.Add(Char(56));
        lower.Add(Modifier(Keys.ModShift, "Shift", 2.75f));
        osk.Rows.Add(lower);
        osk.Rows.Add([ Modifier(Keys.ModCtrl, "Ctrl", 1.5f), Modifier(Keys.ModAlt, "Alt", 1.5f), Named(Keys.Space, "", 9),
            Modifier(Keys.ModAlt, "Alt", 1.5f), Modifier(Keys.ModCtrl, "Ctrl", 1.5f) ]);
        return osk;
    }

    static OskKey Char(int key)
    {
        return new OskKey { Key = key };
    }

    static OskKey Named(int key, string name, float w = 1)
    {
        return new OskKey { Key = key, Name = name, W = w };
    }

    static OskKey Modifier(int mod, string name, float w)
    {
        return new OskKey { Mod = mod, Name = name, W = w };
    }

    static void Letters(List<OskKey> row, List<int> letters)
    {
        foreach (var c in letters)
            row.Add(Char(Keys.A + c - 'a'));
    }

    // Label shown on the key (for character keys, the character typed with the current Shift)
    public string Label(OskKey key)
    {
        if (key.Name != "" || key.Mod != 0 || key.Key == Keys.Space)
            return key.Name;
        var c = Keys.UsChar(key.Key, (Mods & Keys.ModShift) != 0);
        // TODO(tcs): $"{x}" writes a value
        // TODO(tcs): there is no char: a character is a string (s.Chars()), its number an int (s.CodeAt(at))
        return c != 0 ? ((char)c).ToString() : "";
    }

    // Pointer pointer (left hand 0, right hand or mouse 1) pointed at a position within the picture (top left 0,0, bottom right 1,1). Highlights that key (nothing if there is no key there)
    public void Point(int pointer, float u, float v)
    {
        HoverRow[pointer] = -1;
        HoverAt[pointer] = -1;
        if (u < 0 || u >= 1 || v < 0 || v >= 1)
            return;
        var r = (int)(v * Rows.Count);
        var x = u * Units;
        var left = 0.0f;
        for (var i = 0; i < Rows[r].Count; i++)
        {
            if (x >= left && x < left + Rows[r][i].W)
            {
                HoverRow[pointer] = r;
                HoverAt[pointer] = i;
                return;
            }
            left += Rows[r][i].W;
        }
    }

    // The key pointer is pointing at (null if none)
    public OskKey? Hovered(int pointer)
    {
        return HoverRow[pointer] >= 0 ? Rows[HoverRow[pointer]][HoverAt[pointer]] : null;
    }

    // Whether any pointer is pointing at the i-th key of row r
    public bool Lit(int r, int i)
    {
        return (HoverRow[0] == r && HoverAt[0] == i) || (HoverRow[1] == r && HoverAt[1] == i);
    }

    // Presses a key. A modifier key is only applied to (or released from) the next keystroke; other keys return the sequence of press and release events and release the modifiers
    // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
    public List<InputEvent> Press(OskKey key)
    {
        // TODO(tcs): an InputEvent is one of several record structs: switch (e) { case KeyDownEvent down: … }
        List<InputEvent> events = [];
        if (key.Mod != 0)
        {
            Mods ^= key.Mod;
            return events;
        }
        // Keys pressed with Ctrl or Alt do not produce characters
        var plain = Keys.UsChar(key.Key, false);
        var typed = (Mods & (Keys.ModCtrl | Keys.ModAlt)) == 0 ? Keys.UsChar(key.Key, (Mods & Keys.ModShift) != 0) : 0;
        events.Add(new KeyDownEvent(key.Key, Mods, typed, plain));
        events.Add(new KeyUpEvent(key.Key, 0, 0, 0));
        Mods = 0;
        return events;
    }

    // Lider draws the picture in front of the other windows (it is not kept as a picture placed on the display)
    public TextureRef? Texture()
    {
        return null;
    }
}
