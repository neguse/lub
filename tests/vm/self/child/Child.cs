// The app that ../game/Game.cs looks at. It names the lines below by their numbers.
using Lub;

// A half of the picture
class Crate
{
    public required float From;
    public required float To;
    public int Spins = 0;

    public void Draw(ShaderRef shader)
    {
        Gfx.Draw(shader, 4, [new Binding("rect", new Vec4(From, -1, To, 1))], new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None });
    }

    public void Spin()
    {
        Spins += 1;
    }
}

class Child : IGame
{
    Crate left = new Crate { From = -1, To = 0 };
    Crate right = new Crate { From = 0, To = 1 };

    public void Init() { }

    public void Frame(float dt)
    {
        var shader = Gfx.UseShader("half", Vertex, Fragment, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        left.Draw(shader);
        right.Draw(shader);
        Gfx.EndPass();
        right.Spin();
    }

    const string Vertex = """
        struct U { float4 rect; };
        ConstantBuffer<U> u;
        struct VSOut { float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
            float2 c = float2(float(vid & 1), float(vid >> 1));
            VSOut o;
            o.pos = float4(lerp(u.rect.x, u.rect.z, c.x), lerp(u.rect.y, u.rect.w, c.y), 0.5, 1.0);
            return o;
        }
        """;

    const string Fragment = """
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(0.5, 0.5, 0.5, 1.0); }
        """;
}
