# 実行モードと配布

TinyC# で書いたゲームコードは、同じソースのまま 3 つの実行モードで動かせる。

## 3 つの実行モード

- `tcs VM` モード: バイトコード (`.tcsb`) にコンパイルしてプレイヤー上で動かす。`lub Game.csproj`・`lider`・Web 配布で使われ、開発時はホットリロードが効く。
- `tcs C` モード: `tcs c` で C コードへ変換し、`liblub` と静的リンクして単一のネイティブ実行ファイルにする。実行性能を重視する配布向け。
- `.NET` モード: `dotnet run` で実 `.NET` 上から共有ライブラリ `liblub` を呼ぶ。IDE の補完・デバッガの利用や、`tcs VM` との挙動比較に使える。

`.NET` モードで雛形プロジェクトを動かすときは、`Game.csproj` 内の `LubRoot` に lub アーカイブの展開先パスを指定する (既定では相対パス `../..` を参照する)。

## `lub` CLI のオプションと環境変数

```sh
lub <Entry>.csproj|<Entry>.tcsb [options] [-- <ゲームの引数>...]
lub check <Entry>.csproj
lub edit [<Entry>.csproj] [options] [-- <lider の引数>...]
lub export <web|linux|windows|macos|ios|android> <entry> -o <dir>
```

`lub edit` はゲームを専用エディタ (lider) で開く (下の「lider で開く」)。

| オプション / 環境変数 | 内容 |
| --- | --- |
| `--entry CLASS` | エントリクラス名を明示する |
| `--backend B[:D]` | グラフィックスバックエンド B で、device D に描く (下の「描く backend と device を選ぶ」) |
| `--extension LIB` | ネイティブの VM 拡張ライブラリを読み込む |
| `--capture PNG` | 指定フレームの描画結果を PNG に保存して終了する |
| `--capture-frame N` | `--capture` で保存するフレーム番号 |
| `--fixed-dt S` | 毎フレームの `dt` を固定秒 (`0 < S <= 0.25`) にする (テスト・再現用)。ゲームが読む時計も壁時計を読まない。`Sys.Seconds` は frame ごとに `S` 進む。`Sys.ActualFps` は 0 から始まり、`ceil(1e9 / d) + 2` frame 目から `1/S` (小数第 3 位に丸め) を返す。`d` は `S` を float にして ns 単位に丸めた値なので、この frame は `ceil(1/S) + 2` から前後に 1 つずれることがある (`0.02` なら 52 frame 目、`0.04` なら 28 frame 目、`0.0333333333` なら 32 frame 目) |
| `--readback-fixed-latency` | frame の中で呼んだ `Gfx.ReadTexture` の結果を、その frame の 2 つ後の frame に届ける。`Gfx.Pick` の結果 (`Gfx.PickResult`) を、draw を記録した frame の 2 つ後の frame に届ける。draw を記録するのはふつう `Pick` を呼んだ次の frame で、前の `Pick` の draw を記録している frame に呼んだときはそれより後の frame になる。新しい `Pick` は前の `Pick` の結果を捨てる (`ConfigOpts.ReadbackFixedLatency` の既定を true にする) |
| `--digest` | フレームごとの API 呼び出しダイジェストを出力する |
| `--headless` | 窓を出さず、音の device を開かず、OS の入力を読まず、D-Bus につながずに動かす (下を参照) |
| `--window` | 窓を出す。`--headless` の反対で、`--virtual` の実行を人が見るときに足す |
| `--control` | 標準入力の命令で frame を進め、入力を入れ、撮り、待つ (下の「program から動かす」) |
| `--state-dir DIR` | この実行が書くもの (build とセーブ) を DIR の下に置く (下の「実行が書く場所」) |
| `--debug` | 人がデバッグしている。ゲームのコールバックが返らなくても lub を終えない (「ライフサイクルとホットリロード」の「返らないコールバック」) |
| `--virtual` | program が命令で動かす実行のための switch の組 (下の「program が動かす実行」) |
| `--mount PREFIX=DIR` | ゲームの path のうち PREFIX で始まるもの (`cs-lib/...` や project が宣言した mount) を、lub が決める所でなく directory DIR から引く。宣言していない PREFIX にも与えられる。DIR は lub を起動した directory から。何度でも書けるが、同じ PREFIX を 2 回書くと error (「ファイルとアセット」の「mount」) |
| `-h`, `--help` | ヘルプを表示して終了する |
| `LUB_PROFILE=1` | CPU プロファイラを有効化 (`LUB_PROFILE_START_FRAME` / `FRAME` / `EVERY` / `LABEL`) |

