/// ゲームの関数で描く。`corner` は三角形の角がどこにあり、何を pixel へ渡すかを、`pixel` は 3 つの角が渡したものを混ぜた値から pixel の色を答える。
/// `corner` が受け取るのは頂点の番号である。`order` が無ければ角の番号がそのまま頂点の番号で、`order` を渡すと、その中の角の番号の所にある番号になる。
/// 同じ番号の頂点の計算を、GPU は使い回せる。`order` は `Gfx.UseIndices` の buffer を持つ list。
/// ここに書いてあるのは、描くことの意味である。compiler が、同じことを GPU にさせる。
namespace Lub;

using TinySystem;

/// 角が画面のどこにあるかと、pixel へ渡すもの。
record struct Corner<V>(Vec4 At, V Passed);

/// 三角形の面の上に無い pixel。Depth は 0 (手前) から 1 (奥) で、画面の上の位置の Z / W。
record struct Pixel(Color Color, float Depth);

/// compiler が GPU の関数から作ったもの。shader の text と、shader が読む値。Version は text から決まる負の番号で、text が違えば違う。
record struct GpuCode(string Key, string Text, int Version, List<float> Words, List<TextureRef> Textures, List<BufferRef> Lists);

/// 角の関数を値にしたもの。関数そのものと違って、変数や field に入れて渡せる。`Gpu.Corners` が作る。
/// 関数が周りから読む値は、この値を作ったときのものが GPU に渡る。
record struct GpuCorners<V>(GpuCode Code);

/// pixel の関数を値にしたもの。`Gpu.Pixels` が作る。ゲームが library に、物の見た目を渡すのに使う。
record struct GpuPixels<V>(GpuCode Code);

/// GPU が計算して持っている list。GPU で動く関数だけが読める。
/// Buffer には item の数が順に並んでいるので、ゲームの shader からも読める。Most 個まで入る。
record struct GpuList<T>(BufferRef Buffer, int Most, bool IsCounted, List<T> Items)
{
    /// i 番目の item。
    public T At(int i) => Items[i];

    /// item の数。
    public int Count() => Items.Count;
}

static class Gpu
{
    /// `count` より小さい番号ごとに、GPU が item を計算する。`key` は、ゲームの resource の中での list の名前。pass の外で呼ぶ。
    public static GpuList<T> Fill<T>(string key, int count, Func<int, T> item)
    {
        Split.KeepFill();
        List<T> items = [];
        for (var i = 0; i < count; i++) items.Add(item(i));
        return new GpuList<T>(new BufferRef(0, 0), count, false, items);
    }

    /// 同じだが、`item` が null でない答えを返したものだけが、順を決めずに list に入る。`most` 個まで入る。
    public static GpuList<T> Collect<T>(string key, int count, int most, Func<int, T?> item) where T : struct
    {
        Split.KeepFill();
        List<T> items = [];
        for (var i = 0; i < count; i++)
            if (items.Count < most && item(i) is { } one) items.Add(one);
        return new GpuList<T>(new BufferRef(0, 0), most, true, items);
    }

    /// `corner` を値にする。`corner` は、番号の角がどこにあり、pixel へ何を渡すかを答える。
    public static GpuCorners<V> Corners<V>(Func<int, Corner<V>> corner)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// いくつも描くときの `corner` を値にする。`corner` は、何個目かも受け取る。
    public static GpuCorners<V> ManyCorners<V>(Func<int, int, Corner<V>> corner)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// `pixel` を値にする。`pixel` は、3 つの角が渡したものを混ぜた値から、pixel の色を答える。null を答えた pixel は、前のまま残る。
    public static GpuPixels<V> Pixels<V>(Func<V, Color?> pixel)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// 同じだが、`pixel` は pixel の depth も答える。
    public static GpuPixels<V> DeepPixels<V>(Func<V, Pixel?> pixel)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// target がいくつもある pass のための `pixel` を値にする。`pixel` は、target ごとの色を部品に持つ record を答える。部品は `Color` か `Vec4` で、target の順に並べる。
    public static GpuPixels<V> TargetPixels<V, P>(Func<V, P?> pixel) where P : struct
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// 色を前のまま残して、depth だけを書く draw のための値。shadow map に使う。`isThere` は、その pixel を描くかを答える。
    public static GpuPixels<V> DepthOnly<V>(Func<V, bool> isThere)
    {
        Split.Keep();
        throw new Exception("only the compiler of tcs makes a function for the GPU");
    }

