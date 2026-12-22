// A range of FrameData can only be used within its frame, and passing it to a draw / dispatch in the next frame is an error.
// Even in the frame after one that ended with an error, old ranges stay old and recreated ranges can be used.
using Lub;

class TestFrameBufferErrors : IGame
{
    List<Binding> kept = [];
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static List<float> Red()
    {
        return [1, 0, 0, 1];
    }

    static void Draw(ShaderRef sh, List<Binding> b)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 6, b, new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var vsFile = Io.LoadText("data/test_buffer_recording_order.vs.slang");
        var fsFile = Io.LoadText("data/test_buffer_recording_order.fs.slang");
        var csFile = Io.LoadText("data/test_frame_buffer_write.cs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs || csFile.Text is not { } cs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        frame++;
        BindingsTestUtil.Set(kept, "side", new Vec4(0, 0, 0, 0));
        switch (frame)
        {
            case 1:
                BindingsTestUtil.Set(kept, "col", Gfx.FrameData(Red()));
                Draw(sh, kept);
                break;
            case 2:
                Check.Error("a range of an earlier frame must fail", "earlier frame");
                Draw(sh, kept);
                break;
            case 3:
                // Even in the frame after one that ended with an error, a range from the previous frame cannot be used.
                Check.Error("a range must stay invalid after a failed frame", "earlier frame");
                Draw(sh, kept);
                break;
            case 4:
                BindingsTestUtil.Set(kept, "col", Gfx.FrameData(Red()));
                Draw(sh, kept);
                break;
            case 5:
                {
                    var col = Gfx.FrameData(Red());
                    Check.Error("a shader that writes the buffer must fail", "read-only");
                    Gfx.Dispatch(shC, 1, 1, 1, [new Binding("col", col)]);
                    break;
                }
            case 6:
                BindingsTestUtil.Set(kept, "col", Gfx.FrameData([1f, 0, 0]));
                Check.Error("a size that is not a multiple of the element must fail", "multiple");
                Draw(sh, kept);
                break;
            case 7:
                List<float> empty = [];
                Check.Error("empty data must fail", "empty data");
                _ = Gfx.FrameData(empty);
                break;
            case 8:
                BindingsTestUtil.Set(kept, "col", Gfx.FrameData(Red()));
                BindingsTestUtil.Set(kept, "indices", Gfx.FrameData(Red()));
                Check.Error("a range of FrameData as indices must fail", "'indices' must be made by UseIndices or FrameIndices");
                Draw(sh, kept);
                break;
            default:
                Check.Pass();
                break;
        }
    }
}
