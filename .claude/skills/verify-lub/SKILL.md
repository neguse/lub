---
name: verify-lub
description: lub のゲーム、hot reload、lider (エディタ)、窓ありの OS 入力を、利用者と同じ道で実際に動かして確かめ、画像と命令の記録を証拠に残す。lub の変更が動くことを示すとき、PR の検証、バグの再現に使う。GPU も display も無い機械でも動く (Linux で確かめた手順)。
---

# verify-lub

lub (`lub <Entry>.csproj`) を窓を出さずに起動し、`--control` の命令で frame を進め、入力を入れ、撮り、値を読み、reload を待つ。
専用の道具は作らない。動かすのは利用者と同じ `lub` で、この skill の script はその起動と記録だけをする。
命令と答えの形は `docs/manual/11-export-and-run.md` の「program から動かす」にある。何を確かめるかは [features/README.md](features/README.md) にある。

この skill は Linux (lavapipe) だけで動く。`drive.py` は Linux の kernel の機能で lub の後片付けを守り、`os-input.sh` は Xvfb を使う。macOS と Windows では、lub に `--control` を直に渡して同じ命令を送れる (`--backend` は `docs/develop.md` の表の組、`metal`、`d3d12:warp`) が、この skill の script は使えない。

## Launch

コマンドはどれも repo の root で走らせる。`S=.claude/skills/verify-lub` はその root からの path。

一度だけ build する。lub (`build-release-linux/lub`) と、ゲームを変換する tcs (`build-tcs/tcs.dll`) ができる。新しい checkout や worktree では、先に submodule を取る。

```sh
git submodule update --init
scripts/build-release.sh
scripts/build-tcs-dotnet.sh
```

確かめるたびに、run の directory を作る。ゲームの複製 (`game/`)、証拠 (`proof/`)、空の runtime directory (`xdg/`) が入る。複製を動かすので、repo のゲームも、ほかの run も書き換えない。

```sh
S=.claude/skills/verify-lub
R=$($S/scripts/new-run.sh <name> [<game dir>])   # 既定のゲームは templates/game
```

起動は `drive.py` がする (下の Drive)。lub は `.csproj` を渡すと最初の build が終わるまで命令を読まないので、最初の命令の答えが来たら使える状態になっている。最初の build はゲームの変換を待つ (template のゲームで数秒から数十秒)。

## Doctor

動かす前と、何かおかしいときに最初に走らせる。読むだけで何も変えない。

```sh
$S/scripts/doctor.sh [<backend>]
```

lub と tcs が build してあり、source より新しく、lub に `--control` があり、選んだ device (既定は `sdlgpu:lavapipe` の lavapipe の ICD) が入っていれば `doctor: ok`。`NG` の行は直し方を書いている。
`doctor.sh` は lub の version を見ない (lub に `--version` は無い)。build の新しさは source の更新時刻との比較で見る。

## Drive

命令の列を file に書き、`drive.py` に渡す。1 行に 1 つ送り、その答えを待ってから次を送る。

```sh
$S/scripts/drive.py $R $S/features/template-game.cmds -- --fixed-dt 0.02
```

