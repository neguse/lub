// Colors and padding of the editor.
// Colors are Lite XL's default colors (colors/default.lua) with lider's colors layered on top (a night indigo background, no warm colors for text).
// Colors are numbers with RGBA packed into 32 bits (R in the top 8 bits).
using Lub;

namespace LiderEditor;

static class Style
{
    public const float PaddingX = 14;
    public const float PaddingY = 7;
    public const float DividerSize = 1;
    public const float ScrollbarSize = 4;
    public const float CaretWidth = 2;
    // Columns for tabs and indentation
    public const int TabSize = 4;
    public const string TabText = "    ";
    // px moved per wheel notch
    public const float WheelScroll = 50;

    // No background is painted on the surface (the back layers and the glow of executed lines show through)
    public const int Background = 0;
    public const int Background3 = 0x252529 << 8 | 0xff;
    public const int Text = 0xa9b1d0 << 8 | 0xff;
    public const int Caret = 0x8fa8ff << 8 | 0xff;
    public const int Accent = 0xe8ecf6 << 8 | 0xff;
    public const int Dim = 0x5c6480 << 8 | 0xff;
    public const int Divider = 0x1a1f2e << 8 | 0xff;
    public const int Selection = 0x2f3f6b << 8 | 0xff;
    public const int LineNumber = 0x3f4660 << 8 | 0xff;
    public const int LineNumber2 = 0x8a93b2 << 8 | 0xff;
    // The current line band is faint
    public const int LineHighlight = 0xffffff << 8 | 12;
    public const int Scrollbar = 0x3a4260 << 8 | 0xff;
    // The edge of the square of a color, and the two halves behind one that lets something through
    public const int SquareEdge = 0x8a93b2 << 8 | 0xff;
    public const int SquareLight = 0xd0d0d0 << 8 | 0xff;
    public const int SquareDark = 0x505050 << 8 | 0xff;
    // What the bar of the prompt lies on
    public const int Bar = 0x1a2130 << 8 | 0xff;
    // The confirmation strip is not painted red; it sits on the background color
    public const int Nagbar = 0x1a2142 << 8 | 0xff;
    public const int NagbarText = 0xe8ecf6 << 8 | 0xff;

    const int Normal = 0xccd4ee << 8 | 0xff;
    const int Comment = 0x606c92 << 8 | 0xff;
    const int Keyword = 0xa99cf5 << 8 | 0xff;
    const int Type = 0x6fc7e8 << 8 | 0xff;
    const int Number = 0xf09ac0 << 8 | 0xff;
    const int QuotedText = 0x8fd0a8 << 8 | 0xff;
    const int Mark = 0x93a9d6 << 8 | 0xff;
    const int Function = 0x8fb4ff << 8 | 0xff;

    // The color of a color in the source. One that is brighter than the display is as bright as it can be
    public static int Of(Color c)
    {
        var most = Math.Max(1, Math.Max(c.R, Math.Max(c.G, c.B)));
        return Byte(c.R / most) << 24 | Byte(c.G / most) << 16 | Byte(c.B / most) << 8 | Byte(c.A);
    }

    static int Byte(float part) => (int)Math.Round(Math.Clamp(part, 0.0f, 1.0f) * 255);

    // Amber is reserved for execution and values, so source uses no warm colors
    public static int Syntax(TokenColor color) => color switch
    {
        TokenColor.Normal or TokenColor.Symbol => Normal,
        TokenColor.Comment => Comment,
        TokenColor.Keyword => Keyword,
        TokenColor.Type => Type,
        TokenColor.Number or TokenColor.Literal => Number,
        TokenColor.Text => QuotedText,
        TokenColor.Operator => Mark,
        TokenColor.Function => Function,
    };
}
