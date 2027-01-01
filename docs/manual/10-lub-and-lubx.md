# Lub API と Lubx API

API は 2 つの層に分かれている。

- Lub API (`using Lub;`) はエンジンである。`Gfx`、`Input`、`Io`、`Audio`、`Phys2d`、`Phys3d`、`Xr` など、OS や GPU に触る機能がここにある。
- Lubx API (`using Lubx;`) は、Lub API の上に TinyC# で書いたライブラリである。スプライト、文字、3D の描画、カメラなど、どのゲームでも書くことになるものがある。

まず Lubx API で書き、思いどおりにならない所だけ Lub API を直接使う。Lubx API のソースは、配布物の `cs-lib/lubx/` で読める。動きを変えたいものは、ソースを自分のゲームに写し、名前を変えて直す。

| すること | Lubx API のクラス |
| --- | --- |
| 2D の絵 | `SpriteBatch`、`Atlas`、`Camera2d` |
| 描いた絵を加工する | `Fill` ([描画](05-graphics.md)) |
| 文字 | `Text` (決まった大きさ)、`MeshText` (大きな題名) |
| 3D の絵 | `Renderer3d`、`Mesh3d`、`Camera3d` |
| 3D の形を作る | `Shapes` (箱、球、円柱、四角形を集める)、`Sdf` (球や箱の足し引き)、`Bones` (骨で動かす) |
| ファイルを使えるものにする | `Assets` |
| 効果音を式から作る | `Sfx` |
| 決まった間隔で進める | `FixedStep` |
| XR で立つ位置を決める | `XrAnchor` |

