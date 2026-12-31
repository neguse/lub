# lider

lub のゲームを動かしたまま、コードを書き直し、調べるためのエディタである。

lider も、lub の上で動く TinyC# のアプリである。開いたゲームは、lider の中で別の app として動く (`App.Use`)。
C# を読んで動いているゲームに当てるのは lub で、lider は、保存していない本文を lub に渡し (`App.Edit`)、ゲームの絵、値、エラーを受け取って見せる。

```mermaid
flowchart LR
    you["キーと文字"] --> lider["lider"]
    lider -->|保存| disk["ゲームの .cs"]
    disk --> saved["保存した版の<br>ゲーム"]
    lider -->|保存していない本文| draft["編集中の版の<br>ゲーム"]
    saved -->|絵、値、エラー| lider
    draft -->|絵、値、エラー| lider
```

## 動かす

lider は lub に入っていて、`lub edit` で動く。

```
scripts/build-release.sh                       # lub (lider を含む。要 cargo)
cp -r lider/samples/flappy /tmp/flappy
build-release-linux/lub edit /tmp/flappy/Flappy.csproj -- --active
```

- Ctrl+S で保存すると、動いているゲームが新しいコードになる。外のエディタで保存しても同じで、コードの窓も新しい本文になる。
- 保存していない変更がある間に、外のエディタが同じファイルを保存しても、コードの窓の本文は変わらない。Ctrl+S は、外の変更を上書きするかを先に聞く。上書きしないで undo で全部戻すと、コードの窓は外の本文になる。
- Ctrl+Shift+S で選んだ名前のファイルがもうあるときも、上書きするかを先に聞く。
- `.cs` は、保存するときに空白とインデントを揃える。揃えるのは lub の中の tcs で、規則は C# の標準の整形と同じである (`docs/tcs/design.md` の 11 章)。文法の間違いがあるファイルは、書いたまま保存する。undo 1 回で、揃える前に戻る。
- `--` より後ろは lider の引数。`--active` は、起動したときからコードの窓を出し、focus をコードに置く。無ければ F1 で出す。lider が受ける引数は `src/Core/Options.cs` の先頭、key の割り当ての既定は `src/Editor/Keymap.cs` の先頭にある。
- lub のオプション (`--virtual`、`--state-dir` など) は `docs/manual/11-export-and-run.md` にある。

lider もゲームと同じく、自分のディレクトリと、次の mount のほかは見ない (`docs/manual/09-io.md`)。どれも `--mount work=<dir>` のように、別の directory にできる。

| mount | 中身 |
| --- | --- |
| `work/` | 開いたゲームの directory (ゲームを渡さなければ lub を起動した directory)。lider はゲームを `work/<Game>.csproj` と名指す |
| `liderdata/` | lider の、利用者ごとの data の directory (`src/Lider.csproj` が `AppData` と宣言する。Linux は `~/.local/share/lider/`)。key の割り当ては `keys.txt`、かな漢字変換の学習は `jamo-user.dat` |
| `dict/` | かな漢字変換の辞書 (`mozc.dict`)。lub の実行ファイルの directory の隣の `lider/data/` |

font は lider の project の `data/` から読む。

### 操作

操作はどれも名前のある命令で、Ctrl+P で名前か説明から探して実行できる。
key は命令に割り当てる。`keys:set` で替え、`keys:reset` で既定に戻す。
いま何ができるかは、画面の右下に、指している物に合わせて出る。

