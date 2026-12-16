# lider

lub のゲームを動かしたまま、コードを書き直し、調べるためのエディタ。
lider 自身も lub の上で動く C# (TinyC#) で書いてあり、開発中のゲームを別の app として開いて動かす (`App.Use`)。

## 動かす

```
scripts/build-release.sh                 # lub
lider/scripts/build-player.sh            # lider の player (要 cargo)
LIDER_GAME=work/lider/samples/flappy/Flappy.csproj LIDER_ACTIVE=1 \
  lider/build/player/lider_player lider/src/Lider.csproj
```

- `LIDER_GAME`: 開くゲームの `.csproj`。lider が player に組み込んだ tcs で変換し (`src/Core/GameBuild.cs`)、保存した file を変換し直して、動いているゲームに当てる。
- `LIDER_ACTIVE=1`: 起動したときからコードの窓を出し、focus をコードに置く。無ければ F1 で出す。
- ほかの env と key は `src/Lider.cs` の先頭にある。

lider もゲームと同じく、自分の project (`src/`) と mount のほかは見ない (`docs/manual/09-io.md` の「パスの規約」と「mount」)。
`src/Lider.csproj` は 2 つの mount を宣言する。

| mount | 中身 |
| --- | --- |
| `work/` | lider を起動した directory。開くゲームと、窓に並べる code はその下の path で渡す (`work/<起動した directory からの path>`) |
| `liderdata/` | lider の、利用者ごとの data の directory (Linux は `~/.local/share/lider/`、Windows は `%LOCALAPPDATA%\lider\`、macOS は `~/Library/Application Support/lider/`)。key の割り当ては `keys.txt`、かな漢字変換の学習は `jamo-user.dat` |

`--state-dir DIR` (と、それを含む `--virtual`) で起動すると、`liderdata/` は `DIR/appdata/lider/` になり、利用者の file を読み書きしない。`--mount liderdata=<dir>` でほかの directory も渡せる。
font とかな漢字変換の辞書は、lider の project の `src/data/` から読む。

## ブラウザで動かす

lub の web のサイトの入口 (`web/index.html`、`web/lider/main.ts`)。
lider は build のときに作った bytecode (`Lider.tcsb`) で動き、ゲームの C# は lider が player に組み込んだ tcs でブラウザの中で変換する。
project は MEMFS に置き、保存のたびに IndexedDB に写す。lub の cs-lib は player に埋め込まれたものを使う。
MEMFS の `/lider` は lider の directory と同じ形で、page は lider をそこで起動するので、lider は project を `work/project/` (サンプルは `work/samples/<名前>/`) と見る。
page は保存された `.cs` を整形して書き戻す。

```
source ~/emsdk/emsdk_env.sh
emcmake cmake --preset wasm-release && cmake --build build/wasm -j   # lub の wasm
lider/scripts/build-player.sh --web      # lider の player (要 rustup の wasm32-unknown-emscripten)
cd web && npm run dev                    # Lider.tcsb を作って (npm run gen-lider) 配る。http://localhost:5173/
dotnet run -p:Web=true --project tests/lub-test -- --label web-site --web-url http://localhost:5173/   # 入口の page の検査 (../web/README.md)
```

整形は tcs の .NET の wasm の CSharpier を使う (`npm run gen-tcs -- --publish`)。
`?gist=<gist の id か URL>` で開くと、公開の gist の file を project にして、ゲームだけで始まる。
`#sample=<名前>` (メニューの「サンプル」) で開くと、lub のサンプルを project にする。

## Linux arm64 向けに build する

GitHub の release (`lub-linux-arm64.tar.gz`) には、arm64 の Linux で build した lider が入っている。
ここは、x86_64 の Linux の上で、Linux arm64 (aarch64、glibc) の機械で動く lider の player を作る手順。
コンパイラは zig、かな漢字変換 (jamo-core) は Rust の `aarch64-unknown-linux-gnu` で作る。

```
rustup target add aarch64-unknown-linux-gnu
lider/scripts/build-linux-arm64.sh <sysroot>   # lider/build/linux-arm64/player/lider_player
```

`<sysroot>/lib` には、動かす機械から写した arm64 の共有 library を置く (名前は `scripts/build-linux-arm64.sh` の先頭)。
動かす機械には、`lider_player` と、Slang の library (`lider/build/linux-arm64/slang/lib` の `libslang-compiler.so.*`、`libslang-glslang-*.so`、`libslang-glsl-module-*.so`、`libslang-rt.so.*`) を置き、`LD_LIBRARY_PATH` で library の場所を渡す。
lider の bytecode (`scripts/build-module.sh` が作る `Lider.tcsb`) は機械の種類によらないので、x86_64 で作った物をそのまま使う。
XR (OpenXR) で動かすには `--backend openxr` を渡す。

## 画面の組み立て

- 空間 (`Space`) が基底で、画面はそれを視点から見た絵。
- スクリーン (`Screen`、`src/Core/Screen.cs`) は空間に置く面で、上にウィンドウ (`Window`) を並べる。
- どこに並べるかは配置の規則 (`ILayout`、`src/Core/Layout.cs`) が決め、ウィンドウは中身 (`IContent`、`src/Core/Content.cs`) を 1 つ映す。
- ゲームの絵 (`GameView`) は、視点に固定して視野を覆う平面のスクリーン (背景) に映す。画面に描くのは `src/View/ScreenView.cs`。
- コードの窓は、中身が `Code` (file を開いたタブの並び) のウィンドウで、世界に固定した円筒のスクリーンに、横一列 (`Strip`) で並べる。円筒は XR では曲げ、非 XR では平らに開く。
- Alt+D (`game:compare`) で、保存した版 (`GameApp`) と編集中の版 (`DraftGame`。保存していない本文で変換する) のゲームを、スクリーンを左右に等分して (`Even`) 並べる。編集中の版は保存した版の状態を写して、同じ入力で動く。
- 値の木の板、差分の板、検索、画像と音の板、案内のカードは、ウィンドウにせず、コードの窓の円筒の手前に描く。

## 置き場所

| 場所 | 中身 |
|---|---|
| `src/` | lider の本体 (lider の project)。entry は `src/Lider.cs`、ゲームを開いて進めるのは `src/Core/GameApp.cs` |
| `src/data/` | font とかな漢字変換の辞書 |
| `native/` | lider の player。lub の player の library (`find_package(lub)`) に、かな漢字変換 (`third_party/jamo`) と tcs の compiler (`src/tcs/` を `tcs c` で C にした物) を静的に link する |
| `tests/` | runtime テスト。`tests/<name>/` は lider を動かす test、`tests/editor/` はエディタの core だけの test |
| `samples/` | lider で開くゲームの例 |
| `scripts/` | build と test。`build-module.sh` は lider を bytecode にする |

## テスト

```
dotnet run --project tests/lub-test -- --label lider
```

かな漢字変換の辞書 (`src/data/mozc.dict`) はリポジトリに無い。`scripts/build-dict.sh src/data` で作る (要 cargo と curl)。無いと `tests/ime` は失敗し、`tests/editor/ime` は飛ばす。
