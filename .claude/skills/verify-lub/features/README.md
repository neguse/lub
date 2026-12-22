# lub の確かめる地図

lub を利用者がどう使うかと、それぞれを確かめる手順の正本。動かす前にこの index を読み、合う feature の file を手順として使う。

## 前提

- `doctor.sh` が `doctor: ok` を返している (SKILL.md の Doctor)。
- SKILL.md の Launch の変数 (`REPO`、`S`、`LUB`、`R`) を決めてある。
- repo の source を書き換える手順 (hot reload、lider) は、ゲームを `$R` に複製して動かす。ほかは repo の source をそのまま `--virtual` で動かす (何も書かない)。
- 人が起こした lub や lider は動かさない。動かすのは、その run の `drive.py` か `os-input.sh` が起こしたものだけ。

## 動かし方の決まり

- 入力は `--control` の `key` / `text` / `mouse` / `pad` か、OS の入力 (`os-input.sh`) で入れる。ゲームの値を書き換えて代えない。
- `--virtual` で動かす。dt は 1/60 に決まり、同じ命令の列が同じ値と同じ画像になる。
- key の名前は `"a"`、`"space"`、`"left"`、`"enter"` のように書き、修飾 key は `"left ctrl"`、`"left shift"`、`"left alt"`。
- 撮る path は名前だけ (`<name>.png`)。`drive.py` が `$R` の下に書く。

## 証拠と、確かめなかったことの報告

- 操作の前と後の画像か `inspect` の値を残す。終わりの画面だけでは足りない。
- 書き換わるもの (保存したファイル、reload の結果) は、画面とは別に読む。
- 証拠には feature の名前と、通した入口 (`--control` か OS の入力か) を添える。
- 通せなかった入口は、試した命令と足りなかった前提を書く。別の入口で確かめたことで代えない。

## feature の file の形

H1 の題と、利用者に見える動きを書く 1 段落の後に、次の 4 つの H2 をこの順に置く。

1. `Sub-features`: 短い ID と 1 行の説明。
2. `How to get to it (user POV)`: 利用者が入る道を全部。
3. `Driving it with drive.py` (か `os-input.sh`): `Preconditions:` で始め、利用者の操作と、それに当たる命令と、見える結果を組にする。
4. `Gotchas`: 確かめを無駄にするか、間違わせる罠。

## Features

- [template のゲームを遊ぶ](./template-game.md): 落ちる、space や click で羽ばたく、画面に出る。
- [hot reload](./hot-reload.md): 動いているゲームの source を直すと、止めずに次の frame から新しいコードになる。直した source に間違いがあれば、古いコードのまま動く。
- [lider で編集する](./lider.md): `lub edit` でファイルを開き、打ち、保存し、ゲームに当てる。
- [OS の入力 (窓あり)](./os-input.md): 本物のキーボードとマウスの入力が SDL を通ってゲームに届く。
- [Web の player](./web-player.md): browser の player page で同じ命令を `window.lubControl` から送る。
