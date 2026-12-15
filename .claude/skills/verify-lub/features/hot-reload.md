# hot reload

`lub <Entry>.csproj` は source を見張り、保存すると変換し直して、動いているゲームにその場で当てる。static field の値は残り、次の frame から新しいコードで動く。変換が error なら、古いコードのまま動き続ける。

## Sub-features

- `reload-applied`: 直した source が次の frame から動き、static field の値は残る。
- `reload-build-failed`: 通らない source を保存すると error を返し、古いコードのまま。
- `reload-restarted`: その場で当てられない変更 (型を消すなど) は `OnInit` から作り直す (`.cmds` には無い)。

## How to get to it (user POV)

- `lub Game.csproj` で動かしたまま、editor で `Game.cs` を直して保存する。
- lider で直して保存する (features/lider.md)。

## Driving it with drive.py

Preconditions:

- `doctor.sh` が ok で、SKILL.md の Launch の変数を決めてある。
- `cp -r templates/game $R/game && rm -rf $R/game/bin $R/game/obj`。source を書き換えるので、複製を動かす。

- **直す前.** `cd $R/game && $S/scripts/drive.py $S/features/hot-reload.cmds $R -- $LUB Game.csproj --virtual > $R/transcript.txt 2> $R/stderr.txt`。`$R/reload-before.png` の背景は濃い紺 (左上の画素が `(13, 13, 38)`)。
- **直して当てる.** `$ sed` の行で背景色を赤にし、毎 frame `t=` を書く行を足す。`{"cmd":"wait","for":"reload"}` の答えが `"reload":"applied"` で、`frame` は進まない。
- **新しいコードで動く.** 次の `run` 2 frame で `{"event":"log","frame":11,"text":"t=0.18333334"}` と frame 12 の行 (`t=0.2`) が出る。`t` は reload の前から続いている (値が残った)。`$R/reload-after.png` の左上の画素が `(255, 0, 0)`。
- **通らない source.** `this is not C#` を足して `wait reload` すると `"reload":"build_failed"` と、`errors` に `error CS1003` と行番号。次の `run` でも `t=` の行が出て、古いコードが動いている。

## Gotchas

- `wait reload` は送った後に起きる変更も待つので、ファイルを直す `$` の行を `wait` の前に置く。直さずに送ると `timeout` まで待つ。
- 中身が同じ保存 (`touch` だけ) でも `applied` を返す。変わったことの証拠は、画像か新しいコードの出力で取る。
- `wait reload` は tcs C の実行ファイルでは失敗する (reload しない)。確かめるのは tcs VM の player (`lub`) だけ。
- `OnReload` を持つゲームは、その出力と error が `wait` の答えより前に event として出る。