値を取るオプションに値が無いとき、値を取るオプションを 2 回書いたとき (`--extension` と `--mount` は何度でも書ける)、知らないオプションを書いたときは、lub は起動の時点で error で終わる (終了コードは 1)。
空の値と `-` で始まる値も、値が無いとみなす (`lub: --backend needs <backend>[:<device>]`)。設定されていない変数 `B` を `--backend $B --headless` と渡した script で、次のオプションを値に取って別の error になるのを防ぐため。lub が取る値に `-` で始まるものは無い (数は負にならず、`-` で始まる path は `./-x.png` と書く)。
tcs C の実行ファイルと `.NET` の `App.Run` も、受けるオプションについて同じ error を出す。
値を取らないオプション (`--headless` など) は、2 回書いても 1 回書いたのと同じ。
`--headless` と `--window` は反対なので、両方書くと error で終わる。

`--` より後ろはゲームの引数で、lub は読まずにそのままゲームに渡す。ゲームは `App.Args()` で受け取る。
`lub Game.csproj --virtual -- --level 3` なら、lub は `--virtual` を読み、ゲームは `--level` と `3` を受け取る。
`--` が無ければ `App.Args()` は空。tcs C の実行ファイルと `.NET` の `App.Run` も同じに `--` より後ろを渡す。

`lub` (tcs VM の player) 以外が受けるオプションは次の通り。

- tcs C の実行ファイルは、`--entry`、`--extension`、`--readback-fixed-latency` のほかを受ける。build をしないので、`--state-dir` に置くのはセーブだけ。
- `.NET` の `App.Run` は、`--backend`、`--fixed-dt`、`--capture`、`--capture-frame`、`--digest`、`--readback-fixed-latency`、`--headless`、`--state-dir` (セーブだけ)、`--mount` を受ける。命令で動かす口 (`--control`) が無いので `--virtual` と `--window` も無く、コールバックの時間を見ないので `--debug` も無い。
- Web の player は `--state-dir` と `--virtual` を受けない。セーブは page の IndexedDB に置き、build もせず、page が見せるので窓を隠せない。

### lider で開く (`lub edit`)

`lub edit Game.csproj` は、ゲームを動かしたままコードを書き直すエディタ (lider) でゲームを開く。
lider は lub に入っている。`lub Game.csproj` と同じく、`Game.csproj` は lub を起動した directory から引き、どこから起動してもよい。

- lider から見て `work/` はゲームの directory。ゲームを渡さない `lub edit` では、lub を起動した directory。
- lider の、利用者ごとの data (key の割り当て、かな漢字変換の学習) は `liderdata/` で、その場所は `AppData` の mount と同じに lub が決める (`<app>` は `lider`)。`--state-dir` (と `--virtual`) を付けると、その中に置く。
- かな漢字変換の辞書 (`mozc.dict`) は lub に入っておらず、lub の実行ファイルの directory の隣の `lider/data/` (配布の一式の `lub/lider/data/`) から `dict/` として読む。無ければ、かな漢字変換 (Ctrl+Space) は使えない。
- lider が開いたゲームは、`lub Game.csproj` と同じく、`Game.csproj` が宣言した mount を持つ (「ファイルとアセット」の「mount」)。
- `--mount work=<dir>`、`--mount liderdata=<dir>`、`--mount dict=<dir>` は、それぞれに別の directory を渡す。
- `--mount lider=<dir>` は、lub に入った lider の代わりに `<dir>` の lider を動かす。`<dir>` が lider の source (`lider/src`) なら、lub は lider をゲームと同じに build し、lider の C# を保存すると lider に hot reload する。lub が動かすのは `<dir>` の一番上の `.tcsb`、無ければ `.csproj`。
- `--` より後ろは lider の引数 (`lub edit Game.csproj -- --active --open work/Game.cs`)。lider が受ける引数は `lider/src/Core/Options.cs` の先頭にある。
- ほかのオプション (`--virtual`、`--backend`、`--state-dir` など) は `lub Game.csproj` と同じ。

### 描く backend と device を選ぶ (`--backend`)

`--backend <backend>[:<device>]` で、どのグラフィックスバックエンドで、どの device に描くかを選ぶ。
backend は `d3d12` / `vulkan` / `metal` / `sdlgpu` / `openxr` のどれか。
device を省くと、その機械の GPU で描く。
device を付けると、その device で描く。

- `d3d12:warp`: Windows の CPU ラスタライザ (WARP) で描く。
- `vulkan:<名前>`、`sdlgpu:<名前>`: 入っている Vulkan の実装 (ICD) を名前で選ぶ。名前は `lavapipe` (Mesa の CPU ラスタライザ) と `swiftshader`。Vulkan loader が ICD を探す directory (`/usr/share/vulkan/icd.d` など) から探す。
- `vulkan:<path>`、`sdlgpu:<path>`: ICD の manifest (`.json`) を path で選ぶ。その directory に無い ICD (Chrome に入っている SwiftShader など) に使う。