- `{"cmd":...}` の行は lub に送る。`$ <shell>` の行は `game/` で shell を走らせる (reload の前にファイルを直す)。`#` の行と空の行は飛ばす。
- 撮る path は `game/` からの相対なので、`"capture":"../proof/<name>.png"` と書く。
- lub は `--headless --control --backend sdlgpu:lavapipe` で起動し、`DISPLAY`、`WAYLAND_DISPLAY`、`WAYLAND_SOCKET`、`DBUS_SESSION_BUS_ADDRESS` を外し (利用者の session bus にも system bus にも繋がない)、`XDG_RUNTIME_DIR` を run の `xdg/` にする。`TMPDIR` (tcs の .NET が作る debug の pipe)、`XDG_CACHE_HOME` (Vulkan の validation と mesa の shader の cache)、`XDG_DATA_HOME` (ゲームの `save/<名前>/`) も run の `xdg/` の下にするので、`/tmp` にも `~/.cache` にも `~/.local/share` にも書かず、利用者のセーブデータを読みも上書きもしない (`$` の行の出力を溜める一時 file も同じ)。headless の lub は gamepad も音の device も開かない (入力は `--control` からだけで、音は null の device に行く)。tcs の .NET の LTTng の tracer も切る。lavapipe は `/dev/udmabuf` を開くが、本物の GPU (`/dev/dri`) は開かない。machine の desktop には何も出ない。
- `--backend` を変えるときは `--backend <組>` か `LUB_VERIFY_BACKEND`。lub に足す引数は `--` の後 (`--fixed-dt 0.02` を付けると同じ命令の列が同じ画像を撮る)。
- lider のように別の player と entry を使うときは `--lub`、`--entry`、`--env K=V` (features/lider.md)。
- 全部の命令が `"ok":true` を返し、`$` の行が全部終了コード 0 で、lub が終了コード 0 で終われば exit 0。
- 1 つの命令は、送ってから答えまで (途中の event を含めて) `--timeout` 秒 (既定 600) まで。過ぎると lub を止め、残りの命令は送らない。最後の命令の後に lub が終わるのも同じ秒数まで待ち、過ぎれば止める。
- `$` の行も同じ秒数まで。標準入力は空で、その行が残したもの (`cmd &`、`setsid`、`nohup`) も、行が終わったところで止める。
- lub は `drive.py` がどう終わっても (SIGKILL でも) 一緒に終わり、lub が起こした tcs もそれで終わる。Linux の kernel の機能 (`PR_SET_PDEATHSIG`、subreaper) で守るので、`drive.py` は Linux だけで動く。
- 最後まで、期限、止める signal (SIGINT、SIGTERM、SIGHUP、SIGQUIT、SIGUSR1、SIGUSR2、SIGALRM、何度続けて来ても)、`drive.py` の error のどれでも、transcript の最後に `# exit` を書く。途中で止めたときは `! interrupted`、error は `! drive.py failed`。記録の file 名は `--name` で変えられる (既定は script の名前)。
- ゲームを変換する tcs は、いつもこの checkout の `build-tcs/tcs.dll` と `cs-lib/`。環境変数の `LUB_TCS` と `LUB_CS_LIB` は使わない (transcript の 2 行目に使った tcs が出る)。

窓を出して OS の入力 (X server → SDL → `OnEvent`) を通すときだけは `os-input.sh` を使う (features/os-input.md)。Linux だけで、中身は自分の user、mount、pid、network の namespace (`unshare`) の中で動く。そこで起こした Xvfb は外から見えないので、ほかの display を取ることも、ほかの client に使われることもない。中では `/tmp` と `/run/user/<uid>` を空の tmpfs に替え、`XAUTHORITY` を消し、`DBUS_SESSION_BUS_ADDRESS` を socket でない `/dev/null` にし (空のままだと、libdbus が X11 の autolaunch を持つ機械 (Debian、Ubuntu の `dbus-x11`) で dbus-daemon を起こし `~/.dbus/session-bus/` に書く)、その後は利用者の uid の入れ子の namespace で動く (その tmpfs は中から外せない)。そのため利用者の X の socket にも session bus にも届かない (lub が送る screensaver の inhibit も利用者の session に届かない)。SDL は X11 だけを使うので、Xvfb に繋がらなければ本物の GPU や画面には行かず失敗する。Xvfb は GLX 無しで起こすので、Xvfb も本物の GPU (`/dev/dri`) を開かない。`TMPDIR`、cache、ゲームの `save/` は、`drive.py` と同じく run の中に置く (呼んだ側の `TMPDIR` は使わない)。`/dev/input`、`/dev/snd`、`/dev/shm`、`/run/pulse` も空の tmpfs にし、`PULSE_SERVER` を消し、SDL には繋がった gamepad も hidraw も使わせないので、機械の入力と音の device は開かず (ゲームの音は null の device に行く)、機械の共有 memory にも書かない。tcs の .NET の LTTng の tracer も切る。始める前に、呼んだ側から受け継いだ file descriptor (0 から 2 のほかは 255 も含めて全部) を閉じるので、それを通って外に出ることもない。そのため checkout は `/tmp` の下に置けず、xdotool の script は始める前に run の `xdg/` に写してから読む。namespace が終われば、中で起きたものは何が fork したものでも kernel が全部止めるので、script がどう終わっても (signal が続けて来ても、SIGKILL でも) 中の process は残らず、`/tmp/.X11-unix` にも file を残さない。ただし xdotool の `exec` の行は、機械全体の socket (system bus、docker、`/run` のほかの socket、`$HOME` の下の socket) には届くので、そこに頼んで起こしたものは run の後も残る。止める signal を受けると、すぐ止めて 128 + signal の番号で終わる。

