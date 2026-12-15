# lider で編集する

lider は lub で動くエディタで、隣でゲームを動かしながら、その source を開き、打ち、保存する。保存すると、隣のゲームに hot reload が当たる。lider の player (`lider/build/player/lider_player`) も lub と同じ `--control` を持つ。

## Sub-features

- `open`: Ctrl+P でファイル名を打ち、Enter で開く。
- `type`: 開いたファイルに打った文字が入る。
- `save`: Ctrl+S でディスクに書く。

## How to get to it (user POV)

- `lider/scripts/build-player.sh` で build した `lider_player` を、`LIDER_GAME` に編集するゲームの `.csproj` を渡して起動する。
- Web の site の lider (features には無い。page から命令を送る口が無い)。

## Driving it with drive.py

Preconditions:

- `doctor.sh` が ok で、`lider/build/player/lider_player` がある (無ければ `lider/scripts/build-player.sh`。かな漢字変換の jamo を build するので Rust の `cargo` が要る)。
- `R=$(.claude/skills/verify-lub/scripts/new-run.sh lider lider/samples/flappy)`。編集するのは run の複製で、repo の sample は書き換えない。

```sh
REPO=$PWD
.claude/skills/verify-lub/scripts/drive.py $R .claude/skills/verify-lub/features/lider.cmds \
  --lub $REPO/lider/build/player/lider_player --entry $REPO/lider/src/Lider.csproj \
  --env LIDER_GAME=$R/game/Flappy.csproj --env LIDER_HOME=$REPO/lider --env LIDER_ACTIVE=1 \
  --env LIDER_JAMO_USER=$R/xdg/jamo-user.dat --env LIDER_KEYS=$R/xdg/lider-keys.txt --env LIDER_JAMO_DICT= -- --fixed-dt 0.02
```

- **起動.** 最初の `run` 30 frame が答えれば lider が動いている。`proof/lider-start.png` にエディタと隣のゲーム。
- **開く.** Ctrl+P、`text` の `Bird.cs\n`、5 frame の後の `inspect` `Lider.shownFocus.Content.Tabs` が、`type` が `LiderCore.Document` の子を 1 つ返す。`proof/lider-opened.png` に Bird.cs。
- **打って保存.** `text` の `// typed\n` と Ctrl+S の後、`$ head -2 Bird.cs` の 1 行目が `// typed`。`proof/lider-saved.png`。

## Gotchas

- `lider_player` は lub を static に link している。lub を直したら `lider/scripts/build-player.sh` で作り直す (`doctor.sh` が古いと `warn` を出す)。古い player は今の lub のオプション (`--backend` など) を知らず、`lub: unknown argument` で終わる。
- lider 自身の変換の出力 (`lider/src/.lub/`) は repo の中にあり、同時に動かす run が共有する。2 つの lider を同時に初めて起動しない。
- Ctrl と key は、両方を押してから `run` 1 frame、離してから `run` を送る (`.cmds` と `tests/lub-test` の `control.lider` の順)。ほかの順はこの手順では確かめていない。
- `LIDER_JAMO_DICT=` (空) は指定が無いのと同じで、`lider/data/mozc.dict` (`lider/scripts/build-dict.sh data` で作ったときだけある) を読む。無ければ辞書なしで動く。打つのは ASCII だけにする。
- `LIDER_KEYS` と `LIDER_JAMO_USER` を run の中にするので、利用者の key の割り当て (`~/.config/lider/keys.txt`) と学習の data を読まず、`keys:set` でも書かない。外すと、利用者が Ctrl+P や Ctrl+S を変えていれば `.cmds` が通らない。
