using Lub;
using Lubx;

// The score board at the top, and the last call at the bottom.
class Hud
{
    const string FontPath = "data/fonts/MPLUS1p-subset.ttf";
    const float NoticeSeconds = 1.6f;

    static readonly Color Cream = Color.Hex(0xFFF3DB);
    static readonly Color Gold = Color.Hex(0xF5C46B);
    static readonly Color Gray = Color.Hex(0x607380);
    static readonly Color Ink = new Color(0.04f, 0.10f, 0.15f);

    SpriteBatch batch = new SpriteBatch { Key = "bb24_hud", LogicalW = Baseball24.Width, LogicalH = Baseball24.Height };
    // null until the font is read
    Text? text = null;
    int fontVersion = 0;

    // Goes into a pass of the caller.
    public void Draw(ScoreBoard board, Runners runners)
    {
        LoadFont();
        if (text is not { } font) return;
        batch.Begin();
        DrawBoard(font, board, runners);
        batch.Flush();
        if (board.NoticeAge < NoticeSeconds) DrawNotice(font, board);
    }

    void LoadFont()
    {
        var file = Io.LoadBytes(FontPath);
        if (file.Data == null || text != null && fontVersion == file.Version) return;
        text = Text.Make("bb24_text", FontPath, 32, 256);
        fontVersion = file.Version;
    }

    void Write(Text font, string what, float x, float y, float size, Color color)
    {
        font.Draw(batch, what, x, y, color, size / font.Px);
    }

    void DrawBoard(Text font, ScoreBoard board, Runners runners)
    {
        batch.Rect(20, 16, 616, 52, Ink with { A = 0.95f });
        batch.Rect(20, 16, 5, 52, Color.Hex(Scene.ColorOf(board.Batting)));
        DrawBase(runners, 1, 612, 47);
        DrawBase(runners, 2, 596, 31);
        DrawBase(runners, 3, 580, 47);
        Write(font, $"{ScoreBoard.NameOf(Team.Red)}  {board.Red} : {board.Blue}  {ScoreBoard.NameOf(Team.Blue)}", 38, 50, 24, Cream);
        Write(font, $"{(board.Batting == Team.Red ? "TOP" : "BOT")} {board.Inning}", 295, 48, 18, Gold);
        Write(font, $"B {board.Balls}   S {board.Strikes}   O {board.Outs}", 380, 48, 18, Cream);
        Write(font, "F2  MODEL VIEW", 748, 44, 16, Cream);
    }

    // The three bases as they lie on the field, seen from above. A base with a runner is lit.
    void DrawBase(Runners runners, int number, float x, float y)
    {
        var taken = runners.All.Any(runner => runner.Base == number);
        batch.Rect(x - 5, y - 5, 10, 10, taken ? Gold : Gray);
    }

    // Fades out at the end. A long one is written smaller.
    void DrawNotice(Text font, ScoreBoard board)
    {
        var alpha = Math.Clamp((NoticeSeconds - board.NoticeAge) / 0.3f, 0, 1);
        var top = Baseball24.Height - 64;
        var size = Math.Min(28, 380 / Math.Max(1, font.Width(board.Notice)) * font.Px);
        var width = font.Width(board.Notice, size / font.Px);
        batch.Begin();
        batch.Rect(280, top, 400, 44, Ink with { A = 0.93f * alpha });
        batch.Rect(280, top, 3, 44, board.NoticeColor with { A = alpha });
        Write(font, board.Notice, Baseball24.Width * 0.5f - width * 0.5f, top + 32, size, Cream with { A = alpha });
        batch.Flush();
    }
}
