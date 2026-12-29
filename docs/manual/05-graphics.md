# 描画とシェーダ

`Gfx` は、自分で書いたシェーダを GPU で動かして描く API である。ゲームは毎フレーム、シェーダとデータを宣言し、描き先を決め、シェーダに値を渡して描く。
スプライト、文字、3D の物を描くだけなら、シェーダを書かなくても Lubx API で足りる ([Lub API と Lubx API](10-lub-and-lubx.md))。このページは、自分のシェーダで描くときに読む。

## 三角形を描く

回る三角形を描くゲームの全部である。

```csharp
using Lub;
using Lubx;

record struct Vertex(Vec3 Position, float Pad, Color Color);

class Game : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.5f, 0), 0, new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.5f, -0.5f, 0), 0, new Color(0, 1, 0)),
        new Vertex(new Vec3(0.5f, -0.5f, 0), 0, new Color(0, 0, 1)),
    ];

    float angle = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        angle += dt;
        if (Assets.Shader("triangle", "data/triangle.vs.slang", "data/triangle.fs.slang") is not { } shader) return;

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.Draw(shader, 3,
            [new Binding("verts", Gfx.FrameData(Triangle)), new Binding("turn", Mat4.RotateZ(angle))],
            new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
```

`data/triangle.vs.slang` は頂点ごとに、`data/triangle.fs.slang` は塗る画素ごとに動く。シェーダは [Slang](https://shader-slang.org/) で書く。

```slang
struct Vertex {
  float3 position;
  float pad;
  float4 color;
};
StructuredBuffer<Vertex> verts;

struct Uniforms {
  float4x4 turn;
};
ConstantBuffer<Uniforms> uniforms;

struct Output {
  float4 color : COLOR;
  float4 position : SV_Position;
};

[shader("vertex")] Output vs_main(uint index : LUB_VERTEX_ID) {
  Vertex v = verts[index];
  Output o;
  o.color = v.color;
  o.position = mul(uniforms.turn, float4(v.position, 1.0));
  return o;
}
```

```slang
struct Input {
  float4 color : COLOR;
};

[shader("fragment")] float4 fs_main(Input i) : SV_Target { return i.color; }
```

C# とシェーダは、名前でつながる。`new Binding("verts", …)` はシェーダの `verts` に、`new Binding("turn", …)` は `ConstantBuffer` の中の `turn` に入る。
頂点は、シェーダが `StructuredBuffer` から自分で読む。`record struct` は書いた順にそのまま渡るので、シェーダの `struct` を同じ並びで書く。

## 資源と `version`

シェーダ、バッファ、テクスチャは、名前 (`key`) と中身で宣言する。

シェーダの中身はソースである。前と同じソースなら GPU にあるものが使われ、違えばコンパイルし直される。ファイルに書いても、コードの中の文字列に書いても、保存すれば新しいシェーダで描かれる。

バッファとテクスチャの中身は大きいので、`version` という中身の番号も渡す。前と同じ番号なら GPU にあるものが使われ、違えば渡した中身で作り直される。

| 中身 | 渡し方 | `version` |
| --- | --- | --- |
| ファイル | `Io` や `Png` で読んで渡す | 読んだ結果の `Version` |
| コードで作る大きなデータ | `Gfx.UseBuffer`、`Gfx.UseIndices`、`Gfx.UseTexture` | 中身を変えるたびに変える番号 |
| 小さいデータ、毎フレーム変わるデータ | `Gfx.FrameData`、`Gfx.FrameIndices` | 要らない |

GPU にあるものは、ホットリロードしても残る。`version` が同じなら、コードの中の頂点を書き換えて保存しても、描かれるのは前のままである。手で書いた頂点を `Gfx.FrameData` で渡せば、保存してすぐに変わる。

`App.Restart` で始めからやり直すと、ゲームの数える番号も始めに戻り、前と同じ番号がほかの中身に付く。そこで lub は前の番号を忘れ、次に宣言したときに、渡された中身を GPU に送り直す。`Io` や `Png` の `Version` はファイルの中身から決まる負の番号なので、忘れずに使い続ける。自分で数える番号は 0 から上にする。

作るのに時間のかかるデータは、残っているかを先に尋ねると、作るのが 1 回で済む。

```csharp members
int version = 1;

BufferRef Terrain() => Gfx.KeepBuffer("terrain", version) ?? Gfx.UseBuffer("terrain", MakeTerrain(), version);

List<Vec4> MakeTerrain()
{
    List<Vec4> points = [];
    for (var i = 0; i < 100_000; i++) points.Add(new Vec4(i % 300, Math.Sin(i * 0.1f), i / 300, 1));
    return points;
}
```

- 同じフレームに、同じ `key` のバッファを違う `version` で、またはシェーダを違うソースで宣言すると、エラーになる。
- 書き換えたシェーダがコンパイルできなければ、理由がログに出て、前のシェーダのまま描かれる。前のシェーダが無ければ、エラーになる。

## 毎フレーム変わるデータ (`Gfx.FrameData`)

`Gfx.FrameData` は、渡した `List` をこのフレームの間だけ GPU に置く。`key` が無く、呼ぶたびに別の場所に置かれるので、draw ごとに違うデータを渡せる。

```csharp
using Lub;

record struct Star(Vec2 Position, float Size, float Brightness);

class Sky
{
    List<Star> stars = [new Star(new Vec2(0.2f, 0.1f), 0.01f, 1), new Star(new Vec2(-0.4f, 0.6f), 0.02f, 0.5f)];

    public void Draw(ShaderRef shader) =>
        Gfx.Draw(shader, 6, [new Binding("stars", Gfx.FrameData(stars))], new DrawOptions { Depth = false }, stars.Count);
}
```

最後の引数は、同じものを描く数である。シェーダは `LUB_INSTANCE_ID` で、何個目を描いているかを知る。
1 回に渡せるのは 128 MiB までで、コンピュートシェーダが書き込むバッファには使えない。

## 描き先 (pass)

`Gfx.BeginPass` から `Gfx.EndPass` までの間に描いたものが、`PassOptions` の描き先に入る。

| 描き先 | 書き方 |
| --- | --- |
| 画面 | `Target = Gfx.MainTex` |
| テクスチャ | `Target` に `Assets.RenderTarget(…)`。後の pass で、シェーダに渡して読める |
| 同時に何枚か | 2 枚目からを `ExtraTargets` に並べる。シェーダは `SV_Target1`、`SV_Target2` に書く |
| 深度だけ | `Target` を書かず、`DepthTarget` に深度のテクスチャを渡す |

次の例は、小さなテクスチャに描いてから、それを画面いっぱいに広げる。絵から次の絵を作るには、描き先の全部を自分の fragment shader で塗る `Fill` (Lubx API) を使う。

```csharp members
Fill copy = new Fill { Key = "copy", Path = "data/copy.fs.slang" };

void DrawLowResolution(ShaderRef scene)
{
    var small = Assets.RenderTarget("small", 320, 180, GfxPixelFormat.Rgba8, GfxFilter.Nearest);
    var depth = Assets.RenderTarget("small_depth", 320, 180, GfxPixelFormat.Depth32f);

    Gfx.BeginPass(new PassOptions { Target = small, DepthTarget = depth });
    Gfx.Draw(scene, 36, [], new DrawOptions { });
    Gfx.EndPass();

    copy.Draw(Gfx.MainTex, [new Binding("picture", small)]);
}
```

`data/copy.fs.slang` は、描き先の画素ごとに 1 回動く。受け取る `uv` は、描き先の左上が (0, 0)、右下が (1, 1) で、テクスチャの uv と同じ向きである。だから同じ `uv` で読めば、どのグラフィックスバックエンドでも、描いた絵がそのままの向きで出る。

```hlsl
LUB_TEXTURE2D(picture);

[shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target {
  return LUB_SAMPLE(picture, uv);
}
```

画面はいつも自分の深度を持つ。テクスチャに描くときは、物の前後を見るなら `DepthTarget` も渡す。
pass は始めに描き先を塗りつぶす。同じフレームに描いたものへ描き足すときは、`Load = GfxLoadAction.Load` にする。

## 描き方の設定 (`DrawOptions`)

何も書かなければ、不透明な三角形を、裏向きのものを除いて、奥行きを比べながら描く。

- 半透明にするには `Blend = Blends.Alpha` を渡す。足し合わせる `Blends.Additive`、掛け合わせる `Blends.Multiply` もある。
- 裏向きの三角形も描くには `Cull = GfxCull.None` にする。
- 2D のように描いた順に重ねるときは `Depth = false` にする。半透明の物を描くときに、奥行きは見るが書かないなら `DepthWrite = false` にする。
- `indices` という名前のバッファを渡すと、頂点の番号の列として使われる。`Gfx.Draw` に渡す数は、番号の数になる。

シェーダが宣言した uniform は、全部渡す。足りない名前、シェーダに無い名前、大きさの違う値があると、その名前を並べたエラーになる。
配列と行列の uniform には、値を間を空けずに並べた `List<float>` を渡す。行列は行ごとに並べ、`column_major` を付けた行列だけは列ごとに並べる。

## コンピュートシェーダ

`Gfx.Dispatch` は、描く代わりに計算だけをするシェーダを動かす。pass の外で呼ぶ。結果はバッファかテクスチャに書かれ、後の draw で読める。

```csharp members
const int Particles = 10_000;

void MoveParticles(ShaderRef move, float dt)
{
    // 1 つが float4 の列。空で作られ、次のフレームにも中身が残る
    var particles = Gfx.UseBufferEmpty("particles", Particles * 4 * 4);
    Gfx.Dispatch(move, Particles / 100, 1, 1, [new Binding("particles", particles), new Binding("dt", dt)]);
}
```

シェーダは `Gfx.UseComputeShader` で宣言する。入り口の名前は `cs_main`、書き込むバッファは `RWStructuredBuffer` である。
テクスチャに書くときは、`TextureOptions { Storage = true }` で宣言し、シェーダで `RWTexture2D<float4>` (`Rgba32f`) か `RWTexture2D<float>` (`R32f`) にする。ほかの形は `[format("rgba16f")]` のように書く。

## 画素を読み戻す

描いた結果をゲームで調べるには、`Gfx.RequestRead` で頼み、何フレームか後に `Gfx.TakeRead` で受け取る。GPU が描き終わるのを待たないためである。

```csharp members
void ReadCenter(TextureRef picture)
{
    if (Gfx.TakeRead("center") is { } read)
    {
        var at = read.Height / 2 * read.Stride + read.Width / 2 * 4;
        Console.WriteLine($"red: {read.Pixels.At(at)}");
    }
    Gfx.RequestRead("center", picture, 0);
}
```

`Gfx.Pick` は、画面のある画素に一番手前で描いた draw を調べる。結果は後のフレームで `Gfx.PickResult` が返し、draw の番号と、それを呼んだソースの行が入る。クリックした物を知るには、当たり判定の方が向く ([物理](06-physics.md) の `Raycast`)。`Pick` は、描いたコードを探す道具である。

## シェーダの決まり

どのグラフィックスバックエンドでも同じ絵になるように、次のとおりに書く。

- 入り口の名前は `vs_main`、`fs_main`、`cs_main` にする。頂点の番号は `LUB_VERTEX_ID`、何個目かは `LUB_INSTANCE_ID` で受ける。
- `struct` の中で、`float3` と `float4` は 16 バイト、`float2` は 8 バイトの倍数の位置から始まる。`float3` の後が空くので、`float` を 1 つ置いて埋め、C# の `record struct` にも同じ所に `float` を置く。全体の大きさも、`float3` か `float4` があれば 16 の倍数、`float2` までなら 8 の倍数に揃える。
- 頂点シェーダが返す `struct` では、`SV_Position` を最後に置く。フラグメントシェーダが受ける `struct` は、返す方の始めから同じ順に並べる。
- テクスチャは `LUB_TEXTURE2D(picture);` で宣言し、`LUB_SAMPLE(picture, uv)` で読む。`if` やループの中では `LUB_SAMPLE_LOD(picture, uv)` で読む。`LUB_GATHER(picture, uv)` は、`uv` を囲む 4 画素の赤を、左下、右下、右上、左上の順に並べた `float4` で返す。影のように隣り合う画素を 1 つずつ比べるとき、4 回読むより速い。使えるテクスチャは 2D だけで、テクスチャの配列、`TextureCube`、`Texture3D`、整数を読む `Texture2D<uint4>`、比べながら読む `SamplerComparisonState` は、コンパイルのエラーになる。
- uniform とテクスチャの名前は 31 文字までにする。
- 頂点とフラグメントを合わせて、テクスチャは 8 枚、`StructuredBuffer` は 4 つ、`RWTexture2D` は 4 枚まで使える。

glTF などの `MeshData` を頂点の列にするには、`Mesh.Interleave(mesh, MeshLayout.PositionNormal)` を使う。並びは `MeshLayout` の説明に書いてある。
