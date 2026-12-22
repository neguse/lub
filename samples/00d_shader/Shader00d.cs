// A shader, written in Slang inside of the game. Nothing is drawn with it yet: 01_triangle does that.
// Run: lub samples/00d_shader/Shader00d.csproj
using Lub;

class Shader00d : IGame
{
    const string Vertex = """
        struct V { float3 pos; float pad0; };
        StructuredBuffer<V> verts;
        struct VSOut { float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          VSOut o;
          o.pos = float4(verts[vid].pos, 1.0);
          return o;
        }
        """;

    const string Fragment = """
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(1.0, 0.5, 0.0, 1.0); }
        """;

    bool compiled = false;

    public void Init() { }

    public void Frame(float dt)
    {
        // Compiled in the first frame, and again when the version changes
        _ = Gfx.UseShader("test", Vertex, Fragment, 1);
        if (!compiled)
        {
            Console.WriteLine("shader compiled: test");
            compiled = true;
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.EndPass();
    }
}
