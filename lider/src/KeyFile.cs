// The keys as the user changed them, in a file of the user that all projects share.
using Lub;
using LiderCore;
using LiderEditor;

class KeyFile
{
    const string Path = "liderdata/keys.txt";
    // The command that moves the focus between the game and the code. Without a key for it, nothing brings the focus back from the game
    const string FocusGame = "focus:game";
    bool loaded = false;

    // Reads the file, once, when it can be read
    public void Load(Keymap keys)
    {
        if (loaded)
            return;
        var file = Io.LoadText(Path);
        if (file.Status == IoStatus.Pending)
            return;
        loaded = true;
        if (file.Text is not { } text)
            return;
        keys.Load(text);
        if (keys.StrokeOf(FocusGame) == "")
            keys.Bind("f1", FocusGame);
    }

    static void Save(Editor editor)
    {
        _ = editor.Write(Path, $"{editor.Keymap.Lines().Join("\n")}\n");
    }

    public static void Reset(Editor editor)
    {
        editor.Keymap.Reset();
        Save(editor);
    }

    // Asks for the key of a command
    public static string PromptFor(Keymap keys, string command)
    {
        var now = keys.ShownOf(command);
        return $"{command} の key を押す (今は {(now != "" ? now : "無し")}。Esc でやめる)";
    }

    // Binds the pressed key to command. Tells why it cannot be bound ("" if it was, or if Esc ended the question)
    public static string Take(Editor editor, string command, KeyDownEvent key)
    {
        if (key.Key == Key.Escape || Keymap.NameOf(key.Key, key.Plain) is not { } name)
            return "";
        var stroke = editor.Mods.Stroke(name);
        if (!Keymap.Assignable(stroke))
            return $"{Keymap.Shown(stroke)} は割り当てられない (Ctrl か Alt を付けた key か、F key)";
        if (command != FocusGame && editor.Keymap.Binds(stroke, FocusGame))
            return $"{Keymap.Shown(stroke)} は {FocusGame} の key なので割り当てられない";
        editor.Keymap.Bind(stroke, command);
        Save(editor);
        return "";
    }
}
