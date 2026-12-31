# 開発手順

## 構成

lub は、エンジン `liblub` の上で、C# で書いたゲームを動かすプログラムである。C# を読むコンパイラ tcs は lub の中にあり、保存されたファイルをその場でバイトコードにして、動いているゲームに当てる。

```mermaid
flowchart LR
    cs["ゲームの C# と<br>.csproj"] -->|変わったファイル| tcs["tcs<br>(lub_compiler)"]
    tcs -->|変わった関数の<br>バイトコード| vm["tcs VM<br>(lub_vm_player)"]
    vm -->|Lub API| lib["liblub"]
    lib --> os["OS と GPU"]
```

これが `tcs VM` モードである。同じ C# を、ほかの 2 つの実行モードでも動かせる。

| 実行モード | C# がなるもの | エンジンとのつなぎ | 使うとき |
| --- | --- | --- | --- |
| `tcs VM` | バイトコード (`.tcsb`) | `src/gen/lub_glue.c` | 開発と、ふつうの配布 |
| `tcs C` | 1 つの C のファイル | 同じ `src/gen/lub_glue.c` | 計算の多いゲーム、Android |
| `.NET` | .NET のアセンブリ | `dotnet/Lub/` の P/Invoke が、共有ライブラリの `liblub` を呼ぶ | IDE のデバッガで調べるときと、`tcs VM` と `tcs C` の結果を本物の C# と比べるとき |

`tcs C` のプログラムと VM は、値を同じ形でメモリに置き、同じ関数で C を呼ぶ (`src/tcs-runtime/tcs.h`)。だから、エンジンとのつなぎは 1 つで済む。

CMake のターゲットは、下のものほど多くを含む。

| ターゲット | 中身 |
| --- | --- |
| `lub_objs` | エンジン |
| `lub_shared` | `lub_objs` を共有ライブラリにしたもの (`liblub.so`、`lub.dll`、`liblub.dylib`)。`cs-lib/` と標準ライブラリのソースも持つ |
| `lub_vm_player` | tcs VM と、ゲームを動かすループ。コンパイラの要らない所 (Web のプレイヤー、iOS) は、これで `.tcsb` を動かす |
| `lub_compiler` | プロジェクトのファイルを見張るところと、C にした tcs と、ゲームと一緒にコンパイルする `cs-lib/` と標準ライブラリのソース (`cmake/Pack.cmake`) |
| `lub_editor` | lider と、lider の使うかな漢字変換 (`third_party/jamo`) |
| `lub` | 上のすべて |

`lub_vm_player` は、CMake の `find_package(lub)` でほかのプロジェクトからも使える (`include/lub/lub_player.h`)。

| 場所 | 役割 |
| --- | --- |
| `include/lub/`、`src/` | エンジン、プレイヤー、`lub` のコマンド |
| `src/tcs/` | TinyC# のコンパイラ。これも TinyC# で書いてある |
| `src/tcs-system/` | TinyC# の標準ライブラリ |
| `src/tcs-runtime/`、`src/tcs-vm/` | tcs の作ったプログラムが使う C と、VM |
| `cs-lib/` | Lub API の宣言 (`Lub.ref.cs`) とその値の型 (`lub/`)、Lubx API (`lubx/`) |
| `tools/lub-gen/` | `Lub.ref.cs` から、C のヘッダ、VM と .NET のつなぎ、サイトの API リファレンスを書く |
| `tools/names/` | C# の名前の付け方を調べるために、すべての C# を 1 つに入れたプロジェクト。ビルドはしない |
| `dotnet/` | .NET でゲームを動かすところ |
| `lider/` | エディタ。lub の上で動く TinyC# のアプリである ([lider/README.md](../lider/README.md)) |
| `web/` | サイト lub.neguse.net と Web のプレイヤー ([web/README.md](../web/README.md)) |
| `samples/`、`templates/` | サンプルと、ゲームの雛形 |
| `tests/` | テスト |
| `scripts/`、`cmake/` | ビルド、検査、配布物を作るスクリプト |
| `third_party/` | 外のライブラリ (SDL3、Box2D、Box3D、OpenXR、Slang など) |

プレイヤーの中の分かれ方は各ヘッダの始めに (`src/project.h`、`src/compiler.h`、`src/player.h`、`src/run.h`)、tcs の中の分かれ方は [docs/tcs/design.md](tcs/design.md) にある。

## 環境準備

必要なもの:

