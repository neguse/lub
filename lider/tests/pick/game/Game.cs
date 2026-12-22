// The game ../TestPick.cs opens in lider. Draws one board in the center of the screen.
// The board is drawn by a Quad instance (Shown) in its own Draw.
// ../TestPick.cs's DrawLine looks at the line number of Gfx.Draw, so keep it in sync if you add lines.
using Lub;

// One board. Drawn by its own Draw
class Quad
{
    public void Draw(ShaderRef sh)
    {
        Gfx.Draw(sh, 4, [], new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None });
    }
}

class Game : IGame
{
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          return float4(c.x - 0.5, c.y - 0.5, 0.5, 1.0);
        }

        """;
    const string Fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target { return float4(1, 0.8, 0.2, 1); }\n";
    Quad Shown = new Quad { };

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        var sh = Gfx.UseShader("test_pick_quad", Vs, Fs, 1);
        Shown.Draw(sh);
        Gfx.EndPass();
    }
}
