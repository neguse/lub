# hot reload

`lub <Entry>.csproj` は source を見張り、保存すると、動いているゲームにその場で当てる。field の値は残り、次の frame から新しいコードで動く。C# に間違いがあれば、古いコードのまま動き続ける。

## Sub-features

- `reload-applied`: 直した source が次の frame から動き、field の値は残る。
- `reload-build-failed`: 通らない source を保存すると error を返し、古いコードのまま。
- `reload-restarted`: 値を引き継ぎようのない変更 (もうある object の class に `required` の field を足すなど) は、`Init` からやり直す。

## How to get to it (user POV)

- `lub Game.csproj` で動かしたまま、editor で `Game.cs` を直して保存する。
- lider で直して保存する (features/lider.md)。

## Driving it with drive.py

Preconditions:

- `doctor.sh` が ok で、SKILL.md の Launch の変数を決めてある。
- `cp -r templates/game $R/game && rm -rf $R/game/bin $R/game/obj`。source を書き換えるので、複製を動かす。

- **直す前.** `cd $R/game && $S/scripts/drive.py $S/features/hot-reload.cmds $R -- $LUB Game.csproj --virtual > $R/transcript.txt 2> $R/stderr.txt`。`$R/reload-before.png` の背景は濃い紺 (左上の画素が `(13, 13, 38)`)。
- **直して当てる.** `$ sed` の行で背景色を赤にし、毎 frame `time=` を書く行を足す。`{"cmd":"wait","for":"reload"}` の答えが `"reload":"applied"` で、`frame` は進まない。
- **新しいコードで動く.** 次の `run` 2 frame で `{"event":"log","frame":11,"text":"time=0.18333334"}` と frame 12 の行 (`time=0.2`) が出る。`time` は reload の前から続いている (値が残った)。`$R/reload-after.png` の左上の画素が `(255, 0, 0)`。
- **通らない source.** `this is not C#` を足して `wait reload` すると `"reload":"build_failed"` と、`errors` に `Game.cs(48,34): error: …`。次の `run` でも `time=` の行が出て、古いコードが動いている。
- **始めからやり直す変更.** class `Door` と、それを持つ field を足すと `applied`。その `Door` に `required` の field をもう 1 つ足すと `"reload":"restarted"` で、`$R/stderr.txt` に `Door.Height is new, and there is no initial value for it` と理由が出る。次の frame の `time` は `0.016666668` (始めから)。

## Gotchas

- `wait reload` は送った後に起きる変更も待つので、ファイルを直す `$` の行を `wait` の前に置く。直さずに送ると `timeout` まで待つ。
- `tcs c` で作ったゲームは reload しないので、`wait reload` は失敗する。
- `restarted` の答えの前に、古いコードの最後の frame (`App.Quitting()` が true) が 1 回動く。その frame が書いた行は `wait` の答えより前に出て、`frame` も 1 進む。
