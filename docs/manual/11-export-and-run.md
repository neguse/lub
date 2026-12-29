# 動かし方と配り方

ゲームの C# は 1 つで、動かし方は 3 つある。どれも同じエンジンを呼び、同じ C# は同じ動きをする。

| 実行モード | 仕組み | 使うとき |
| --- | --- | --- |
| `tcs VM` | `lub` が C# をバイトコードにして、中の VM で動かす | 作っている間と、配るとき。ホットリロードはここだけにある |
| `.NET` | `dotnet` が C# を .NET のプログラムにし、エンジンを共有ライブラリとして呼ぶ | IDE のデバッガで調べるとき |
| `tcs C` | C# を C のソースにし、エンジンと 1 つの実行ファイルにする | 計算を速くしたいとき、Android で動かすとき |

ふだんは `tcs VM` だけでよい。このページは `lub` のコマンドから始め、ほかの 2 つは後ろで説明する。

## `lub` のコマンド

| コマンド | すること |
| --- | --- |
| `lub Game.csproj` | 動かす。ソースを保存すると、動いているゲームが変わる ([ライフサイクルとホットリロード](03-lifecycle.md)) |
| `lub check Game.csproj` | 動かさずに、C# の間違いだけを調べる。間違いがあれば、場所と理由を書いて終了コード 1 で終わる |
| `lub edit Game.csproj` | lub に入っているエディタ (lider) で開く |
| `lub export <プラットフォーム> Game.csproj -o dist` | 配る形に書き出す (下の「配る」) |

`.csproj` のあるディレクトリから下の `.cs` が、すべて 1 つのプログラムになる。`bin`、`obj`、`.` で始まるディレクトリは除く。
動くのは `: IGame` と書いたクラスである。2 つ以上あれば `.csproj` と同じ名前のクラスが動き、ほかのクラスは `--entry` で選ぶ。名前空間は、同じ名前のクラスがほかに無ければ省ける。`Cave.Game` と `Forest.Game` があれば、`--entry Cave.Game` と書く。
ウィンドウの題と、SteamVR のメニューに出るゲームの名前は、`.csproj` の名前になる。`Cave.csproj` なら `Cave` である。

`lub Game.csproj` と `lub edit Game.csproj` には、次のオプションを付けられる。

| オプション | すること |
| --- | --- |
| `--entry CLASS` | 動かすクラスを選ぶ |
| `--backend B[:D]` | グラフィックスバックエンド B で、デバイス D に描く |
| `--mount PREFIX=DIR` | `PREFIX/` で始まるパスを、ディレクトリ DIR の中から読む ([ファイルとアセット](09-io.md)) |
| `--state-dir DIR` | セーブを DIR の下に書く |
| `--extension LIB` | C で書いたライブラリを読み込む |
| `--headless` | ウィンドウを出さず、音を鳴らさず、キーボードやマウスを読まずに動かす |
| `--window` | ウィンドウを出す。`--virtual` で動かすところを見たいときに使う |
| `--fixed-dt S` | `Frame` の `dt` を、いつも S 秒にする (0 より大きく 0.25 まで)。音は鳴らさない |
| `--capture PNG` | 1 フレームを PNG に書いて終わる |
| `--capture-frame N` | `--capture` で撮るフレーム。1 から数え、書かなければ 30 |
| `--control` | 標準入力の命令で動かす (下の「プログラムから動かす」) |
| `--virtual` | `--control` と、いつも同じ結果になるためのオプションをまとめて付ける |
| `--debug` | デバッガで止められるように、`Init` と `Frame` にかかる時間を見張らない |
| `--digest` | エンジンの関数の呼び出しを、フレームごとに 1 つの値にまとめて出す。2 つの実行を比べるのに使う |
| `--digest-trace` | `--digest` に加えて、そのもとになる値も 1 つずつ出す。2 つの実行がどの呼び出しから違うかを探すのに使う。`--control` とは一緒に使えない |
| `--profile N` | N フレームごとに、CPU の時間の内訳と、描き先ごとの GPU の時間をログに出す ([速さの目安](13-performance.md))。終わるときには、残りのフレームの分を出す |
| `--gpu-stats N` | N フレームごとと、終わるときに、GPU にあるバッファやテクスチャなどの数をログに出す |
| `--gpu-validation` | エンジンの GPU の使い方を検査し、間違いをログに出す。`vulkan` と `openxr` は Vulkan の validation layer で、`d3d12` は D3D12 の debug layer で検査する。layer は lub に付いておらず、layer の無い機械では終了コード 1 で終わる。`sdlgpu` は SDL が検査し、Vulkan の layer があればそれも使う。ほかのバックエンドでは終了コード 1 で終わる |
| `--vulkan-render-pass` | Vulkan の dynamic rendering を使わず、それが無いデバイスと同じように描く。`vulkan` と `openxr` のほかでは、終了コード 1 で終わる |
| `--exit-file FILE` | 終わるときに、終了コードを FILE に書く。終了コードを受け取れない iOS のシミュレータと web で使う |
| `--readback-fixed-latency` | GPU から読んだ値を、いつも 2 フレーム後に届ける (`ConfigOptions` の `ReadbackFixedLatency`) |

