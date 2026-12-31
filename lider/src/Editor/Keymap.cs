// Which commands a key runs, by the name of the key with its modifiers ("ctrl+shift+left"): the first of them that applies.
// Commands are held by name, so the commands of lider, which the editor does not know, stand beside those of the editor.
// Key names are looked up by the character without modifiers (KeyDownEvent.Plain), so even on JIS, Ctrl+[ works with the key labeled [.
// The user's changes lie over the defaults. They are read and written as text with one "key command" per line (a line without a command unbinds the key).
using Lub;

namespace LiderEditor;

// The modifier keys that are held
record struct Mods(bool Ctrl, bool Shift, bool Alt)
{
    // The name of key together with them
    public string Stroke(string key) => $"{(Ctrl ? "ctrl+" : "")}{(Shift ? "shift+" : "")}{(Alt ? "alt+" : "")}{key}";
}

class Keymap
{
    static readonly Dictionary<string, string> defaults = [
        // lider search (files, declarations, and commands). When running the editor alone, it becomes the editor's file search
        ("ctrl+p", "search:open core:find-file"),
        ("ctrl+o", "core:open-file"),
        ("ctrl+n", "core:new-doc"),

        ("ctrl+f", "find-replace:find"),
        ("ctrl+r", "find-replace:replace"),
        ("f3", "find-replace:repeat-find"),
        ("shift+f3", "find-replace:previous-find"),
        ("ctrl+i", "find-replace:toggle-sensitivity autocomplete:open"),
        ("ctrl+g", "doc:go-to-line"),
        ("ctrl+s", "doc:save"),
        ("ctrl+shift+s", "doc:save-as"),

        ("ctrl+z", "doc:undo"),
        ("ctrl+y", "doc:redo"),
        ("ctrl+x", "doc:cut"),
        ("ctrl+c", "doc:copy"),
        ("ctrl+v", "doc:paste"),
        ("ctrl+insert", "doc:copy"),
        ("shift+insert", "doc:paste"),
        ("escape", "autocomplete:cancel command:escape doc:select-none dialog:select-no"),
        ("tab", "autocomplete:complete command:complete doc:indent"),
        ("shift+tab", "doc:unindent"),
        ("backspace", "doc:backspace"),
        ("shift+backspace", "doc:backspace"),
        ("ctrl+backspace", "doc:delete-to-previous-word-start"),
        ("ctrl+shift+backspace", "doc:delete-to-previous-word-start"),
        ("delete", "doc:delete"),
        ("shift+delete", "doc:delete"),
        ("ctrl+delete", "doc:delete-to-next-word-end"),
        ("ctrl+shift+delete", "doc:delete-to-next-word-end"),
        ("return", "autocomplete:complete-rest command:submit doc:newline dialog:select"),
        ("keypad enter", "autocomplete:complete-rest command:submit doc:newline dialog:select"),
        ("ctrl+return", "doc:newline-below"),
        ("ctrl+shift+return", "doc:newline-above"),
        ("ctrl+j", "doc:join-lines"),
        ("ctrl+a", "doc:select-all"),
        ("ctrl+d", "find-replace:select-add-next doc:select-word"),
        ("ctrl+f3", "find-replace:select-next"),
        ("ctrl+shift+f3", "find-replace:select-previous"),
        ("ctrl+l", "doc:select-lines"),
        ("ctrl+shift+l", "find-replace:select-add-all doc:select-word"),
        ("ctrl+/", "doc:toggle-line-comments"),
        ("ctrl+shift+/", "doc:toggle-block-comments"),
        ("ctrl+up", "doc:move-lines-up"),
        ("ctrl+down", "doc:move-lines-down"),
        ("ctrl+shift+d", "doc:duplicate-lines"),
        ("ctrl+shift+k", "doc:delete-lines"),

        ("left", "doc:move-to-previous-char dialog:previous-entry"),
        ("right", "doc:move-to-next-char dialog:next-entry"),
        ("up", "autocomplete:previous command:select-previous doc:move-to-previous-line"),
        ("down", "autocomplete:next command:select-next doc:move-to-next-line"),
        ("ctrl+left", "doc:move-to-previous-word-start"),
        ("ctrl+right", "doc:move-to-next-word-end"),
        ("ctrl+[", "doc:move-to-previous-block-start"),
        ("ctrl+]", "doc:move-to-next-block-end"),
        ("home", "doc:move-to-start-of-indentation"),
        ("end", "doc:move-to-end-of-line"),
        ("ctrl+home", "doc:move-to-start-of-doc"),
        ("ctrl+end", "doc:move-to-end-of-doc"),
        ("pageup", "doc:move-to-previous-page"),
        ("pagedown", "doc:move-to-next-page"),

        ("shift+1lclick", "doc:select-to-cursor"),
        ("ctrl+1lclick", "doc:split-cursor"),
        ("1lclick", "doc:set-cursor"),
        ("2lclick", "doc:set-cursor-word"),
        ("3lclick", "doc:set-cursor-line"),
        ("shift+left", "doc:select-to-previous-char"),
        ("shift+right", "doc:select-to-next-char"),
        ("shift+up", "doc:select-to-previous-line"),
        ("shift+down", "doc:select-to-next-line"),
        ("ctrl+shift+left", "doc:select-to-previous-word-start"),
        ("ctrl+shift+right", "doc:select-to-next-word-end"),
        ("ctrl+shift+[", "doc:select-to-previous-block-start"),
        ("ctrl+shift+]", "doc:select-to-next-block-end"),
        ("shift+home", "doc:select-to-start-of-indentation"),
        ("shift+end", "doc:select-to-end-of-line"),
        ("ctrl+shift+home", "doc:select-to-start-of-doc"),
        ("ctrl+shift+end", "doc:select-to-end-of-doc"),
        ("shift+pageup", "doc:select-to-previous-page"),
        ("shift+pagedown", "doc:select-to-next-page"),
        ("ctrl+shift+up", "doc:create-cursor-previous-line"),
        ("ctrl+shift+down", "doc:create-cursor-next-line"),

        // Game time and focus (operations pressed repeatedly, bound to a single unmodified key)
        ("f1", "focus:game"),
        ("f5", "game:pause"),
        ("shift+f5", "game:restart"),
        ("f6", "game:step-back"),
        ("f7", "game:step-forward"),
        // Operations on the content
        ("ctrl+b", "code:go-to-definition"),
        ("ctrl+-", "code:back"),
        ("ctrl+e", "code:next-error"),
        ("ctrl+w", "window:close"),
        ("ctrl+tab", "tab:next"),
        ("ctrl+shift+tab", "tab:previous"),
        // Operations on windows and screens
        ("alt+left", "window:focus-left"),
        ("alt+right", "window:focus-right"),
        ("alt+up", "window:focus-up"),
        ("alt+down", "window:focus-down"),
        ("shift+alt+left", "window:move-back"),
        ("shift+alt+right", "window:move-forward"),
        ("shift+alt+up", "window:move-back"),
        ("shift+alt+down", "window:move-forward"),
        ("alt+1", "window:focus-1"),
        ("alt+2", "window:focus-2"),
        ("alt+3", "window:focus-3"),
        ("alt+4", "window:focus-4"),
        ("alt+5", "window:focus-5"),
        ("alt+6", "window:focus-6"),
        ("alt+7", "window:focus-7"),
        ("alt+8", "window:focus-8"),
        ("alt+9", "window:focus-9"),
        ("alt+pageup", "window:grow"),
        ("alt+pagedown", "window:shrink"),
        ("shift+alt+pageup", "window:widen"),
        ("shift+alt+pagedown", "window:narrow"),
        ("ctrl+alt+left", "tab:move-left"),
        ("ctrl+alt+right", "tab:move-right"),
        ("alt+return", "window:zen"),
        ("alt+l", "arrange:next"),
        ("alt+i", "inspector:toggle"),
        ("alt+d", "game:compare"),
    ];

