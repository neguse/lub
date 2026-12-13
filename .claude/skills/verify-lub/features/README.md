# lub の確認の地図

lub の利用者が触る機能と、その確かめ方の正本。
手順は全部 lubctl ([../SKILL.md](../SKILL.md)) で行う。

## 前提

- checkout の root で `L="$(git rev-parse --show-toplevel)/.claude/skills/verify-lub/lubctl"`、`S` はこの確認だけのセッション (`S=$(mktemp -d)`)。
- `$L $S doctor` が FAIL を出さない。
- `P=$($L $S new)` で作った templates/game のコピーを使う。samples、tests、templates のファイルは書き換えない。
- 利用者が自分で起動したアプリは操作しない。

## 動かし方の決まり

- 各手順は、断りが無ければ `new` した直後の project から始める。
- 保存はファイルの書き換え (`sed -i`、Edit tool) で行い、`$L $S note` で何を変えたかを残す。
- ログ行で分かることは `$L $S wait` で待ち、固定の sleep にしない。
- 終わりは `$L $S stop` で終了コードを取り、`$L $S cleanup` する。失敗した試行のあとも cleanup する。

## 証拠と報告

- 操作と、その結果の窓 (`shot`) とログ行を組で残す。
- 終了コードを `stop` か `run` の `exit <code>` で残す。
- ファイルを書く機能は、書かれたファイルも見る。
- 入口に届かなかったら、試した command と足りなかった前提を書く。別の入口で確かめたことを、その入口の確認として報告しない。

## 機能のファイルの形

H1 の題と、利用者から見た振る舞いの 1 段落のあと、次の 4 つの H2 をこの順に置く。

1. `Sub-features`: 短い ID と 1 行の説明。
2. `How to get to it (user POV)`: 利用者の入口を全部。
3. `Driving it with lubctl`: `Preconditions:` で始め、操作、command、見える結果を組にした箇条書き。
4. `Gotchas`: 確認を無駄にしたり無効にしたりする罠。

実装の説明は書かない。書くのは利用者の道筋、command、要る状態、見える結果。

## 機能

- [ゲームを動かす](./run-game.md): project と sample の起動、キーとクリック、窓を閉じる、決まったフレームの capture。
- [ホットリロード](./hot-reload.md): 動かしたまま保存して反映、状態の保持、変換エラー、作り直し。
- [検査](./check.md): `lub check` で窓を出さずに検査する。
- [書き出し](./export.md): `lub export` で配布の snapshot を書き、それを動かす。
- [lider](./lider.md): lider でゲームを開き、コードを打ち替えて保存する。