- `--` より後ろは lub が読まず、ゲームが `App.Args()` で受け取る。`lub Game.csproj -- --level 3` なら `["--level", "3"]` になる。
- 値の足りないオプション、2 回書いたオプション (`--mount` と `--extension` を除く)、知らないオプションがあれば、理由を出して終了コード 1 で終わる。

## グラフィックスバックエンドとデバイス

何も書かなければ、Windows は `d3d12`、Linux は `vulkan`、macOS と iOS は `metal` で、その機械の GPU に描く。
変えるときは、`<グラフィックスバックエンド>:<デバイス>` の形で書く。デバイスを省くと GPU になる。

| 書き方 | 描くもの |
| --- | --- |
| `d3d12`、`vulkan`、`metal`、`sdlgpu`、`openxr` | GPU |
| `d3d12:warp` | CPU (Windows の WARP) |
| `vulkan:lavapipe`、`sdlgpu:lavapipe` | CPU (Mesa の lavapipe) |
| `vulkan:swiftshader`、`sdlgpu:swiftshader` | CPU (SwiftShader) |
| `vulkan:<ファイル>.json`、`sdlgpu:<ファイル>.json` | その JSON が指す Vulkan のドライバ |

CPU で描くデバイスは、GPU の無い機械でも動き、どの機械でも同じ画像になる。

ゲームからは `App.Config` の `Backend` に同じ形で書く。設定画面で選ばせるなら、選んだものを保存し、次に起動したときに渡す。動いている間は変えられない。

```csharp
using Lub;

class Game : IGame
{
    const string BackendFile = "save/mygame/backend.txt";

    public void Init()
    {
        // まだ選んでいなければファイルが無いので、いつものもので描く
        App.Config(new ConfigOptions { Backend = Io.LoadText(BackendFile).Text ?? "default" });
    }

    public void Frame(float dt)
    {
        if (Input.KeyPressed(Key.F2)) Choose("sdlgpu");
    }

    // 次に起動したときから変わる
    static void Choose(string backend)
    {
        if (Io.SaveText(BackendFile, backend) is { } reason) Console.WriteLine($"保存できない: {reason}");
    }
}
```

`--backend` を付けて起動すると、`App.Config` に何が書いてあっても `--backend` のほうで描く。

## 1 枚だけ撮る

```sh
lub Game.csproj --headless --fixed-dt 0.02 --capture title.png --capture-frame 60
```

60 フレーム目を `title.png` に書いて終わる。`--fixed-dt` を付けると、機械の速さによらず、60 フレーム目はいつも同じ場面になる。
画像の大きさは、どの OS でも `App.Config` の `Width` と `Height` になる。`--headless` は、ディスプレイの無い機械でも動く。

## プログラムから動かす

`--virtual` を付けて起動すると、lub は標準入力から命令を 1 行に 1 つ読み、標準出力に答えを 1 行に 1 つ返す。どちらも 1 行が 1 つの JSON である。
スクリプトや AI エージェントが、キーを押し、画面を撮り、ホットリロードを待って、ゲームを確かめるのに使う。

```text
$ lub Game.csproj --virtual
{"cmd":"run","frames":10,"capture":"before.png"}
{"ok":true,"frame":10}
{"cmd":"key","key":"space","down":true}
{"ok":true,"frame":10}
{"cmd":"run","frames":1}
{"event":"log","frame":11,"text":"flap"}
{"ok":true,"frame":11}
{"cmd":"quit"}
{"ok":true,"frame":12}
```

