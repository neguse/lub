/// Drawing with functions of the game. `corner` tells where a corner is and what it passes on, `pixel` tells the color of a pixel from what the three corners passed on, mixed.
/// What is written here is what a draw means. The compiler has the GPU do it.
namespace Lub;

using TinySystem;

/// Where a corner lies on the screen, and what it passes on.
record struct Corner<V>(Vec4 At, V Passed);

/// A pixel that does not lie on its triangle. Depth goes from 0 (near) to 1 (far): Z / W of the place on the screen.
record struct Pixel(Color Color, float Depth);

/// What the compiler made of a function for the GPU: its shader as text, and what the shader reads.
record struct GpuCode(string Key, string Text, List<Vec4> Words, List<TextureRef> Textures, List<BufferRef> Lists);

/// A function for the corners of a draw, as a value: it can be kept and handed on, which a function itself can not. `Gpu.Corners` makes it.
/// What the function reads from around it is read when the value is made.
record struct GpuCorners<V>(GpuCode Code);

/// A function for the pixels of a draw, as a value. `Gpu.Pixels` makes it. So a game hands a library how its things look.
record struct GpuPixels<V>(GpuCode Code);

/// A list that the GPU calculates and keeps. Only a function that runs on the GPU reads it.
/// Buffer has the numbers of the items, one behind the other, so a shader of the game can read it as well. There is room for Most items.
record struct GpuList<T>(BufferRef Buffer, int Most, bool IsCounted, List<T> Items)
{
    /// The item at i.
    public T At(int i) => Items[i];

    /// How many there are.
    public int Count() => Items.Count;
}

static class Gpu
{
    /// The GPU calculates an item for every number below `count`. `key` names the list among the resources of the game. Outside of a pass.
    public static GpuList<T> Fill<T>(string key, int count, Func<int, T> item)
    {
        Split.KeepFill();
        List<T> items = [];
        for (var i = 0; i < count; i++) items.Add(item(i));
        return new GpuList<T>(new BufferRef(0, 0), count, false, items);
    }

    /// The same, but only the items that are there go into the list, in no order. It has room for `most`.
    public static GpuList<T> Collect<T>(string key, int count, int most, Func<int, T?> item) where T : struct
    {
        Split.KeepFill();
        List<T> items = [];
        for (var i = 0; i < count; i++)
            if (items.Count < most && item(i) is { } one) items.Add(one);
        return new GpuList<T>(new BufferRef(0, 0), most, true, items);
    }

    /// `corner` as a value: it tells where the corner with a number is, and what it passes on to the pixels.
    public static GpuCorners<V> Corners<V>(Func<int, Corner<V>> corner)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// The same for a draw of many: `corner` also gets which one of them it is.
    public static GpuCorners<V> ManyCorners<V>(Func<int, int, Corner<V>> corner)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// `pixel` as a value: it tells the color of a pixel from what the three corners passed on, mixed. A pixel for which it gives null stays as it is.
    public static GpuPixels<V> Pixels<V>(Func<V, Color?> pixel)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// The same, but `pixel` also tells how far away the pixel is.
    public static GpuPixels<V> DeepPixels<V>(Func<V, Pixel?> pixel)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// The same for a pass with more targets than one: `pixel` gives a record with a part for each of them, in their order. A part is a Color or a Vec4.
    public static GpuPixels<V> TargetPixels<V, P>(Func<V, P?> pixel) where P : struct
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// For a draw that leaves the colors as they are and only tells how far away things are, as a shadow map needs it. `isThere` tells whether a pixel is drawn.
    public static GpuPixels<V> DepthOnly<V>(Func<V, bool> isThere)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// Draws triangles with functions that are values, `many` times.
    public static void DrawWith<V>(int corners, GpuCorners<V> corner, GpuPixels<V> pixel, DrawOptions options, int many = 1) => Split.Draw(corners, many, corner.Code, pixel.Code, options);

