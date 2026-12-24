// One of the two games that ../launcher opens. ../one has the same names for other things.
using Lub;
using Lubx;

record struct Spark(Vec2 At, float Left);

static class Score
{
    public static List<Spark> Value = [];
}

class Game : IGame
{
    Fill paint = new Fill
    {
        Key = "paint",
        Source = """
            struct Paint { float4 spark; };
            ConstantBuffer<Paint> u;
            [shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target {
              return float4(0.1, 0.1, step(distance(uv, u.spark.xy), 0.25) * u.spark.z, 1.0);
            }
            """,
    };
    Random random = new Random { Seed = 7 };
    float time = 0;
    string word = "";

    public void Init()
    {
        word = (Io.LoadText("word.txt").Text ?? "no word").Trim();
        Console.WriteLine($"{word} begins with {Score.Value.Count}");
    }

    public void Frame(float dt)
    {
        time += dt;
        if (time > 0.2f || Input.MousePressed())
        {
            time = 0;
            var spark = new Spark(new Vec2(random.NextSingle(), random.NextSingle()), 1);
            Score.Value.Add(spark);
            Console.WriteLine($"{word}: {Score.Value.Count}, {spark.At}");
        }
        for (var i = 0; i < Score.Value.Count; i++) Score.Value[i] = Score.Value[i] with { Left = Score.Value[i].Left - dt };
        Score.Value = Score.Value.Where(spark => spark.Left > 0);
        var newest = Score.Value.Count > 0 ? Score.Value[Score.Value.Count - 1] : new Spark(Vec2.Zero, 0);
        paint.Draw(Gfx.MainTex, [new Binding("spark", new Vec4(newest.At.X, newest.At.Y, newest.Left, 0))]);
        if (App.Quitting()) Console.WriteLine($"{word} ends with {Score.Value.Count}");
    }
}