フレームが進むのも、入力が届くのも、直したソースが効くのも、命令したときだけである。だから、同じ命令を並べれば、同じ答えと同じ画像が返る。

| 命令 | すること |
| --- | --- |
| `{"cmd":"run","frames":N}` | N フレーム動かす。`"capture":"a.png"` を付けると、最後のフレームを PNG に書く |
| `{"cmd":"key","key":"space","down":true}` | キーを押す。`false` で離す。`"a"`、`"1"`、`"left"`、`"enter"`、`"f1"`、`"left ctrl"`、`"left shift"` のように書く |
| `{"cmd":"text","text":"Hi!"}` | 文字を順に打つ。打てるのは、英語の配列のキーボードにある文字だけである |
| `{"cmd":"mouse","x":X,"y":Y}` | マウスを動かす。座標は `Input.MousePos()` と同じ |
| `{"cmd":"mouse","button":1,"down":true}` | マウスのボタンを押す。`false` で離す |
| `{"cmd":"mouse","wheel_x":0,"wheel_y":1}` | ホイールを回す |
| `{"cmd":"pad","slot":0,"connected":true}` | ゲームパッドをつなぐ。`false` で外す |
| `{"cmd":"pad","slot":0,"button":"South","down":true}` | ゲームパッドのボタンを押す。`false` で離す |
| `{"cmd":"pad","slot":0,"axis":"LeftX","value":0.5}` | スティックやトリガを傾ける |
| `{"cmd":"wait","for":"reload"}` | 保存したソースが効くまで待つ。ソースを保存してから送る。`"timeout":S` を付けると、S 秒で諦める |
| `{"cmd":"wait","for":"log","text":"goal","frames":N}` | ゲームが `goal` を含む行を書くまで、多くて N フレーム動かす |
| `{"cmd":"inspect","path":""}` | ゲームのフィールドの値を読む |
| `{"cmd":"quit"}` | 最後のフレームを動かして終わる |

答えは、命令ができたかどうかの `"ok"` と、それまでに動かしたフレームの数の `"frame"` を持つ。できなかった命令は、`"error"` に理由を書き、何も変えない。
入力の命令は、次に動かすフレームに届く。
標準入力を閉じると、`quit` と同じに終わる。標準出力を閉じて答えを読むのをやめると、lub は次の答えを書けないところで、終了コード 1 で終わる。

ゲームが書いたログと、途中で止まったことは、答えの前に `"event"` の行で届く。

```text
{"event":"log","frame":11,"text":"flap"}
{"event":"error","frame":12,"in":"Frame","text":"index 9 is outside a list of 2\n  at Game.Frame (Game.cs:12)"}
```

`wait` の `reload` の答えは、`"reload"` にどうなったかを持つ。

| `"reload"` | どうなったか |
| --- | --- |
| `applied` | 動いているゲームに効いた |
| `restarted` | 値を引き継げない直し方だったので、始めからやり直した |
| `build_failed` | C# に間違いがある。`"errors"` に場所と理由がある。ゲームは前のコードのまま続く |
| `failed` | C# は正しいが、始められなかった。`"errors"` に理由がある |

`inspect` は、`path` が指すものの中身を 1 段だけ返す。空の `path` でゲームのオブジェクトが分かり、返ってきた `path` を渡すと、その中に進める。

```text
{"cmd":"inspect","path":""}
{"ok":true,"frame":11,"nodes":[{"path":"game(Game)","name":"game(Game)","text":"Game { time = 0.18, score = 0 }","type":"Game","id":"1","count":2,"cycle":false}]}
{"cmd":"inspect","path":"game(Game)"}
{"ok":true,"frame":11,"nodes":[{"path":"game(Game).time","name":"time","text":"0.18","type":"float","id":"","count":0,"cycle":false}, …]}
```

中身が 4096 より多いものは、`"offset"` (何番目から) と `"count"` (いくつ) を付けて分けて読む。

`--virtual` は、次の 5 つを付けたのと同じである。どれかを自分で書けば、そちらが使われる。

| オプション | `--virtual` での値 |
| --- | --- |
| `--control` | |
| `--headless` | `--window` を書けば、ウィンドウを出す |
| `--fixed-dt` | 1/60 秒。物理の 1 回分と同じ長さ |
| `--backend` | CPU で描くデバイス。Linux は `sdlgpu:lavapipe`、Windows は `d3d12:warp`。macOS には無いので、GPU で描く `metal` |
| `--state-dir` | 一時ディレクトリ。終わると消える |