ICD を選ぶと、lub は自分のプロセスの Vulkan loader にその ICD だけを読ませる。
見つからない device や、backend に合わない device (`metal:warp` など) を渡すと、lub は起動の時点で error で終わる (終了コードは 1)。

ゲームも `App.Config` の `ConfigOpts.Backend` に同じ形の組を渡して選べる。どの組で描くかは、次の順で決まる。

1. `--backend` があれば、その組。`App.Config` が違う組を渡していれば、`config: backend '<組>' is overridden by --backend` をログに 1 行出し、その組は使わない。
2. 無ければ、`App.Config` の組。
3. どちらも無ければ、その OS の既定 (Windows は `d3d12`、Linux は `vulkan`、macOS と iOS は `metal`) で、機械の GPU に描く。

`--backend` が勝つので、CI や agent は、ゲームがどの組を選んでいても、GPU の無い機械で `lavapipe` や `warp` に描かせられる。

`App.Config` の組が効くのは、起動して最初の `OnInit` だけ。
VM を作り直したあとの `OnInit` で違う組を渡すと、`config: backend '<組>' applies after restarting lub` をログに出し、動いている backend は変わらない。
そのため、ゲームの設定画面で backend を選ばせるときは、選んだ組を保存し、lub を起動し直してもらう。
次の起動の `OnInit` で、保存した組を `App.Config` に渡す。

```csharp
public static void OnInit()
{
    // 設定画面が保存した組。まだ無ければ null で、既定の組になる
    Io.LoadText("save/mygame/backend.txt", out var backend, out _, out _, out _);
    App.Config(new ConfigOpts { Backend = backend });
}

// 設定画面で選ばれたとき。描く組が変わるのは、次に起動したとき
static void OnBackendChosen(string backend)
{
    Io.SaveText("save/mygame/backend.txt", backend);
}
```

### 窓を出さずに動かす (`--headless`)

`--headless` を付けると、lub は窓を出さず、音の device を開かず、OS の入力 (キーボード・マウス・ゲームパッド) を読まない。
それでも毎フレームが進み、描かれる。
display の無い機械 (CI など) でも、`DISPLAY` や `WAYLAND_DISPLAY` が無くても動く。

- どの backend も、メインパスは lub が持つ画像 (メイン画像) に描く。窓があるときは、その画像を毎フレーム窓へ写して見せる。
- `--headless`、`--capture`、`--control` のとき、メイン画像の大きさは `App.Config` の `Width` / `Height` (無ければ 1280x720) で、窓の大きさが変わっても変わらない。窓があれば、その画像を窓の大きさに引き伸ばして見せる。
- `--capture` と `--capture-frame` は、窓の有無によらずメイン画像を読む。
- `Input.Focused()` は常に true を返す。
- D-Bus の session bus にも system bus にもつながない。session bus の address が無いときに bus を起動すること (X11 の `dbus-launch`) もしない。
- backend の `d3d12` (`warp` を含む)・`vulkan`・`sdlgpu`・`metal` で使える。`openxr` は窓が無いと描けないので、起動の時点で error で終わる。

## program が動かす実行 (`--virtual`)

`lub Game.csproj --virtual` は、agent や test のような program が命令で動かすための実行を起動する。
窓も音も OS の入力も使わず、同じ命令の列は同じ画像を撮り、終わると何も残さない。
同じ source directory から何本同時に動かしても互いに何も共有しないので、ゲームを複写しなくてよい。

`--virtual` は次の switch をまとめて入れる。

| switch | `--virtual` での値 |
| --- | --- |
| `--control` | 入れる |
| `--headless` | 入れる |
| `--fixed-dt` | `0.0166666666666667` (1/60 秒。物理の world の既定の `FixedDt` と同じで、1 frame に物理が 1 step 進む) |
| `--backend` | その OS の CPU で描く device。Linux は `sdlgpu:lavapipe`、Windows は `d3d12:warp`。macOS には CPU で描く device が無いので `metal` (機械の GPU) |
| `--state-dir` | その実行のために作る一時 directory (`$TMPDIR/lub-XXXXXX`、Windows は `%TEMP%` の下)。lub が終わると中身ごと消す |

どの switch も単独で使え、`--virtual` と一緒に書いた switch は `--virtual` の値より勝つ。

