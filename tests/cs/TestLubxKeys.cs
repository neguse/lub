// lubx components take the key as their first argument and declare resources under that key or key + "/name".
// Checks that using the same component under 2 paths in one app does not conflict, and that the same path refers to the same resource.
// The shaders of SpriteBatch (lubx/sprite/instanced) and of the passes in which Renderer3d makes a picture from pictures (lubx/renderer3d/...) are always
// the same, so all paths share them.
using Lub;
using Lubx;

// A game that has one of each component under one path
class TestLubxKeysGame
{
    public required string Root;
    public required string Fs;
    public required SoundRef Snd;
    public required Mesh3d Mesh;
    public required Atlas Atlas;
    public required SpriteBatch Batch;
    public required Text Text;
    public required MeshText MeshText;
    public required Renderer3d Ren;
    public TextureRef? Target = null;
    Camera cam = new Camera { Eye = new Vec3(0, 1.5f, -4), Target = new Vec3(0, 0, 0) };

    public static TestLubxKeysGame Make(string root, string fs, string font, float gain)
    {
        var itsSnd = Sfx.Synth($"{root}/sfx", 0.01f, 1, (t, u) => gain);
        var mesh = new Mesh3d { Key = $"{root}/mesh" };
        mesh.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
        List<byte> pixels = [];
        for (int i = 0; i < 2 * 2 * 4; i++)
            pixels.Add(255);
        var atlas = new Atlas { Key = $"{root}/atlas" };
        atlas.SetPixels(2, 2, pixels);
        return new TestLubxKeysGame
        {
            Root = root,
            Fs = fs,
            Snd = itsSnd,
            Mesh = mesh,
            Atlas = atlas,
            Batch = new SpriteBatch { Key = $"{root}/batch", LogicalW = 320, LogicalH = 180 },
            Text = new Text { Key = $"{root}/text", Path = font, Px = 16, AtlasSize = 32 },
            MeshText = new MeshText { Key = $"{root}/mesh_text", Path = font, LogicalW = 320, LogicalH = 180 },
            Ren = new Renderer3d { Key = $"{root}/ren" },
        };
    }

    public void Declare(string vsPath)
    {
        _ = Assets.Shader($"{Root}/shader", vsPath, Fs);
        Target = Assets.RenderTarget($"{Root}/rt", 8, 8, GfxPixelFormat.Rgba8);
        Ren.Begin(cam);
        Ren.Draw(Mesh, Mat4.Identity);
        Ren.End();
        Batch.Begin();
        Batch.Quad(Atlas, new Rect(0, 0, 2, 2), 0, 0, 2, 2);
        Text.Draw(Batch, "A", 0, 20);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        Batch.Flush();
        MeshText.Text("A", 10, 100, 48);
        Gfx.EndPass();
    }

    // Asks for a representative of the resources each component declares, and returns how many are alive.
    // The glyph images of Text, the shaders and what is made empty (the textures of Renderer3d) have no version to ask for.
    public int Live()
    {
        int n = 0;
        if (Mesh.Vb is { } vb && Gfx.KeepBuffer($"{Root}/mesh/vb", vb.Version) != null) n++;
        if (Mesh.Ib is { } ib && Gfx.KeepBuffer($"{Root}/mesh/ib", ib.Version) != null) n++;
        if (Gfx.KeepBuffer($"{Root}/mesh_text/v:65", Io.LoadBytes(MeshText.Path).Version) != null) n++;
        if (Gfx.KeepBuffer($"{Root}/batch/quad", 1) != null) n++;
        if (Atlas.Texture is { } texture && Gfx.KeepTexture($"{Root}/atlas", texture.Version) != null) n++;
        return n;
    }

    // Nothing of the components is left.
    // To ask for a resource of another kind is an error, so this ends the frame when one is still there, whatever its version is.
    public void CheckGone()
    {
        List<string> buffers = ["/mesh/vb", "/mesh/ib", "/mesh_text/v:65", "/batch/quad"];
        foreach (var name in buffers) _ = Gfx.KeepTexture($"{Root}{name}", 0);
        List<string> others = ["/atlas", "/text", "/rt", "/ren/hdr", "/mesh_text/shader", "/ren/lit_s"];
        foreach (var name in others) _ = Gfx.KeepBuffer($"{Root}{name}", 0);
    }
}

