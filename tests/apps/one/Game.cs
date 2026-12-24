// One of the two games that ../launcher opens. ../two has the same names for other things.
using Lub;
using Lubx;

static class Score
{
    public static int Value = 0;
}

class Game : IGame
{
    Fill paint = new Fill
    {
        Key = "paint",
        Source = """
            struct Paint { float4 score; };
            ConstantBuffer<Paint> u;
            [shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target { return float4(uv.x, u.score.x, uv.y, 1.0); }
            """,
    };
    string word = "";

    public void Init()
    {
        word = (Io.LoadText("word.txt").Text ?? "no word").Trim();
        Console.WriteLine($"{word} begins at {Score.Value}");
    }

    public void Frame(float dt)
    {
        Score.Value += Input.KeyDown(Key.Right) ? 3 : 1;
        paint.Draw(Gfx.MainTex, [new Binding("score", new Vec4(Score.Value % 64 / 64.0f, 0, 0, 0))]);
        if (Score.Value % 10 == 0) Console.WriteLine($"{word}: {Score.Value}");
        if (App.Quitting()) Console.WriteLine($"{word} ends at {Score.Value}");
    }
}