    /// 値にした関数で三角形を描く。`many` は描く回数。
    public static void DrawWith<V>(int corners, GpuCorners<V> corner, GpuPixels<V> pixel, DrawOptions options, int many = 1, GpuList<int>? order = null) =>
        Split.Draw(corners, many, corner.Code, pixel.Code, options, order);

    /// 三角形を描く。`pixel` が null を答えた pixel は、前のまま残る。
    public static void Draw<V>(int corners, Func<int, Corner<V>> corner, Func<V, Color?> pixel, DrawOptions options, GpuList<int>? order = null)
    {
        Split.Keep();
        for (var i = 0; i + 2 < corners; i += 3)
            Picture.Triangle(corner(Vertex(order, i)), corner(Vertex(order, i + 1)), corner(Vertex(order, i + 2)), passed => Dot.Flat(pixel(passed)));
    }

    /// 同じだが、`pixel` は pixel の depth も答える。三角形の面と違う形を描ける。
    public static void DrawDeep<V>(int corners, Func<int, Corner<V>> corner, Func<V, Pixel?> pixel, DrawOptions options, GpuList<int>? order = null)
    {
        Split.Keep();
        for (var i = 0; i + 2 < corners; i += 3)
            Picture.Triangle(corner(Vertex(order, i)), corner(Vertex(order, i + 1)), corner(Vertex(order, i + 2)), passed => Dot.Deep(pixel(passed)));
    }

    /// 同じものを `many` 回描く。`corner` は、何個目かも受け取る。
    public static void DrawMany<V>(int corners, int many, Func<int, int, Corner<V>> corner, Func<V, Color?> pixel, DrawOptions options, GpuList<int>? order = null)
    {
        Split.Keep();
        for (var k = 0; k < many; k++)
        {
            for (var i = 0; i + 2 < corners; i += 3)
                Picture.Triangle(corner(Vertex(order, i), k), corner(Vertex(order, i + 1), k), corner(Vertex(order, i + 2), k), passed => Dot.Flat(pixel(passed)));
        }
    }

    /// depth も答える `pixel` で、`many` 回描く。
    public static void DrawManyDeep<V>(int corners, int many, Func<int, int, Corner<V>> corner, Func<V, Pixel?> pixel, DrawOptions options, GpuList<int>? order = null)
    {
        Split.Keep();
        for (var k = 0; k < many; k++)
        {
            for (var i = 0; i + 2 < corners; i += 3)
                Picture.Triangle(corner(Vertex(order, i), k), corner(Vertex(order, i + 1), k), corner(Vertex(order, i + 2), k), passed => Dot.Deep(pixel(passed)));
        }
    }

    // The number of the vertex that a corner is.
    static int Vertex(GpuList<int>? order, int corner) => order is { } listed ? listed.At(corner) : corner;

    /// a、b、c を、それぞれの割合で混ぜる。
    public static V Mix<V>(V a, V b, V c, float ofA, float ofB, float ofC) => a;

    /// texture の uv の所の色。GPU で動く関数の中でだけ呼べる。
    public static Color Sample(TextureRef texture, Vec2 uv) => throw new Exception("only in a function that runs on the GPU");

    /// x が、右隣の pixel までにどれだけ増えるか。pixel の関数の中でだけ呼べる。
    public static float Ddx(float x) => throw new Exception("only in a function that runs on the GPU");

    /// x が、下隣の pixel までにどれだけ増えるか。pixel の関数の中でだけ呼べる。
    public static float Ddy(float x) => throw new Exception("only in a function that runs on the GPU");
}

// What a pixel becomes. Without a Depth it lies on its triangle.
record struct Dot(Color Color, float? Depth)
{
    public static Dot? Flat(Color? color) => color is { } there ? new Dot(there, null) : null;
    public static Dot? Deep(Pixel? pixel) => pixel is { } there ? new Dot(there.Color, there.Depth) : null;
}

/// GPU が描かないときに、`Gpu.Draw` が描き込む絵。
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

    /// 絵を画面に出す。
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