class TestLubxKeys : IGame
{
    const int sweepFrames = 2;
    const int allResources = 5;
    // Game_b is declared for the last time in frame 2. That frame ends with an error, so the sweep does not count it
    const int goneFrame = 3 + 1 + sweepFrames + 1;
    const string fontPath = "data/fonts/MPLUS1p-subset.ttf";
    const string vsPath = "data/test_dup_binding.vs.slang";
    const string fsPathA = "data/test_dup_binding.fs.slang";
    const string fsPathB = "data/test_buffer_capacity.fs.slang";

    int frame = 0;
    TestLubxKeysGame? a = null;
    TestLubxKeysGame? b = null;
    BufferRef? otherMesh = null;
    TextureRef? otherAtlas = null;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
            ResourceSweepAfterFrames = sweepFrames,
        });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (Assets.Shader("game_a/shader", vsPath, fsPathA) == null || Assets.Shader("game_b/shader", vsPath, fsPathB) == null)
            return;
        frame++;

        if (frame == 1)
        {
            var aNow = TestLubxKeysGame.Make("game_a", fsPathA, fontPath, 0.25f);
            a = aNow;
            var bNow = TestLubxKeysGame.Make("game_b", fsPathB, fontPath, 0.5f);
            b = bNow;
            Check.That(aNow.Snd != bNow.Snd, "two paths must not share a snd");
            aNow.Declare(vsPath);
            bNow.Declare(vsPath);
            Check.That(aNow.Live() == allResources, $"game_a declares everything under its path: {aNow.Live()}");
            Check.That(bNow.Live() == allResources, $"game_b declares everything under its path: {bNow.Live()}");
            otherMesh = bNow.Mesh.Vb;
            otherAtlas = bNow.Atlas.Texture;
            Check.That(aNow.Target != bNow.Target, "two paths must not share a render target");
            Check.That(Gfx.KeepBuffer("game_a/batch/instanced", 0) == null, "a sprite batch must not have a shader of its own");
            Check.Error("the sprite batches of both paths must share one shader", "is a shader");
            _ = Gfx.KeepBuffer("lubx/sprite/instanced", 0);
        }
        else if (frame == 2)
        {
            // Recreating the components of the same path updates the same resources, and other paths do not change
            var aOld = a ?? throw new Exception("no a");
            var bNow = b ?? throw new Exception("no b");
            var aNew = TestLubxKeysGame.Make("game_a", fsPathA, fontPath, 0.25f);
            a = aNew;
            bNow.Declare(vsPath);
            aNew.Declare(vsPath);
            Check.That(aNew.Snd == aOld.Snd, "the same path must return the same snd");
            Check.That(aNew.Mesh.Vb is { } vb && aOld.Mesh.Vb is { } oldVb && vb.Id == oldVb.Id && vb.Version != oldVb.Version,
                "the same path must update the same mesh");
            Check.That(aNew.Atlas.Texture is { } atlas && aOld.Atlas.Texture is { } oldAtlas && atlas.Id == oldAtlas.Id && atlas.Version != oldAtlas.Version,
                "the same path must update the same atlas");
            Check.That(bNow.Mesh.Vb == otherMesh, "another path must keep its mesh");
            Check.That(bNow.Atlas.Texture == otherAtlas, "another path must keep its atlas");
            Check.That(aNew.Target == aOld.Target, "the same path must return the same render target");
            Check.Error("Renderer3d must declare its textures under its path", "is a texture");
            _ = Gfx.KeepBuffer("game_b/ren/hdr", 0);
        }
        else if (frame < goneFrame)
        {
            // Stop declaring only game_b
            var aNow = a ?? throw new Exception("no a");
            aNow.Declare(vsPath);
        }
        else if (frame == goneFrame)
        {
            var aNow = a ?? throw new Exception("no a");
            aNow.Declare(vsPath);
            Check.That(aNow.Live() == allResources, $"the path still declared must stay live: {aNow.Live()}");
            var bNow = b ?? throw new Exception("no b");
            bNow.CheckGone();
        }
        else if (frame == goneFrame + 1)
        {
            Check.Error("the textures of Renderer3d under the path still declared must stay live", "is a texture");
            _ = Gfx.KeepBuffer("game_a/ren/hdr", 0);
        }
        else if (frame == goneFrame + 2)
        {
            Check.Error("two shaders on the same path must conflict", "different sources");
            _ = Assets.Shader("game_a/shader", vsPath, fsPathB);
        }
        else
        {
            Check.Pass();
        }
    }
}
