# ゲームを動かす

`lub Game.csproj` は project の .cs を tcs で変換して窓を開き、ゲームを動かす。
キーとマウスはゲームに届き、窓を閉じると終了コード 0 で終わる。
`--capture` を付けると、決まったフレームを PNG に書いて終わる。

## Sub-features

- `run-project`: project のディレクトリで `lub Game.csproj` を起動すると、窓が出てゲームが動く。
- `run-sample`: repo の root で `lub <sample>` を起動すると、samples/<sample>/ のゲームが動く。
- `run-input`: キーとクリックがゲームに届く (templates/game では `space` とクリックで飛ぶ、死んだあとはやり直す)。
- `run-close`: 窓を閉じると exit 0 で終わる。
- `run-capture`: `--capture <png> --capture-frame N --fixed-dt S` で N フレーム目を PNG に書いて exit 0。
- `run-digest`: `--digest` で毎フレーム `digest <frame> <hash>` を出す。
- `run-backend`: `LUB_BACKEND` で graphics backend を選ぶ (Linux は `vulkan` が既定、ほかに `sdlgpu`)。

## How to get to it (user POV)

- project のディレクトリで `lub Game.csproj` (release の kit なら `../lub/bin/lub Game.csproj`)。
- repo の root で `lub <sample>` (例 `lub 09_breakout`)。
- 変換済みの bytecode を `lub Game.tcsb` で。
- ブラウザの player の page は lubctl では動かさない (`tests/lub-test --label web`)。

## Driving it with lubctl

Preconditions:

- `P=$($L $S new)` の直後。

- 起動: `$L $S start $P`。`ready: window ...` が出て、ログに `tcs: ... ready (watching)` と `backend selected: vulkan` がある。
- 入力 (キー): 2 秒待つと立方体が落ちて止まる。`$L $S shot dead` で立方体が左下にある。`$L $S key space` のあと `$L $S shot after-space` で、立方体が中央の高さに戻り、パイプが右寄りの位置に戻っている (やり直した)。
- 入力 (クリック): もう一度 2 秒待ち、`$L $S click 640 360` のあと `$L $S shot after-click` で、同じくやり直している。
- 閉じる: `$L $S stop` が `exit 0` を出す。
- sample: `$L $S start 09_breakout` のあと `$L $S shot breakout` で、6 段のブロック、パドル、ボールが見える。`$L $S stop` が `exit 0`。
- capture: `$L $S run $P --capture $S/evidence/frame30.png --capture-frame 30 --fixed-dt 0.016666667` の出力に `captured frame 30 -> .../frame30.png` と `exit 0`。同じ command を `frame30-again.png` で走らせると `cmp` で同じバイト列。
- digest: `$L $S run $P --digest --capture $S/evidence/frame3.png --capture-frame 3` の出力に `digest 0 <hash>` から `digest 2 <hash>` まで。
- backend: `LUB_BACKEND=sdlgpu $L $S start $P` のログに `backend selected: sdlgpu`。窓に同じゲームが出る。

## Gotchas

- ゲームは data/ を起動したディレクトリから読む。lubctl は .csproj のディレクトリで起動するので、自分で `cd` しない。
- templates/game は入力が無いと 1 秒ほどで落ちて止まる (死んだ状態)。動いている途中を撮るなら、直前に `key space` を送る。
- `lub <sample>` は samples/<sample>/.lub/ に変換結果を書く (gitignore)。同じ sample を 2 つのセッションで同時に動かさない。
- `--fixed-dt` は OnFrame に渡る dt を固定するだけで、フレームの速さは変えない。
- capture のバイト列が一致するのは同じ Mesa の上の run の間だけ。tests/golden の画像とは比べない (そちらは `tests/lub-test --label golden`)。
- `--capture` を付けた run は N フレーム目で終わるので、入力やホットリロードの確認には `start` を使う。
