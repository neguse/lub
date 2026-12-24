// The counts of Gfx.Draw and Gfx.Dispatch: 0 does nothing, and what cannot be meant is an error.
// The compute shader writes 0.5 to the red of mark[1] for every group, so 0 groups leave it at 0.
using Lub;

class TestDrawCounts : IGame
{
    const string Fs = """
        StructuredBuffer<float4> mark;
        [shader("fragment")] float4 fs_main() : SV_Target {
          return float4(1.0, mark[0].x, mark[1].x, 1.0);
        }
        """;
    const string Vs = """
        static const float2 corners[6] = {float2(-1, -1), float2(1, -1), float2(1, 1),
                                          float2(-1, -1), float2(1, 1), float2(-1, 1)};
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(corners[vid], 0.0, 1.0);
        }
        """;
    const string Cs = """
        RWStructuredBuffer<float4> mark;
        [shader("compute")][numthreads(1, 1, 1)] void cs_main(uint3 id : SV_DispatchThreadID) {
          mark[id.x] = float4(0.5, 0.0, 0.0, 0.0);
        }
        """;

    static readonly List<string> names = ["drawn", "drawn with no vertex", "drawn after 0 groups"];

    int frame = 0;
    int seen = 0;
    int refused = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "readback never became ready");
        var draw = Gfx.UseShader("draw", Vs, Fs);
        var fill = Gfx.UseComputeShader("fill", Cs);
        var filled = Gfx.UseBufferEmpty("filled", 32);
        var empty = Gfx.UseBufferEmpty("empty", 32);
        var indices = Gfx.UseIndices("indices", [0, 1, 2, 3, 4, 5], 1);
        var targets = names.Select(name => BindingsTestUtil.Target(name, 4, 4));

        if (seen == names.Count)
        {
            refused++;
            Refuse(draw, fill, empty, indices, targets[0]);
            return;
        }

        List<Binding> write = [new Binding("mark", filled)];
        Gfx.Dispatch(fill, 2, 1, 1, write);
        write = [new Binding("mark", empty)];
        Gfx.Dispatch(fill, 0, 1, 1, write);
        Gfx.Dispatch(fill, 2, 1, 0, write);
        for (var i = 0; i < names.Count; i++)
        {
            Gfx.BeginPass(new PassOptions { Target = targets[i], ClearColor = new Color(0, 0, 0) });
            List<Binding> bindings = [new Binding("mark", i == 2 ? empty : filled), new Binding("indices", indices)];
            Gfx.Draw(draw, i == 1 ? 0 : 6, bindings, BindingsTestUtil.Flat());
            Gfx.EndPass();
        }
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("counts") is { } read && read.Id == seen)
        {
            List<int> want = seen == 0 ? [255, 128, 128] : seen == 1 ? [0, 0, 0] : [255, 0, 0];
            var p = read.Pixels;
            Check.That(BindingsTestUtil.Is(p, 0, want[0], want[1], want[2]),
                $"{names[seen]}: got ({p.At(0)}, {p.At(1)}, {p.At(2)}), want ({want[0]}, {want[1]}, {want[2]})");
            seen++;
        }
        if (seen < names.Count) Gfx.RequestRead("counts", targets[seen], seen);
    }

    void Refuse(ShaderRef draw, ShaderRef fill, BufferRef buffer, BufferRef indices, TextureRef target)
    {
        List<Binding> bindings = [new Binding("mark", buffer)];
        if (refused == 1)
        {
            Check.Error("a dispatch of less than 0 groups", "dispatch: 1 x -1 x 1 groups; each is from 0 to 65535");
            Gfx.Dispatch(fill, 1, -1, 1, bindings);
        }
        else if (refused == 2)
        {
            Check.Error("a dispatch of too many groups", "dispatch: 65536 x 1 x 1 groups");
            Gfx.Dispatch(fill, 65536, 1, 1, bindings);
        }
        else if (refused == 3)
        {
            Gfx.BeginPass(new PassOptions { Target = target });
            Check.Error("a draw of less than 0 vertices", "draw: count is -3");
            Gfx.Draw(draw, -3, bindings, BindingsTestUtil.Flat());
        }
        else if (refused == 4)
        {
            bindings.Add(new Binding("indices", indices));
            Gfx.BeginPass(new PassOptions { Target = target });
            Check.Error("a draw of more indices than there are", "draw: count is 7, but 'indices' has 6");
            Gfx.Draw(draw, 7, bindings, BindingsTestUtil.Flat());
        }
        else
        {
            Check.Pass();
        }
    }
}
