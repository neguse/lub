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

- Ctrl+S で保存すると、動いているゲームが新しいコードになる。外のエディタで保存しても同じである。
- `--` より後ろは lider の引数。`--active` は、起動したときからコードの窓を出し、focus をコードに置く。無ければ F1 で出す。lider が受ける引数は `src/Core/Options.cs` の先頭、key は `src/Lider.cs` の先頭にある。
- lub のオプション (`--virtual`、`--state-dir` など) は `docs/manual/11-export-and-run.md` にある。

lider もゲームと同じく、自分のディレクトリと、次の mount のほかは見ない (`docs/manual/09-io.md`)。どれも `--mount work=<dir>` のように、別の directory にできる。

| mount | 中身 |
| --- | --- |
| `work/` | 開いたゲームの directory (ゲームを渡さなければ lub を起動した directory)。lider はゲームを `work/<Game>.csproj` と名指す |
| `liderdata/` | lider の、利用者ごとの data の directory (`src/Lider.csproj` が `AppData` と宣言する。Linux は `~/.local/share/lider/`)。key の割り当ては `keys.txt`、かな漢字変換の学習は `jamo-user.dat` |
| `dict/` | かな漢字変換の辞書 (`mozc.dict`)。lub の実行ファイルの directory の隣の `lider/data/` |

font は lider の project の `data/` から読む。

### lider を直す

lub は build したときの lider を中に持つ。
`lub edit <Game>.csproj --mount lider=lider/src` で起動すると、lub は disk の `src/` の lider を動かし、lider の C# を保存するたびに lider に hot reload する。

### かな漢字変換の辞書

辞書 (`mozc.dict`) はリポジトリに無く、lub にも入らない (jamo は辞書を file として map し、辞書は mozc を取ってきて作る)。
`scripts/build-dict.sh data` で `lider/data/` に作る (要 cargo と curl)。lub の build がリポジトリの一番上の directory (`build-release-linux/` など) にあれば、`lub edit` はそれを `dict/` にする。
配布の一式は `lub/lider/data/` に入れる。

## ブラウザで動かす

lub の web のサイトの入口 (`web/index.html`、`web/lider/main.ts`)。
lub の wasm の build の `lub_edit` (lider を含む lub。`edit/lub.{js,wasm}`) を、page が `edit` の引数で起動する。ゲームの C# も、ブラウザの中の lub が読む。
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

lub に入る lider の build と、かな漢字変換 (jamo) の link は、lub の `CMakeLists.txt` の `lub_editor`。

## テスト

```
dotnet run --project tests/lub-test -- --label lider
```

テストは `lub edit` が lider として動かす (`--mount lider=<テストの directory>`)。
かな漢字変換の辞書 (`data/mozc.dict`) はリポジトリに無い。`scripts/build-dict.sh data` で作る (要 cargo と curl)。無いと `tests/ime` は失敗し、`tests/editor/ime` は飛ばす。
