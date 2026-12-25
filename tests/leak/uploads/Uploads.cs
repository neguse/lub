// Gives many buffers new contents and draws a lot, in every frame.
using Lub;

class Uploads : IGame
{
    const int Buffers = 300;
    const int Draws = 50;

    const string Vs = """
        static const float2 corners[3] = {float2(-1, -1), float2(3, -1), float2(-1, 3)};
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(corners[vid], 0.0, 1.0);
        }

        """;
    const string Fs = """
        StructuredBuffer<float4> color;
        [shader("fragment")] float4 fs_main(float4 pos : SV_Position) : SV_Target { return color[0]; }

        """;

    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 16, Height = 16 });
    }

    public void Frame(float dt)
    {
        frame++;
        var shader = Gfx.UseShader("shader", Vs, Fs);
        List<BufferRef> colors = [];
        for (var i = 0; i < Buffers; i++)
            colors.Add(Gfx.UseBuffer($"color{i}", [i / 300.0f, frame % 60 / 60.0f, 0, 1], frame));
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        for (var i = 0; i < Draws; i++)
            Gfx.Draw(shader, 3, [new Binding("color", colors[i])], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
