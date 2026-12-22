// What a tool that records lider (--caret-log) has to know: where the caret is on the display, so that a cut can follow the typing, and which file typed keys go into, so that it can check that before it types.
// Both are written to standard output when they change, as "lider_caret X Y H" and "lider_focus PATH".
using Lub;
using LiderCore;

class RecordingLog
{
    // The top of the caret of the focused window on the display (px, top left is 0,0), and its height (Z). It stays as it was while no caret is drawn
    public Vec3 Caret = new Vec3(0, 0, 0);
    string caretTold = "";
    string? focusTold = null;

    public void TakeCaret(Vec2 top, Vec2 bottom)
    {
        Caret = new Vec3(top.X, top.Y, bottom.Y - top.Y);
        var line = $"lider_caret {(int)top.X} {(int)top.Y} {(int)(bottom.Y - top.Y)}";
        if (!Options.CaretLog || line == caretTold)
            return;
        caretTold = line;
        Console.WriteLine(line);
    }

    // path is empty when no file takes the keys
    public void TakeFocus(string path)
    {
        if (!Options.CaretLog || path == focusTold)
            return;
        focusTold = path;
        Console.WriteLine($"lider_focus {path}");
    }
}
