// On-screen keyboard: pressing a key in the layout produces the same key events as a connected keyboard.
// Shift, Ctrl and Alt apply to the next keystroke when pressed (pressing again releases them).
// The layout is US, and every row is Units wide.
using Lub;

namespace LiderCore;

class OskKey
{
    // Unknown for a modifier key
    public Key Key = Key.Unknown;
    // For a modifier key, its bit (KeyMods)
    public long Mod = 0;
    // Label of a non-character key (empty for character keys, which show the US layout character)
    public string Name = "";
    // Width (1 = one character key)
    public float W = 1;
}

class Osk
{
    public const int Units = 15;
    public List<List<OskKey>> Rows = [
        [
            new OskKey { Key = Key.Escape, Name = "Esc", W = 1.5f }, new OskKey { Key = Key.F1, Name = "F1" },
            new OskKey { Key = Key.F5, Name = "F5" }, new OskKey { Key = Key.F6, Name = "F6" }, new OskKey { Key = Key.F7, Name = "F7" },
            new OskKey { Key = Key.Home, Name = "Home" }, new OskKey { Key = Key.End, Name = "End" }, new OskKey { Key = Key.PageUp, Name = "PgUp" },
            new OskKey { Key = Key.PageDown, Name = "PgDn" }, new OskKey { Key = Key.Delete, Name = "Del", W = 1.5f },
            new OskKey { Key = Key.Left, Name = "←" }, new OskKey { Key = Key.Down, Name = "↓" }, new OskKey { Key = Key.Up, Name = "↑" },
            new OskKey { Key = Key.Right, Name = "→" },
        ],
        [
            new OskKey { Key = Key.Grave }, new OskKey { Key = Key.Digit1 }, new OskKey { Key = Key.Digit2 }, new OskKey { Key = Key.Digit3 },
            new OskKey { Key = Key.Digit4 }, new OskKey { Key = Key.Digit5 }, new OskKey { Key = Key.Digit6 }, new OskKey { Key = Key.Digit7 },
            new OskKey { Key = Key.Digit8 }, new OskKey { Key = Key.Digit9 }, new OskKey { Key = Key.Digit0 }, new OskKey { Key = Key.Minus },
            new OskKey { Key = Key.Equals }, new OskKey { Key = Key.Backspace, Name = "BS", W = 2 },
        ],
        [
            new OskKey { Key = Key.Tab, Name = "Tab", W = 1.5f }, new OskKey { Key = Key.Q }, new OskKey { Key = Key.W }, new OskKey { Key = Key.E },
            new OskKey { Key = Key.R }, new OskKey { Key = Key.T }, new OskKey { Key = Key.Y }, new OskKey { Key = Key.U },
            new OskKey { Key = Key.I }, new OskKey { Key = Key.O }, new OskKey { Key = Key.P }, new OskKey { Key = Key.LeftBracket },
            new OskKey { Key = Key.RightBracket }, new OskKey { Key = Key.Backslash, W = 1.5f },
        ],
        [
            new OskKey { Mod = KeyMods.Ctrl, Name = "Ctrl", W = 1.75f }, new OskKey { Key = Key.A }, new OskKey { Key = Key.S },
            new OskKey { Key = Key.D }, new OskKey { Key = Key.F }, new OskKey { Key = Key.G }, new OskKey { Key = Key.H },
            new OskKey { Key = Key.J }, new OskKey { Key = Key.K }, new OskKey { Key = Key.L }, new OskKey { Key = Key.Semicolon },
            new OskKey { Key = Key.Apostrophe }, new OskKey { Key = Key.Enter, Name = "Enter", W = 2.25f },
        ],
        [
            new OskKey { Mod = KeyMods.Shift, Name = "Shift", W = 2.25f }, new OskKey { Key = Key.Z }, new OskKey { Key = Key.X },
            new OskKey { Key = Key.C }, new OskKey { Key = Key.V }, new OskKey { Key = Key.B }, new OskKey { Key = Key.N },
            new OskKey { Key = Key.M }, new OskKey { Key = Key.Comma }, new OskKey { Key = Key.Period }, new OskKey { Key = Key.Slash },
            new OskKey { Mod = KeyMods.Shift, Name = "Shift", W = 2.75f },
        ],
        [
            new OskKey { Mod = KeyMods.Ctrl, Name = "Ctrl", W = 1.5f }, new OskKey { Mod = KeyMods.Alt, Name = "Alt", W = 1.5f },
            new OskKey { Key = Key.Space, W = 9 }, new OskKey { Mod = KeyMods.Alt, Name = "Alt", W = 1.5f },
            new OskKey { Mod = KeyMods.Ctrl, Name = "Ctrl", W = 1.5f },
        ],
    ];
    public bool Shown = false;
    // Modifier keys applied to the next keystroke (sum of KeyMods bits)
    public long Mods = 0;
    // Pointed key (row and index within the row; -1 if none). Held per pointer (left hand 0, right hand or mouse 1)
    public List<int> HoverRow = [-1, -1];
    public List<int> HoverAt = [-1, -1];
    // The drawn picture (drawn by OskView)
    public TextureRef? Picture = null;

    // Label shown on the key (for character keys, the character typed with the current Shift)
    public string Label(OskKey key)
    {
        if (key.Name != "" || key.Key == Key.Space)
            return key.Name;
        var code = UsLayout.Code(key.Key, (Mods & KeyMods.Shift) != 0);
        return code != 0 ? Texts.CharOf(code) : "";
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
    public List<InputEvent> Press(OskKey key)
    {
        if (key.Mod != 0)
        {
            Mods ^= key.Mod;
            return [];
        }
        // Keys pressed with Ctrl or Alt do not produce characters
        var plain = UsLayout.Code(key.Key, false);
        var typed = (Mods & (KeyMods.Ctrl | KeyMods.Alt)) == 0 ? UsLayout.Code(key.Key, (Mods & KeyMods.Shift) != 0) : 0;
        var mods = Mods;
        Mods = 0;
        return [new KeyDownEvent(key.Key, mods, typed, plain), new KeyUpEvent(key.Key, 0, 0, 0)];
    }
}
