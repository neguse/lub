// The game ../TestProfile.cs opens in lider. Every frame it repeats additions, makes an array and puts it in a static (Game.keep), and emits two draws in a pass to MainTex.
// ../TestProfile.cs looks at the line numbers, so keep them in sync if you add lines.
using Lub;

class Game : IGame
{
    List<int>? keep = null;
    int sum = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        for (int i = 0; i < 200000; i++)
            sum += i;
        keep = Lists.Repeat(0, 1000);
        var sh = Gfx.UseShader("profile", Vs, Fs, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.Draw(sh, 4, [new Binding("rect", new Vec4(-1, -1, 1, 1))],
            new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None });
        Gfx.Draw(sh, 4, [new Binding("rect", new Vec4(-1, -1, 1, 1))],
            new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    const string Vs = """
        struct U { float4 rect; };
        ConstantBuffer<U> u;
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          return float4(lerp(u.rect.x, u.rect.z, c.x), lerp(u.rect.y, u.rect.w, c.y), 0.5, 1.0);
        }

        """;
    const string Fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target { return float4(0.1, 0.1, 0.1, 1); }\n";
}