- CMake、Ninja、bash (Windows では Git for Windows のもの)
- C17 と C++17 のコンパイラ (GCC、Clang、MSVC)
- .NET 11 の SDK ([dotnetup](https://learn.microsoft.com/dotnet/core/tools/dotnetup) の `dotnetup sdk install` で入る)。lub のビルドは、.NET で動く tcs で tcs 自身を C にする
- Rust (cargo)。lider のかな漢字変換をビルドする
- Linux では、Vulkan のローダと開発用のヘッダ (Arch は `vulkan-icd-loader` と `vulkan-headers`、Debian と Ubuntu は `libvulkan-dev`)

clone したら一度だけ、サブモジュールの取得と commit フックの有効化を行う。

```sh
git submodule update --init
git config core.hooksPath .githooks
```

## ビルド

```sh
# Windows では、先に Visual Studio の環境に入る
& 'C:\Program Files\Microsoft Visual Studio\18\Professional\VC\Auxiliary\Build\vcvars64.bat'
cmake -S . -B build -G Ninja
cmake --build build -j
```

何も付けなければ、最適化した Release のビルドになる。C の assert を入れて調べるには、1 行目に `-DCMAKE_BUILD_TYPE=Debug` を付ける。テストは、`scripts/build-release.sh` が作る Release のビルドを使う。Windows では `scripts/build-release.ps1` が、Visual Studio の環境に入るところから同じビルドを作る。どちらも `lub` のほかに `lub_shared` を作るので、サンプルは `dotnet run --project samples/01_triangle` でも動く。

## 整形と検査

commit フックが、変えたファイルを整形し、文書を調べる。手で動かすときは次のとおり。

```sh
scripts/format.sh            # 全部のソースを整形する (clang-format、dotnet format、prettier)
scripts/format.sh --check    # 整形されているかと、C# の名前の付け方を調べる
scripts/docs-lint.sh         # 太字、切れたリンク、無いファイルの名前を調べる
scripts/gen-api.sh --check   # 生成するファイルが宣言と合っているかを調べる
```

TinyC# のファイルは、`scripts/tcs.sh format <file>...` でも、`lub edit` で保存しても、`dotnet format` と同じ形になる ([tcs の設計](tcs/design.md#11-整形))。

## テスト

テストは全部、ランナー `tests/lub-test` で動かす。先に `scripts/build-release.sh` で lub をビルドしておく。

```sh
dotnet run --project tests/lub-test -- --list                    # テストの一覧とラベル
dotnet run --project tests/lub-test --                           # 全部
dotnet run --project tests/lub-test -- --label cs                # ラベルで選ぶ
dotnet run --project tests/lub-test -- --name TestFixedDt        # 名前の正規表現で選ぶ
dotnet run --project tests/lub-test -- --label golden --update-goldens   # 正解の画像を作り直す
dotnet run --project tests/lub-test -- --label leak --leak-frames 60000  # 長く動かし、メモリと GPU の資源が増えないことを見る
dotnet run --project tests/lub-test -- costs                     # マニュアルの「速さの目安」の表を、この機械で測り直す
./build/lub tests/cs/<Entry>.csproj                              # tests/cs の 1 つを手で動かす
```

残りのオプションは `tests/lub-test/Program.cs` の始めにある。失敗したテストは、出力と、作ったファイルの置き場所を示す。

ラベル `tcs` のテストは、tcs、標準ライブラリ、VM だけを調べる。lub のビルドは要らない。1 つのテストが 1 つのスクリプトを動かすので、tcs を直している間は、スクリプトのほうを手で動かしてもよい。スクリプトの一覧は [docs/tcs/design.md](tcs/design.md) の 10 章にある。

```sh
scripts/tcs-test.sh                                              # 名前の一部を渡すと、それだけを試す
```

| 場所 | 調べること |
| --- | --- |
| `tests/tcs/` | tcs、標準ライブラリ、VM (`--label tcs`) |
| `samples/`、`templates/` | 同じ入力で遊び、3 つの実行モードの画像、ログ、エンジンの呼び方が同じこと (`--label samples`) |
| `tests/cs/` | Lub API と Lubx API。ゲームと同じ形で書き、3 つの実行モードで動かして、終了コードで判定する。一覧は `tests/cs/tests.json`、判定の関数は `tests/cs/Check.cs`。音のデバイスを待たないことは、Linux の音のサービスの偽物 (`tests/c/sound_service.c`) で試す |
| `tests/apps/` | `App.Use` で 2 つのゲームを開くゲームと、開かれるゲーム |
| `tests/leak/` | 長く動かして、メモリと GPU の資源が増えないことを見るゲーム (`--label leak`。サンプルも同じように動かす) |
| `tests/golden/` | `tests/cs/` のうち、描いたものを比べるテストの正解の画像 |
| `tests/c/` | C の部品 (CMake の `lub_*_smoke`) |
| `tests/xr/` | XR のゲームの終わり方。ヘッドセットの代わりに、OpenXR のランタイムの偽物 (`tests/c/openxr_runtime.c`) で動かす |
| `tests/vm/` | ホットリロード、拡張、デバッガなど、プレイヤーの動きを調べるゲーム |
| `tests/dotnet/` | .NET とエンジンのつなぎ |
| `tests/cmake/` | ほかの CMake のプロジェクトから `find_package(lub)` で使えること |
| `tests/lub-test/` | 上のものと、コマンド、lider、サイトのテストを走らせるランナー |

ランナーは、ウィンドウを出さずに、CPU で描いてテストする。使うグラフィックスバックエンドとデバイスは `--backend` で選べ、付けなければ次の表の全部を使う。同じものでゲームを 1 本動かすには、`lub Game.csproj --headless --backend sdlgpu:lavapipe` のように書く。

| OS | `--backend` | 入れるもの |
| --- | --- | --- |
| Linux | `sdlgpu:lavapipe`、`vulkan:lavapipe` | Mesa の lavapipe (Arch は `vulkan-swrast`、Debian と Ubuntu は `mesa-vulkan-drivers`) |
| Windows | `d3d12:warp` | 無し (Windows に入っている) |
| macOS | `metal` | CPU で描くものが無いので、GPU で描く。ディスプレイは要らない |

次のテストは、先にすることがある。

| テスト | 先にすること |
| --- | --- |
| lider のかな漢字変換 | `lider/scripts/build-dict.sh lider/data` で辞書を作る |
| ウィンドウとマウス (`--label window`) | Linux で、`Xvfb`、`libXtst`、`libXi` を入れる。無ければ、何も試さずに通る |
| Web (`--label web` など) | [web/README.md](../web/README.md) を見る |
| iOS のシミュレータ (`--label ios`) | macOS で `scripts/build-ios.sh` を動かす |
| 配布物 (`--label kit --kit <ファイル>`) | `scripts/package-release.sh` で配布物を作る |

push すると、GitHub Actions が全部の OS でテストする (`.github/workflows/ci.yml`)。Linux と Web の分は、手元でも `scripts/pre-push.sh` でまとめて動かせる。

### 動いているゲームを確かめる

`lub <Entry>.csproj --virtual` は、命令を 1 行ずつ受け取ってフレームを進め、キーを押し、画面を撮り、ホットリロードを待つ。ディスプレイも GPU も要らず、同じ命令からはいつも同じ画像ができる ([動かし方と配り方](manual/11-export-and-run.md) の「プログラムから動かす」)。
AI エージェントが、ゲーム、ホットリロード、lider を利用者と同じ道で確かめる手順は、`.claude/skills/verify-lub/` にある。

## Lub API を足す、直す

宣言は `cs-lib/Lub.ref.cs` の 1 か所にある。宣言の形の決まりは [docs/design.md](design.md) の「API 設計」にある。

1. `cs-lib/Lub.ref.cs` に、宣言と、日本語の `///` の説明を書く。
2. `scripts/gen-api.sh` を動かす。C のヘッダ (`include/lub/lub_api.h`)、VM と C のつなぎ、.NET のつなぎ、サイトの API リファレンスができる。
3. ヘッダに増えた関数を、`src/api_*.c` に書く。
4. `tests/cs/` にテストを足す。

`cs-lib/` を直している間は、リポジトリの一番上から `lub <Entry>.csproj --mount cs-lib=cs-lib` で動かす。ふだんは lub の中に入っているソースの代わりにディスクのものを読むので、保存するとホットリロードされる。

## lider を直す

リポジトリの一番上から `lub edit <Game>.csproj --mount lider=lider/src` で動かす。lub の中に入っている lider の代わりに、ディスクの `lider/src` をビルドして動かすので、lider の C# を保存すると、動いている lider にホットリロードされる。

## C で書いた関数をゲームから呼ぶ

ゲームの `.cs` の隣に、宣言だけの `.ref.cs` と、同じ名前の共有ライブラリを置く。

```csharp
/// C で書いた関数。
static partial class Ext
{
    /// a と b の和。
    public static partial int Add(int a, int b);
}
```

```c
#include <lub/lub_extension.h>

LUB_NATIVE(Ext_Add) {
  *(int32_t *)into = *(int32_t *)arguments[0] + *(int32_t *)arguments[1];
}

LUB_EXTENSION(Ext, LUB_FUNCTION(Ext_Add))
```

上を `Ext.ref.cs`、下を `ext.c` とすると、次で `Ext.so` ができ、ゲームは `Ext.Add(1, 2)` と呼べる。C++ のファイルにも、下と同じように書ける。

```sh
cc -shared -fPIC -I <lub>/include -I <lub>/src/tcs-runtime ext.c -o Ext.so
```

ゲームが動いている間に、同じ名前で作り直してもよい。次に `.cs` を保存すると、lub は作り直した方を読み込む。C の static な変数は、始めの値に戻る。Windows では、読み込まれている DLL に linker が書けないので、lub を止めてから作り直す。

Linux の `g++` で C++ を作るときは、`-fno-gnu-unique` を付ける。付けないと、作り直したライブラリも、inline 関数や template の中の static には前のライブラリのメモリを使うので、その型を大きくすると落ちる。

値がメモリにどう並ぶかと、C から文字列や `List` を作る関数は、`src/tcs-runtime/tcs.h` の始めにある。この関数を使うゲームは、`dotnet run` では動かない。

## `tcs C` のゲームを作る

`tcs c` に、ライブラリとゲームのソースを全部渡すと、1 つの C のファイルになる。それを `LUB_GAME_C` に渡して CMake でビルドすると、`lub` がそのゲームの実行ファイルになる。

```sh
libraries=()
for file in src/tcs-system/*.cs src/tcs-system/tcs/*.cs cs-lib/*.cs cs-lib/lub/*.cs cs-lib/lubx/*.cs; do
  libraries+=(--lib "$file")
done
scripts/tcs.sh c /tmp/game.c "${libraries[@]}" templates/game/Game.cs
cmake -S . -B build-game -G Ninja -DCMAKE_BUILD_TYPE=Release -DLUB_GAME_C=/tmp/game.c
cmake --build build-game --target lub
cd templates/game && ../../build-game/lub
```

ゲームが GPU で動かす関数は、`tcs c` が shader にして C に入れる。形は、ソースの前に `--gpu <形>` と書いて選ぶ。backend を選べるゲームには、使う backend の形を全部書く。何も書かなければ `spirv` になる。

| 形 | backend |
| --- | --- |
| `spirv` | `vulkan`、`sdlgpu`、`openxr` |
| `msl` | `metal` |
| `hlsl` | `d3d12` |
| `wgsl` | Web (`scripts/web-tcs-host-build.sh`) |

`App.Use` で別のゲームを開くゲームには、開かれるゲームの C も `LUB_GAME_APPS` で渡す。`<module>=<C のファイル>` を `;` でつなぐ。module は、ゲームが `App.Use` に渡す文字列と同じに書く。C のファイルは絶対パスで書く。

```sh
scripts/tcs.sh c /tmp/launcher.c "${libraries[@]}" tests/apps/launcher/Launcher.cs
scripts/tcs.sh c /tmp/one.c "${libraries[@]}" tests/apps/one/Game.cs
scripts/tcs.sh c /tmp/two.c "${libraries[@]}" tests/apps/two/Game.cs
cmake -S . -B build-game -G Ninja -DCMAKE_BUILD_TYPE=Release -DLUB_GAME_C=/tmp/launcher.c \
  "-DLUB_GAME_APPS=apps/one/Game.csproj=/tmp/one.c;apps/two/Game.csproj=/tmp/two.c"
cmake --build build-game --target lub
cd tests && ../build-game/lub
```

Android のアプリも、同じ C から作る。shader のコンパイラは Android に無いので、`lub export android` が書いたディレクトリをデータとして入れる。

```sh
build/lub export android templates/game/Game.csproj -o /tmp/game-data
bash scripts/build-android.sh --game /tmp/game.c --assets /tmp/game-data --package com.example.game --label Game -o /tmp/game.apk
```

Android の SDK と NDK の場所は `ANDROID_HOME` で渡す。要る版は、`scripts/build-android.sh` の始めに書いてある。
