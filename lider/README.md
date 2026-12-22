# lider

lub のゲームを動かしたまま、コードを書き直し、調べるためのエディタ。
lider 自身も lub の上で動く C# (TinyC#) で書いてあり、開発中のゲームを別の app として開いて動かす (`App.Use`)。

## 動かす

lider は lub に入っていて、`lub edit` で動く。

```
scripts/build-release.sh                       # lub (lider を含む。要 cargo)
cp -r lider/samples/flappy /tmp/flappy
build-release-linux/lub edit /tmp/flappy/Flappy.csproj -- --active
```

- `lub edit` に渡したゲームの `.csproj` を、lider は lub に入った tcs で変換し (`src/Core/GameBuild.cs`)、保存した file を変換し直して、動いているゲームに当てる。
- `--` より後ろは lider の引数。`--active` は、起動したときからコードの窓を出し、focus をコードに置く。無ければ F1 で出す。lider が受ける引数は `src/Core/Options.cs` の先頭、key は `src/Lider.cs` の先頭にある。
- lub のオプション (`--virtual`、`--state-dir` など) と `lub edit` の決まり (`work/`、`liderdata/`、`dict/`) は `docs/manual/11-export-and-run.md` の「lider で開く」。

lider もゲームと同じく、自分の project と mount のほかは見ない (`docs/manual/09-io.md` の「パスの規約」と「mount」)。

| mount | 中身 |
| --- | --- |
| `work/` | 開いたゲームの directory (ゲームを渡さなければ lub を起動した directory)。lider はゲームを `work/<Game>.csproj` と名指す |
| `liderdata/` | lider の、利用者ごとの data の directory (`src/Lider.csproj` が `AppData` と宣言する。Linux は `~/.local/share/lider/`)。key の割り当ては `keys.txt`、かな漢字変換の学習は `jamo-user.dat` |
| `dict/` | かな漢字変換の辞書 (`mozc.dict`)。lub の実行ファイルの directory の隣の `lider/data/` |

font は lider の project の `data/` から読む。

### lider を直す

lub は build したときの lider (`src/` を変換した bytecode、`src/Lider.csproj`、`src/data/` の font) を埋め込んで持つ。
`lub edit <Game>.csproj --mount lider=lider/src` で起動すると、lub は disk の `src/` で lider を build し、lider の C# を保存するたびに lider に hot reload する。

### かな漢字変換の辞書

辞書 (`mozc.dict`) はリポジトリに無く、lub にも入らない (jamo は辞書を file として map し、辞書は mozc を取ってきて作る)。
`scripts/build-dict.sh data` で `lider/data/` に作る (要 cargo と curl)。lub の build がリポジトリの一番上の directory (`build-release-linux/` など) にあれば、`lub edit` はそれを `dict/` にする。
配布の一式は `lub/lider/data/` に入れる。

## ブラウザで動かす

lub の web のサイトの入口 (`web/index.html`、`web/lider/main.ts`)。
lub の wasm の build の `lub_edit` (lider を含む lub。`edit/lub.{js,wasm}`) を、page が `edit` の引数で起動する。ゲームの C# は lider が lub の tcs でブラウザの中で変換する。
project は MEMFS の `/lider/project/` に置き、page は lider を `/lider` で起動するので、lider は project を `work/project/` (サンプルは `work/samples/<名前>/`) と見る。保存のたびに IndexedDB に写す。
page は保存された `.cs` を整形して書き戻す。

```
source ~/emsdk/emsdk_env.sh
rustup target add wasm32-unknown-emscripten
emcmake cmake --preset wasm-release && cmake --build build/wasm -j && cmake --build build/wasm --target lub_edit
cd web && npm run dev                    # http://localhost:5173/
dotnet run -p:Web=true --project tests/lub-test -- --label web-site --web-url http://localhost:5173/   # 入口の page の検査 (../web/README.md)
```

整形は tcs の .NET の wasm の CSharpier を使う (`npm run gen-tcs -- --publish`)。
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

- 空間 (`Space`) が基底で、画面はそれを視点から見た絵。
- スクリーン (`Screen`、`src/Core/Screen.cs`) は空間に置く面で、上にウィンドウ (`Window`) を並べる。
- どこに並べるかは配置の規則 (`ILayout`、`src/Core/Layout.cs`) が決め、ウィンドウは中身 (`IContent`、`src/Core/Content.cs`) を 1 つ映す。
- ゲームの絵 (`GameView`) は、視点に固定して視野を覆う平面のスクリーン (背景) に映す。画面に描くのは `src/View/ScreenView.cs`。
- コードの窓は、中身が `Code` (file を開いたタブの並び) のウィンドウで、世界に固定した円筒のスクリーンに、横一列 (`Strip`) で並べる。円筒は XR では曲げ、非 XR では平らに開く。
- Alt+D (`game:compare`) で、保存した版 (`OpenGame.Saved`) と編集中の版 (`DraftGame`。保存していない本文で変換する) のゲームを、スクリーンを左右に等分して (`Even`) 並べる。編集中の版は保存した版の状態を写して、同じ入力で動く。
- 値の木の板、差分の板、検索、画像と音の板、案内のカードは、ウィンドウにせず、コードの窓の円筒の手前に描く。

## 置き場所

| 場所 | 中身 |
|---|---|
| `src/` | lider の本体 (lider の project)。entry は `src/Lider.cs`、引数は `src/Core/Options.cs`、ゲームを開いて進めるのは `src/Core/OpenGame.cs` |
| `src/data/` | font |
| `data/` | かな漢字変換の辞書 (`scripts/build-dict.sh` が作る。リポジトリに無い) |
| `tests/` | runtime テスト。`tests/<name>/` は lider を動かす test、`tests/editor/` はエディタの core だけの test |
| `samples/` | lider で開くゲームの例 |
| `scripts/` | かな漢字変換の辞書を作る script |

lub に入る lider の build と、かな漢字変換 (jamo) の link は、lub の `CMakeLists.txt` の `lub_editor`。

## テスト

```
dotnet run --project tests/lub-test -- --label lider
```

テストは `lub edit` が lider として動かす (`--mount lider=<テストの directory>`)。
かな漢字変換の辞書 (`data/mozc.dict`) はリポジトリに無い。`scripts/build-dict.sh data` で作る (要 cargo と curl)。無いと `tests/ime` は失敗し、`tests/editor/ime` は飛ばす。