- F1 で focus をゲームとコードの間で移す。押した窓にも移る。key は focus のある窓に、mouse は指している窓に届く。
- F5 でゲームを止め、続ける。止めている間は F6 で 1 frame 戻し、F7 で進める。Shift+F5 で最初から作り直す。戻れるのは、frame ごとに控えた状態がメモリの上限 (既定は 256 MB、lider の引数 `--rewind`) に収まる所まで。
- 名前を打つと、そこに書ける名前の一覧が出る。`.` の後ろでは、何も打たないうちから出る。上下で選び、Tab か Enter か mouse で入れる。メソッドの `(` のように、名前の後ろに必ず来るものも一緒に入る。名前を終わりまで打ってあれば、Enter は改行になる。字を消すと、残った字に合う一覧になる。Backspace を押し続けている間は出ず、離すと出る。Esc で閉じ、Ctrl+I でまた出す。まだ保存していない名前も出る。
- `( )` の中で打つと、その呼び出しの引数の名前と型が行の上に出て、いま書いている引数が明るくなる。`///` にその引数のことが書いてあれば、それも出る。Esc は、一覧があれば先に一覧を閉じ、次にこれを閉じる。
- enum や class のように、名前でしか書けない引数やフィールドの値では、何も打たないうちから、型に合うものの一覧が出る。上下で選ぶまでは何も選ばれていないので、Enter は改行になる。Tab は先頭のものを入れる。
- Ctrl+B で、カーソルの所の名前の宣言へ飛び、Ctrl+- で戻る。lub に入っている `cs-lib/` と標準ライブラリの宣言へも飛ぶ。宣言の無い語では、その語で検索を開く。
- コードの数字を押すと、その下にツマミが出る。左右に引くと、ゲームは新しい値で動き続ける。ツマミの上で wheel を回すと、1 目盛りが 10 倍か 10 分の 1 になる。focus がゲームにあれば、focus はゲームに残る。
- `new Vec3(…)` の数字には x、y、z の矢印が、`new Quat(…)` の数字と、`Rotate` と `Quat.FromAxisAngle` の角度には輪が出て、それも引ける。`new Color(…)` と `Color.Hex(0x…)` の前の四角を押すと、カラーピッカーが出る。
- 引いて放すと、ファイルに保存する。このときは空白を揃えず、引いた値のほかは書き換えない。保存していない変更がほかにあれば、それも一緒に保存する。
- 引いている途中の Esc は、引く前に戻す。放した後は、undo 1 回で引く前に戻る。横に出る元の値を押すと、ツマミやカラーピッカーを出したときの値に戻る。フィールドの初期値を引いたり戻したりすると、動いている物のそのフィールドも同じ値になる。
- 止めている間は、ゲームの絵の上の物を押すと、それを描いたコードを開く。手前にコードがあれば、中ボタンで後ろの物を指す。
- Alt+D で、保存した版と、保存していない本文の版を並べる。もう一度で戻る。入力は両方に届き、`game:copy-to-draft` は保存した版の状態を写す。
- Ctrl+E で、エラーの行を順に回る。
- ファイルに書けなかったとき、直した初期値が動いている物に入らないときなどは、理由がコードの窓の下の帯に出る。
- 保存した変更に今の状態を引き継げず、ゲームが最初からやり直したときは、そのことが理由と一緒に同じ帯に出る。
- Alt+L で配置を替える。配置は、どの screen にどの窓をどの規則で並べるかで、`arrange:save` で名前を付けて控えられる。控えた配置は、ゲームの directory の `.lider/arrangements.txt` に残る。始めからあるのは、ゲームの右にコードを並べるものと、ゲームの上にコードを重ねるものである。
- `state:save` で、今のゲームの状態を名前を付けて控える。lider を閉じるまで、`state:load:<名前>` で戻せる。
- Alt と矢印で隣の窓へ、Alt と数字でその番号の窓へ移る。Alt+Shift と矢印で窓を並べ替える。
- 窓を右ドラッグすると掴んで並べ替え、その間の wheel で大きさを変える。窓の外の右ドラッグは、窓の列を動かす。
- Alt を押している間、screen の輪郭と名札が出る。名札を右ドラッグすると screen が動き、その間の wheel で近づけ、遠ざける。

### XR での操作

key はどれも XR でも使える。加えて、頭の向きと 2 つのコントローラーで次のことができる。

