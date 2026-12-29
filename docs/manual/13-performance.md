# 速さの目安

1 秒に 60 回描くなら、1 フレームは 16.7 ms である。計算も、宣言も、描くことも、全部がこの中に入らなければならない。
何にどれだけかかるかを先に知っておくと、遅くなってから書き直すことが減る。

## 1 ms でできる数

| すること | `tcs VM` | `tcs C` | Web |
| --- | ---: | ---: | ---: |
| `List` の中の物を 1 つ動かす (`s.X += s.VelocityX * dt` を、X と Y で) | 60,000 | 2,000,000 | 20,000 |
| 2 つの物が当たっているかを、距離で調べる | 60,000 | 1,000,000 | 30,000 |
| メソッドを呼ぶ (`x = Next(x)`) | 100,000 | 700,000 | 50,000 |
| `Dictionary<string, int>` から 1 つ引く | 20,000 | 200,000 | 7,000 |
| `record struct` を作る (`new Vec2(x, y)`) | 90,000 | 1,000,000 | 40,000 |
| `class` のオブジェクトを作る (フィールドは `float` が 4 つ) | 60,000 | 300,000 | 30,000 |
| `List` を作って 1 つ入れる | 90,000 | 200,000 | 30,000 |
| 文字列を作る (`$"thing{i}"`) | 30,000 | 50,000 | 9,000 |
| `SpriteBatch` で絵を 1 枚描く | 10,000 | 80,000 | 4,000 |
| `Gfx.Draw` を 1 回呼ぶ | 4,000 | 4,000 | 1,000 |
| `Renderer3d` で物を 1 つ描く | 400 | 500 | 90 |
| 前と同じ `Gfx.UseBuffer` を 1 つ宣言する | 30,000 | 30,000 | 9,000 |
| 前からある `Phys2d.Body` と `Shape` を 1 組宣言する | 4,000 | 6,000 | 2,000 |

- CPU の時間だけを数えた。GPU が塗る時間は、塗る広さとシェーダで決まり、ここには入っていない。
- 8 コアのデスクトップで測り、1 桁に丸めた。Web は同じ機械の Chromium である。機械が違えば数倍は変わるので、どれがどれより重いかを見るのに使う。
- `tcs C` で速くなるのは、C# の計算である。`SpriteBatch` も、Lubx の C# で絵を並べるので速くなる。`Gfx.Draw` や宣言は、ほとんどがエンジンの中の仕事なので、あまり変わらない。エンジンは、どの実行モードでも同じものである。

## 毎フレーム通るコード

前のフレームと同じ答えになることは、毎フレームしない。同じことをたくさんするなら、まとめる。

- 形、表、音の波形のように、1 度作れば済むものは、`if (App.JustLoaded())` の中で作ってフィールドに置く ([ライフサイクルとホットリロード](03-lifecycle.md))。
- 同じ絵はまとめて描く。`SpriteBatch` は、1 つの `Atlas` の絵を何枚置いても、`Gfx.Draw` を 1 回しか呼ばない。自分のシェーダで同じ形をたくさん描くときは、`Gfx.Draw` の `instances` に数を渡す。
- 総当たりは、物の数が 2 倍になると 4 倍かかる。1,000 個どうしは 100 万組で、`tcs VM` ではそれだけで 1 フレームが終わる。画面をマス目に分けて近くのマスの物だけを調べるか、物理のワールドに入れて、当たった物だけを受け取る ([物理](06-physics.md))。
- それでも計算が間に合わなければ、`tcs C` にする ([動かし方と配り方](11-export-and-run.md))。

オブジェクトや `List` は、毎フレーム作ってよい。1 つ作るのは、`tcs VM` と Web では物を 1 つ動かす計算と同じくらいで、`tcs C` ではもっと速い。`List` を `Clear` して使い回しても、作り直すより速くはならない。

弾をたくさん動かすゲームなら、こうなる。

```csharp
using Lub;
using Lubx;

class Bullet
{
    public required Vec2 Position;
    public required Vec2 Velocity;
}

class Game : IGame
{
    SpriteBatch batch = new SpriteBatch { Key = "game", LogicalW = 1280, LogicalH = 720 };
    List<Bullet> bullets = [];
    float turn = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        turn += dt * 3;
        for (var i = 0; i < 8; i++)
        {
            var angle = turn + i * Math.PI / 4;
            bullets.Add(new Bullet { Position = new Vec2(640, 360), Velocity = new Vec2(Math.Cos(angle), Math.Sin(angle)) * 300 });
        }

        foreach (var bullet in bullets) bullet.Position += bullet.Velocity * dt;
        bullets = bullets.Where(bullet => IsInside(bullet.Position));

        batch.Begin();
        foreach (var bullet in bullets) batch.Disc(bullet.Position.X, bullet.Position.Y, 4);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        batch.Flush();
        Gfx.EndPass();
    }

    static bool IsInside(Vec2 at) => at.X >= 0 && at.X <= 1280 && at.Y >= 0 && at.Y <= 720;
}
```

## 作ったものの片付け

使わなくなったものは、`Frame` が終わった後に片付く。
作ってすぐ捨てたものは、いくつあっても、片付けにほとんど時間がかからない。時間がかかるのは、残したものである。1 フレームに 2 万個のオブジェクトを作って残すと、その後に数 ms 止まる。
だから、たくさん作って持っておくものは、何フレームかに分けて作る ([ライフサイクルとホットリロード](03-lifecycle.md) の「大きなデータを作る」)。

## 遅い所を探す

- `lub edit` で開き、コマンド `inspector:load` を選ぶと、ゲームのどの行が CPU と GPU の時間を使い、どの行がオブジェクトを作っているかが並ぶ。数えている間は、ゲームは遅くなる。
- Linux では、`lub Game.csproj` や `lub edit` で動かしている間の GPU の時間は、書き出したゲームより少し長い。保存したシェーダがすぐ映るように、頂点シェーダとフラグメントシェーダを別々にコンパイルするからである。書き出したゲームでは、2 つをまとめて最適化する。
- `lub Game.csproj --profile 300` で動かすと、`Frame` の中と外で CPU の時間をどう使ったかと、描き先ごとに GPU の時間をどう使ったかが、300 フレームごとと、終わるときにログに出る。Android のゲームでも、同じように測れる ([動かし方と配り方](11-export-and-run.md) の「Android でオプションを付ける」)。

`--profile` は、GPU の時間を、描き先 1 つにつき 1 行で出す。

```text
LUB_PROFILE_PASS label=every target=main calls=300 draws=600 timed=300 total_ms=612.480 avg_ms=2.042 max_ms=2.913 pct=12.2
```

| 名前 | 意味 |
| --- | --- |
| `target` | 描き先。テクスチャは key、`Gfx.MainTex` は `main`、XR の眼は `xr0` と `xr1` |
| `calls` | その描き先の pass の数 |
| `draws` | その pass の中で描いた回数 |
| `timed` | `calls` のうち、GPU の時間を測れた数 |
| `total_ms`、`avg_ms`、`max_ms` | 測れた pass の時間の合計、平均、一番長いもの |
| `pct` | 合計が、フレームの時間の合計の何 % か |

- GPU の時間を測れないとき (`sdlgpu` など) は、行が `timed=0` で終わる。
- GPU は、CPU がフレームを終えた後に描き終わる。行に入るのは、その行までのフレームの間に時間が届いた pass である。ゲームが終わる直前の数フレームの pass は、どの行にも入らない。
- 1 フレームの 65 個目からの pass は、数えない。
- `App.Use` で開いたゲームの pass も入る。描き先の名前が同じなら、1 行にまとまる。
