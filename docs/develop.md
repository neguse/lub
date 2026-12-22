# 開発手順

## 構成

`lub` は以下の要素で構成される:

- `liblub` (ライブラリ): `Lub API` の C/C++ 実装ライブラリ (描画・物理・音・入力・IO・グラフィックスバックエンド)
- `player` (ライブラリ `lub_vm_player`): `liblub` と `tcs VM` でバイトコード (`.tcsb`) を動かす最小限の実行ライブラリ。`lub` CLI・Web (`lub.wasm`)・外部 CMake プロジェクト (`find_package(lub)`) がリンクして使う
- `lub` CLI (実行ファイル): プレイヤーの起動と `check` / `edit` / `export` を持つコマンドライン入口
- `lub_compiler` (ライブラリ): C にした tcs。desktop の `player` は、これを 1 つの thread で動かして `.csproj` を build する。Web・iOS・Android の player は持たない
- `tcs`: TinyC# コンパイラ (`tcs vm` / `tcs c`) と VM
- `Lub API` / `Lubx API`: engine の宣言 (`cs-lib/Lub.ref.cs`) と C# 便利層 (`cs-lib/`)。lub の build が cs-lib を stored の zip にして `liblub` に埋め込み、ゲームの path の `cs-lib/...` はそこから読む (`src/files.h`、`cmake/Pack.cmake`)
- `lider` / `web`: ホットリロード対応の専用エディタ (lub の上で動く TinyC# アプリ。`lub edit` で動く) と Web 配信ページ
- `lub_editor` (ライブラリ): `lub edit` が動かす lider。lider の bytecode・`.csproj`・font を stored の zip にしたもの (`cmake/Pack.cmake`) と、lider が呼ぶかな漢字変換 (`third_party/jamo`、Rust、`src/jamo_extension.c`)。desktop の `lub` と Web のエディタ (`lub_edit`) だけがリンクする

### 実行モード

TinyC# のゲームは、用途に応じて 3 つの実行モードで共通の `liblub` 上に動く。

#### `tcs VM` モード

`tcs vm` でバイトコード (`.tcsb`) に変換し、`player` (`lub_vm_player`) 上で動かす。開発時のホットリロードに使う。
`lub Game.csproj` は、自分の中の tcs (`lub_compiler`) で変換し、保存のたびに差分を作って当てる。

```mermaid
flowchart LR
    subgraph vm_proc["プロセス"]
        subgraph vm_mod["バイトコード (.tcsb)"]
            direction TB
            vm_game["ゲーム"] ~~~ vm_lubx["Lubx API"] ~~~ vm_ts["TinySystem"]
        end
        subgraph vm_player["player (lub_vm_player)"]
            subgraph vm_core["VM 層"]
                direction TB
                vm_vm["tcs VM"] ~~~ vm_rt["tcs-runtime"] ~~~ vm_glue["VM 連携"]
            end
            vm_lib["liblub"]
            vm_core ~~~ vm_lib
        end
        vm_mod ~~~ vm_player
    end
```

#### `tcs C` モード

`tcs c` で C コードに変換し、`liblub` と静的リンクして単一バイナリにする。実行性能を重視する配布ビルドに使う。

```mermaid
flowchart LR
    subgraph c_proc["プロセス"]
        subgraph c_mod["生成 C"]
            direction TB
            c_game["ゲーム"] ~~~ c_lubx["Lubx API"] ~~~ c_ts["TinySystem"]
        end
        subgraph c_core["C 実行層"]
            direction TB
            c_host["エントリ接続 (tcs_host)"] ~~~ c_glue["C 接続"] ~~~ c_rt["tcs-runtime"]
        end
        c_lib["liblub"]
        c_mod ~~~ c_core ~~~ c_lib
    end
```

#### `.NET` モード

実 `.NET` 上で動かし、共有ライブラリ `liblub` を P/Invoke で呼ぶ。`.NET` のエコシステムを利用したいとき、および `tcs VM` / `tcs C` の実行結果を本家 C# と比較する検証に使う。

```mermaid
flowchart LR
    subgraph dn_proc["プロセス"]
        subgraph dn_mod["アセンブリ"]
            direction TB
            dn_game["ゲーム"] ~~~ dn_lubx["Lubx API"] ~~~ dn_ts["TinySystem"] ~~~ dn_facade["dotnet/Lub (P/Invoke)"]
        end
        dn_clr[".NET CLR"]
        dn_lib["liblub"]
        dn_mod ~~~ dn_clr ~~~ dn_lib
    end
```

| 場所 | 役割 |
| --- | --- |
| `src/`, `include/` | `liblub`、`player` (`lub_vm_player`)、`lub` CLI (`src/main.c`) |
| `src/tcs/` | TinyC# コンパイラ (`tcs vm` / `tcs c`)。.NET では `tcs.dll`、C では `tcs`。lub の build が C にして組み込む (`src/tcs_compiler.c`) |
| `src/tcs-vm/` | tcs VM |
| `src/tcs-runtime/` | 標準 C 補助 (tcs VM と `tcs c` の出力が使う) |
| `src/tcs-system/` | `TinySystem` (.NET で動かすときの型と、source で配る LINQ) |
| `src/tcs-analyzers/` | IDE と `dotnet build` に TinyC# の診断を出す analyzer |
| `src/tcs-format/` | サイトが C# を整形する wasm |
| `tests/tcs/`, `tests/tcs-backends/`, `tests/tcs-vm/`, `tests/tcs-analyzers/`, `tests/tcs-perf/` | tcs のテストと性能の計測 (ランナーの label `tcs` が全部を回す) |
| `cs-lib/` | `Lub API` の宣言 (`Lub.ref.cs`) とその値の型 (`lub/`)、C# で書いた `Lubx API` (`lubx/`)。`.ref.cs` は C で書いた関数の宣言 |
| `tools/lub-gen/` | 宣言から、C ヘッダ・TinyC# と C の結び・`.NET` 側の関数・サイトの API reference を書くツール |
| `dotnet/` | `.NET` でゲームを動かす所 (`Lub`) と、sample と `tests/cs/` をそれで動かす project (`SampleRunner`) |
| `lider/` | ホットリロード対応の専用エディタ (自身も lub 上の TinyC# で動作) |
| `web/` | ブラウザ版 (`lub.neguse.net`) の配信ページ (lider / player / docs) |
| `samples/`, `templates/` | 動作サンプルとゲーム雛形 (`templates/game/`) |
| `tests/` | `lub` 本体のテスト一式 (`cs/`, `golden/`, `c/`, `vm/`, `dotnet/`, `cmake/`) |
| `scripts/`, `cmake/` | ビルド・検査・パッケージング用のスクリプトと CMake モジュール |
| `third_party/` | 外部依存 (SDL3、Box2D、Box3D、OpenXR、Slang、jamo 等) |

## 環境準備

必要なもの:
- 共通
    - CMake
    - Ninja
    - C11 / C++17 対応コンパイラ (GCC / Clang / MSVC)
    - .NET SDK (lub の build は、組み込む tcs を .NET の tcs で C にする)
        - [dotnetup](https://learn.microsoft.com/dotnet/core/tools/dotnetup) `dotnetup sdk install`
    - Rust (cargo。lub の build は、lider のかな漢字変換 `third_party/jamo` を cargo で build する)
    - bash
- Windows
    - clang-cl (Visual Studio の「C++ Clang tools」か LLVM)。C にした tcs は GNU C の文の式を使い、MSVC の cl では compile できないので、その 1 つの file だけを clang-cl で compile する
    - bash は Git for Windows のもの
- Linux
    - Vulkan loader と開発ヘッダ
        - Arch: `vulkan-icd-loader`
        - Debian/Ubuntu: `libvulkan-dev`

clone 後に一度、submodule の取得と commit フックの有効化を行う:

```sh
git submodule update --init
git config core.hooksPath .githooks
```

## ビルド

```sh
# Windows + Visual Studio の場合
& 'C:\Program Files\Microsoft Visual Studio\18\Professional\VC\Auxiliary\Build\vcvars64.bat'
cmake -S . -B build -G Ninja
cmake --build build -j
```

Release ビルドにする場合は configure 時に `-DCMAKE_BUILD_TYPE=Release` を付ける。

## フォーマットと検査

commit フックにより整形や lint が行われる。

```sh
# 手動で個別実行する場合
scripts/format.sh            # 全ソースを整形 (clang-format / dotnet format / prettier)
scripts/format.sh --check    # 整形確認のみ
scripts/docs-lint.sh         # bold・リンク切れ・docs/ パスを検査
scripts/gen-api.sh --check   # 生成物が engine の宣言に追いついているか確認
```

## テスト

テストは `tests/` の下に目的別に分かれている。

- `tests/cs/` — エンジン API の挙動テスト (TinyC# で書き、`lub` の VM、.NET、`tcs c` の C で動かして終了コードで判定)
- `tests/golden/` — 描画テスト (`tests/cs/` の一部) の正解画像
- `tests/c/` — C 内部モジュールの単体テスト (CMake の `lub_*_smoke` ターゲット)
- `tests/vm/` — ホットリロード・プロジェクト監視・拡張など player 周りの結合テスト
- `tests/dotnet/` — engine との結びのテスト。`Values` はどの種類の値も engine に渡して受け取り、`Small` は絵、文字、音、入力を 1 つずつ使うゲーム、`Lubx` は `cs-lib/lubx` の全部を 1 度ずつ使い、`Layout` は struct の並びが C と .NET で同じことを確かめる
- `tests/cmake/` — 外部 CMake 組み込みの検証
- `tests/tcs*/` — tcs 自身のテスト。`scripts/tcs-test.sh` で動かす ([docs/tcs/design.md](tcs/design.md) の 9 章)
- `tests/lub-test/` — テストを走らせるランナー

`tests/cs/` のテストは `<Entry>.cs` と 1 行の `<Entry>.csproj` で書き、判定には `tests/cs/Check.cs`、一覧は `tests/cs/tests.json` に置く。
テストへの指示は `--` の後に置く語で渡し、`tests/cs/Words.cs` で読む。

テストは全部、ランナー (`tests/lub-test`) から走らせる。
ランナーは、どのテストを、どの OS の、どの backend で走らせるかの宣言 (`tests/lub-test/Tests/`) を 1 か所に持ち、並列、timeout、絞り込み、分割、画面なしでの起動を受け持つ。
lub の build は先に済ませておく (`scripts/build-release.sh`)。dotnet は必須。

```sh
dotnet run --project tests/lub-test -- --list                    # テストの一覧と label
dotnet run --project tests/lub-test --                           # 全部
dotnet run --project tests/lub-test -- --label cs                # label で選ぶ (smoke、cs、golden、tools、bindings、vm、lider、tcs など)
dotnet run --project tests/lub-test -- --name TestFixedDt        # 名前の正規表現で選ぶ
dotnet run --project tests/lub-test -- --label golden --update-goldens   # 正解画像を作り直す
dotnet run --project tests/lub-test -- --label fuzz --fuzz-count 500     # 長い fuzz (全部を回すときには走らない)
dotnet run --project tests/lub-test -- --label leak --leak-frames 60000   # sample を長く回して、memory と GPU の資源が増えないことを見る
./build/lub tests/cs/<Entry>.csproj                              # tests/cs/ のテストを 1 本、手で実行
```

ほかの option (`--skip-label`、`--shard`、`--jobs`、`--build`、`--logs`) は `tests/lub-test/Program.cs` の先頭にある。
失敗したテストは、出力と、作った file の置き場所を表示する。

tcs の program fuzz は `--name '^tcs.fuzz.programs$' --fuzz-count 500 --fuzz-seed 1000` で実行する。失敗した入力 (`original.cs`) と各実行経路の結果・環境 (`original.json`) は、表示されたログのディレクトリに残る。
`TCS_FUZZ_REPLAY=/absolute/path/original.cs` を付けて同じランナーを呼ぶと、その入力だけを再実行する (entry は `Program.Main`)。`TCS_FUZZ_REDUCE=80` も付けると、最大 80 候補を試して不要な Main の文と宣言を削り、`reduced.cs` と `reduced.json` に残す。縮小は .NET で正常に動き、同じ経路間の出力不一致・同じ種類の失敗が続く候補だけを採用する。最小性は保証しない。

ランナーは bash の script を起動しない。tcs の呼び出し、生成物の比較は全部 C# で持つ。
ランナーはゲームを `--headless` と `--backend <組>` を付けて動かす。命令で動かすゲームは `--virtual` と `--backend <組>` で動かす。窓も display も使わず、どの組で描いたかはログに出るコマンド行でわかる。組はランナーの `--backend` (繰り返せる) で選ぶ。付けなければ、その OS で CI が使う組 (Linux は `sdlgpu:lavapipe` と `vulkan:lavapipe`、Windows は `d3d12:warp`、macOS は `metal`) で描く。1 本だけ同じように動かすときは `./build-release-linux/lub <args> --headless --backend sdlgpu:lavapipe` とする。
C の tcs (`scripts/build-tcs-native.sh`) も、lub の build と同じく先に作っておく。lider のテストのかな漢字変換は、辞書 (`lider/scripts/build-dict.sh lider/data`) を使う。
iOS の simulator のテストはランナーの `--label ios` (macOS で、`scripts/build-ios.sh` の後に走らせる)。browser の page のテスト (`--label web`、`web-site`、`web-export`、`web-tcs`) は `-p:Web=true` を付けて build する (`web/README.md`)。Linux と web をまとめて回すのは `scripts/pre-push.sh`。
配布の kit (`scripts/package-release.sh` の出力) のテストはランナーの `--label kit --kit <lub-<target>.tar.gz か .zip>`。kit だけを展開した所で、template のゲームを export、check、.NET 実行、lider で開いて動かす。

GitHub ActionsのCIにより自動でテスト通過が確認される。

### GPU も display も無い機械で、動いているゲームを確かめる

`lub <Entry>.csproj --virtual` で起動すると、窓を出さずに CPU で描き、標準入力の命令で frame を進め、入力を入れ、撮り、reload やログの行を待てる。
frame の時間は固定なので、同じ命令の列は同じ画像を撮る。
build とセーブは終わると消える一時 directory に置くので、同じ source directory から何本でも同時に動かせ、ゲームを複写しなくてよい。
命令と答えの形と、`--virtual` がまとめる switch は `docs/manual/11-export-and-run.md` の「program から動かす」と「program が動かす実行」にある。
人が見たいときは `--window` を足すと、同じ命令で窓に描く。
agent がゲーム、hot reload、lider、窓ありの OS 入力を確かめる手順と、確かめる対象の一覧は `.claude/skills/verify-lub/` にある。

GPU が無いときは、`--backend` で CPU で描く device を選ぶ。
次の表は、CI (`.github/workflows/ci.yml` がランナーに渡す `--backend`) と `tests/lub-test/Tests/Backends.cs` が描いている組だけを並べている。
`--virtual` は、各 OS の最初の組 (Linux は `sdlgpu:lavapipe`、Windows は `d3d12:warp`、macOS は `metal`) で描く。

| OS | `--backend` | device の入手 |
| --- | --- | --- |
| Linux | `sdlgpu:lavapipe`、`vulkan:lavapipe` | Mesa の lavapipe (Arch は `vulkan-swrast`、Debian/Ubuntu は `mesa-vulkan-drivers`) |
| Linux | `sdlgpu:<path>`、`vulkan:<path>` | lavapipe の代わりの SwiftShader。Chrome に入っている ICD の manifest を path で渡す (`/opt/google/chrome/vk_swiftshader_icd.json`、Playwright の Chromium の `vk_swiftshader_icd.json`) |
| Windows | `d3d12:warp` | Windows に入っている WARP。足すものは無い |
| macOS | `metal` | CPU で描く device は無い。機械の GPU で描く (`--headless` なら display は要らない) |

## API の追加と変更

engine の宣言は `cs-lib/Lub.ref.cs` で、宣言の形の決まりは [docs/design.md](design.md) の「API 設計」にある。

1. `cs-lib/Lub.ref.cs` に、宣言と、日本語の `///` の説明を書く
2. `scripts/gen-api.sh` で、C ヘッダ、TinyC# と C の結び、.NET 側の関数、API reference を書き直す (出すものの一覧は `tools/lub-gen/Program.cs`)
3. `include/lub/lub_api.h` に増えた関数を `src/api_*.c` に書く
4. `dotnet run --project dotnet/SampleRunner -p:Sample=<名前>` が、同じゲームを .NET で動かす

lub は build したときの cs-lib を埋め込んで持つ。
cs-lib を直している間は、repository の root から `lub <Entry>.csproj --mount cs-lib=cs-lib` で起動すると、lub は disk の `cs-lib/` で build し、保存のたびに hot reload する。

## lider を直す

lub は build したときの lider を埋め込んで持つ (`lub_editor`)。
lider を直している間は、repository の root から `lub edit <Game>.csproj --mount lider=lider/src` で起動すると、lub は disk の `lider/src` で lider を build し、lider の C# を保存するたびに lider に hot reload する。