- コードの窓を見つめると、focus がその窓に移る。
- trigger は、手が指している所を押す。mouse の左ボタンと同じである。指している所には点が出る。
- 右の grip を引いている間、指しているコードの窓が手に付いて動く。左の grip も引くと、両手の間を広げた分だけ窓が大きくなる。
- 右の stick の上下で、focus のある窓を scroll する。インスペクタを指していれば、インスペクタを scroll する。
- 左の stick を横に倒すと、止めているゲームを 1 frame ずつ戻し、進める。
- X でインスペクタを、Y で画面のキーボードを出し、しまう。キーボードは両手の trigger で打つ。
- focus がゲームにある間は、画面のキーボードだけを押せる。その F1 で focus をコードに戻す。

### lider を直す

lub は build したときの lider を中に持つ。
`lub edit <Game>.csproj --mount lider=lider/src` で起動すると、lub は disk の `src/` の lider を動かし、lider の C# を保存するたびに lider に hot reload する。

C# の IDE は `src/Lider.csproj` を開いて、.NET の C# として検査する。`dotnet build lider/src/Lider.csproj` でも同じに検査できる。
.NET の lider に、かな漢字変換と整形は無い。

### かな漢字変換の辞書

辞書 (`mozc.dict`) はリポジトリに無く、lub にも入らない (jamo は辞書を file として map し、辞書は mozc を取ってきて作る)。
`scripts/build-dict.sh data` で `lider/data/` に作る (要 cargo と curl)。lub の build がリポジトリの一番上の directory (`build-release-linux/` など) にあれば、`lub edit` はそれを `dict/` にする。
配布の一式は `lub/lider/data/` に入れる。

## ブラウザで動かす

lub の web のサイトの入口 (`web/index.html`、`web/lider/main.ts`)。
lub の wasm の build の `lub_edit` (lider を含む lub。`edit/lub.{js,wasm}`) を、page が `edit` の引数で起動する。ゲームの C# も、ブラウザの中の lub が読む。
project は MEMFS の `/lider/project/` に置き、page は lider を `/lider` で起動するので、lider は project を `work/project/` (サンプルは `work/samples/<名前>/`) と見る。保存のたびに IndexedDB に写す。

```
source ~/emsdk/emsdk_env.sh
rustup target add wasm32-unknown-emscripten
emcmake cmake --preset wasm-release && cmake --build build/wasm -j && cmake --build build/wasm --target lub_edit
cd web && npm run dev                    # http://localhost:5173/
dotnet run -p:Web=true --project tests/lub-test -- --label web-site --web-url http://localhost:5173/   # 入口の page の検査 (../web/README.md)
```

`?gist=<gist の id か URL>` で開くと、公開の gist の file を project にして、ゲームだけで始まる。
`#sample=<名前>` (メニューの「サンプル」) で開くと、lub のサンプルを project にする。

## Linux arm64 向けに build する

GitHub の release (`lub-linux-arm64.tar.gz`) には、arm64 の Linux で build した lub が入っている。
x86_64 の Linux の上で、Linux arm64 (aarch64、glibc) の機械で動く lub (lider を含む) を作るには `scripts/build-linux-arm64.sh <sysroot>` を使う。
コンパイラは zig、かな漢字変換 (jamo-core) は Rust の `aarch64-unknown-linux-gnu` で作る (`rustup target add aarch64-unknown-linux-gnu`)。
`<sysroot>/lib` には、動かす機械から写した arm64 の共有 library を置く (名前は script の先頭)。
動かす機械には、`build-linux-arm64/lub/lub` と、Slang の library (`build-linux-arm64/slang/lib` の `libslang-compiler.so.*`、`libslang-glslang-*.so`、`libslang-glsl-module-*.so`、`libslang-rt.so.*`) を置き、`LD_LIBRARY_PATH` で library の場所を渡す。
XR (OpenXR) で動かすには `--backend openxr` を渡す。

## 画面の組み立て

画面は、空間に置いた窓を、視点から見た絵である。

