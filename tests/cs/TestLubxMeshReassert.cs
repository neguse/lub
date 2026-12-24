// Checks that Lubx.Mesh3d and MeshText reassert their GPU buffers every frame.
// Makes ResourceSweepAfterFrames small, and checks that drawing the same mesh and glyphs for longer than the sweep period does not cause stale handle errors.
// Then lets only the cube be swept by not drawing it for longer than the sweep period, and also checks that Mesh3d recreates the buffers from the vertices and indices it kept.
using Lub;
using Lubx;

class TestLubxMeshReassert : IGame
{
    const int SweepFrames = 2;
    const int Frames = 8;
    // Number of frames in which the cube is not drawn (longer than the sweep period)
    const int IdleFrames = SweepFrames + 2;
    const string FontPath = "data/fonts/MPLUS1p-subset.ttf";

    int frame = 0;
    Renderer3d ren = new Renderer3d { Key = "mesh_reassert" };
    Mesh3d cube = new Mesh3d { Key = "mesh_reassert_cube" };
    MeshText text = new MeshText { Key = "mesh_reassert_text", Path = FontPath, LogicalW = 320, LogicalH = 180 };
    Camera cam = new Camera { Eye = new Vec3(0, 1.5f, -4), Target = new Vec3(0, 0, 0) };
    int cubeVersion = 0;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
            ResourceSweepAfterFrames = SweepFrames,
        });
        cube.SetParts([Shapes.Box(Vec3.Zero, Vec3.One, Color.White)]);
    }

    void Draw(bool withCube)
    {
        ren.Begin(cam);
        if (withCube)
            ren.Draw(cube, Mat4.Identity);
        ren.End();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        text.Text("Ab", 10, 100, 48);
        Gfx.EndPass();
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame == 1)
        {
            Check.That(cube.Ready() && cube.Vb == null, "the shape of Init must be ready, and nothing of it on the GPU");
            cube.Ensure();
            var vb = cube.Vb ?? throw new Exception("no vb");
            cubeVersion = vb.Version;
        }
        else if (frame == Frames)
        {
            // If it was not reasserted, the draw after the sweep would use a stale handle.
            // To ask with KeepBuffer keeps a buffer, too, so the question comes only once, long after the first sweep.
            Check.That(Gfx.KeepBuffer("mesh_reassert_cube/vb", cubeVersion) != null, "cube vb was swept");
            Check.That(Gfx.KeepBuffer("mesh_reassert_text/v:65", Io.LoadBytes(FontPath).Version) != null, "glyph vb was swept");
        }
        else if (frame == Frames + IdleFrames + 1)
        {
            // KeepTexture would be an error if the buffer was still there
            Check.That(Gfx.KeepTexture("mesh_reassert_cube/vb", 0) == null, "cube vb was not swept while the cube was not drawn");
            Check.That(Gfx.KeepTexture("mesh_reassert_cube/ib", 0) == null, "cube ib was not swept while the cube was not drawn");
            cube.Ensure();
            Check.That(Gfx.KeepBuffer("mesh_reassert_cube/vb", cubeVersion) != null, "cube vb was not made again");
            Check.That(Gfx.KeepBuffer("mesh_reassert_cube/ib", cubeVersion) != null, "cube ib was not made again");
        }
        Draw(frame <= Frames || frame > Frames + IdleFrames);
        if (frame == Frames + IdleFrames + 1)
            Check.Pass();
    }
}
