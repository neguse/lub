# 試作の計測に使ったゲームと script

#1364、#1365、#1366 の表の数を出したゲームと script である。
どれも使い捨てとして書いた。

## 動かす前に

- repo の root で `scripts/build-release.sh` を走らせる。script は `build-release-linux/lub` を使う。ほかの lub で測るときは、環境変数 `LUB` にその絶対 path を入れる。
- Linux と Vulkan、Python 3 と numpy と Pillow が要る。`window.py` は Xvfb と ImageMagick も、`shaders.py` は SPIR-V Tools も使う。
- 下の命令は、この directory から書いてある。
- 時間は、ほかの物が動いていないときに、1 つずつ測る。並べて測ると、GPU の時間が 2 倍から 5 倍に延びることがある。

名前の `today` は、いまのやり方 (Slang のシェーダと、いまの `Sdf`) で書いたもの、`melted` は C# だけで書いたものである。

## 海と船 (#1364、#1365)

| 数 | 命令 |
| --- | --- |
| hot reload、Slang | `python3 hot/today_hot.py`、新しい式は `python3 hot/today_new.py` |
| hot reload、C# だけ | `python3 hot/melted_hot.py` |
| 30 種類の船が使うシェーダの hot reload | `python3 hot/scale.py 30`、pipeline を部品に分けるなら `LUB_PARTS=1` を付ける |
| フレームの時間、船 12 隻 | `hot/frame.sh 3` |
| フレームの時間、船 10,000 隻 | `hot/frame.sh 3 10000` (CPU の行を見る) |
| 同じ描く呼び出しを CPU と GPU で動かした絵 | `before/measure.sh picture` |
| GPU の `normalize` に替えたときの GPU の時間 | `before/measure.sh gpu` |
| 1 回の保存の中で、tcs のどの段に時間がかかるか | `hot/steps.sh build` の後、`hot/steps.sh run 20 '* 0.6f;' '* 0.#f;' prototype/hot/melted/Harbor.cs` |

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
| #1363 の不具合 | `python3 hot/settle2.py`、`hot/settle3.py`、`hot/settle4.py`。直っていない lub を `LUB` に入れると、止まる所が見える |
