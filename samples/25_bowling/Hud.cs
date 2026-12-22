using Lub;
using Lubx;

// The score sheet, the four presses with what is set, and the name of the last roll.
class Hud
{
    const string FontPath = "data/fonts/MPLUS1p-subset.ttf";
    const float NoticeSeconds = 1.6f;

    static readonly Color Cream = Color.Hex(0xFFF3DB);
    static readonly Color Muted = Color.Hex(0xA8BCC6);
    static readonly Color Gold = Color.Hex(0xEDC782);
    static readonly Color Ink = new Color(0.035f, 0.08f, 0.13f, 0.94f);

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
        var file = Io.LoadBytes(FontPath);
        if (file.Data == null || text != null && fontVersion == file.Version) return;
        text = Text.Make("bw25_text", FontPath, 40, 1024);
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
        batch.Rect(24, 24, 120, 76, Ink);
        batch.Rect(148, 24, 652, 76, Ink);
        batch.Rect(804, 24, 132, 76, Ink);
        Write(font, "TEN PIN", 84, 55, 20, Cream);
        Write(font, "BOWLING CLUB", 84, 78, 11, Gold);
        for (var frame = 0; frame < 10; frame++)
        {
            var x = 151 + frame * 65;
            var current = frame == sheet.Frame && !over;
            if (current)
            {
                batch.Rect(x, 24, 62, 76, new Color(0.16f, 0.25f, 0.30f));
                batch.Rect(x, 97, 62, 3, Gold);
            }
            Write(font, $"{frame + 1}", x + 31, 46, 13, current ? Gold : Muted);
            Write(font, sheet.Marks(frame), x + 31, 80, 22, Cream);
        }
        Write(font, "TOTAL", 870, 45, 12, Gold);
        Write(font, $"{sheet.Total()}", 870, 84, 36, Cream);
    }

    static readonly List<HudPress> Presses = [
        new HudPress(Stage.Aim, "POSITION"),
        new HudPress(Stage.Angle, "ANGLE"),
        new HudPress(Stage.Hook, "HOOK"),
        new HudPress(Stage.Power, "POWER"),
    ];

    void DrawPresses(Text font, Stage stage, Throw aim, bool autoPlay)
    {
        batch.Rect(232, 441, 496, 79, Ink);
        for (var i = 0; i < Presses.Count; i++)
        {
            var press = Presses[i];
            var x = 246 + i * 119;
            batch.Rect(x, 453, 111, 3, press.Stage <= stage ? Gold : Color.Hex(0x304653));
            Write(font, press.Name, x + 55, 478, 14, press.Stage == stage ? Cream : Muted);
        }
        var help = autoPlay ? "AUTO PLAY  /  PRESS TO TAKE OVER"
            : stage == Stage.Power ? "SPACE / CLICK  /  THROW"
            : "SPACE / CLICK  /  LOCK IN";
        Write(font, help, Bowling25.Width * 0.5f, 505, 14, Gold);
        if (stage != Stage.Power) return;
        batch.Rect(316, 414, 328, 10, Ink);
        batch.Rect(320, 417, 320 * aim.Power, 4, Gold);
    }

    // The name of the roll slides up and fades. The end of the game stays.
    void DrawNotice(Text font, bool over, int total)
    {
        if (!over && (notice == "" || noticeAge >= NoticeSeconds)) return;
        var alpha = over ? 1 : Math.Clamp((NoticeSeconds - noticeAge) / 0.3f, 0, 1);
        var slide = over ? 0 : Math.Exp(-noticeAge * 14) * 26;
        batch.Begin();
        batch.Rect(240, 369 + slide, 480, 129, Ink with { A = 0.96f * alpha });
        batch.Rect(240, 369 + slide, 480, 3, Gold with { A = alpha });
        Write(font, over ? "GAME SET" : notice, Bowling25.Width * 0.5f, 432 + slide, 42, Cream with { A = alpha });
        Write(font, $"TOTAL  {total}", Bowling25.Width * 0.5f, 473 + slide, 20, Gold with { A = alpha });
        batch.Flush();
    }
}

// One of the four presses as it stands on the screen.
record struct HudPress(Stage Stage, string Name);