- `lub Game.csproj --virtual --fixed-dt 0.02`: frame を 0.02 秒ずつ進める。
- `lub Game.csproj --virtual --backend vulkan:lavapipe`: vulkan で描く。
- `lub Game.csproj --virtual --state-dir out`: `out` に書き、終わっても消さない。セーブを確かめた証拠として残したいときに使う。
- `lub Game.csproj --virtual --window`: 同じ実行を窓に描き、人が見る。

`lub --help` も、その OS で `--virtual` が入れる switch を表示する。
SIGKILL などで lub が後始末をせずに終わると、一時 directory は残る。

## 実行が書く場所 (`--state-dir`)

`--state-dir DIR` を付けると、lub がその実行のために書くものを全部 DIR の下に置く。
DIR が無ければ作る。相対 path は lub を起動した directory から。

| 場所 | 書くもの | `--state-dir` が無いとき |
| --- | --- | --- |
| `DIR/build/<project の directory 名>-<8 桁の 16 進>/` | `.csproj` の build (`<Entry>.tcsb`)。16 進は project の directory の path の hash で、同じ名前の別の project と重ならない。`App.Use` で開いた `.csproj` の build もここに並ぶ | project の `.lub/` |
| `DIR/save/<名前>/` | ゲームの `save/<名前>/` (「ファイルとアセット」の「セーブデータ」) | ユーザーの保存領域 |
| `DIR/appdata/<app>/` | project が宣言した `AppData` の mount (「ファイルとアセット」の「mount」) | その app のユーザーごとの data の directory |

`--state-dir` が無ければ、どれも今まで通りの場所に書く。
ホットリロードは build の場所によらず同じに効く。
`lub check` はオプションを取らず、何も書かない。
`--capture` と `run` の `capture` の PNG は、渡した path に書く。
DIR の外に残るのは、GPU の driver や Vulkan の layer が持つ cache (Mesa の `~/.cache/mesa_shader_cache` など) だけ。内容で引く cache なので、同時に動く実行が互いの結果を変えることはない。

## program から動かす (`--control`)

`lub <Entry>.csproj --control` で起動すると、lub は標準入力から命令を 1 行に 1 つ受け、標準出力に答えを 1 行に 1 つ返す。
命令も答えも、1 行が 1 つの JSON object。
lub が書く行は UTF-8 で、文字列の中の UTF-8 でない byte (命令にあったものも) は U+FFFD (`\ufffd`) にする。
ゲームを確かめる program (test や検証の手順) が、人の代わりに入力を入れ、画面を撮り、reload を待つための口。

lub は命令が言うときだけ frame を進め、reload を当てる。
入力も命令だけから入り、OS の key、mouse、gamepad は届かない (窓を閉じることと大きさを変えることだけは届く)。
frame loop の回り方も命令だけが決め、環境変数 `SDL_MAIN_CALLBACK_RATE` (SDL の hint) は効かない。
そのため `--fixed-dt` と組めば、同じ命令の列は同じ frame に同じ入力を入れ、同じ画像を撮る。
`--fixed-dt` のとき、ゲームが読む時計 (`Sys.Seconds`) は frame で進むので、命令の間に経った時間はゲームに見えない。
それでも run ごとに変わるのは、seed を渡さない `TinySystem.Random` の列 (`new Random()` と、`Random.Seed` を呼ばない `Random.Shared`) と、かかった時間を測る値 (`Sys.TakeProfile`、`Sys.TakeGcPauses`、`Sys.TakeGpuPasses`、`Phys2d.Profile`、`Phys3d.Profile`) で、同じ画像にしたいゲームはこれらで絵を変えない。
`Gfx.ReadTexture` と `Gfx.Pick` の結果が何 frame 目に届くかも、`--readback-fixed-latency` (または `ConfigOpts.ReadbackFixedLatency = true`) を付けないと GPU が終わり次第で決まり、backend と環境で変わる。tcs C の実行ファイルはこの flag を受け付けないので、`ConfigOpts.ReadbackFixedLatency = true` で固定する (tcs C では `Gfx.ReadTexture` が使えないので、固定するのは `Gfx.Pick` だけになる)。
`--headless` と組めば、窓も display も無い機械で動かせる。窓があってもなくても、同じ命令の列は同じ答えと同じ画像を返す。
`--virtual` (上) は、これらをまとめて入れる。

```sh
$ lub Game.csproj --virtual
{"cmd":"run","frames":10,"capture":"before.png"}
{"ok":true,"frame":10}
{"cmd":"key","key":"space","down":true}
{"ok":true,"frame":10}
{"cmd":"run","frames":1}
{"event":"log","frame":11,"text":"flap"}
{"ok":true,"frame":11}
{"cmd":"quit"}
{"ok":true,"frame":11}
```