どのクラスとメソッドにも、宣言のすぐ上に説明がある。Lub API は `cs-lib/Lub.ref.cs` にまとまっていて、[lub.neguse.net/docs](https://lub.neguse.net/docs) でも読める。

## 2D (`SpriteBatch`)

決めた大きさの画面のピクセルで、図形、画像、文字を置く。画面の左上が (0, 0) で、下へ行くほど Y が増える。

```csharp
using Lub;
using Lubx;

class Game : IGame
{
    SpriteBatch batch = new SpriteBatch { Key = "screen", LogicalW = 320, LogicalH = 180 };
    Atlas sheet = new Atlas { Key = "sheet", Path = "data/sheet.png" };
    Text font = new Text { Key = "font", Path = "data/font.ttf", Px = 16 };
    float angle = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        angle += dt;
        batch.Begin();
        batch.Rect(8, 8, 120, 32, new Color(0.2f, 0.2f, 0.3f));
        batch.Disc(280, 90, 12, new Color(1, 0.8f, 0.2f));
        // 画像の左上の 16 × 16 を、(40, 80) に置く
        batch.Quad(sheet, new Rect(0, 0, 16, 16), 40, 80, 16, 16);
        // となりの 16 × 16 を、(160, 90) を中心に回す
        batch.Sprite(sheet, new Rect(16, 0, 16, 16), 160, 90, 32, 32, angle);
        font.Draw(batch, "SCORE 100", 16, 28);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.15f) });
        batch.Flush();
        Gfx.EndPass();
    }
}
```

`Atlas` と `Text` は、書いたファイルを自分で読む。読めるまでは何も描かず、ファイルを書き換えると新しい絵や文字になる。読めたかは `Ready()` でわかる。ファイルが無ければ、パスと理由がログに 1 度だけ出る。

`SpriteBatch` は `Begin` から `Flush` までに置いたものを、画像ごとにまとめて描く。だから、違う画像を置いた順に重ねるには、重ねる層ごとに `Begin` から `Flush` までを分ける。同じ画像の中では、置いた順に重なる。

```csharp members
void DrawLayers(SpriteBatch batch, Atlas background, Atlas characters)
{
    batch.Begin();
    batch.Quad(background, new Rect(0, 0, 320, 180), 0, 0, 320, 180);
    batch.Flush();
    batch.Begin();
    batch.Quad(characters, new Rect(0, 0, 16, 16), 100, 80, 16, 16);
    batch.Flush();
}
```

半透明の絵は、その透明度の分だけ、下の絵に混ざる。光や炎のように重なるほど明るくするには、`new SpriteBatch { …, Blend = Blends.Additive }` の `SpriteBatch` を別に作り、それに置く。

ドット絵をぼかさずに大きくするには、`Atlas` に `Options = new TextureOptions { Filter = GfxFilter.Nearest }` と書く。画素を自分で作る画像は、`Path` を書かずに `SetPixels` で渡す。

## 3D (`Renderer3d`)

`Mesh3d` に形を入れ、`Renderer3d` に置く場所を渡すと、光と影を付けて描く。

```csharp
using Lub;
using Lubx;

class Game : IGame
{
    Renderer3d renderer = new Renderer3d { Key = "scene" };
    Mesh3d floor = new Mesh3d { Key = "floor" };
    Mesh3d ball = new Mesh3d { Key = "ball" };
    float time = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt;
        if (App.JustLoaded())
        {
            floor.SetParts([Shapes.Box(Vec3.Zero, new Vec3(5, 0.1f, 5), new Color(0.5f, 0.6f, 0.5f))]);
            ball.SetParts([Shapes.Sphere(Vec3.Zero, 1, new Color(0.9f, 0.4f, 0.3f))]);
        }

        renderer.Begin(new Camera { Eye = new Vec3(0, 4, -8), Target = new Vec3(0, 1, 0) });
        renderer.Draw(floor, Mat4.Identity);
        renderer.Draw(ball, Mat4.Translate(new Vec3(0, 1 + Math.Abs(Math.Sin(time * 3)) * 2, 0)));
        renderer.End();
    }
}
```

- 形は `Mesh3d` に入れる。`Shapes` の部品は `SetParts`、`Sdf` の形は `SetSdf`、glTF のファイルから読んだ mesh は `SetData` ([ファイルとアセット](09-io.md))。`SetParts` と `SetSdf` は、前と同じ形なら何もしない。だから、`App.JustLoaded()` のフレームに全部の形を入れておくと、コードを直したとき、変わった形だけが作り直される。
- 光は `renderer.Light`、影の届く範囲は `renderer.Shadow`、霧は `renderer.Fog`、輪郭線は `renderer.Outline` で変える。
- 透ける物には、`Tint` の透明度と一緒に `Blend = Blends.Alpha` を渡す。
- 細い線や小さい文字が欠けるときは、`renderer.RenderScale = 2` で、縦にも横にも 2 倍の細かさで描いて縮める。GPU の仕事は、およそ 4 倍になる。画素の多い画面で GPU が間に合わないときは、1 より小さくする。`End` の後に重ねる 2D は、どちらでも画面の画素のまま描かれる。
- `End` の後に 2D を重ねるときは、`Load = GfxLoadAction.Load` で pass を始める。

### 自分の関数で塗る

`Draw3dOptions.Pixels` に渡した関数は、その物の pixel の色を決める。関数は C# で書き、`Gpu.Pixels` で値にして渡す。GPU がこれを pixel ごとに動かす。

```csharp members
// 縞模様。lit は Renderer3d が pixel に渡す値、light はこの frame の光
static Color? Stripes(Renderer3dLit lit, Renderer3dLighting light)
{
    var bright = Math.Max(lit.Normal.Normalize().Dot(light.Toward), 0) + 0.2f;
    var isWhite = lit.At.Y * 4 - Math.Floor(lit.At.Y * 4) >= 0.5f;
    var color = isWhite ? Vec3.Splat(1) : new Vec3(lit.Albedo.R, lit.Albedo.G, lit.Albedo.B);
    return new Color(color.X * bright, color.Y * bright, color.Z * bright);
}

void DrawStriped(Renderer3d renderer, Mesh3d mesh)
{
    var light = renderer.Lighting();
    renderer.Draw(mesh, Mat4.Identity, new Draw3dOptions
    {
        Tint = new Color(0.2f, 0.5f, 0.9f),
        Pixels = Gpu.Pixels<Renderer3dLit, Color>(lit => Stripes(lit, light)),
    });
}
```

- `Renderer3dLit` には、世界での位置 `At` と法線 `Normal`、mesh の中での位置 `Local`、色 `Albedo`、`MetalRough` がある。
- 返す色は、明るさに比例する値 (リニア) である。`Albedo` は、頂点の色に `Tint` を掛けてリニアに直してある。
- `renderer.Lighting()` は、`Begin` の後で、その frame の光を返す。関数が周りから読む値 (上の `light`) は、`Gpu.Pixels` を呼んだときの値が GPU に渡る。
- 影は `Renderer3dPasses.Shadow(lit.ToLight, light)` で読む。影の中が 0、外が 1。
- texture は `Gpu.Sample(texture, uv)` で読む。
- 奥行きも決めるときは、`Gpu.Pixels<Renderer3dLit, Pixel>` で作り、色と奥行きを `Pixel` で返す。`samples/19_sdf` は、箱の pixel ごとに光線を進めて、箱の中の形を描く。落とす影は、mesh の形 (この場合は箱) のままである。
- 関数のあるファイルを保存すると、次の frame から新しい関数で描かれる。
- 関数の中では、GPU にできることだけが書ける。できないこと (`double`、ファイルを読む、自分の field を書き換える) は、保存したときに error になる。

## `key` の付け方

`key` は、フレームをまたいで同じものだと知らせるための名前である。ゲーム全体で 1 つなので、同じ種類の中で重ならないように付ける。
Lubx API のクラスは、渡した `Key` の後に自分の名前を足して使う。`Renderer3d { Key = "scene" }` は、`scene/hdr` のような `key` を使う。
たくさんある物には、`$"enemy/{id}"` のように番号を入れる。リストの何番目かを番号にすると、途中の 1 つが消えたときに後ろの全部が別の物になるので、物ごとに変わらない番号を持たせる。
