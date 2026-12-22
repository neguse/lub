// Behavior of Gfx.Pick with respect to events within a frame.
// 1. Top and bottom: draws planes on the top and bottom halves of the screen; pointing at the top and at the bottom returns the respective plane (target px has its origin at the top left).
// 2. Request during recording: a request issued within a frame that is being recorded picks from a later frame, not from that frame.
//    The recorded frame draws 1 full-screen plane and the later frame draws 2 planes, a corner one and a full-screen one, so picking from the later frame returns 1.
// 3. Frame data: after drawing a plane in the center with vertices of FrameData, more frame data of the same frame with vertices pointing at a corner does not reach the replay.
// 4. Recreate: does the same with a buffer that compute writes, made anew with another size after the draw.
// 5. Out of range: pointing outside the target returns a "nothing" result (-1).
using Lub;

class TestPickFrame : IGame
{
    const string RectVs = """
        struct U { float4 rect; };
        ConstantBuffer<U> u;
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          return float4(lerp(u.rect.x, u.rect.z, c.x), lerp(u.rect.y, u.rect.w, c.y), 0.5, 1.0);
        }

        """;
    const string PullVs = """
        StructuredBuffer<float2> verts;
        static const uint idx[6] = {0, 1, 2, 0, 2, 3};
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(verts[idx[vid]], 0.5, 1.0);
        }

        """;
    const string CopyCs = """
        StructuredBuffer<float2> src;
        RWStructuredBuffer<float2> dst;
        [shader("compute")] [numthreads(1, 1, 1)]
        void cs_main(uint3 id : SV_DispatchThreadID) { dst[id.x] = src[id.x]; }

        """;
    const string Fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target { return float4(0.5, 0.5, 0.5, 1); }\n";

    static readonly List<float> center = [-0.5f, -0.5f, 0.5f, -0.5f, 0.5f, 0.5f, -0.5f, 0.5f];
    static readonly List<float> corner = [0.8f, 0.8f, 0.9f, 0.8f, 0.9f, 0.9f, 0.8f, 0.9f];
    static readonly List<float> cornerBig = [0.8f, 0.8f, 0.9f, 0.8f, 0.9f, 0.9f, 0.8f, 0.9f, 0, 0, 0, 0];

    int step = 0;
    int phaseFrame = 0;
    int waited = 0;

    static void Rect(ShaderRef sh, float x0, float y0, float x1, float y1)
    {
        Gfx.Draw(sh, 4, [new Binding("rect", new Vec4(x0, y0, x1, y1))],
            new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false });
    }

    // Draws a plane with the vertices.
    static void Pulled(ShaderRef pull, BindingValue verts)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.Draw(pull, 6, [new Binding("verts", verts)], new DrawOptions { Cull = GfxCull.None, Depth = false });
        Gfx.EndPass();
    }

    // The buffer of the key with these vertices, written by compute.
    static BufferRef Written(ShaderRef copy, string key, List<float> verts)
    {
        var buffer = Gfx.UseBufferEmpty(key, verts.Count * 4);
        Gfx.Dispatch(copy, verts.Count / 2, 1, 1, [new Binding("src", Gfx.FrameData(verts)), new Binding("dst", buffer)]);
        return buffer;
    }

    // Wait for the result.
    // -2 if it has not arrived
    int Result()
    {
        if (Gfx.PickResult(App.Self) is not { } hit)
        {
            waited++;
            Check.That(waited < 30, $"no pick result in 30 frames at step {step}");
            return -2;
        }
        waited = 0;
        return hit.Draw;
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        phaseFrame++;
        var rect = Gfx.UseShader("test_pick_frame_rect", RectVs, Fs, 1);
        var pull = Gfx.UseShader("test_pick_frame_pull", PullVs, Fs, 1);
        var copy = Gfx.UseComputeShader("test_pick_frame_copy", CopyCs, 1);
        var (w, h) = Gfx.Size();
        if (step == 4)
        {
            Pulled(pull, Gfx.FrameData(center));
            _ = Gfx.FrameData(corner);
        }
        if (step == 5)
        {
            Pulled(pull, Written(copy, "test_pick_frame_resize", center));
            _ = Written(copy, "test_pick_frame_resize", cornerBig);
        }
        if (step != 4 && step != 5) Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        if (step <= 2)
        {
            // The top half is 0, the bottom half is 1 (NDC y is +1 at the top)
            Rect(rect, -1, 0, 1, 1);
            Rect(rect, -1, -1, 1, 0);
        }
        else if (step == 3)
        {
            // phaseFrame 1 is the frame that records the request
            if (phaseFrame == 1)
            {
                Rect(rect, -1, -1, 1, 1);
            }
            else
            {
                Rect(rect, 0.8f, 0.8f, 0.9f, 0.9f);
                Rect(rect, -1, -1, 1, 1);
            }
        }
        else if (step == 6)
        {
            Rect(rect, -1, -1, 1, 1);
        }
        if (step != 4 && step != 5) Gfx.EndPass();

        if (step == 0)
        {
            Gfx.Pick(App.Self, Gfx.MainTex, w / 2, h / 4);
            step = 1;
            phaseFrame = 0;
            return;
        }
        if (step == 1)
        {
            var top = Result();
            if (top == -2)
                return;
            Check.That(top == 0, $"top: draw {top}, want 0");
            Gfx.Pick(App.Self, Gfx.MainTex, w / 2, h * 3 / 4);
            step = 2;
            phaseFrame = 0;
            return;
        }
        if (step == 2)
        {
            var bottom = Result();
            if (bottom == -2)
                return;
            Check.That(bottom == 1, $"bottom: draw {bottom}, want 1");
            // Have the next frame recorded
            Gfx.Pick(App.Self, Gfx.MainTex, w / 2, h / 2);
            step = 3;
            phaseFrame = 0;
            return;
        }
        if (step == 3)
        {
            if (phaseFrame == 1)
            {
                Gfx.Pick(App.Self, Gfx.MainTex, w / 2, h / 2);
                return;
            }
            var later = Result();
            if (later == -2)
                return;
            Check.That(later == 1, $"a request made while recording was answered from the frame it was made in: draw {later}, want 1");
            Gfx.Pick(App.Self, Gfx.MainTex, w / 2, h / 2);
            step = 4;
            phaseFrame = 0;
            return;
        }
        if (step == 4)
        {
            var updated = Result();
            if (updated == -2)
                return;
            Check.That(updated == 0, $"frame data after the draw: draw {updated}, want 0");
            Gfx.Pick(App.Self, Gfx.MainTex, w / 2, h / 2);
            step = 5;
            phaseFrame = 0;
            return;
        }
        if (step == 5)
        {
            var resized = Result();
            if (resized == -2)
                return;
            Check.That(resized == 0, $"a buffer made again after the draw: draw {resized}, want 0");
            Gfx.Pick(App.Self, Gfx.MainTex, -5, h + 5);
            step = 6;
            phaseFrame = 0;
            return;
        }
        var outside = Result();
        if (outside == -2)
            return;
        Check.That(outside == -1, $"a pick outside the target: draw {outside}, want -1");
        Check.Pass();
    }
}
