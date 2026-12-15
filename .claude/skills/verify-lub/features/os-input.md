# OS の入力 (窓あり)

利用者のキーボードとマウスは、OS (Linux では X server) から SDL を通ってゲームの `OnEvent` と `Input.*` に届く。`--control` の入力はこの道を通らないので、ここだけは窓を出し、本物の X の入力を送って確かめる。

## Sub-features

- `os-key`: key の down / up が、物理の位置 (scancode) と、打つ文字 (`Typed`) を持って届く。
- `os-shift`: Shift を押したまま打つと大文字の code point になる。
- `os-mouse`: button の down / up が位置を持って届く。
- `os-wheel`: wheel の上下が `Dy` の `+1` / `-1` で届く。
- `os-quit`: ゲームが `App.Quit` を呼ぶと窓が閉じ、終了コード 0。

## How to get to it (user POV)

- `lub Game.csproj` で出た窓に、キーボードとマウスで入力する。

## Driving it with os-input.sh

Preconditions:

- Linux で、`Xvfb`、`xdotool`、ImageMagick の `import`、util-linux の `setpriv` と `unshare` があり、特権の無い user namespace の中で mount できる (`unshare --map-root-user --mount true` が通る)。checkout が `/tmp` の下に無い。
- `doctor.sh` が ok。
- `R=$(.claude/skills/verify-lub/scripts/new-run.sh os-input)` と `.claude/skills/verify-lub/scripts/log-events.sh $R` (受けた event を全部 1 行ずつ書き、Escape で終わる `OnEvent` を足す)。

- **送る.** `.claude/skills/verify-lub/scripts/os-input.sh $R .claude/skills/verify-lub/features/os-input.xdo`。自分の namespace の中に Xvfb を起こし、窓ありの lub に `a`、`shift+b`、space、(100, 50) での左と右の click、wheel の上と下、Escape を送る。
- **key.** `proof/os-input.stdout` に `ev 2 key=4 typed=97` と `ev 3 key=4 typed=97` (`a` の down と up)、`ev 2 key=5 typed=66` (Shift を押した `b` は `B`)、`ev 2 key=44 typed=32` (space)。
- **mouse.** `ev 4 ... button=1 x=100 y=50` と `ev 5 ... button=1`、`button=3` も同じ。wheel は `ev 7 ... dy=1` と `dy=-1`。
- **終わる.** 最後に `ev 2 key=41` (Escape を押した) が来る (lub が終わる前に離した `ev 3 key=41` が続くこともある)。その後 `lub exit 0`、`os-input.sh` も exit 0。`proof/os-input.png` は Escape の前の画面。最初の `ev 9` (`Other`) は送った入力より前に来る event で、送った入力ではない。

## Gotchas

- Linux の X11 だけ。Wayland、macOS、Windows の OS の入力はこの手順では確かめていない。
- `--headless` と `--control` は OS の入力を読まないので付けない。`os-input.sh` は付けずに起動する。
- 窓は最初の build の前に出る。`os-input.sh` は stderr の `<path>.tcsb ready` を待ってから送る。build が error だと lub は直るのを待ち続けるので、`os-input.sh` は `OS_INPUT_READY_TIMEOUT` 秒で exit 1 にする。
- `os-input.stderr` の最初の `Error: socket path ".../xdg/wayland-0" plus null terminator exceeds 108 bytes` は、SDL が run の中の `XDG_RUNTIME_DIR` で Wayland を試して X11 に移ったときのもので、失敗ではない。
- template のゲームは入力を受けてもログを書かないので、`log-events.sh` を当てないと証拠が残らない。
- Escape で終わらないゲームは、`os-input.sh` が最後に自分の起こした lub を止め (`lub still running after the script`)、exit 1 になる。
