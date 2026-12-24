// The values of a uniform arrive one by one in the order of its list, whatever its type: an element of an array and a row of a matrix begin at places of their own in the memory of the shader.
// Each value is its place in the list, from 1. The shader paints value y of member x at the pixel (x, y).
using Lub;

record struct UniformLayoutMember(string Name, int Count);

class TestUniformLayout : IGame
{
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(vid == 1 ? 3.0 : -1.0, vid == 2 ? 3.0 : -1.0, 0.0, 1.0);
        }
        """;

    const string Fs = """
        struct Values {
          float scalars[4];
          float2 pairs[3];
          float3 triples[2];
          float4 quads[2];
          float nested[2][3];
          float2x2 m2x2;
          float3x3 m3x3;
          float4x3 m4x3;
          float3x4 m3x4;
          column_major float4x3 c4x3;
          column_major float3x4 c3x4;
          float4x4 m4x4;
          float2x2 many2x2[3];
          float3x3 many3x3[2];
          float3 triple;
          float last;
        };
        ConstantBuffer<Values> u;

        float value(int member, int i) {
          switch (member) {
          case 0: return i < 4 ? u.scalars[i] : 0.0;
          case 1: return i < 6 ? u.pairs[i / 2][i % 2] : 0.0;
          case 2: return i < 6 ? u.triples[i / 3][i % 3] : 0.0;
          case 3: return i < 8 ? u.quads[i / 4][i % 4] : 0.0;
          case 4: return i < 6 ? u.nested[i / 3][i % 3] : 0.0;
          case 5: return i < 4 ? u.m2x2[i / 2][i % 2] : 0.0;
          case 6: return i < 9 ? u.m3x3[i / 3][i % 3] : 0.0;
          case 7: return i < 12 ? u.m4x3[i / 3][i % 3] : 0.0;
          case 8: return i < 12 ? u.m3x4[i / 4][i % 4] : 0.0;
          // The list of a column_major matrix goes down its columns
          case 9: return i < 12 ? u.c4x3[i % 4][i / 4] : 0.0;
          case 10: return i < 12 ? u.c3x4[i % 3][i / 3] : 0.0;
          case 11: return i < 16 ? u.m4x4[i / 4][i % 4] : 0.0;
          case 12: return i < 12 ? u.many2x2[i / 4][i % 4 / 2][i % 2] : 0.0;
          case 13: return i < 18 ? u.many3x3[i / 9][i % 9 / 3][i % 3] : 0.0;
          case 14: return i < 3 ? u.triple[i] : 0.0;
          default: return i < 1 ? u.last : 0.0;
          }
        }

        [shader("fragment")] float4 fs_main(float4 at : SV_Position) : SV_Target {
          return float4(value(int(at.x), int(at.y)) / 255.0, 0.0, 0.0, 1.0);
        }
        """;

    // In the order of the cases of the shader
    static readonly List<UniformLayoutMember> members =
    [
        new UniformLayoutMember("scalars", 4),
        new UniformLayoutMember("pairs", 6),
        new UniformLayoutMember("triples", 6),
        new UniformLayoutMember("quads", 8),
        new UniformLayoutMember("nested", 6),
        new UniformLayoutMember("m2x2", 4),
        new UniformLayoutMember("m3x3", 9),
        new UniformLayoutMember("m4x3", 12),
        new UniformLayoutMember("m3x4", 12),
        new UniformLayoutMember("c4x3", 12),
        new UniformLayoutMember("c3x4", 12),
        new UniformLayoutMember("m4x4", 16),
        new UniformLayoutMember("many2x2", 12),
        new UniformLayoutMember("many3x3", 18),
        new UniformLayoutMember("triple", 3),
        new UniformLayoutMember("last", 1),
    ];

    int frames = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_uniform_layout: the picture never came");

        List<Binding> bindings = [];
        foreach (var member in members)
        {
            List<float> values = [];
            for (var n = 1; n <= member.Count; n++) values.Add(n);
            bindings.Add(new Binding(member.Name, values));
        }
        var target = BindingsTestUtil.Target("rt", members.Count, 18);
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(Gfx.UseShader("sh", Vs, Fs), 3, bindings, BindingsTestUtil.Flat());
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        var read = Gfx.TakeRead("uniform_layout");
        if (frames == 1) Gfx.RequestRead("uniform_layout", target, 1);
        if (read is not { } picture) return;
        var wrong = "";
        for (var x = 0; x < members.Count; x++)
        {
            for (var n = 0; n < members[x].Count; n++)
            {
                var got = picture.Pixels.At(n * picture.Stride + x * 4);
                if (got != n + 1) wrong = $"{wrong} {members[x].Name}[{n}]={got}";
            }
        }
        Check.That(wrong == "", $"test_uniform_layout: the shader reads other values than the list has:{wrong}");
        Check.Pass();
    }
}