    /// Draws triangles. A pixel for which `pixel` gives null stays as it is.
    public static void Draw<V>(int corners, Func<int, Corner<V>> corner, Func<V, Color?> pixel, DrawOptions options)
    {
        Split.Keep();
        for (var i = 0; i + 2 < corners; i += 3) Picture.Triangle(corner(i), corner(i + 1), corner(i + 2), passed => Dot.Flat(pixel(passed)));
    }

    /// The same, but `pixel` also tells how far away the pixel is. So something else than the triangle can be there.
    public static void DrawDeep<V>(int corners, Func<int, Corner<V>> corner, Func<V, Pixel?> pixel, DrawOptions options)
    {
        Split.Keep();
        for (var i = 0; i + 2 < corners; i += 3) Picture.Triangle(corner(i), corner(i + 1), corner(i + 2), passed => Dot.Deep(pixel(passed)));
    }

    /// The same, `many` times. `corner` also gets which one it is.
    public static void DrawMany<V>(int corners, int many, Func<int, int, Corner<V>> corner, Func<V, Color?> pixel, DrawOptions options)
    {
        Split.Keep();
        for (var k = 0; k < many; k++)
        {
            for (var i = 0; i + 2 < corners; i += 3) Picture.Triangle(corner(i, k), corner(i + 1, k), corner(i + 2, k), passed => Dot.Flat(pixel(passed)));
        }
    }

    /// `DrawMany` with pixels that also tell how far away they are.
    public static void DrawManyDeep<V>(int corners, int many, Func<int, int, Corner<V>> corner, Func<V, Pixel?> pixel, DrawOptions options)
    {
        Split.Keep();
        for (var k = 0; k < many; k++)
        {
            for (var i = 0; i + 2 < corners; i += 3) Picture.Triangle(corner(i, k), corner(i + 1, k), corner(i + 2, k), passed => Dot.Deep(pixel(passed)));
        }
    }

    /// a, b and c mixed: every number by its shares.
    public static V Mix<V>(V a, V b, V c, float ofA, float ofB, float ofC) => a;

    public static Color Sample(TextureRef texture, Vec2 uv) => throw new Exception("only in a function that runs on the GPU");

    /// How much x grows from this pixel to the next one to the right. Only in a function of pixels.
    public static float Ddx(float x) => throw new Exception("only in a function that runs on the GPU");

    /// How much x grows from this pixel to the next one below.
    public static float Ddy(float x) => throw new Exception("only in a function that runs on the GPU");
}

// What a pixel becomes. Without a Depth it lies on its triangle.
record struct Dot(Color Color, float? Depth)
{
    public static Dot? Flat(Color? color) => color is { } there ? new Dot(there, null) : null;
    public static Dot? Deep(Pixel? pixel) => pixel is { } there ? new Dot(there.Color, there.Depth) : null;
}

/// The picture that Gpu.Draw fills when no GPU does it.
static class Picture
{
    static int width = 0;
    static int height = 0;
    static readonly List<Color> colors = [];
    static readonly List<float> depths = [];
    static int version = 0;

    public static void Clear(Color color)
    {
        var (w, h) = Gfx.Size();
        width = w;
        height = h;
        colors.Clear();
        depths.Clear();
        for (var i = 0; i < width * height; i++)
        {
            colors.Add(color);
            depths.Add(1);
        }
    }

    // To the 256th part of a pixel, as a GPU does.
    static float Snap(float x) => Math.Floor(x * 256 + 0.5f) / 256;

