// The game ../TestWhatis.cs opens in lider. Draws one square in the center of the screen.
using Lub;

class Game : IGame
{
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          return float4(c.x - 0.5, c.y - 0.5, 0.5, 1.0);
        }

        """;
    const string Fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target { return float4(1, 0.8, 0.2, 1); }\n";

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Quad();
        Gfx.EndPass();
    }

    static void Quad()
    {
        var sh = Gfx.UseShader("test_whatis_quad", Vs, Fs, 1);
        Gfx.Draw(sh, 4, [], new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None });
    }
}
