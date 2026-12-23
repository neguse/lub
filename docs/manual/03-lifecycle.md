# ライフサイクルとホットリロード

## lub がゲームを呼ぶ所

lub は、ゲームのオブジェクトを 1 つ作り、`Init` を 1 回呼び、それから終わるまで毎フレーム `Frame` を呼ぶ。呼ぶのはこの 2 つだけである。
終わるときも、ホットリロードした後も、いつもの `Frame` が呼ばれる。いまがどのフレームかは、`Frame` の中で尋ねる。

| 尋ねる | `true` になるフレーム |
| --- | --- |
| `App.JustLoaded()` | いまのコードで動く最初のフレーム。始めと、始めからやり直した後と、ホットリロードした後に 1 回ずつ |
| `App.Quitting()` | 終わる前と、始めからやり直す前の、最後のフレーム |
| `App.Exporting()` | `lub export` が動かす、1 回だけのフレーム |

- `Frame` に渡る `dt` は、前のフレームからの秒数である。最初のフレームでは 1/60 で、どんなに間が空いても 0.25 までである。
- `App.Config` は `Init` の中でだけ呼べる。反対に、`Gfx` は `Init` が終わってから始まるので、描くことも、テクスチャなどを宣言することも `Frame` でする。
- ゲームを終えるには `App.Quit()` を呼ぶ。`App.Quit(1)` のように、終了コードも渡せる。
- OS に強制終了されたときは、`App.Quitting()` のフレームは来ない。失って困るものは、終わるときではなく、変わったときに保存する。
- 始めからやり直すには `App.Restart(App.Self)` を呼ぶ。フィールドも物理のワールドも始めに戻り、`Init` から始まる。ファイルから宣言した画像や音は、読み直さずに残る。

## 使うものを毎フレーム宣言する

テクスチャ、バッファ、シェーダ、音は、作って後で捨てるのではなく、使っている間、毎フレーム同じ名前 (`key`) で宣言する。

```csharp statements
if (Assets.Shader("cube", "data/cube.vs.slang", "data/cube.fs.slang") is not { } shader) return;
```

- 初めて宣言したフレームで作られ、次のフレームからは同じものが返る。元のファイルを書き換えれば、次のフレームから新しいものになる。
- 宣言しないフレームが 120 続くと、捨てられる。続ける数は `ConfigOptions.ResourceSweepAfterFrames` で変えられる。
- 返ってきた値 (`ShaderRef` など) は、そのフレームの中だけで使う。フィールドにしまわない。

どこで作り、いつ捨てるかを覚えておかなくてよいので、コードをどう直しても、消えたものを使ったり、捨て忘れたりしない。

## 決まった速さで進める (`FixedStep`)

`Frame` は画面に合わせて呼ばれるので、1 秒に 60 回の機械も、144 回の機械もある。
見た目の動きは `速さ * dt` でよい。当たり判定や物理のように、刻みの大きさで結果が変わるものは、`FixedStep` で 1/60 秒ずつ進めると、どの機械でも同じ動きになる。

```csharp members
FixedStep step = new FixedStep { };
float y = 0;
float speed = 0;

public void Frame(float dt)
{
    step.Add(dt);
    while (step.Next()) Tick();
}

void Tick()
{
    if (step.KeyPressed(Key.Space)) speed = 5;
    speed -= 9.8f * step.TickDt();
    y += speed * step.TickDt();
}
```

- 速い画面では `Tick` が 1 回も呼ばれないフレームがあり、遅い画面では 1 フレームに何回か続けて呼ばれる。
- 押した瞬間は、`Input.KeyPressed` ではなく `step.KeyPressed` で読む。`Tick` のないフレームに押したものも、次の `Tick` に届く。押している間を見る `Input.KeyDown` は、そのままでよい。
- 1 秒の回数は `new FixedStep { Hz = 30 }` のように変えられる。

## プログラムが止まったとき

範囲の外を読んだり、`throw new Exception("…")` を実行したりすると、`Frame` はそこで終わる。
ゲームは落ちない。理由と場所がログに出て、次のフレームがまた始めから呼ばれる。だから、動かしたままコードを直せる。

```text
the game stopped: index 9 is outside a list of 2
  at Game.Frame (Game.cs:12)
```

- 止まるまでに変えたフィールドは、変わったままになる。
- 止まったことをゲームから知るには、次のフレームで `App.TakeError()` を読む。止まっていれば理由の文字列、止まっていなければ `null` を返す。
- フィールドの初期値を作る途中で止まると、ゲームは始まらない。直して保存すると、そこから始まる。`--headless` と `dotnet run` では、待たずに終了コード 1 で終わる。
- 終わらないループのように、`Init` か `Frame` が 10 秒たっても返らなければ、lub は終了コード 1 で終わる。デバッガで止めるときは `--debug` を付けると、時間を見ない。Web と `dotnet run` では、時間を見ない。

## 大きなデータを作る

使わなくなったものが片付くのは、`Init` か `Frame` が終わった後である。1 回の中で作って捨てたものも、終わるまではメモリに残る。
だから、地形や画像のように大きなデータは、何フレームかに分けて作る。途中で捨てたものがフレームごとに片付き、作っている間も画面が動く。

```csharp
using Lub;
using Lubx;

class Game : IGame
{
    List<float> heights = [];
    int rows = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        // 1 フレームに 32 行ずつ、512 行まで作る
        for (var i = 0; i < 32 && rows < 512; i++)
        {
            for (var x = 0; x < 512; x++) heights.Add(Math.Sin(x * 0.02f) * Math.Cos(rows * 0.03f));
            rows++;
        }
    }
}
```

## ホットリロードで残るもの

ソースを保存すると、次のフレームからは新しいコードで動く。フィールドの値も、`List` の中身も、オブジェクトも残る。
ログには `lub: reloaded Game.cs (3.1 ms)` のように出る。

| 直したもの | どうなるか |
| --- | --- |
| メソッド、`const` | 新しいものになる |
| `class` に足したフィールド | もうあるオブジェクトでは、初期値が入る |
| `class` のフィールドの初期値 | もうあるオブジェクトの値は変わらない。新しく作るオブジェクトから効く |
| `static` フィールドの初期値 | 新しい初期値になる |
| フィールドの型 | 初期値になる。どれが戻ったかがログに出る |
| フィールドや型の名前 | 消して別のものを足したことになり、値は残らない |

- ゲームのクラスのフィールドも、もうあるオブジェクトのフィールドである。`int lives = 3;` を `5` に直しても、いまの `lives` は変わらない。始めから試すときは `App.Restart` を使う。
- コードで作って持っているもの (形、表、音の波形) は、作るコードを直しても古いままである。`Init` ではなく、`Frame` の中の `if (App.JustLoaded())` で作ると、直すたびに作り直す。
- コードに間違いがあれば、`lub: the game goes on as it was, because of this:` の後に間違いの場所が出て、前のコードのまま動き続ける。間違いが多ければ、最初の方だけが出る。

値を引き継ぎようのない直し方もある。`required` のフィールドを足したとき、いまあるオブジェクトに入れる値はどこにもない。
そのときは、`App.Quitting()` が `true` のフレームを 1 回動かしてから、`Init` からやり直す。ログには `lub: Game.cs: the game starts again, because its state can not go on:` の後に理由が出る。
どう直すと何が残るかの全部は、[TinyC# の言語仕様](https://github.com/neguse/lub/blob/master/docs/tcs/language.md) の 16 章にある。

`App.Config` に渡すグラフィックスバックエンドとウィンドウの大きさは、直してもやり直しても変わらない。lub を起動し直すと変わる。
