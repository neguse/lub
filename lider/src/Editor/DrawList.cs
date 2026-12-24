// What a view draws: rects, texts and clips in the order in which they are painted, in px of the view. lider paints them into the texture of the window.
using Lub;

namespace LiderEditor;

enum DrawKind { Rect, Text, Clip }

enum Align { Left, Center, Right }

// Color has RGBA packed into 32 bits (R in the top 8 bits).
// Line is the line of the text that is drawn: 0 for what belongs to no line, such as the gutter, and DrawList.InFront for what covers the text
record struct DrawCommand(DrawKind Kind, float X, float Y, float W, float H, int Color, string Text, int Line);

record struct Area(float X, float Y, float W, float H);

// How large text is. lider has a single monospace font, in which a character is one or two columns wide
class Metrics
{
    // Column width and line height (px)
    public float CellW = 8;
    public float LineH = 16;
    // Whether line numbers are drawn, and the least width of their column (lider draws the load there instead)
    public bool LineNumbers = true;
    public float MinNumberWidth = 0;

    public float Width(string text) => Str.Columns(text, Style.TabSize) * CellW;
}

class DrawList
{
    // Line of the commands that cover the text: the bars and the candidates of the conversion
    public const int InFront = -1;

    public required Metrics Metrics;
    public List<DrawCommand> Commands = [];
    // Top left of each cursor. They are no commands, because lider draws them outside of the texture and lets them slide
    public List<Vec2> Carets = [];
    // The line of the commands that come next
    public int Line = 0;
    // The area to which it is clipped now, behind those to which PopClip goes back
    List<Area> clips = [];

    // For a view of w x h px
    public static DrawList Of(Metrics metrics, float w, float h)
    {
        var list = new DrawList { Metrics = metrics };
        list.Clip(new Area(0, 0, w, h));
        return list;
    }

    // Clips to the part of the area that is inside of the current one
    public void PushClip(float x, float y, float w, float h)
    {
        var outer = clips[clips.Count - 1];
        var left = Math.Max(x, outer.X);
        var top = Math.Max(y, outer.Y);
        Clip(new Area(left, top, Math.Min(x + w, outer.X + outer.W) - left, Math.Min(y + h, outer.Y + outer.H) - top));
    }

    // Goes back to the area before the last PushClip
    public void PopClip()
    {
        clips.RemoveAt(clips.Count - 1);
        var outer = clips[clips.Count - 1];
        clips.RemoveAt(clips.Count - 1);
        Clip(outer);
    }

    void Clip(Area area)
    {
        clips.Add(area);
        Commands.Add(new DrawCommand(DrawKind.Clip, area.X, area.Y, area.W, area.H, 0, "", Line));
    }

    public void Rect(float x, float y, float w, float h, int color)
    {
        Commands.Add(new DrawCommand(DrawKind.Rect, x, y, w, h, color, "", Line));
    }

    // Places text and returns the x of its right edge. Tabs become spaces, so that lider only has to put characters on columns
    public float Text(string text, float x, float y, int color)
    {
        var w = Metrics.Width(text);
        Commands.Add(new DrawCommand(DrawKind.Text, x, y, w, Metrics.LineH, color, text.Replace("\t", Style.TabText), Line));
        return x + w;
    }

    // Places text within an area, in the middle of its height
    public float TextIn(Area area, string text, int color, Align align)
    {
        var free = area.W - Metrics.Width(text);
        var x = align switch
        {
            Align.Left => area.X,
            Align.Center => area.X + free / 2,
            Align.Right => area.X + free,
        };
        return Text(text, x, Round(area.Y + (area.H - Metrics.LineH) / 2), color);
    }

    // To the nearest px, and away from 0 in the middle
    public static float Round(float n) => n >= 0 ? Math.Floor(n + 0.5f) : Math.Ceiling(n - 0.5f);
}
