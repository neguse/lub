// One shader drawn with every kind of state that a draw and its targets have, all in one frame: how the corners are joined, which side of a triangle is left
// out, depth, blending, and how many targets there are and in which formats.
// A backend may share what it made of the shader between these draws. If it shares over a state that matters, one of them looks like another.
// Each draw fills a cell of 8 x 8 pixels. Its corners are the centers of the pixels (1, 1), (6, 1), (1, 6) and (6, 6) of the cell.
// What was drawn into other targets is copied into cells of its own.
using Lub;

// The pixel (X, Y) of the cell has to be Want.
record struct Look(string What, int Cell, int X, int Y, Color Want);

class TestDrawStates : IGame
{
    const string Vs = """
        struct Place {
          float4 place; // The cell, the number of cells, the depth
        };
        ConstantBuffer<Place> p;
        static const float2 corners[4] = {float2(1.5, 1.5), float2(6.5, 1.5), float2(1.5, 6.5), float2(6.5, 6.5)};
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 at = float2(p.place.x * 8.0 + corners[vid].x, corners[vid].y) / float2(p.place.y * 8.0, 8.0);
          return float4(at.x * 2.0 - 1.0, 1.0 - at.y * 2.0, p.place.z, 1.0);
        }
        """;
    // The second target gets the color backwards
    const string Fs = """
        struct Paint {
          float4 color;
        };
        ConstantBuffer<Paint> p;
        struct Colors {
          float4 first : SV_Target0;
          float4 second : SV_Target1;
        };
        [shader("fragment")] Colors fs_main() {
          Colors colors;
          colors.first = p.color;
          colors.second = p.color.bgra;
          return colors;
        }
        """;
    const string CopyFs = """
        LUB_TEXTURE2D(from);
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(LUB_SAMPLE(from, float2(0.5, 0.5)).rgb, 1.0); }
        """;