命令は来た順に 1 つずつ実行し、答えを返してから次の命令を読む。
1 行には必ず 1 つの答えを返す。空の行や空白だけの行も、失敗の答えになる。
文字列 (field の名前も) に U+0000 (`\u0000`) を含む命令は失敗する。
答えは `"ok"` と、それまでに走り終えた frame の数 `"frame"` を持つ。
失敗した命令の答えは `{"ok":false,"error":"...","frame":N}` で、その命令は何も変えず、frame も進めない。
`run` は、frame を進める前に `capture` の path に書けることを確かめる。
frame を進めた後で失敗するのは、撮った画像を GPU から読めないか書けないとき (disk が一杯など) と、lub が終わるとき (下) だけで、そのときも `"frame"` は進めた後の数を示す。

| 命令 | すること | 答えに足すもの |
| --- | --- | --- |
| `{"cmd":"run","frames":N}` | N frame 進める。`"capture":"<path>.png"` を付けると、最後の frame を PNG に書く。相対 path は lub の作業 directory (lub を起動した directory) から | |
| `{"cmd":"key","key":"space","down":true}` | key を押す (`false` で離す)。名前は `Input.KeyDown` と同じで、修飾 key は SDL の名前 (`"left ctrl"`、`"left shift"`、`"left alt"`)。押していない key は離せない。押している key をもう一度押すと key の repeat になる | |
| `{"cmd":"text","text":"Hi!"}` | 1 文字ごとに、その文字を打つ key を押して離す (要るときは Shift も)。`\n` は Enter、`\t` は Tab。修飾 key を押している間と、US 配列で打てない文字は失敗 | |
| `{"cmd":"mouse","x":X,"y":Y}` | mouse を動かす。座標はメイン画像の pixel で、`Input.MousePos` と同じ (窓があっても、窓の大きさによらない) | |
| `{"cmd":"mouse","button":1,"down":true}` | button を押す (`false` で離す。番号は `Input.MouseDown` と同じ) | |
| `{"cmd":"mouse","wheel_x":0,"wheel_y":1}` | wheel を回す | |
| `{"cmd":"pad","slot":0,"connected":true}` | slot に gamepad をつなぐ (`false` で抜く) | |
| `{"cmd":"pad","slot":0,"button":"South","down":true}` | button を押す (`false` で離す)。名前は `PadButton` | |
| `{"cmd":"pad","slot":0,"axis":"LeftX","value":0.5}` | 軸を傾ける。名前は `PadAxis`、値は `Input.GamepadAxis` と同じ範囲 | |
| `{"cmd":"wait","for":"reload"}` | 次の reload が終わるまで待つ (frame は進めない)。reload は、この命令が待つ間にだけ当てる。この命令の時点で変更が見つかっていなくても待つので、file を保存してから送る。`"timeout"` に秒を付けると、それまでに終わらなければ失敗。標準入力が終わっていると、待たずに失敗する | `"reload"`: `applied`、`build_failed`、`restarted`、`failed` (下)。`build_failed` と `failed` は `"errors"` に理由 |
| `{"cmd":"wait","for":"log","text":"...","frames":N}` | text を含む行をゲームが書くまで、最大 N frame 進める | `"text"`: その行。N frame の間に書かなければ `"text"` は無い (失敗ではない) |
| `{"cmd":"inspect","path":"Game"}` | `Sys.Inspect` と同じに、値の木の節の子を返す。根 (空の path) の子は entry class で、その static field から辿れる値が見える。辿れない path は失敗。`"offset"` (何番目の子から) と `"count"` (いくつ。1 から 4096) も付けられる (省くと先頭から 4096 個) | `"nodes"`: 子ごとに `path`、`name`、`text`、`type`、`id`、`count`、`cycle` |
| `{"cmd":"quit"}` | 窓を閉じたときと同じに終わる (`OnQuit` を呼ぶ) | |

reload の終わり方は次の 4 つ。

- `applied`: 差分を、動いている VM にその場で当てた (`OnReload` を呼ぶ)。
- `build_failed`: 変換が error で終わった。動いているコードはそのまま (`OnBuildFailed` を呼ぶ)。
- `restarted`: その場で当てられない変更 (型を消す、型の種類や基底を変える、static field の初期化子を消すなど) か、`.tcsb` を直接動かしていてそれが書き換わった。`OnQuit` を呼んでから、VM を `OnInit` から作り直した。始まっていなかったゲーム (下) は、`OnInit` から始めた。
- `failed`: 当てられなかった。作り直す module が読めない (壊れた `.tcsb`、static field の初期化子が失敗するなど) ときは、`restarted` と同じに `OnQuit` を呼んでから読もうとしたので、次に書き換わるまでゲームは動かない。

