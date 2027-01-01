# 試作の計測に使ったゲームと script

#1364、#1365、#1366 の表の数を出したゲームと script である。
どれも使い捨てとして書いた。

## 動かす前に

- repo の root で `scripts/build-release.sh` を走らせる。script は `build-release-linux/lub` を使う。ほかの lub で測るときは、環境変数 `LUB` にその絶対 path を入れる。
- Linux と Vulkan、Python 3 と numpy と Pillow が要る。`window.py` は Xvfb と ImageMagick も、`shaders.py` と `stages.py` は SPIR-V Tools も、`stages.py` は `clang++` も使う。`stages.py --dxc` には [DirectXShaderCompiler の release](https://github.com/microsoft/DirectXShaderCompiler/releases) にある Linux の `dxc` を渡す。
- 下の命令は、この directory から書いてある。
- 時間は、ほかの物が動いていないときに、1 つずつ測る。並べて測ると、GPU の時間が 2 倍から 5 倍に延びることがある。

名前の `today` は、いまのやり方 (Slang のシェーダと、いまの `Sdf`) で書いたもの、`melted` は C# だけで書いたものである。

## 海と船 (#1364、#1365)

| 数 | 命令 |
| --- | --- |
| hot reload、Slang | `python3 hot/today_hot.py`、新しい式は `python3 hot/today_new.py` |
| hot reload、C# だけ | `python3 hot/melted_hot.py` |
| 隠れていた絵が戻る frame の時間と、そこで作る shader | `python3 hot/hidden_hot.py` |
| 同じ 2 つを、ほかの backend で | 環境変数 `BACKEND` に backend を入れる (`metal`、`d3d12:warp`)。各行の下に、その保存で lub がシェーダを作るのにかけた時間が出る。CI の `linux (runtime)`、`windows (runtime)`、`macos (1/3)` が、test の後にこの 2 つを動かして数を log に出す |
| 30 種類の船が使うシェーダの hot reload | `python3 hot/scale.py 30` |
| フレームの時間、船 12 隻 | `hot/frame.sh 3` |
| フレームの時間、船 10,000 隻 | `hot/frame.sh 3 10000` (CPU の行を見る) |
| 同じ描く呼び出しを CPU と GPU で動かした絵 | `before/measure.sh picture` |
| GPU の `normalize` に替えたときの GPU の時間 | `before/measure.sh gpu` |
| 1 回の保存の中で、tcs のどの段に時間がかかるか | `hot/steps.sh build` の後、`hot/steps.sh run 20 '* 0.6f;' '* 0.#f;' prototype/hot/melted/Harbor.cs`。`FORMS="spirv wgsl"` を付けると、stage をその形で書く |

`before/` は、切り分ける層を tcs の外に置いた最初の版である。
この 2 つの数は、tcs に入れた版では測れない。
環境変数 `RC9` に、`scripts/build-release.sh` を走らせた v0.2.0-rc.9 の checkout を入れ、先に `before/measure.sh build` を走らせる。

## 形 (#1366)

| 数 | 命令 |
| --- | --- |
| 雪だるまの hot reload | `python3 sdf/snow_hot.py snow-today`、`snow` (GPU で張る)、`snow-sharp` (角も出す) |
| 毎フレーム変わる形の hot reload | `python3 sdf/monster_hot.py frame/net-slang`、`frame/list` (GPU で張る)、`frame/march-only` (ray marching) |
| フレームの時間、雪だるま | `sdf/frame.sh 2 snow-today snow-fit snow-sharp-fit` |
| フレームの時間、姿の違う 12 体 | `sdf/frame.sh 2 crowd-today crowd` |
| フレームの時間、毎フレーム変わる形 | `sdf/frame.sh 2 today-mesh list list-near march-only march-only-near`。`today-mesh` は CPU で張り直す。いまの面を描くだけの GPU の時間は `mesh-still` で測る |
| 欠けた画素 | `sdf/words.sh` |
| 関数が答える距離と、いまの木の距離。関数が書き出す木と、手で書いた木 | `sdf/same.sh` |

## `Renderer3d` と `samples/12_sfb` を C# の関数で書いた版

| 確かめること | 命令 |
| --- | --- |
| Slang が、どこにいくつ残っているか (`.slang` の file と、C# の文字列の中の stage) | `python3 slang_left.py` |
| Slang で書いた版と絵が同じ | `python3 r3d/compare.py`。30 フレーム目を、2 つの device で比べる。名前を足すと、その program だけを比べる |
| `12_sfb` の絵が、どの pass から違うか | `python3 r3d/compare.py 30 12_sfb` の後、`python3 r3d/stops.py`。`FOLDED=1` を付けると、下の 2 つ目の違いを消して比べる |
| SSAO の乱数の式の、途中の値 | `r3d/stops.py` の後、`python3 r3d/probe.py '<Slang の 1 行>' '<C# の 1 行>'` |
| hot reload。Slang の版と C# の版を、1 回ずつ交互に保存する | `python3 r3d/hot.py 6` |
| フレームの時間。Slang の版と C# の版を、100 フレームずつ交互に動かす | `python3 r3d/frame.py 5 [名前...]`。`BASE=<checkout>` で Slang の版を変える。`/` の入った名前 (`samples/13_sprites`) は、その program を測る |
| pass ごとの GPU の時間。同じく交互に動かす | `python3 r3d/passes.py 5 [名前...]`。`/` の入った名前 (`samples/14_sponza`) は、その program を測る。`ROUND=20` で 1 回の番を 20 フレームに、`SIZE=240x180` でゲームの大きさを変える。`GAMES=slang=base,cs=,sat==<cs-lib の写し>` で、library の写しや別の lub も同じ番で動かす |
| driver (RADV) が shader ごとに作った命令の数と cost の見積もり | `RADV_DEBUG=nir,shaderstats MESA_SHADER_CACHE_DISABLE=true` を付けて lub を動かし、標準エラーを file に取る。`python3 r3d/shaderstats.py <file>...` |
| その中で、どの演算が増えたか | `python3 r3d/nirops.py <Slang の file> <C# の file> 6:6`。数は、それぞれの file で何番目の shader か |
| その中で、GPU の機械語のどの命令が増えたか | `RADV_DEBUG=asm,shaderstats` で取った file で `python3 r3d/asmops.py <Slang の file> <C# の file> 3:3` |
| 1 フレームに CPU が動かす命令の数 (lub と、その process の中の driver) | `python3 r3d/cpu.py [名前...]`。perf で、短い run と長い run の差を数える。`/` の入った名前 (`samples/13_sprites`) は、その program を測る。`GAMES` は `passes.py` と同じ、`BASE=<checkout>` で Slang の版を変える |
| code の panel を開いた editor (`lub edit`) の、1 フレームの CPU の命令の数 | `BASE=<Slang の版の checkout> python3 r3d/editor.py 3`。それぞれの editor が、自分の `lider/samples/flappy` を開く。`CS=<checkout>` で関数の版の checkout を、`GAME=<directory>` でその側のゲームを、`FILE=Pilot` で開く file を変える |
| その命令を、TinyC# の関数ごとと、TinyC# が呼ぶ lub の関数ごとに数える | 2 つの checkout で `git apply r3d/vmcount.patch` の後、`scripts/build-release.sh --build-dir build-count --target lub -DCMAKE_C_FLAGS=-DVM_COUNT`。足した code は commit しない。`COUNT=build-count BASE=<checkout> python3 r3d/editor.py`。`0:` は editor、`1:` はゲームの関数である。ほかの program は、その lub を `VM_COUNT_OUT=<file>` を付けて動かすと、終わるときに関数ごとの数を書く |
| `12_sfb` の動く物を、C# の list の代わりに buffer 1 つと `order` で GPU に送る写し | `python3 r3d/sfb_buffers.py` が写しを作り、その root を出す。`GAMES=slang=base,cs=,buffers=<root>=<checkout の cs-lib> python3 r3d/cpu.py 12_sfb` |
| lub が 1024 byte 以上の列を比べた回数と byte 数 (シェーダの本文の比較) | `gcc -O2 -shared -fPIC -o bigcmp.so r3d/bigcmp.c` で作り、`LD_PRELOAD=bigcmp.so` を付けて lub を動かす。終わるときに標準エラーに出る。フレームの数を変えた 2 回の差が、その間のフレームの分 |
| pass ごとに、頂点と pixel の shader が動いた回数 | `python3 r3d/count-patch.py <checkout>` で backend に数える code を足して build し、`LUB_COUNT=60` を付けて動かす。足した code は commit しない |

`r3d/compare.py` は、Slang で書いた版 (script の `BASE` の commit) を `r3d/run/` に取り出して動かす。
そのままでは、計算の最後の 1 bit の違いが絵に出る所が 3 つあるので、既定では次のように揃えてから比べる。`ORDER=slang` を付けると、揃えない。

- Slang の `mul(行列, ベクトル)` は、足す順を driver が決める。同じ平面に 2 枚の面がある所では、depth の最後の 1 bit でどちらが見えるかが変わる。Slang の版の積を、`Mat4 * Vec4` と同じ順に書き直す。
- driver は、シェーダの定数同士を先に掛け合わせる (`(x * 1920) * 0.1031` を `x * 197.952` にする)。C# の数は値として GPU に渡るので、GPU は書いた順に計算する。`12_sfb` の SSAO は、乱数に見える式でこの違いを大きくする。C# の版の写しで、その式を driver の畳み方に書き直す。
- `Vec3.Normalize` は、長さの逆数を掛ける。Slang の `normalize` とは最後の 1 bit が違い、CPU が作る行列も同じだけ違う。Slang の版の `normalize` を同じ計算に書き直し、Slang の版の `Math.cs` を checkout のものにする。

## GPU の仕事を CPU にさせる

角の関数、pixel の関数、list の item の関数を、同じ関数のまま CPU で動かしたときの時間である。

| 数 | 命令 |
| --- | --- |
| 海と船の角と pixel、雪だるまの 3 つの list。`tcs VM` と `tcs C` で | repo の root で、`scripts/build-tcs-dotnet.sh` と `prototype/cpu/measure.sh build` の後、`prototype/cpu/measure.sh run 5` |

`cpu/harbor` は `hot/melted` の海と船を、`cpu/snow` は `sdf/snow` の雪だるまの list を、CPU で計算する。
三角形の塗り方と list の loop は、`cs-lib/lub/Gpu.cs` が `Gpu.Draw`、`Gpu.Fill`、`Gpu.Collect` の意味として書いているものを写した。
ゲームは `Sys.Seconds` で時間を測り、決まった数のフレームの中央値を 1 行で出す。`--fixed-dt` を付けると時計が止まるので、付けない。

## 正しさ

| 確かめること | 命令 |
| --- | --- |
| でたらめな保存の後の tcs の出力が、最初から compile したものと同じ | repo の root で `scripts/build-tcs-dotnet.sh` を走らせて `build-tcs/` を作る。`hot/live` を `dotnet build -c Release` で build して、`dotnet hot/live/bin/Release/net11.0/tcs-live-tests.dll fuzz hot/live/monster.json 1 60 30 55`。`snow.json` でも同じにする |
| でたらめな保存の後の絵が、始め直したゲームの絵と同じ | `python3 hot/soak.py 1 8`、`python3 sdf/soak.py 1 8` (種と、保存の回数) |
| 直し方の種類ごとに、同じことを見る | `python3 hot/kinds.py` |
| 間違いを保存しても、ゲームが動き続ける | `python3 hot/mistakes.py`、`python3 sdf/mistakes.py` |
| C# と Slang の片方だけを保存したとき | `python3 hot/between.py` |
| 動かない形を計算し直さない | `python3 sdf/still.py` |
| 状態を残して戻る、始め直す | `python3 sdf/back.py` |
| 全部の語を、GPU と CPU で比べる | `sdf/words.sh` の後、`python3 sdf/words_cpu.py words` |
| ふつうの歩幅の ray marching を、細かい歩幅と比べる | `sdf/words.sh` の後、`python3 sdf/careful.py words words-careful` |
| ほかの device と backend | `python3 hot/devices.py vulkan sdlgpu vulkan:lavapipe`、`python3 sdf/backends.py sdf/snow-sharp 20 vulkan vulkan+validation` |
| 窓を出して、手で直すように保存する | `python3 hot/window.py`、`python3 sdf/window.py` |
| 書いた SPIR-V が仕様に合う | `hot/vm.sh vm prototype/hot/run/melted.tcsb prototype/hot/melted/Harbor.cs` の後、`python3 hot/shaders.py hot/run/melted.tcsb hot/run/shaders` |
| 描く関数を使うゲーム全部の stage が、SPIR-V と WGSL で仕様に合い、HLSL が DXIL になり、MSL が C++ として読める | `python3 forms/stages.py --checker '<.wgsl を 1 つ受け取って調べる命令>' --dxc <dxc>`。同じ stage は 1 度だけ数える。`--out <dir>` を付けると、stage ごとの `.spv` と `.wgsl` と `.metal` と `.hlsl`、`dxc` が書いた DXIL の一覧 `.dxil.txt` がそこに残る。Linux に Metal の compiler は無いので、MSL は `forms/metal/metal_stdlib` の宣言を使って `clang++` に読ませる。書き間違い、宣言の無い名前、合わない型は見つかるが、Metal の属性と規則は見ない。通っても、正しい MSL だとは言えない。`forms/probe` は、stage に書ける物を 1 つずつ持つゲームである |
| Windows の lub が HLSL を DXIL にする `src/dxc.cpp` が、全部の stage を通し、間違った HLSL には `dxc` の言葉を返す | `forms/dxil.sh <DirectXShaderCompiler の Linux の release> <dir>/*.hlsl`。`<dir>` は `stages.py --out` が残した所。間違いは、`.hlsl` を 1 つ書き換えて渡すと見られる |
| 書き出した page が、browser の WebGPU で動く | web の player を build し (`web/README.md`)、`lub export web <.csproj> -o <dir>` の後、`python3 forms/page.py <dir> <絵.png> 12`。headless の chromium (swiftshader の WebGPU) で開き、12 秒後の絵と、console に出た行と error の数を出す |
| sample、雛形、lider の見本が、その backend で error 無く数 frame 動く | `python3 forms/samples.py`。環境変数 `BACKEND` に backend、`LUB` に動かす lub、`FRAMES` に frame の数を入れる。CI の `linux (runtime)`、`windows (runtime)`、`macos (1/3)` が、test の後にこれを動かして結果を log に書く |
| #1363 の不具合 | `python3 hot/settle2.py`、`hot/settle3.py`、`hot/settle4.py`。直っていない lub を `LUB` に入れると、止まる所が見える |