- 空間 (`Space`) にスクリーン (`Screen`) を置き、スクリーンの上にウィンドウ (`Window`) を並べる。
- スクリーンには、視点に固定して視野を覆う平面 (ゲームの絵の背景) と、世界に固定した円筒 (コードの窓) がある。円筒は、XR では曲げ、ほかでは平らに開く。
- 並べ方は配置の規則 (`Layout`、`src/Core/Layout.cs`) が決める。ウィンドウは中身 (`Content`、`src/Core/Content.cs`) を 1 つ映す。中身は、ゲームの絵、コードを開いたタブの並び、値の木、差分、検索、画像と音、操作の案内、画面のキーボードのどれかである。
- Alt+D (`game:compare`) で、保存した版と編集中の版のゲームを左右に並べる。編集中の版は保存した版の状態を写して、同じ入力で動く。

## 置き場所

| 場所 | 中身 |
|---|---|
| `src/` | lider の本体 (lider の project)。`src/Lider.cs` が `IGame` で、引数は `src/Core/Options.cs` |
| `src/data/` | font |
| `data/` | かな漢字変換の辞書 (`scripts/build-dict.sh` が作る。リポジトリに無い) |
| `tests/` | runtime テスト。`tests/<name>/` は lider を動かす test、`tests/editor/` はエディタの core だけの test |
| `samples/` | lider で開くゲームの例 |
| `scripts/` | かな漢字変換の辞書を作る script |
| `dotnet/` | .NET で build するときだけ使う C#。tcs は読まない |

### `src/` の中

`src/Lider.cs` を読むと、1 frame にすること、入力の行き先、命令ですることが、順に分かる。
窓と、その見える所は `Stage` が持ち、ほかの部品は `Stage` を渡されて働く。
部品は `Lider` を知らず、ほかの部品にしてほしいことは戻り値で返す。

| 場所 | 中身 |
|---|---|
| `src/Stage.cs` | 窓の集まり (`Workspace`) と、窓の見える所と動き、光線が当たる窓 |
| `src/GameWindows.cs`、`src/Picks.cs` | ゲームの絵の窓と、絵の中の mouse。絵を描いたコードを尋ねること |
| `src/CodePanels.cs`、`src/Titles.cs`、`src/Edges.cs` | コードの窓の絵、窓の題、窓の縁 |
| `src/CodeHandles.cs` | コードの数字と色のそばに出す、ツマミ、矢印、輪、カラーピッカー |
| `src/InspectorPanel.cs` | 値と負荷の板 |
| `src/ScreenTags.cs`、`src/Slide.cs`、`src/Hands.cs` | screen の名札、窓の列の横への動き、XR の手 |
| `src/OnScreenKeyboard.cs`、`src/Palette.cs`、`src/HintPanel.cs` | 画面のキーボード、探す板と画像や音の板、右下の案内 |
| `src/Effects.cs` | 保存、反映、エラー、打鍵に返す光と粒と音 |
| `src/Arrangements.cs`、`src/SavedStates.cs`、`src/KeyFile.cs` | 名前を付けた配置と状態、利用者が替えた key |
| `src/LiderCommand.cs` | lider の命令の名前と説明 |
| `src/RecordingLog.cs` | 録画する道具に告げる、caret の位置と打鍵の行き先 |
| `src/Core/` | 絵を描かない部分。ゲームの版 (`OpenGame`、`GameVersion`)、file と窓 (`Workspace`)、検索、配置の規則、1 行のコードの中の値 (`LineValues`) と引いたときの変わり方 |
| `src/Editor/` | 本文の編集 (`Editor`)。key の割り当て、検索と置換、かな漢字変換 |
| `src/View/` | 1 つの物の絵。視点 (`Eye`)、空間への描き方 (`Quad3d`)、窓の中身ごとの絵 |

lub に入る lider の build と、かな漢字変換 (jamo) の link は、lub の `CMakeLists.txt` の `lub_editor`。

## テスト

```
dotnet run --project tests/lub-test -- --label lider
```

テストは `lub edit` が lider として動かす (`--mount lider=<テストの directory>`)。
かな漢字変換の辞書 (`data/mozc.dict`) はリポジトリに無い。`scripts/build-dict.sh data` で作る (要 cargo と curl)。無いと `tests/ime` は失敗し、`tests/editor/ime` は飛ばす。
