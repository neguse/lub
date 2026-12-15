# template のゲームを遊ぶ

ゲームの雛形 (`templates/game`、立方体の Flappy Bird) は、起動すると立方体が落ち、space か mouse の click で上に羽ばたき、柱の間を抜けると点が入る。利用者が最初に動かすゲームで、描画、入力、時計、frame の進み方がそろって動くことを見る入口。

## Sub-features

- `fall`: 何も押さないと `velocityY` が負で、立方体が下がる。
- `flap-key`: space を押した frame で `velocityY` が正になり、立方体が上がる。
- `flap-click`: mouse の左 button でも同じに羽ばたく。
- `draw`: 立方体と柱が画面に出る。

## How to get to it (user POV)

- repo で `lub templates/game/Game.csproj` を起動する (窓が出る)。
- `lub export` で書き出したものを起動する (features には無い)。

## Driving it with drive.py

Preconditions:

- `doctor.sh` が ok。
- `R=$(.claude/skills/verify-lub/scripts/new-run.sh template-game)`。

- **起動と落下.** `.claude/skills/verify-lub/scripts/drive.py $R .claude/skills/verify-lub/features/template-game.cmds -- --fixed-dt 0.02`。最初の `run` 10 frame の後の `inspect` で、`velocityY` が負 (`-1.6`)。`proof/template-before.png` に立方体と柱。
- **space で羽ばたく.** script の `key` space down の後の `run` 1 frame で、`inspect` の `velocityY` が正 (`2.84`) になる。
- **上がり続ける.** さらに 10 frame の後、`playerY` が羽ばたく前より大きい (`-0.176` から `0.27`)。`proof/template-after.png` で立方体が上にある。
- **終わる.** `quit` に `{"ok":true,...}`、transcript の最後が `# exit 0`。
- **click.** `.cmds` の `key` space の 2 行を `{"cmd":"mouse","button":1,"down":true}` と `false` に替えると、同じ値 (`velocityY` が `-1.6` から `2.84`) になる。

## Gotchas

- 羽ばたきは `Input.KeyPressed` / `Input.MousePressed` (押した瞬間) で読み、frame ごとに latch される。down と up を `run` を挟まずに送っても、次の frame で 1 回羽ばたく。押したままにしても 2 回目は羽ばたかないので、もう一度羽ばたかせるときは離してから押す。
- `--fixed-dt` を外すと、値も画像も run ごとに変わる。数値を比べるときは付ける。
- 長く動かすときは、`inspect` の `dead` も読む。`dead` の間の羽ばたきは、羽ばたきではなくやり直し (`playerY` と `velocityY` が 0 に戻る) になる。
