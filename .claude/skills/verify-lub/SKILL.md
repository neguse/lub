---
name: verify-lub
description: lub のゲーム、hot reload、lider (エディタ)、窓ありの OS 入力を、利用者と同じ道で実際に動かして確かめ、画像と命令の記録を証拠に残す。lub の変更が動くことを示すとき、PR の検証、バグの再現に使う。GPU も display も無い機械でも動く。
---

# verify-lub

`lub <Entry>.csproj --virtual` で起動すると、lub は窓を出さず、標準入力の命令で frame を進め、入力を入れ、撮り、値を読み、reload を待つ。
`--virtual` の run は、決まった dt で進み、その OS の CPU の device で描き、変換の出力もセーブも自分の一時 directory に書いて終わるときに消す。同じ source を複製せずに、いくつでも同時に動かせる。
命令と答えの形、`--virtual` が何の switch をまとめているかは `docs/manual/11-export-and-run.md` にある。何を確かめるかは [features/README.md](features/README.md) にある。

## Launch

コマンドは repo の root から書く。新しい checkout や worktree では、先に submodule を取り、一度だけ build する。

```sh
git submodule update --init
scripts/build-release.sh        # build-release-linux/lub
scripts/build-tcs-dotnet.sh     # build-tcs/tcs.dll (ゲームを変換する tcs)
```

確かめるたびに、次を決める。

```sh
REPO=$PWD
S=$REPO/.claude/skills/verify-lub
LUB=$REPO/build-release-linux/lub
export LUB_TCS="dotnet $REPO/build-tcs/tcs.dll" LUB_CS_LIB=$REPO/cs-lib
R=$(mktemp -d $REPO/.verify/<name>-XXXX)   # 証拠を置く directory
```

- `LUB_TCS` を決めないと、lub は checkout の tcs を `dotnet run` で起こす。遅く、同時に動かすと tcs の build 同士がぶつかって失敗する。配布版の lub は隣の tcs を使うので、これは checkout で動かすときだけ要る。`LUB_CS_LIB` は `lider_player` に要る: lub は実行ファイルの 1 つ上の directory の `cs-lib` を探すので、`lider/build/player/` にある player からは見つからず、`Vec3` や `Gfx` が無いという変換の error になる。
- lub は**ゲームの directory で**起動する。ゲームは asset (`data/...`) を起動した directory からの相対 path で読む決まりなので (`docs/manual/09-io.md`)、ほかの directory から起動すると shader が読めず、error も出さずにゲームが進まない。

最初の命令の答えが来たら使える状態になっている (lub は最初の変換が終わるまで命令を読まない)。

## Doctor

動かす前と、何かおかしいときに最初に走らせる。読むだけで何も変えない。

```sh
$S/scripts/doctor.sh [<backend>]
```

lub と tcs が build してあり、source より新しく、選んだ device (既定は `sdlgpu:lavapipe` の lavapipe の ICD) が入っていれば `doctor: ok`。`NG` の行は直し方を書いている。

## Drive

命令を流すだけなら、pipe で足りる。

```sh
cd templates/game
printf '%s\n' '{"cmd":"run","frames":10,"capture":"'$R'/ten.png"}' '{"cmd":"quit"}' | $LUB Game.csproj --virtual
```

命令の途中で file を直すとき (hot reload) と、記録を残すときは `drive.py` を使う。1 行送り、その答えを待ってから次へ進む。

```sh
cd templates/game
$S/scripts/drive.py $S/features/template-game.cmds $R -- $LUB Game.csproj --virtual > $R/transcript.txt 2> $R/stderr.txt
```

- `{"cmd":...}` の行は lub に送る。`$ <shell>` の行は作業 directory (ゲームの directory) で shell を走らせる。`#` の行と空の行は飛ばす。
- `"capture"` の相対 path は `$R` の下に書く。
- 全部の命令が `"ok":true` を返し、`$` の行が全部終了コード 0 で、lub が終了コード 0 で終われば exit 0。最後の行は `# <失敗の数> failed, lub exit <code>`。
- `drive.py` は期限を持たない。ゲームが hook (`OnFrame` など) から 10 秒戻らなければ、lub が失敗の答え (`... has not returned in 10 seconds`) を返して終了コード 1 で終わる。`drive.py` が止められれば標準入力が閉じ、lub も終わる。全体を区切りたいときは `timeout <秒> $S/scripts/drive.py ...` とする。
- 個別の switch は `--virtual` の後ろに書けば勝つ: `--virtual --backend vulkan:lavapipe`、`--virtual --fixed-dt 0.02`。セーブを証拠に残すときは `--virtual --state-dir $R/state` (`$R/state/save/<名前>/` に残る)。人が窓で見るときは `--virtual --window`。
- source を書き換える手順 (hot reload、lider) だけは、ゲームを `$R` に複製してから動かす。repo の source を書き換えないためで、ほかの手順は複製しない。

窓を出して OS の入力 (X server → SDL → `OnEvent`) を通すときだけは `os-input.sh` を使う ([features/os-input.md](features/os-input.md))。`--virtual` ではなく、自分用の Xvfb に窓を出す。

## Evidence

証拠は `$R` に残す。

- `transcript.txt`: 送った命令 (`>`)、受けた行 (`<`、ゲームのログと error の event を含む)、shell (`$`) とその終了コード (`=`)、最後に失敗の数と lub の終了コード。
- `stderr.txt`: lub のログ (どの backend と device で描いたか、変換の出力)。
- 撮った PNG。

証拠にするときは次を守る。

- 利用者の道を通す。入力は `key`、`text`、`mouse`、`pad` の命令か OS の入力で入れ、ゲームの値を直接書き換えない。`inspect` は結果を読むだけに使う。
- 操作の前と後を両方撮るか読む。終わりの画面 1 枚だけでは足りない。
- 画面に出ないもの (保存したファイル、reload の結果) は、`$` の行か `inspect` で別に確かめる。
- 確かめられなかった道は、確かめた別の道で代えずに、試した命令と足りなかった前提を書いて報告する。

## Cleanup

`--virtual` の run は、終われば何も残さない (変換の出力とセーブは一時 directory ごと消える)。片付けるのは、自分で `$R` に作ったゲームの複製と `--state-dir` の directory だけで、証拠 (`transcript.txt`、`stderr.txt`、PNG) は残す。

- lub は `drive.py` や pipe の相手が終われば終わる。名前で process を止めない。止めるのは自分が起こした pid だけ。
- lub が SIGKILL されるか crash したときだけ、一時 directory (`$TMPDIR` の `lub*`) が残る。crash の core は OS の設定しだいで別に残る (`coredumpctl list lub`)。証拠なので消さない。
- lider は自分の変換の出力を checkout の `lider/src/.lub/` に置く (git には無視される。[features/lider.md](features/lider.md))。

## Helpers

| script | すること |
| --- | --- |
| `scripts/doctor.sh [<backend>]` | 動かせる状態かを読むだけで確かめる |
| `scripts/drive.py <file.cmds> <proof dir> -- <lub> <Entry>.csproj --virtual [...]` | 命令の列を 1 行ずつ流し、`$` の行を挟み、記録を標準出力に書く |
| `scripts/os-input.sh <proof dir> <file.xdo> <lub> <Entry>.csproj [...]` | 自分用の Xvfb の窓で lub を動かし、xdotool で本物の X の入力を送る (Linux) |

`features/*.cmds` と `features/*.xdo` は、features の各 file が使う命令の列。`features/input-echo/` は、受けた入力を書き出すだけのゲーム。
