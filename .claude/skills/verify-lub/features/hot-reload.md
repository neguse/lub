# ホットリロード

`lub Game.csproj` で動いているゲームの .cs を保存すると、ゲームを止めずに次のフレームから新しいコードが動き、変数の値はそのまま残る。
変換できない保存では前のコードが動き続け、差分では移せない変更 (static の初期化子を消すなど) では VM を作り直して OnInit から始める。

## Sub-features

- `reload-live`: 保存した変更が動いているゲームに出て、ログに `lub: reloaded` が出る。
- `reload-state`: 反映のあとも static の値 (立方体の位置、死んだかどうか) が残る。
- `reload-error`: 変換エラーのある保存では、ログに `tcs vm: <path>(<line>,<col>): error ...` と `lub: reload failed: the build has errors, the running code is unchanged` が出て、前のコードが動き続ける。
- `reload-recover`: エラーを直して保存すると、また `lub: reloaded` が出る。
- `reload-restart`: 差分で移せない保存では、ログに `lub: reload needs a restart:` と理由が出て、`lub: restarted` のあと OnInit から動く。
- `reload-first-error`: 起動の時点で変換エラーがあると、窓を出さずにエラーの行を出して待ち、直して保存すると窓が出て動き出す。

## How to get to it (user POV)

- project のディレクトリで `lub Game.csproj` を動かしたまま、エディタで .cs を保存する。
- repo の root で `lub <sample>` を動かしたまま、samples/<sample>/ の .cs を保存する。
- lider の中での保存は [lider](./lider.md)。

## Driving it with lubctl

Preconditions:

- `P=$($L $S new)` の直後で、`$S/project/Game.cs` は templates/game と同じ。

- 起動: `$L $S start $P`。2 秒待って (立方体が落ちて死ぬ) `$L $S shot before`。背景は濃い紺、立方体は左下。
- 反映: 背景色を赤にして保存する。`sed -i 's/0.05f, 0.05f, 0.15f, 1.0f/0.6f, 0.1f, 0.1f, 1.0f/' $S/project/Game.cs` と `$L $S note 'ClearColor を赤に'`。`$L $S wait 'lub: reloaded' 1` のあと `sleep 0.5` を置いて `$L $S shot after-reload` で、背景が赤く、立方体は before と同じ左下にいる (死んだ状態が残っている)。ログに `lub: restarted` は無い。
- 変換エラー: `sed -i 's/score = score + 1;/score = score + oops;/' $S/project/Game.cs` と `$L $S note 'oops で変換エラー'`。`$L $S wait 'lub: reload failed' 1` の出力の前のログに `error CS0103: The name 'oops' does not exist in the current context`。`$L $S shot during-error` で、赤い背景のまま動いている。
- 直す: `sed -i 's/score = score + oops;/score = score + 1;/' $S/project/Game.cs` と `$L $S note 'oops を戻す'`。`$L $S wait 'lub: reloaded' 2` が 2 行を出す。
- 作り直し: `sed -i 's/    static float t = 0;/    static float t;/' $S/project/Game.cs` と `$L $S note 't の初期化子を消す'`。`$L $S wait 'lub: restarted' 1` の前のログに `lub: reload needs a restart:` と `static initializer removed: Game.t`。すぐ `$L $S shot after-restart` で、立方体が中央の高さに戻っている (OnInit からやり直した)。
- 終わり: `$L $S stop` が `exit 0`。`$L $S cleanup` のあと `$S/evidence/project.diff` に最後の差分 (背景色と t の初期化子) がある。
- 起動の時点のエラー (別のセッション `S2=$(mktemp -d)` で): `P2=$($L $S2 new)`、`sed -i 's/score = score + 1;/score = score + oops;/' $S2/project/Game.cs` のあと `$L $S2 start $P2` が `error CS0103` の行と `the first build has errors, and lub waits for a fix to be saved` を出して exit 1。直して保存 (`sed -i 's/score = score + oops;/score = score + 1;/' $S2/project/Game.cs`) すると `$L $S2 wait '^backend selected: '` が戻り、`$L $S2 shot fixed` にゲームが出る。`$L $S2 stop` が `exit 0`。

## Gotchas

- `lub: reloaded` はログに出た時点では、新しい code で描いた frame がまだ窓に出ていないことがある。`wait` の直後に `shot` すると古い画面が写る (2 回に 1 回、背景が紺のまま写った)。reload の後の `shot` の前には `sleep 0.5` を置き、写った画面がログと合っているかを見てから証拠にする。

- `wait` の count はログの始めからの数。2 回目の反映は `wait 'lub: reloaded' 2`。
- 次の保存は、前の保存の結果の行を `wait` で見てからにする。結果の行と保存の組が分からなくなる。
- 作り直しの直後の絵は 1 秒ほどしか続かない (立方体がまた落ちる)。`wait` のすぐあとに `shot` する。
- `lub Game.tcsb` (bytecode を直接) で起動したときは .cs を見張らない。保存での反映は `.csproj` で起動したときだけ。
