# OS の入力 (窓あり)

利用者のキーボードとマウスは、OS (Linux では X server) から SDL を通ってゲームの `Input` に届く。`--control` の入力はこの道を通らないので、ここだけは窓を出し、本物の X の入力を送って確かめる。

## Sub-features

- `os-key`: key の down と up が、key の位置 (`Key`) と、打つ文字 (`Typed`) を持って届く。
- `os-shift`: Shift を押したまま打つと大文字の code point になる。
- `os-mouse`: button の down / up が位置を持って届く。
- `os-wheel`: wheel の上下が `Delta.Y` の `1` と `-1` で届く。
- `os-capture`: `Input.CaptureMouse(true)` で隠したカーソルは、窓の幅より遠くまで mouse を動かしても、解除すると隠した所に出る。`Input.MousePos()` と button の位置も、隠した所のまま変わらない。
- `os-quit`: ゲームが `App.Quit` を呼ぶと窓が閉じ、終了コード 0。

## How to get to it (user POV)

- `lub Game.csproj` で出た窓に、キーボードとマウスで入力する。

## Driving it with os-input.sh

Preconditions:

- Linux で、`Xvfb`、`xdotool`、ImageMagick の `import` がある。
- `doctor.sh` が ok で、SKILL.md の Launch の変数を決めてある。
- 動かすのは `features/input-echo` (受けた event を、mouse の移動のほかは 1 行ずつ書き、C でカーソルを隠すか出すかし、Escape で終わるゲーム)。

- **送る.** `cd $S/features/input-echo && $S/scripts/os-input.sh $R $S/features/os-input.xdo $LUB Game.csproj --backend sdlgpu:lavapipe`。自分用の Xvfb を起こし、窓ありの lub の窓を画面の左上に置いて、`a`、`shift+b`、space、(100, 50) での左と右の click、wheel の上と下を送る。次に C で隠し、右へ 3000 動かして左を click し、C で出し、カーソルの位置を聞いてから、Escape を送る。
- **key.** `$R/os-input.stdout` に `KeyDownEvent { Key = A, Mods = 0, Typed = 97, Plain = 97 }` と同じ `KeyUpEvent`、`KeyDownEvent { Key = B, Mods = 1, Typed = 66, Plain = 98 }` (Shift を押した `b` は `B`)、`KeyDownEvent { Key = Space, … Typed = 32 … }`。
- **mouse.** `MouseDownEvent { Button = Left, Position = Vec2 { X = 100, Y = 50 } }` と `MouseUpEvent`、`Button = Right` も同じ。wheel は `MouseWheelEvent { Delta = Vec2 { X = 0, Y = 1 } }` と `Y = -1`。
- **capture.** `MouseCaptured True, MousePos 100,50`、`MouseDownEvent { Button = Left, Position = Vec2 { X = 100, Y = 50 } }` と `MouseUpEvent`、`MouseCaptured False, MousePos 100,50`。`os-input.sh` の標準出力に `getmouselocation` の答え `x:100 y:50 …`。
- **終わる.** 最後に `KeyDownEvent { Key = Escape, … }` が来る (lub が終わる前に離した `KeyUpEvent` が続くこともある)。`os-input.sh` は lub の終了コード 0 で終わる。`$R/os-input.png` は Escape の前の画面。

## Gotchas

- Linux の X11 だけ。Wayland、macOS、Windows の OS の入力はこの手順では確かめていない。
- `--virtual`、`--headless`、`--control` は OS の入力を読まないので付けない。セーブは、`os-input.sh` が `--state-dir` で一時 directory に向け、終わると消す。
- 窓、音、bus が機械の desktop に行かないように、`os-input.sh` は SDL を X11 だけにし (`SDL_VIDEO_DRIVER=x11`)、Wayland の socket を探す `XDG_RUNTIME_DIR` を空の directory にし、音を dummy にし、bus の address を繋がらない先にする。Xvfb は `-displayfd` で空いた display 番号を自分で選ぶので、同時に動かしてもぶつからない。
- `os-input.sh` は、ゲームが始まると出る行 (`backend selected: …`) を待ってから送る。C# に間違いがあると lub は直るのを待ち続けるので、60 秒で exit 1 にする。
- template のゲームは入力を受けてもログを書かないので、証拠が残らない。`features/input-echo` を使う。
- Escape で終わらないゲームは、`os-input.sh` が最後に自分の起こした lub を止め (`lub still running after the script`)、exit 1 になる。
