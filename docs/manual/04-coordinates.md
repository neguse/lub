# 座標系と数学

位置を表す空間は 6 つある。どの API がどの空間で話すかを決めておき、空間をまたぐ所だけで変換する。

| 空間 | 単位 | 原点と向き | 使う所 |
| --- | --- | --- | --- |
| 2D のワールド | ゲームが決める。物理ではメートル | +X が右、+Y が上 | `Phys2d`、`Camera2d` |
| 2D の画面 | ゲームが決めた大きさ (`LogicalW` × `LogicalH`) のピクセル | 左上が原点、+Y が下 | `SpriteBatch`、`Text`、`MeshText` |
| ウィンドウ | 描く絵のピクセル | 左上が原点、+Y が下 | `Input.MousePos`、`Gfx.Size` |
| `Ui` | PC の 1 px にあたる長さ | 左上が原点、+Y が下 | `Ui.SetNextWindow`、`Ui.Size` |
| 3D のワールド | ゲームが決める。物理ではメートル | 左手系。+X が右、+Y が上、+Z が前 | `Phys3d`、`Camera3d`、`Renderer3d` |
| XR | メートル | 右手系。+X が右、+Y が上、-Z が前 | `Xr.View`、`XrAnchor` |

## 2D のワールドと画面

ゲームの計算は Y が上向きのワールドで行い、描くときに `Camera2d` で画面の位置に直す。Y の向きの違いは `Camera2d` だけが知っていればよい。

```csharp members
SpriteBatch batch = new SpriteBatch { Key = "game", LogicalW = 1280, LogicalH = 720 };
// ワールドの 1 が 64 ピクセル。ワールドの原点は、画面の (640, 600) に映る
Camera2d camera = new Camera2d { LogicalW = 1280, LogicalH = 720, Ppm = 64, OriginX = 640, OriginY = 600 };
Vec2 ball = new Vec2(2, 3);

void DrawBall()
{
    batch.Disc(camera.Sx(ball.X), camera.Sy(ball.Y), 0.5f * camera.Ppm);
    if (Input.MousePressed()) ball = camera.MouseWorld();
}
```

- `Sx` と `Sy` はワールドから画面へ、`Wx` と `Wy` は画面からワールドへ直す。
- `MouseWorld` は、マウスが指しているワールドの位置を返す。

`LogicalW` と `LogicalH` は、ウィンドウの大きさと違ってよい。描いたものは、ウィンドウの大きさに合わせて引き伸ばされる。
マウスの位置はウィンドウのピクセルで届くので、`Camera2d` を使わずにボタンなどと比べるときは、比を掛けて画面の位置に直す。

```csharp statements
var (width, height) = Gfx.Size();
var mouse = Input.MousePos() * new Vec2(1280f / width, 720f / height);
```

縦横の比が違えば、描いたものは伸びて映る。iPhone と Web では、ウィンドウの比は端末とその向きで決まる ([動かし方と配り方](11-export-and-run.md) の「画面の大きさ」)。
どの画面でも形を保つには、`LogicalW` と `LogicalH` を毎フレーム、ウィンドウと同じ比にする。次の書き方では、1280 × 720 がいつも画面に入り、余った右か下には、その外側が映る。

```csharp members
SpriteBatch batch = new SpriteBatch { Key = "game", LogicalW = 1280, LogicalH = 720 };
Vec2 mouse = Vec2.Zero;

void FitToWindow()
{
    var (width, height) = Gfx.Size();
    var scale = Math.Min(width / 1280f, height / 720f);
    batch.LogicalW = (int)(width / scale);
    batch.LogicalH = (int)(height / scale);
    mouse = Input.MousePos() / scale;
}
```

## `Ui` の位置

`Ui` は、画素の細かい画面でも文字と部品が PC と同じ大きさに見えるように、描く絵のピクセルではなく、PC の 1 px にあたる長さで数える。
その 1 が何ピクセルかは画面で違い、`Gfx.Size` の幅を `Ui.Size` の幅で割るとわかる。

```csharp statements
// 画面の右と下から 20 空けて置く
var (width, height) = Ui.Size();
Ui.SetNextWindow(width - 280, height - 175, 260, 155);

// 描いた絵の (400, 300) に置く
var pixels = Gfx.Size().Width / width;
Ui.SetNextWindow(400 / pixels, 300 / pixels, 260, 155);
```

## 3D のワールドと画面

`Camera3d.Vp` は、カメラの位置と見る先から、ワールドの位置を画面に映す行列を作る。縦に見える角度は 60 度、縦横の比は `Gfx.Size` の比で始まり、`Fov` や `Aspect` で変えられる。
画面のどこに映るかは `Project`、画面のどこかが指すワールドの位置は `ViewportRay` で求める。

```csharp statements
var (width, height) = Gfx.Size();
var vp = Camera3d.Vp(new Camera3dOptions { Eye = new Vec3(0, 5, -8), Target = Vec3.Zero });

// 頭の上の位置が映る、ウィンドウの位置。カメラの後ろにあれば null
if (Camera3d.Project(vp, new Vec3(0, 2, 0), width, height) is { } head) Console.WriteLine($"{head.X:F0} {head.Y:F0}");

// マウスが指している床の位置
var mouse = Input.MousePos();
var ray = Camera3d.ViewportRay(vp, mouse.X, mouse.Y, width, height);
if (ray.IntersectPlane(Vec3.Zero, Vec3.Up) is { } distance) Console.WriteLine($"{ray.At(distance)}");
```

シェーダが返す `SV_Position` は、x と y が -1 から 1 で、右と上が正である。深度は近い所が 0、遠い所が 1 である。

## 回転と行列

- 角度はどれもラジアンで、`MathUtil.Radians(90)` で度から直せる。
- `Mat4.RotateZ(angle)` は +X を +Y の向きへ、`RotateX` は +Y を +Z の向きへ、`RotateY` は +Z を +X の向きへ回す。
- `SpriteBatch.Sprite` と `MeshText.Char` の角度も +X を +Y の向きへ回す。2D の画面は +Y が下なので、右回りになる。+Y が上のワールドの角度は、符号を変えて渡す。
- 行列は、先に効かせるものほど右に書く。`vp * Mat4.Translate(at) * Mat4.RotateY(angle)` は、回してから動かし、画面に映す。`Quat` の `a * b` も、`b` で回してから `a` で回す。
- 位置に掛けるときは `m.MulPoint(v)`、向きに掛けるときは `m.MulDir(v)` を使う。
- `Vec2`、`Vec3`、`Color`、`Mat4` などは `record struct` である。部品を変えるには `at = at with { X = 3 };` と書く。

## テクスチャ

テクスチャの位置 (uv) は左上が (0, 0)、右下が (1, 1) である。`Gfx.UseTexture` に渡す画素も、上の行から並べる。
`SpriteBatch` に渡す `Rect` は、画像の左上から数えたピクセルである。