    // What the user changed ("" unbinds the key)
    Dictionary<string, string> changes = [];

    // Commands bound to stroke ("" if none)
    public string CommandsOf(string stroke) => changes.GetOrNull(stroke) ?? defaults.GetOrNull(stroke) ?? "";

    // Whether stroke has the command name among its commands
    public bool Binds(string stroke, string name) => CommandsOf(stroke).SplitBy(" ").Contains(name);

    // Runs the first command of stroke that applies. false if there is none. run runs the command of a name, and tells whether it applied
    public bool Perform(string stroke, Func<string, bool> run) => CommandsOf(stroke).SplitBy(" ").Any(run);

    // The first key whose commands fit: one with its default, or else one that the user changed
    string? StrokeWhere(Func<string, bool> fits)
    {
        foreach (var (stroke, commands) in defaults.Pairs())
            if (!changes.ContainsKey(stroke) && fits(commands))
                return stroke;
        foreach (var (stroke, commands) in changes.Pairs())
            if (commands != "" && fits(commands))
                return stroke;
        return null;
    }

    // The key of the command name ("" if none), and rather one that has no other command
    public string StrokeOf(string name) =>
        StrokeWhere(commands => commands == name) ?? StrokeWhere(commands => commands.SplitBy(" ").Contains(name)) ?? "";

    // Binds stroke to the command name and to nothing else. Other keys that have only this command are unbound
    public void Bind(string stroke, string name)
    {
        while (StrokeWhere(commands => commands == name) is { } other)
            Change(other, "");
        Change(stroke, name);
    }

    // The commands of stroke are now these. What is as in the defaults is no change
    void Change(string stroke, string commands)
    {
        if ((defaults.GetOrNull(stroke) ?? "") == commands)
            changes.Remove(stroke);
        else
            changes[stroke] = commands;
    }

    // Back to the defaults
    public void Reset()
    {
        changes.Clear();
    }

    // Takes the changes from the lines of text
    public void Load(string text)
    {
        changes.Clear();
        foreach (var raw in text.SplitBy("\n"))
        {
            var words = raw.Trim().SplitBy(" ").Where(word => word != "");
            if (words.Count > 0 && !words[0].StartsWith("#"))
                Change(words[0], words.Skip(1).Join(" "));
        }
    }