`.csproj` を渡すと、lub は最初の build が終わるまで命令を読まずに待つ。
最初の build が error で終わるか、できた module が読めないと (`.tcsb` を渡して読めないときも)、ゲームは始まらないまま命令に答える。

- `run`、`wait` の `log`、`inspect` は失敗し、答えの `"errors"` に理由 (build の error か、module が読めない理由) を持つ。`"frame"` は 0。
- 入力の命令は、ゲームの最初の frame の前に届く。
- `wait` の `reload` は次の build を待ち、その build でゲームを `OnInit` から始めて `restarted` を答える。`OnInit` の `App.Config` は、すぐに始まったときと同じに backend とメイン画像の大きさを決める。build が error なら `build_failed`、module が読めなければ `failed` を答え、ゲームは始まらないまま。

入力の命令は、次に進める frame の前に、OS の入力と同じ道でゲームに届く (`Input.*` が読む状態に入り、`OnEvent` に渡る)。
key が打つ文字 (`EventData.Typed` と `Plain`) は、OS の配列の設定によらず US 配列で決まる。
始めは何も押しておらず、mouse は (0, 0) にあり、窓は入力のフォーカスを持つ。

ゲームが書いたものと、ゲームのエラーは、標準出力に event の行として出る。
`frame` は、書いたときに走っていた frame の番号 (frame の外で書いたものは、それまでに走り終えた frame の数)。