人が見たいときは `--headless` を外して自分で `lub` を起動すればよいが、それは確かめる手順ではない。

## Evidence

証拠は `$R/proof/` に残り、片付けても消えない。

- `<script>.transcript`: 起動の command 行、送った命令 (`>`)、受けた行 (`<`、ゲームのログと error の event を含む)、shell (`$`) とその終了コード (`=`)、lub の終了コード。
- `<script>.stderr`: lub のログ (どの backend と device で描いたか、build の出力)。
- 撮った PNG。

証拠にするときは次を守る。

- 利用者の道を通す。入力は `key`、`text`、`mouse`、`pad` の命令か OS の入力で入れ、ゲームの値を直接書き換えない。`inspect` は結果を読むだけに使う。
- 操作の前と後を両方撮るか読む。終わりの画面 1 枚だけでは足りない。
- 画面に出ないもの (保存したファイル、reload の結果) は、`$` の行か `inspect` で別に確かめる。
- 確かめられなかった道は、確かめた別の道で代えずに、試した命令と足りなかった前提を書いて報告する。

## Cleanup

```sh
$S/scripts/cleanup.sh $R
```

ゲームの複製 (`.lub/` を含む) と `xdg/` (ゲームの `save/` を含む) を消し、`proof/` を残して中身を出す。
lub と Xvfb は、それを起こした `drive.py` と `os-input.sh` が終わらせる。ほかのものは止めない。名前で process を止めない。
残りうるのは 3 つだけで、lub、tcs、Xvfb はどれでも残らず、run の外に file も書かない (lider だけは、lider 自身の変換の出力を checkout の `lider/src/.lub/` に置く。git には無視される。features/lider.md)。`drive.py` が SIGKILL (または上に無い signal) で止められたときに動いていた `$` の行が起こしたもの、`$` の行がほかの daemon に渡したもの (`systemd-run --user`、`at`、docker)、`os-input.sh` の xdotool の `exec` の行が機械全体の daemon (system bus、docker) に渡したものである。この 3 つとは別に、lub が crash したときは、OS の設定 (`/proc/sys/kernel/core_pattern`) しだいで core が run の外 (`systemd-coredump` なら `coredumpctl list lub` で見える) に残る。crash の証拠なので消さない。残ったものは、自分が起こしたもの (cwd がその run の中) の pid だけを止める。ゲームのコードが固まった lub は SIGTERM では終わらない (SDL が quit の event にするが、固まった loop は読まない) ので、`kill -9` にする。

## Helpers

どれも repo の root から `$S/scripts/<name>` で呼ぶ。

| script | すること |
| --- | --- |
| `new-run.sh <name> [<game dir>]` | run の directory を `.verify/` の下に作り、path を出す |
| `doctor.sh [<backend>]` | 動かせる状態かを読むだけで確かめる |
| `drive.py <run> <script> [options] [-- <lub args>]` | `--control` で命令の列を流し、記録を `proof/` に書く |
| `log-events.sh <run> [<file>]` | ゲームの複製に、受けた入力 event を全部書いて Escape で終わる `OnEvent` を足す |
| `os-input.sh <run> <xdotool script> [<backend>]` | Xvfb の窓で lub を動かし、xdotool で本物の X の入力を送る (Linux)。ゲームの build を `OS_INPUT_READY_TIMEOUT` 秒 (既定 300) 待つ。script の 1 行 (`sleep` も) は `OS_INPUT_STEP_TIMEOUT` 秒 (既定 60) までで、過ぎれば exit 1。期限はどちらも整数の秒。xdotool の行は空白で区切るだけで、引用符や glob は解かない。空の行と `#` で始まる行は飛ばす。script の後もゲームが終わらなければ止めて exit 1 |
| `cleanup.sh <run>` | 証拠のほかを消す |

`features/*.cmds` と `features/*.xdo` は、features の各 file が使う命令の列。