    // The lines of the changes
    public List<string> Lines()
    {
        List<string> lines = [];
        foreach (var (stroke, commands) in changes.Pairs())
            lines.Add(commands == "" ? stroke : $"{stroke} {commands}");
        return lines;
    }

    // A key that only changes what other keys do
    public static bool IsModifier(Key key) =>
        key == Key.LeftShift || key == Key.RightShift || key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt;

    // Name of the key (the name the keymap looks up; null if none).
    // plain is the character the key types without modifiers. Symbol positions differ by layout, so the keymap looks up by this character.
    // It is used only when it is ASCII, so that Ctrl+S and the like work even on non-ASCII layouts
    public static string? NameOf(Key key, int plain) => plain > 32 && plain < 127 ? Texts.CharOf(plain).ToLowerAscii() : KeyName(key);

    static string? KeyName(Key key) => key switch
    {
        Key.A => "a",
        Key.B => "b",
        Key.C => "c",
        Key.D => "d",
        Key.E => "e",
        Key.F => "f",
        Key.G => "g",
        Key.H => "h",
        Key.I => "i",
        Key.J => "j",
        Key.K => "k",
        Key.L => "l",
        Key.M => "m",
        Key.N => "n",
        Key.O => "o",
        Key.P => "p",
        Key.Q => "q",
        Key.R => "r",
        Key.S => "s",
        Key.T => "t",
        Key.U => "u",
        Key.V => "v",
        Key.W => "w",
        Key.X => "x",
        Key.Y => "y",
        Key.Z => "z",
        Key.Digit1 => "1",
        Key.Digit2 => "2",
        Key.Digit3 => "3",
        Key.Digit4 => "4",
        Key.Digit5 => "5",
        Key.Digit6 => "6",
        Key.Digit7 => "7",
        Key.Digit8 => "8",
        Key.Digit9 => "9",
        Key.Digit0 => "0",
        Key.F1 => "f1",
        Key.F2 => "f2",
        Key.F3 => "f3",
        Key.F4 => "f4",
        Key.F5 => "f5",
        Key.F6 => "f6",
        Key.F7 => "f7",
        Key.F8 => "f8",
        Key.F9 => "f9",
        Key.F10 => "f10",
        Key.F11 => "f11",
        Key.F12 => "f12",
        Key.Enter => "return",
        Key.Escape => "escape",
        Key.Backspace => "backspace",
        Key.Tab => "tab",
        Key.Space => "space",
        Key.Minus => "-",
        Key.Equals => "=",
        Key.LeftBracket => "[",
        Key.RightBracket => "]",
        Key.Backslash => "\\",
        Key.Semicolon => ";",
        Key.Apostrophe => "'",
        Key.Grave => "`",
        Key.Comma => ",",
        Key.Period => ".",
        Key.Slash => "/",
        Key.CapsLock => "capslock",
        Key.Insert => "insert",
        Key.Home => "home",
        Key.PageUp => "pageup",
        Key.Delete => "delete",
        Key.End => "end",
        Key.PageDown => "pagedown",
        Key.Right => "right",
        Key.Left => "left",
        Key.Down => "down",
        Key.Up => "up",
        Key.KeypadEnter => "keypad enter",
        _ => null,
    };

    // Whether the key can be bound to a command.
    // Keys without modifiers or with only Shift are input to the content, so only keys with Ctrl or Alt and F keys can be bound
    public static bool Assignable(string stroke)
    {
        if (stroke.Contains("ctrl+") || stroke.Contains("alt+"))
            return true;
        var key = stroke.Replace("shift+", "");
        return key.StartsWith("f") && key.Replace("f", "").ToIntOrNull() != null;
    }

    // How key names are written when shown to people (names not here are uppercased)
    static readonly Dictionary<string, string> shownNames = [
        ("ctrl", "Ctrl"), ("shift", "Shift"), ("alt", "Alt"),
        ("return", "Enter"), ("escape", "Esc"), ("tab", "Tab"), ("space", "Space"),
        ("backspace", "Backspace"), ("delete", "Delete"), ("insert", "Insert"),
        ("home", "Home"), ("end", "End"), ("pageup", "PageUp"), ("pagedown", "PageDown"),
        ("left", "←"), ("right", "→"), ("up", "↑"), ("down", "↓"),
    ];

    // Turns stroke into the form shown to people ("ctrl+shift+left" becomes "Ctrl+Shift+←")
    public static string Shown(string stroke)
    {
        if (stroke == "")
            return "";
        List<string> parts = [];
        foreach (var part in stroke.SplitBy("+"))
        {
            // When the key is +, as in "ctrl++"
            if (part == "")
            {
                if (parts.Count == 0 || parts[parts.Count - 1] != "+")
                    parts.Add("+");
                continue;
            }
            parts.Add(shownNames.GetOrNull(part) ?? part.ToUpperAscii());
        }
        return parts.Join("+");
    }

    // Display form of the key bound to command name ("" if none)
    public string ShownOf(string name) => Shown(StrokeOf(name));
}
