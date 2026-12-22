// The app that ../game/Game.cs measures. It names the lines below by their numbers.
using Lub;

class Child : IGame
{
    List<int> few = [];
    List<int> many = [];
    int sum = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        few = [1, 2, 3];
        for (var i = 0; i < 200_000; i++)
            sum = sum * 31 + i;
        many = Lists.Repeat(0, 100_000);
        var shader = Gfx.UseShader("full", Vertex, Fragment, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.Draw(shader, 3, [], new DrawOptions { Cull = GfxCull.None });
        Gfx.Draw(shader, 3, [], new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }

    const string Vertex = """
        struct VSOut { float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
            VSOut o;
            o.pos = float4(vid == 1 ? 3 : -1, vid == 2 ? 3 : -1, 0.5, 1.0);
            return o;
        }
        """;

    const string Fragment = """
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(0.5, 0.5, 0.5, 1.0); }
        """;
}