同じゲームをいくつ同時に動かしても、互いに何も共有しない。

## .NET で動かす

ゲームの `.csproj` は、ふつうの C# のプロジェクトでもある。.NET 11 の SDK を入れて、`LubRoot` に lub のディレクトリを書くと、`dotnet run` で動く。C# の IDE で開けば、ブレークポイントで止められる。

```sh
dotnet run -- --headless --capture title.png
```

- `--` より後ろに、`lub Game.csproj` のオプションを書ける。使えないのは `--extension` だけである。ゲームへの引数は、もう 1 つ `--` を書いた後ろに置く。
- ホットリロードは無い。`App.Restart`、`App.Use`、`Sys.Inspect` も使えない。
- .NET の例外は、名前や文が `tcs VM` と違うことがある。

## C にする

`tcs c` は、ゲームの C# とエンジンのライブラリの C# を、1 つの C のファイルにする。それを lub のソースと一緒にコンパイルすると、VM の入っていない `lub` ができる。それがゲームの実行ファイルで、引数なしで起動するとゲームが始まる。ゲームの名前は、実行ファイルの名前になる。ファイルは、起動したときのディレクトリから読む。`cs-lib/…` は入っていないので、ゲームが読むなら、使うファイルをそこへ写しておく。
コンパイルには lub のソースと CMake が要る。手順は lub の [docs/develop.md](https://github.com/neguse/lub/blob/master/docs/develop.md) にある。

`--control` の命令には、`tcs VM` と同じ答えと同じ画像を返す。違うのは次のところである。

- ホットリロードと `inspect` は無く、命令しても失敗の答えになる。
- 再帰が深すぎるときは、フレームが途中で止まるのではなく、実行ファイルごと落ちる。

`App.Use` で別のゲームを開くゲームは、開かれるゲームもそれぞれ C にして、1 つの実行ファイルに入れる。C# は変えなくてよい。`App.Use` に渡した module は、入れたゲームを選ぶ名前になる。入れていないゲームは開けず、`App.Status` の `BuildErrors` に出る。開かれたゲームがファイルを読む起点は、`tcs VM` と同じく、module のディレクトリである。

## 配る

```sh
lub export web Game.csproj -o dist
```

`web`、`linux`、`windows`、`macos`、`ios`、`android` のどれかを書く。`windows` は、Windows の lub でだけ書き出せる。

`-o` には、新しいディレクトリか空のディレクトリを書く。
lub は `Init` と、`App.Exporting()` が `true` の `Frame` を 1 回だけ動かし、その間にゲームが使ったものを `dist` に集める。GPU もウィンドウも使わない。

| `dist` に入るもの | |
| --- | --- |
| `Game.tcsb` | ゲームのバイトコード |
| `Game.csproj` | マウントの宣言を読むため |
| `Io` や `Assets` で読んだファイル | 元と同じパスに置く。`cs-lib/…` も入る |
| `cache/shader/` | そのプラットフォームの形にコンパイルしたシェーダ |
| `index.html` | `web` のとき。プレイヤーと上のものすべてを中に持ち、これだけで動く |

`--entry` を付けて書き出すと、`.tcsb` と `.csproj` は、`--entry` に書いた名前になる (`--entry Cave.Game` なら `Cave.Game.tcsb`)。その `.tcsb` を起動すると、そのクラスが動く。

書き出しの間、`save/` と `AppData` のマウントは空の一時ディレクトリを指し、終わると消える。自分の記録は書き換わらず、`dist` の中身も自分の記録では変わらない。`--state-dir` を付けると、そのディレクトリを使う。

`.csproj` で宣言したマウント ([ファイルとアセット](09-io.md)) の下のファイルは、遊ぶ人のものなので入らない。
宣言せずに `--mount` だけで渡した名前は、書き出したゲームには無い。その下のファイルを読むと、`lub export` はファイルの名前を出して失敗する。

この 1 フレームで使わなかったファイルとシェーダは入らない。先の場面で使うものがあれば、`App.Exporting()` のときにまとめて読む。

```csharp members
static readonly List<string> stages = ["data/stage1.png", "data/stage2.png", "data/stage3.png"];

void ReadAll()
{
    if (!App.Exporting()) return;
    foreach (var stage in stages) _ = Io.LoadBytes(stage);
    _ = Assets.Shader("ending", "data/ending.vs.slang", "data/ending.fs.slang");
}
```

デスクトップでは、`dist` に `lub` の実行ファイルと、その隣にある共有ライブラリを置く。`lub` を引数なしで起動すると、隣の `.tcsb` が始まる。

Web では、`index.html` を開くか、サーバに置く。WebGPU の使えるブラウザ (Chrome、Edge、Safari、Firefox) で動く。

## Android でオプションを付ける

Android のゲームには、`adb` でつないだ PC から、`debug.lub.args` にオプションを書いて渡す。アプリは作り直さなくてよい。

```sh
adb shell "setprop debug.lub.args '--profile 120'"
adb shell am start -S -n com.example.game/lub.PhoneActivity
adb logcat -s SDL/APP
```

- オプションは、次に起動したときに効く。`am start -S` は、動いているゲームを止めてから起動する。`com.example.game` には、そのアプリの package を書く。Quest では、`lub.PhoneActivity` の代わりに `org.libsdl.app.SDLActivity` と書く。
- `lub Game.csproj` のオプションのうち、使えないのは `--extension` だけである。全部で 91 文字まで書ける。空白で区切るので、空白のある値は書けない。
- 消すか、端末を再起動するまで、その端末で起動する lub のアプリの全部に効く。消すときは `adb shell "setprop debug.lub.args ''"` とする。
- `debug.lub.args` から受け取ったオプションは、起動したときにログに出る。

## 画面の更新の速さ

`Frame` は、画面が更新されるたびに 1 回呼ばれる。PC では、モニターの設定の速さになる。
Android のスマホでは、その端末で出せる一番速い更新を求める。求めた速さになるかは、端末の設定、電池の節約、熱さで決まる。Android 10 では求める方法が無く、端末が決めた速さになる。

1 フレームが更新の間隔に入らなければ、画面は次の更新まで前の絵のままになる。120 Hz なら、1 フレームは 8.3 ms である。

## 画面の大きさ

PC のウィンドウは、`App.Config` の `Width` × `Height` で開く。
スマホと Web では、いつも画面いっぱいに描く。ノッチやカメラの穴で隠れる所は使わない。

いま描いている大きさは `Gfx.Size` が返す。端末の向きやブラウザの窓が変わると、その大きさも縦横の比も変わり、`WindowResizeEvent` が届く。比が変わっても形をゆがめない書き方は、[座標系と数学](04-coordinates.md) にある。

スマホの画面は画素が細かく、全部を描くと GPU が間に合わないことがある。`MaxPixelDensity` で上限を決めると、少ない画素で描いた絵を、画面の大きさに引き伸ばす。

```csharp statements
App.Config(new ConfigOptions { MaxPixelDensity = 2 });
```

Web では、`index.html` の `canvas` に CSS で大きさを付ければ、ゲームはその箱いっぱいに描く。次の CSS を `<style>` に足すと、いつも 16:9 で画面の真ん中に置く。

```css
canvas {
  position: absolute;
  inset: 0;
  margin: auto;
  aspect-ratio: 16 / 9;
  width: min(100vw, 100dvh * 16 / 9);
  height: auto;
}
```

## Web ページと話す

Web のゲームは、通信やログインのような、ブラウザにしかないものを `Host` でページの JavaScript に頼む。
ページは、ゲームが始まる前に `window.lubHost` を用意する。`index.html` にスクリプトを書き足せばよい。

```js
window.lubHost = {
  // ゲームが Host.Poll() で、先頭から 1 つずつ取り出す
  queue: [{ topic: "name", payload: "Alice" }],
  // ゲームの Host.Send が届く。payload は UTF-8 の Uint8Array
  onMessage(topic, payload) {
    console.log(topic, new TextDecoder().decode(payload));
  },
};
```

```csharp members
string playerName = "";

void Talk(int score)
{
    Host.Send("score", $"{score}");
    while (Host.Poll() is { } message)
        if (message.Topic == "name") playerName = message.Payload;
}
```

ページの用意が無いときと、Web でないときは、`Host.Available()` が `false` で、`Send` は何もせず、`Poll` は `null` を返す。