    public static void Triangle<V>(Corner<V> a, Corner<V> b, Corner<V> c, Func<V, Dot?> pixel)
    {
        if (a.At.W <= 0 || b.At.W <= 0 || c.At.W <= 0) return;
        var (ax, ay) = (Snap((a.At.X / a.At.W + 1) * 0.5f * width), Snap((1 - a.At.Y / a.At.W) * 0.5f * height));
        var (bx, by) = (Snap((b.At.X / b.At.W + 1) * 0.5f * width), Snap((1 - b.At.Y / b.At.W) * 0.5f * height));
        var (cx, cy) = (Snap((c.At.X / c.At.W + 1) * 0.5f * width), Snap((1 - c.At.Y / c.At.W) * 0.5f * height));
        var area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        // The back of a triangle is not drawn.
        if (area <= 0) return;
        var left = Math.Max((int)Math.Floor(Math.Min(ax, Math.Min(bx, cx))), 0);
        var right = Math.Min((int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))), width);
        var top = Math.Max((int)Math.Floor(Math.Min(ay, Math.Min(by, cy))), 0);
        var bottom = Math.Min((int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))), height);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var (px, py) = (x + 0.5f, y + 0.5f);
                var toA = ((bx - px) * (cy - py) - (by - py) * (cx - px)) / area;
                var toB = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) / area;
                var toC = ((ax - px) * (by - py) - (ay - py) * (bx - px)) / area;
                if (toA < 0 || toB < 0 || toC < 0) continue;
                var depth = toA * a.At.Z / a.At.W + toB * b.At.Z / b.At.W + toC * c.At.Z / c.At.W;
                if (depth < 0 || depth > 1) continue;
                // What is far away takes less of the screen, so the shares follow the depth.
                var (wa, wb, wc) = (toA / a.At.W, toB / b.At.W, toC / c.At.W);
                var all = wa + wb + wc;
                if (pixel(Gpu.Mix(a.Passed, b.Passed, c.Passed, wa / all, wb / all, wc / all)) is not { } dot) continue;
                depth = dot.Depth ?? depth;
                if (depth < 0 || depth > 1 || depth >= depths[y * width + x]) continue;
                depths[y * width + x] = depth;
                colors[y * width + x] = dot.Color;
            }
        }
    }

    static byte Byte(float x) => (byte)(int)(Math.Clamp(x, 0f, 1f) * 255 + 0.5f);

    const string Whole = """
        struct Out { float2 uv : TEXCOORD0; float4 at : SV_Position; };
        [shader("vertex")] Out vs_main(uint i : LUB_VERTEX_ID) { Out o; o.uv = float2(i == 1 ? 2.0 : 0.0, i == 2 ? 2.0 : 0.0); o.at = float4(o.uv.x * 2.0 - 1.0, 1.0 - o.uv.y * 2.0, 0.0, 1.0); return o; }
        """;

    const string Copy = """
        LUB_TEXTURE2D(picture);
        [shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target { return LUB_SAMPLE(picture, uv); }
        """;

    /// Puts the picture on the screen.
    public static void Show()
    {
        List<byte> bytes = [];
        foreach (var color in colors)
        {
            bytes.Add(Byte(color.R));
            bytes.Add(Byte(color.G));
            bytes.Add(Byte(color.B));
            bytes.Add(255);
        }
        version++;
        var texture = Gfx.UseTexture("picture pixels", width, height, GfxPixelFormat.Rgba8, bytes, version, new TextureOptions { Filter = GfxFilter.Nearest });
        Gfx.Draw(Gfx.UseShader("picture", Whole, Copy), 3, [new Binding("picture", texture)], new DrawOptions { Cull = GfxCull.None, Depth = false });
    }
}

/// What the compiler calls in the place of the functions of Gpu that take a function.
static class Split
{
    public static void Draw(int corners, int many, GpuCode corner, GpuCode pixel, DrawOptions options)
    {
        if (corners <= 0 || many <= 0) return;
        List<Binding> bindings = [];
        if (corner.Words.Count > 0) bindings.Add(new Binding("corner words", Gfx.FrameData(corner.Words)));
        if (pixel.Words.Count > 0) bindings.Add(new Binding("pixel words", Gfx.FrameData(pixel.Words)));
        for (var i = 0; i < corner.Textures.Count; i++) bindings.Add(new Binding($"corner texture {i}", There(corner.Textures[i])));
        for (var i = 0; i < pixel.Textures.Count; i++) bindings.Add(new Binding($"pixel texture {i}", There(pixel.Textures[i])));
        for (var i = 0; i < corner.Lists.Count; i++) bindings.Add(new Binding($"corner list {i}", corner.Lists[i]));
        for (var i = 0; i < pixel.Lists.Count; i++) bindings.Add(new Binding($"pixel list {i}", pixel.Lists[i]));
        // Any corners go with any pixels, so the two together name the shader
        Gfx.Draw(Gfx.UseShader($"{corner.Key} + {pixel.Key}", corner.Text, pixel.Text), corners, bindings, options, many);
    }