// What the compiler calls in the place of the functions of Gpu that take a function.
static class Split
{
    public static void Draw(int corners, int many, GpuCode corner, GpuCode pixel, DrawOptions options, GpuList<int>? order)
    {
        if (corners <= 0 || many <= 0) return;
        List<Binding> bindings = [];
        // What makes Gfx.Draw give the numbers of the list to the shader, in the place of those of the corners
        if (order is { } listed) bindings.Add(new Binding("indices", listed.Buffer));
        if (corner.Words.Count > 0) bindings.Add(new Binding("corner_words", Gfx.FrameData(corner.Words)));
        if (pixel.Words.Count > 0) bindings.Add(new Binding("pixel_words", Gfx.FrameData(pixel.Words)));
        for (var i = 0; i < corner.Textures.Count; i++) bindings.Add(new Binding($"corner_texture_{i}", There(corner.Textures[i])));
        for (var i = 0; i < pixel.Textures.Count; i++) bindings.Add(new Binding($"pixel_texture_{i}", There(pixel.Textures[i])));
        for (var i = 0; i < corner.Lists.Count; i++) bindings.Add(new Binding($"corner_list_{i}", corner.Lists[i]));
        for (var i = 0; i < pixel.Lists.Count; i++) bindings.Add(new Binding($"pixel_list_{i}", pixel.Lists[i]));
        // Any corners go with any pixels, so the two together name the shader, and its version comes from both
        var version = With(corner.Version, pixel.Version) | int.MinValue;
        Gfx.Draw(Gfx.UseShaderMade($"{corner.Key} + {pixel.Key}", corner.Text, pixel.Text, version), corners, bindings, options, many);
    }

    // A texture that the game does not have (a `TextureRef?` that is null) is not read, but the shader names it, so something has to stand there.
    static TextureRef There(TextureRef texture) =>
        texture.Id != 0 ? texture : Gfx.UseTextureEmpty("lub/no texture", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });

    // So that the compiler finds what it calls in every program that has a function for the GPU.
    public static void Keep() => Draw(0, 0, new GpuCode("", "", 0, Words(), [], []), new GpuCode("", "", 0, [], [], []), new DrawOptions { }, null);

    // With what the compiler calls to bring a number into the words and to stay inside of a list.
    static List<float> Words() => [Bits.ToFloat(Math.Max(Math.Min(Bits.OfFloat(0), 1), 0))];

    // How many items there are stands behind the last one that has room
    const string Zero = """
        RWStructuredBuffer<int> items;
        struct Uniforms { int at; };
        ConstantBuffer<Uniforms> u;
        [shader("compute")][numthreads(1, 1, 1)] void cs_main() { items[u.at] = 0; }
        """;

    // What the compiler calls in the place of Gpu.Fill and Gpu.Collect. An item has `size` numbers, and `number` is the version of the text.
    public static BufferRef Fill(string key, string shader, string text, int count, int most, int size, bool isSome, int number, List<float> words, List<TextureRef> textures, List<BufferRef> lists)
    {
        var end = Math.Max(most, 1) * size;
        var version = VersionOf(number, count, most, words, textures, lists);
        if (version < 0 && Gfx.KeepBuffer(key, version) is { } same) return same;
        var buffer = version < 0 ? Gfx.UseBufferMade(key, end * 4 + (isSome ? 4 : 0), version) : Gfx.UseBufferEmpty(key, end * 4 + (isSome ? 4 : 0));
        List<Binding> bindings = [new Binding("items", buffer)];
        if (words.Count > 0) bindings.Add(new Binding("item_words", Gfx.FrameData(words)));
        for (var i = 0; i < textures.Count; i++) bindings.Add(new Binding($"item_texture_{i}", There(textures[i])));
        for (var i = 0; i < lists.Count; i++) bindings.Add(new Binding($"item_list_{i}", lists[i]));
        if (isSome) Gfx.Dispatch(Gfx.UseComputeShader("lub zero", Zero), 1, 1, 1, [new Binding("items", buffer), new Binding("at", Bits.ToFloat(end))]);
        var groups = (Math.Max(count, 0) + 63) / 64;
        Gfx.Dispatch(Gfx.UseComputeShaderMade(shader, text, number), Math.Min(groups, 65535), (groups + 65534) / 65535, 1, bindings);
        return buffer;
    }

    // The function changes nothing and reads nothing else, so the same shader with the same words and lists gives the same items. Their number comes from
    // these, and is below zero as that of a file. 0 when a texture is among them that a pass draws into. What lies beside a bool or a byte in the items
    // of a list counts too: then the same values can have another number, and are calculated once more.
    static int VersionOf(int number, int count, int most, List<float> words, List<TextureRef> textures, List<BufferRef> lists)
    {
        number = With(With(number, count), most);
        foreach (var word in words) number = With(number, Bits.OfFloat(word));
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
