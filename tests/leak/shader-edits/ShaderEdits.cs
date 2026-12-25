// Edits a shader in every frame: the same key gets the next text, as if a file of the game was saved again and again.
// The texts take turns, because lub keeps what it compiled of every text it has seen.
using Lub;

class ShaderEdits : IGame
{
    const int Texts = 4;

    const string Vs = """
        static const float2 corners[3] = {float2(-1, -1), float2(3, -1), float2(-1, 3)};
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(corners[vid], 0.0, 1.0);
        }

        """;
    const string Fs = """
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(shade / 4.0, 0.0, 0.0, 1.0); }

        """;

    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 16, Height = 16 });
    }

    public void Frame(float dt)
    {
        frame++;
        var shader = Gfx.UseShader("shader", Vs, $"static const float shade = {frame % Texts};\n{Fs}");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.Draw(shader, 3, [], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.Draw(shader, 3, [], new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = Blends.Additive });
        Gfx.EndPass();
    }
}