- `{"event":"log","frame":N,"text":"..."}`: `Console.Write` と `Console.WriteLine` で書いた 1 行
- `{"event":"digest","frame":N,"hash":"..."}`: `--digest` の値
- `{"event":"error","frame":N,"in":"OnFrame","text":"..."}`: `in` の callback がエラー (C# の例外にあたるもの) で止まった。`text` はエラーの文で、tcs VM の player では C# の stack trace を含む

標準入力が終わると、それまでに来た命令を終えてから `quit` と同じに終わる。最初の build の間でも、来た命令が無いまま標準入力が終わるか、signal を受けると、build を待たずに終わる。
lub が終わるときは、`OnQuit` が書いた行を出してから、`quit` の答えか、終わることで途中で止まった命令 (ゲームが `App.Quit` を呼んだ、窓を閉じた、signal を受けた) の失敗の答えを出し、標準出力を閉じる。
その後ろに送られていた行 (`quit` の後の行など) は読まず、答えない。
読まれずに一杯の標準出力へ行を書きかけたところで signal を受けても、その行は切らずに最後まで書いてから終わる。
標準出力に書けなくなると (読む側が閉じたなど)、lub は終わる。
SIGPIPE を無視させて起動していれば、標準エラーに `lub: --control cannot write to stdout: ...` を書いて終了コード 1 で終わる。
SIGPIPE が既定の動作のままだと、その signal で終わることがある (tcs C の実行ファイルと、`.tcsb` を渡した tcs VM の player)。
Python の `subprocess` で起動した lub は、Python 自身が SIGPIPE を無視していても、`restore_signals=False` を渡さないかぎり SIGPIPE が既定の動作に戻る。
標準入力の終わりで終わるときは答えるものが無く、`OnQuit` が書いた行の後に標準出力が閉じる。
どの終わり方でも、標準出力が閉じたところが行の終わり。

ゲームのコールバックが 10 秒たっても返らないと (「ライフサイクルとホットリロード」の「返らないコールバック」)、lub は、走っている命令か、まだ取っていない次の命令に `{"ok":false,"error":"OnFrame has not returned in 10 seconds, so lub ends (exit code 1)","frame":N}` と答え、ほかの行を書かずに終了コード 1 で終わる。
program が標準入力と標準出力を閉じて去った後でも、同じに終わる。
コールバックの中でゲームが書いた行を program が読まずにいて、lub が書けずに待つ間は、10 秒に数えない。
`--debug` を付けると、返るまで待ち続ける。

標準出力にはこの口の行だけが出る。
lub 自身のログと、ほかに標準出力へ書かれたものは標準エラーに出る。
`--capture` とは組めない (撮るのは `run` の `capture`)。

`tcs c` で作った実行ファイル (`tcs C` モード) も `--control` を受け、同じ命令に同じ形の行で答える。同じゲームに同じ命令を送れば、tcs VM の player と同じ行と同じ画像を返す。
違うのは次のところ。

- `wait` の `reload` と `inspect` は失敗の答えを返し、何も変えない。tcs C の実行ファイルは reload せず、値の木は tcs VM の player だけが持つ。
- エラーの文 (`error` event の `text`、`OnError` が受ける `message`) は fault の種類 (`divide-by-zero` など) だけで、stack trace を持たない。
- 再帰が深すぎるときの止まり方。tcs VM の player は、呼び出しが VM の stack に収まらなくなると `stack-overflow` のエラー (`error` event) で callback を止めて続ける。tcs C の実行ファイルは C の stack を使うので、どこまで深く呼べるかは OS の stack の上限と C compiler の最適化で決まり、tcs VM の player が止める深さでも動くことがある。C の stack を使い切ると OS に SIGSEGV で止められ、標準出力はそこで終わり、走っていた命令にも後の命令にも答えない。
- callback を受ける API (物理の query など) を callback の中から呼ぶ入れ子は、tcs VM の player では 200 段まで。201 段目の callback は呼ばれずに fault (`call-nesting`) になる。物理の query では、その query が null を返し、fault は event にならず lub のログに出る。tcs C の実行ファイルにはこの上限が無く、深すぎると上の再帰と同じに落ちる。
- static field の初期化子が失敗すると、module が読めない tcs VM の player と同じに、ゲームは始まらないまま命令に答える (`OnInit` も `OnQuit` も呼ばない)。答えの `"errors"` は fault の種類。reload しないので、終わるまで始まらない。
- `WorldCallbacks` の callback (`Filter`、`PreSolve`、`Friction`、`Restitution`) は渡せない。渡すと、渡したゲームの callback (`OnFrame` など) がエラー (`lub-callback-field: WorldCallbacks.Filter` など) で止まる。

### Web の player から動かす

Web の player の page (`web/player.html`) も、`--control` を付けて起動すると同じ命令を受け、同じ形の行を返す。
標準入力と標準出力の代わりに、page の `window.lubControl` を使う。

```js
// 1 行の命令を渡し、lub が書いた行のうち、前の答えの後からこの命令の答えまでを順に受け取る (最後の行が答え)
const lines = await window.lubControl.send('{"cmd":"run","frames":10,"capture":"/ten.png"}');
// [..., '{"event":"log","frame":10,"text":"..."}', '{"ok":true,"frame":10}']
```

- player は postMessage の `setFiles` で起動し、`argv` に `--control` を入れる (`["Game.tcsb", "--control", "--fixed-dt", "0.02"]`)。
  起動するのは最初の `setFiles` だけ。その後の `setFiles` は、file も `send` を受けるかどうかも変えない。
- `send` は、page を読み込んでからならいつ呼んでもよい (`window.lubControl` は page が `playerReady` を送る前からある)。`setFiles` より前に送った行も、`setFiles` と同じ task の中で送った行も、page が持っておき、lub が受けられるようになってから順に渡す。
- `setFiles` の `argv` に `--control` が無いと、それまでに送った `send` もその後の `send` も `the player was not started with --control` の error で reject される。
- 命令は 1 行ずつ渡す。改行を含む文字列は reject される。ほかの文字は U+0000 も含めて UTF-8 の byte のまま lub に届き、標準入力の行と同じ答えになる。対になっていない surrogate (JavaScript の文字列には入りうる) は U+FFFD として届く。
- 行の長さには、native と同じに memory のほかの限りは無い。lub の memory に入らない行は lub に届かず、その `send` だけが `lub has no memory for the line` の error で reject される。
- `OnInit` が書いた行など、最初の答えより前の行は、最初の命令の結果に入る。
- `capture` の path と reload で見る file は、page の file system (MEMFS) の path。撮った PNG は `window.FS.readFile(path)` で読む。
- page は命令を順に受け、答えも順に返すので、答えを待たずに次の命令を送ってもよい。
- 標準入力の終わりにあたるものは無い。終えるときは `quit` を送る。
- lub が終わると、答えを受けていない `send` とその後の `send` は `lub ended` の error で reject される。native で標準出力が閉じるのにあたる。
  - 最初に reject される `send` の error は、lub が最後の答えの後に書いた行を `lines` (文字列の配列) に持つ。native で標準出力の終わりの前に読める行にあたる。たとえば `OnInit` で `App.Quit` を呼ぶゲームなら、`OnInit` と `OnQuit` が書いた行が入る。ほかの error の `lines` は空。
  - page が lub を動いているとみなすのは、lub が起動を終え (lub.js が lub の runtime を page に渡し、lub.wasm が読め、lub の `main` が戻る)、その後は browser の frame loop の 1 回ごとに lub の frame loop を 1 回終えている間だけ。そのため `quit`、ゲームの `App.Quit`、起動の失敗 (`--control` と `--capture` を組んだとき、WebGPU が使えない、lub.js か lub.wasm が読めないか lub のものでない)、wasm の abort や trap のどれでも、lub は終わる。
  - page の script は lub の frame loop を止めない (emscripten の `Module.pauseMainLoop` を呼ばない)。止めると、page は lub が終わったとみなす。

lub は browser の frame loop (`requestAnimationFrame`) の 1 回ごとに、命令が無ければ待ち、`run` なら 1 frame 進め、`wait` の `reload` なら 1 度 file を見る。
`--control` の下では、`setFiles` の `env` に `SDL_MAIN_CALLBACK_RATE` があっても、lub の frame loop は browser の frame loop の 1 回ごとに回る。
browser では GPU から画像を読むのを待って止まれないので、`capture` は画像が届いた後の回で答える。
`send` が渡した行は次の回に取られ、答えは lub がその行を書いたときに `send` の結果になる。
そのため page と lub の間で frame がずれることはなく、`--fixed-dt` と組めば同じ命令の列は同じ行と同じ画像を返す。
描く device が違うので、画像は native の player と同じ byte にはならない。

## 配布物の書き出し (`lub export`)

`lub export` は GPU やウィンドウを使わずに `OnInit` → `OnExport` を 1 回実行し、対象プラットフォーム向けの配布スナップショットを書き出す:

```sh
lub export <platform> Game.csproj -o dist/
```

`<platform>` には `web`・`linux`・`windows`・`macos`・`ios`・`android` のいずれかを指定する (`windows` は DXIL 生成に `dxcompiler` が必要なため、Windows 版の `lub` で実行する)。
描かないので `--backend` は取らず、付けると error で終わる (終了コードは 1)。

出力ディレクトリには次がまとめられる:

- ゲームのバイトコード (`<Entry>.tcsb`)
- ゲームの `.csproj` (`<Entry>.csproj` として。スナップショットのプレイヤーはここから mount の宣言を読む)
- `OnInit` / `OnExport` 中に `Io.Load*` で読み込んだファイル (project の directory からの同じ相対 path に複製。mount の下の file は同梱されない)
- 対象プラットフォームのグラフィックスバックエンド向けに事前コンパイルしたシェーダ (`cache/shader/`)

`OnExport` で宣言されなかったシェーダはキャッシュに入らないため、Slang コンパイラを持たないプレイヤー (Web 等) では実行時にエラーになる。

ネイティブ配布では、出力したスナップショットと同じディレクトリにプレイヤー (`lub` 実行ファイルと必要な共有ライブラリ) を置くと、引数なしで起動したときに隣の `.tcsb` を自動で実行する。どの directory から起動しても、ゲームは実行ファイルの directory から file を読む。

## Web 配布 (WASM + WebGPU)

Web プレイヤーは `liblub` と `tcs VM` を WASM にしたもの (`lub.js` / `lub.wasm`) で、WebGPU で描画する。ゲームの C# コードはネイティブと同じまま動く。

`lub export web` は、スナップショットと Web プレイヤーを圧縮して埋め込んだ 1 枚の `index.html` を出力する。外部ファイルを読めない環境でも単体で動作する。

独自の Web ページへ組み込む場合は、生成された `index.html` にスクリプトを書き足すか、起動スクリプトを自分のページへ写して使う。起動処理は WebGPU デバイスを作ってプレイヤーへ渡し、ゲームが読むファイルを MEMFS に配置してから `lub.js` を読み込む。

### 対応ブラウザ

WebGPU に対応したブラウザ (Chrome / Edge / Safari / Firefox の WebGPU 有効版) で動作する。

## Web ページの JS とやり取りする (`Host`)

ページ側で `window.lubHost` を定義しておくと、ゲームから `Host` API でトピックとペイロードをやり取りできる。通信 (WebTransport 等) やクリップボードのようにプレイヤーが持たない機能はページ側の JS に置く:

```js
window.lubHost = {
  // ゲームの Host.Poll が先頭から 1 件ずつ取り出す (payload は Uint8Array か string)
  queue: [],
  // ゲームの Host.Send が届く (payload は UTF-8 の Uint8Array)
  onMessage(topic, payload) {},
};
```

- `Host.Available()`: `window.lubHost.onMessage` が関数のとき `true`。
- `Host.Send(topic, payload)`: `onMessage` を同期で呼ぶ。`onMessage` が無いときや `topic` が 255 バイトを超えるときは捨てる。
- `Host.Poll(out topic, out payload)`: `queue` の先頭を取り出す。空のときは `topic` が `null`。
- ネイティブ環境では `Available()` が `false` を返し、`Send` / `Poll` は何もしない。