    static readonly Color None = new Color(0, 0, 0);
    static readonly Color Red = new Color(1, 0, 0);
    static readonly Color Green = new Color(0, 1, 0);
    static readonly Color Dim = new Color(0.2f, 0.4f, 0.6f);
    static readonly List<GfxPixelFormat> DepthFormats = [GfxPixelFormat.Depth16, GfxPixelFormat.Depth24Stencil8, GfxPixelFormat.Depth32f];
    static readonly DrawOptions Strip = new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false };
    static readonly DrawOptions DepthStrip = new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None };

    // The first triangle has the pixel (3, 3), and only the second one of a strip has (5, 5). The line between the first two corners goes through (4, 1), and
    // the one from the second to the third corner through (4, 3).
    static readonly List<Look> looks = [
        new Look("a triangle", 0, 3, 3, Red), new Look("a triangle", 0, 5, 5, None),
        new Look("a triangle strip", 1, 3, 3, Red), new Look("a triangle strip", 1, 5, 5, Red),
        new Look("two lines", 2, 4, 1, Red), new Look("two lines", 2, 4, 3, None), new Look("two lines", 2, 3, 3, None),
        new Look("a line strip", 3, 4, 1, Red), new Look("a line strip", 3, 4, 3, Red), new Look("a line strip", 3, 3, 3, None),
        new Look("Cull.Back", 4, 3, 3, Red),
        new Look("Cull.Front", 5, 3, 3, None),
        new Look("behind", 6, 3, 3, Red),
        new Look("behind, and Depth is false", 7, 3, 3, Green),
        new Look("behind what is in front", 8, 3, 3, Green),
        new Look("behind what is in front, and DepthWrite was false", 9, 3, 3, Dim),
        new Look("behind what is in front, and Depth was false", 10, 3, 3, Dim),
        new Look("no blend", 11, 3, 3, Dim),
        new Look("Blends.Additive", 12, 3, 3, new Color(1, 0.4f, 0.6f)),
        new Look("Blends.Multiply", 13, 3, 3, new Color(0.2f, 0, 0)),
        new Look("the first of two targets", 14, 3, 3, Dim),
        new Look("the second of two targets", 15, 3, 3, new Color(0.6f, 0.4f, 0.2f)),
        new Look("a target with one number, and no depth", 16, 3, 3, new Color(0.2f, 0, 0)),
        new Look("behind in Depth16", 17, 3, 3, Dim),
        new Look("behind in Depth24Stencil8", 18, 3, 3, Dim),
        new Look("behind in Depth32f", 19, 3, 3, Dim),
    ];
    const int Cells = 20;

    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static TextureRef Target(string key, int cells, GfxPixelFormat format) =>
        Gfx.UseTextureEmpty(key, cells * 8, 8, format, new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

    static void Draw(int cell, int cells, float z, Color color, DrawOptions options, int corners = 4)
    {
        Gfx.Draw(Gfx.UseShader("shader", Vs, Fs), corners, [new Binding("place", new Vec4(cell, cells, z, 0)), new Binding("color", color)], options);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "the picture never came");

        var picture = Target("picture", Cells, GfxPixelFormat.Rgba8);
        Gfx.BeginPass(new PassOptions { Target = picture, DepthTarget = Target("depth", Cells, GfxPixelFormat.Depth32f), ClearColor = None });
        Draw(0, Cells, 0, Red, new DrawOptions { Cull = GfxCull.None, Depth = false }, 3);
        Draw(1, Cells, 0, Red, Strip);
        Draw(2, Cells, 0, Red, new DrawOptions { Primitive = GfxPrimitive.Lines, Cull = GfxCull.None, Depth = false });
        Draw(3, Cells, 0, Red, new DrawOptions { Primitive = GfxPrimitive.LineStrip, Cull = GfxCull.None, Depth = false });
        Draw(4, Cells, 0, Red, new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.Back, Depth = false });
        Draw(5, Cells, 0, Red, new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.Front, Depth = false });
        for (var cell = 6; cell <= 10; cell++) Draw(cell, Cells, 0.5f, Red, DepthStrip);
        Draw(6, Cells, 0.7f, Green, DepthStrip);
        Draw(7, Cells, 0.7f, Green, Strip);
        Draw(8, Cells, 0.3f, Green, DepthStrip);
        Draw(9, Cells, 0.3f, Green, new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, DepthWrite = false });
        Draw(10, Cells, 0.3f, Green, Strip);
        for (var cell = 8; cell <= 10; cell++) Draw(cell, Cells, 0.4f, Dim, DepthStrip);
        for (var cell = 11; cell <= 13; cell++) Draw(cell, Cells, 0, Red, Strip);
        Draw(11, Cells, 0, Dim, Strip);
        Draw(12, Cells, 0, Dim, new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false, Blend = Blends.Additive });
        Draw(13, Cells, 0, Dim, new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false, Blend = Blends.Multiply });
        Gfx.EndPass();

        List<TextureRef> others = [Target("first", 1, GfxPixelFormat.Rgba16f), Target("second", 1, GfxPixelFormat.Rgba8), Target("one", 1, GfxPixelFormat.R8)];
        Gfx.BeginPass(new PassOptions { Target = others[0], ExtraTargets = [new ColorTarget(others[1], None)], ClearColor = None });
        Draw(0, 1, 0, Dim, Strip);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = others[2], ClearColor = None });
        Draw(0, 1, 0, Dim, DepthStrip);
        Gfx.EndPass();
        foreach (var format in DepthFormats)
        {
            var target = Target($"{format}", 1, GfxPixelFormat.Rgba8);
            Gfx.BeginPass(new PassOptions { Target = target, DepthTarget = Target($"{format} depth", 1, format), ClearColor = None });
            Draw(0, 1, 0.5f, Dim, DepthStrip);
            Draw(0, 1, 0.7f, Red, DepthStrip);
            Gfx.EndPass();
            others.Add(target);
        }
        var copy = Gfx.UseShader("copy", Vs, CopyFs);
        Gfx.BeginPass(new PassOptions { Target = picture, Load = GfxLoadAction.Load });
        for (var i = 0; i < others.Count; i++)
            Gfx.Draw(copy, 4, [new Binding("place", new Vec4(14 + i, Cells, 0, 0)), new Binding("from", others[i])], Strip);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (frame == 1) Gfx.RequestRead("picture", picture, 1);
        if (Gfx.TakeRead("picture") is not { } read) return;
        foreach (var look in looks)
        {
            var at = look.Y * read.Stride + (look.Cell * 8 + look.X) * 4;
            var want = look.Want;
            Check.That(BindingsTestUtil.Is(read.Pixels, at, Byte(want.R), Byte(want.G), Byte(want.B)),
                $"{look.What}: ({look.X}, {look.Y}) is ({read.Pixels.At(at)}, {read.Pixels.At(at + 1)}, {read.Pixels.At(at + 2)}), want ({Byte(want.R)}, {Byte(want.G)}, {Byte(want.B)})");
        }
        Check.Pass();
    }

    static int Byte(float value) => (int)(value * 255 + 0.5f);
}
