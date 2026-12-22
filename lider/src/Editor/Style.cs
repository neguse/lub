// Editor colors, padding, and font ids.
// Colors are Lite XL's default colors (colors/default.lua) with lider's colors layered on top (a night indigo background, no warm colors for text).
// Colors are numbers with RGBA packed into 32 bits (R in the top 8 bits).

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

    // Font ids. lider draws with its own monospace font, so the names are used only to tell them apart
    public const int Font = 1;
    public const int BigFont = 2;
    public const int IconFont = 3;
    public const int IconBigFont = 4;
    public const int CodeFont = 5;

    public static string FontName(int id)
    {
        if (id == Font || id == BigFont)
            return "FiraSans-Regular.ttf";
        if (id == IconFont || id == IconBigFont)
            return "icons.ttf";
        if (id == CodeFont)
            return "JetBrainsMono-Regular.ttf";
        return "";
    }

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
    // The confirmation strip is not painted red; it sits on the background color
    public const int Nagbar = 0x1a2142 << 8 | 0xff;
    public const int NagbarText = 0xe8ecf6 << 8 | 0xff;

    const int normal = 0xccd4ee << 8 | 0xff;
    const int comment = 0x606c92 << 8 | 0xff;
    const int keyword = 0xa99cf5 << 8 | 0xff;
    const int type = 0x6fc7e8 << 8 | 0xff;
    const int number = 0xf09ac0 << 8 | 0xff;
    const int text = 0x8fd0a8 << 8 | 0xff;
    const int mark = 0x93a9d6 << 8 | 0xff;
    const int function = 0x8fb4ff << 8 | 0xff;

    // Amber is reserved for execution and values, so source uses no warm colors
    public static int Syntax(TokenColor color) => color switch
    {
        TokenColor.Normal or TokenColor.Symbol => normal,
        TokenColor.Comment => comment,
        TokenColor.Keyword => keyword,
        TokenColor.Type => type,
        TokenColor.Number or TokenColor.Literal => number,
        TokenColor.Text => text,
        TokenColor.Operator => mark,
        TokenColor.Function => function,
    };
}