    // A texture that the game does not have (a `TextureRef?` that is null) is not read, but the shader names it, so something has to stand there.
    static TextureRef There(TextureRef texture) =>
        texture.Id != 0 ? texture : Gfx.UseTextureEmpty("lub/no texture", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });

    // So that the compiler finds what it calls in every program that has a function for the GPU.
    public static void Keep() => Draw(0, 0, new GpuCode("", "", Words(), [], []), new GpuCode("", "", [], [], []), new DrawOptions { });

    // With what the compiler calls to bring a number into the words and to stay inside of a list.
    static List<Vec4> Words() => [new Vec4(Bits.ToFloat(Math.Max(Math.Min(Bits.OfFloat(0), 1), 0)), 0, 0, 0)];

    // How many items there are stands behind the last one that has room
    const string Zero = """
        RWStructuredBuffer<int> items;
        struct Uniforms { int at; };
        ConstantBuffer<Uniforms> u;
        [shader("compute")][numthreads(1, 1, 1)] void cs_main() { items[u.at] = 0; }
        """;

    /// What the compiler calls in the place of Gpu.Fill and Gpu.Collect. An item has `size` numbers.
    public static BufferRef Fill(string key, string shader, string text, int count, int most, int size, bool isSome, int number, List<Vec4> words, List<TextureRef> textures, List<BufferRef> lists)
    {
        var end = Math.Max(most, 1) * size;
        var version = VersionOf(number, count, most, words, textures, lists);
        if (version < 0 && Gfx.KeepBuffer(key, version) is { } same) return same;
        var buffer = version < 0 ? Gfx.UseBufferMade(key, end * 4 + (isSome ? 4 : 0), version) : Gfx.UseBufferEmpty(key, end * 4 + (isSome ? 4 : 0));
        List<Binding> bindings = [new Binding("items", buffer)];
        if (words.Count > 0) bindings.Add(new Binding("item words", Gfx.FrameData(words)));
        for (var i = 0; i < textures.Count; i++) bindings.Add(new Binding($"item texture {i}", There(textures[i])));
        for (var i = 0; i < lists.Count; i++) bindings.Add(new Binding($"item list {i}", lists[i]));
        if (isSome) Gfx.Dispatch(Gfx.UseComputeShader("lub zero", Zero), 1, 1, 1, [new Binding("items", buffer), new Binding("at", Bits.ToFloat(end))]);
        var groups = (Math.Max(count, 0) + 63) / 64;
        Gfx.Dispatch(Gfx.UseComputeShader(shader, text), Math.Min(groups, 65535), (groups + 65534) / 65535, 1, bindings);
        return buffer;
    }

    // The function changes nothing and reads nothing else, so the same shader with the same words and lists gives the same items. Their number comes from
    // these, and is below zero as that of a file. 0 when a texture is among them that a pass draws into.
    static int VersionOf(int number, int count, int most, List<Vec4> words, List<TextureRef> textures, List<BufferRef> lists)
    {
        number = With(With(number, count), most);
        foreach (var four in words) number = With(With(With(With(number, Bits.OfFloat(four.X)), Bits.OfFloat(four.Y)), Bits.OfFloat(four.Z)), Bits.OfFloat(four.W));
        foreach (var texture in textures)
        {
            if (texture.Version == 0) return 0;
            number = With(With(number, texture.Id), texture.Version);
        }
        foreach (var list in lists)
        {
            if (list.Version == 0) return 0;
            number = With(number, list.Version);
        }
        return number | int.MinValue;
    }

    static int With(int number, int more)
    {
        var mixed = (number ^ more) * -1640531527;
        return mixed ^ mixed >>> 15;
    }

    // So that the compiler finds it in every program that has a list of the GPU.
    public static void KeepFill()
    {
        _ = Fill("", "", "", 0, 0, 0, false, 0, Words(), [], []);
    }
}
