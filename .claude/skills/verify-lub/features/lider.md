# lider で編集する

lider は lub に入ったエディタで、`lub edit` で動く。隣でゲームを動かしながら、その source を開き、打ち、保存する。保存すると、隣のゲームに hot reload が当たる。`lub edit` も lub と同じ `--control` を持つ。

## Sub-features

- `open`: Ctrl+P でファイル名を打ち、Enter で開く。
- `type`: 開いたファイルに打った文字が入る。
- `save`: Ctrl+S でディスクに書く。
- `reload`: 保存したファイルを lider が変換し、動いているゲームに当てる。

## How to get to it (user POV)

- `lub edit <Game>.csproj`。ゲームの `.csproj` はどこにあってもよく、lub を起動した directory から引く。`--` より後ろは lider の引数 (`lider/src/Core/Options.cs`)。
- Web の site の lider (features には無い。page から命令を送る口が無い)。

## Driving it with drive.py

Preconditions:

- `doctor.sh` が ok (lider は lub に入っているので、lub の build だけでよい)。
- SKILL.md の Launch の変数を決めてある。
- `cp -r lider/samples/flappy $R/game`。lider が書き換えるので、複製を開かせる。

```sh
cd $R
$S/scripts/drive.py $S/features/lider.cmds $R -- \
  $LUB edit game/Flappy.csproj --virtual -- --active > $R/transcript.txt 2> $R/stderr.txt
```

ゲームの外の directory から起動する。lider はゲームの directory を `work/` と見る (`lider/README.md`)。`--active` は、起動したときからコードの窓を出す。

- **起動.** 最初の `run` 30 frame が答えれば lider が動いている。`$R/lider-start.png` にエディタと隣のゲーム。
- **開く.** Ctrl+P、`text` の `Bird.cs\n`、5 frame の後の `inspect` `Lider.shownFocus.Content.Tabs` が、`type` が `LiderCore.Document` の子を 1 つ返す。`$R/lider-opened.png` に Bird.cs。
- **打って保存.** `text` の `// typed\n` と Ctrl+S の後、`$ head -2 game/Bird.cs` の 1 行目が `// typed`。`$R/lider-saved.png`。
- **reload.** Ctrl+S の frame に lider が変換の結果をログに書き (`lider: build saved batch`)、30 frame の後の `inspect` `Lider` の `Reloads` が 1 になる (ゲームに差分が当たった)。

## Gotchas

- lider を直しているときは、`--virtual` の後ろに `--mount lider=$REPO/lider/src` を足す。lub は disk の lider を変換し、lider の C# の保存で lider に hot reload する。変換の出力は `lider/src/.lub/` に置く (git には無視される)。2 つの lider を同時に初めて起動しない。
- Ctrl と key は、両方を押してから `run` 1 frame、離してから `run` を送る (`.cmds` と `tests/lub-test` の `control.lider` の順)。ほかの順はこの手順では確かめていない。
- かな漢字変換の辞書は `lider/data/mozc.dict` (`lider/scripts/build-dict.sh data` で作ったときだけある)。無ければ漢字に変換しない。打つのは ASCII だけにする。
- `--virtual` は lider の `liderdata/` (key の割り当てと学習の data) を run の state directory に置くので、利用者の key の割り当てを読まず、`keys:set` でも書かない。外すと、利用者が Ctrl+P や Ctrl+S を変えていれば `.cmds` が通らない。
