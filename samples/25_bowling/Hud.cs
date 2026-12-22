using Lub;
using Lubx;

// The score sheet, the four presses with what is set, and the name of the last roll.
class Hud
{
    const string fontPath = "data/fonts/MPLUS1p-subset.ttf";
    const float noticeSeconds = 1.6f;

    static readonly Color cream = Color.Hex(0xFFF3DB);
    static readonly Color muted = Color.Hex(0xA8BCC6);
    static readonly Color gold = Color.Hex(0xEDC782);
    static readonly Color ink = new Color(0.035f, 0.08f, 0.13f, 0.94f);

    SpriteBatch batch = new SpriteBatch { Key = "bw25_hud", LogicalW = Bowling25.Width, LogicalH = Bowling25.Height };
    // null until the font is read
    Text? text = null;
    int fontVersion = 0;
    string notice = "";
    float noticeAge = 0;

    public void Announce(string what)
    {
        notice = what;
        noticeAge = 0;
    }

    public void Tick(float dt)
    {
        noticeAge += dt;
    }

    // Goes into a pass of the caller.
    public void Draw(Stage stage, Throw aim, ScoreSheet sheet, bool autoPlay)
    {
        LoadFont();
        if (text is not { } font) return;
        batch.Begin();
        DrawSheet(font, sheet, stage == Stage.End);
        if (stage <= Stage.Power) DrawPresses(font, stage, aim, autoPlay);
        batch.Flush();
        DrawNotice(font, stage == Stage.End, sheet.Total());
    }

    void LoadFont()
    {
        var file = Io.LoadBytes(fontPath);
        if (file.Data == null || text != null && fontVersion == file.Version) return;
        text = Text.Make("bw25_text", fontPath, 40, 1024);
        fontVersion = file.Version;
    }

    // x is the middle of the text.
    void Write(Text font, string what, float x, float y, float size, Color color)
    {
        var scale = size / font.Px;
        font.Draw(batch, what, x - font.Width(what, scale) * 0.5f, y, color, scale);
    }

    void DrawSheet(Text font, ScoreSheet sheet, bool over)
    {
        batch.Rect(24, 24, 120, 76, ink);
        batch.Rect(148, 24, 652, 76, ink);
        batch.Rect(804, 24, 132, 76, ink);
        Write(font, "TEN PIN", 84, 55, 20, cream);
        Write(font, "BOWLING CLUB", 84, 78, 11, gold);
        for (var frame = 0; frame < 10; frame++)
        {
            var x = 151 + frame * 65;
            var current = frame == sheet.Frame && !over;
            if (current)
            {
                batch.Rect(x, 24, 62, 76, new Color(0.16f, 0.25f, 0.30f));
                batch.Rect(x, 97, 62, 3, gold);
            }
            Write(font, $"{frame + 1}", x + 31, 46, 13, current ? gold : muted);
            Write(font, sheet.Marks(frame), x + 31, 80, 22, cream);
        }
        Write(font, "TOTAL", 870, 45, 12, gold);
        Write(font, $"{sheet.Total()}", 870, 84, 36, cream);
    }

    static readonly List<HudPress> presses = [
        new HudPress(Stage.Aim, "POSITION"),
        new HudPress(Stage.Angle, "ANGLE"),
        new HudPress(Stage.Hook, "HOOK"),
        new HudPress(Stage.Power, "POWER"),
    ];

    void DrawPresses(Text font, Stage stage, Throw aim, bool autoPlay)
    {
        batch.Rect(232, 441, 496, 79, ink);
        for (var i = 0; i < presses.Count; i++)
        {
            var press = presses[i];
            var x = 246 + i * 119;
            batch.Rect(x, 453, 111, 3, press.Stage <= stage ? gold : Color.Hex(0x304653));
            Write(font, press.Name, x + 55, 478, 14, press.Stage == stage ? cream : muted);
        }
        var help = autoPlay ? "AUTO PLAY  /  PRESS TO TAKE OVER"
            : stage == Stage.Power ? "SPACE / CLICK  /  THROW"
            : "SPACE / CLICK  /  LOCK IN";
        Write(font, help, Bowling25.Width * 0.5f, 505, 14, gold);
        if (stage != Stage.Power) return;
        batch.Rect(316, 414, 328, 10, ink);
        batch.Rect(320, 417, 320 * aim.Power, 4, gold);
    }

    // The name of the roll slides up and fades. The end of the game stays.
    void DrawNotice(Text font, bool over, int total)
    {
        if (!over && (notice == "" || noticeAge >= noticeSeconds)) return;
        var alpha = over ? 1 : Math.Clamp((noticeSeconds - noticeAge) / 0.3f, 0, 1);
        var slide = over ? 0 : Math.Exp(-noticeAge * 14) * 26;
        batch.Begin();
        batch.Rect(240, 369 + slide, 480, 129, ink with { A = 0.96f * alpha });
        batch.Rect(240, 369 + slide, 480, 3, gold with { A = alpha });
        Write(font, over ? "GAME SET" : notice, Bowling25.Width * 0.5f, 432 + slide, 42, cream with { A = alpha });
        Write(font, $"TOTAL  {total}", Bowling25.Width * 0.5f, 473 + slide, 20, gold with { A = alpha });
        batch.Flush();
    }
}

// One of the four presses as it stands on the screen.
record struct HudPress(Stage Stage, string Name);
