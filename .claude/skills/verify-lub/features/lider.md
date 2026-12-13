# lider

lider は lub のゲームを動かしたまま、そのコードを書き換えて調べるエディタ。
ゲームを開くと最初はゲームの絵だけが出て、F1 でコードの窓に移り、コードを打ち替えて保存すると、動いているゲームに反映される。

## Sub-features

- `lider-open`: ゲームを開くと、ゲームが変換されて (`lider: build saved module (revision 1)`) ゲームの絵だけが出る。
- `lider-code`: F1 で Game と Inspector の窓が並び、Ctrl+P で file を探して開ける。
- `lider-edit`: Ctrl+F で探して打ち替え、Ctrl+S で保存すると、file が書き換わり (`lider: build saved batch (revision 2)`)、ゲームの絵に反映される。ゲームの状態は残る。
- `lider-close`: 窓を閉じると exit 0 で終わる。

## How to get to it (user POV)

- release の kit で `../lub/bin/lider Game.csproj`。checkout では `lider/build/player/lider_player` に lider の bytecode (`Lider.tcsb`) を渡し、`LIDER_GAME` で開くゲームを渡す (`lubctl lider` がこれをする)。
- ブラウザの lub.neguse.net (lider の web 版) は lubctl では動かさない (`tests/lub-test --label web-site`)。

## Driving it with lubctl

Preconditions:

- `lider/build/player/lider_player` があり、`$L $S doctor` が lider_player を stale と言わない。
- `P=$($L $S new)` の直後。

- 開く: `$L $S lider $P` が `ready: ...` を出す。`$L $S shot lider-start` に、窓いっぱいのゲームの絵だけ。
- コードの窓: `$L $S key F1` のあと、`$L $S key ctrl+p`、`$L $S type 'Game.cs'`、`$L $S key Return`。`$L $S shot lider-open` に、左にゲーム、右上に `Game.cs` のタブ、右下に `Inspector`。
- 打ち替えて保存: `$L $S key ctrl+f`、`$L $S type '0.05f, 0.05f, 0.15f'`、`$L $S key Return Escape` で 134 行目の背景色の後ろに cursor が来る。`$L $S key BackSpace BackSpace BackSpace BackSpace BackSpace`、`$L $S type '0.90f'`、`$L $S key ctrl+s`。`$L $S wait '^lider: build .* batch ' 1` のあと `$L $S shot lider-saved` で、ゲームの背景が青く、立方体は前と同じ左下。`grep -n ClearColor $S/project/Game.cs` が `0.05f, 0.05f, 0.90f, 1.0f`。
- 閉じる: `$L $S stop` が `exit 0`。

## Gotchas

- 起動したときの focus はゲームにある。キーをコードに送るには先に F1 を押す。
- 検索のあと Escape で検索の欄が閉じ、cursor は一致したところの後ろに残る。選択は残らないので、消すのは BackSpace で。
- ログの ALSA と jack のエラーのあとの `audio: device OK (Null, 48000 Hz)` は、lubctl が音を塞いだ結果で、失敗ではない。
- `config: size 1280x720 applies after restarting lub` は毎回出る。
- `lubctl lider` は毎回 lider/src から `Lider.tcsb` を作り直す (`lider/scripts/build-module.sh`) ので、lider の C# の変更は次の `lider` で効く。lider/native と lub の C の変更は `lider/scripts/build-player.sh` で player を作り直してから。
- lider/README.md の `lider_player lider/src/Lider.csproj` は lider/src/.lub/ に書くので、セッションの間で共有される。lubctl はセッションの中に書く。
