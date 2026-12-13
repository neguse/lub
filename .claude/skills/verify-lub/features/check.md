# 検査

`lub check Game.csproj` は窓も VM も作らずに project の .cs を tcs で検査し、結果を終了コードで返す。
エラーがあれば、場所とエラーの番号と説明を 1 行ずつ出す。

## Sub-features

- `check-ok`: 通る project では何も出さずに exit 0。
- `check-error`: エラーがあれば `<path>(<line>,<col>): error <code>: <message>` を出して exit 1。
- `check-usage`: .csproj でない path を渡すと `usage: lub check <entry>.csproj` を出して exit 1。

## How to get to it (user POV)

- project のディレクトリで `lub check Game.csproj` (release の kit なら `../lub/bin/lub check Game.csproj`)。

## Driving it with lubctl

Preconditions:

- `P=$($L $S new)` の直後。

- 通る: `$L $S run check $P` の出力は `exit 0` の行だけ。
- エラー: `sed -i 's/score = score + 1;/score = score + oops;/' $S/project/Game.cs` と `$L $S note 'oops で変換エラー'`。`$L $S run check $P` の出力に `Game.cs(107,33): error CS0103: The name 'oops' does not exist in the current context` と `exit 1`。
- 使い方の誤り: `$L $S run check $S/project/Game.cs` の出力に `usage: lub check <entry>.csproj` と `exit 1`。
- 窓を作らないこと: どの出力にも `backend selected:` が無い (graphics backend を立てていない)。

## Gotchas

- `run` はセッションの X server を立てるが、`check` は使わない。終わったら cleanup する。
- エラーの行と列は templates/game の今の内容に依る。行番号ではなく `error CS0103` と `oops` で確かめる。
