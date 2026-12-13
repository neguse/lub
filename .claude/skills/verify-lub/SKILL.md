---
name: verify-lub
description: lub のゲームを利用者と同じ操作で動かし、挙動を証拠付きで確かめる。player (`lub Game.csproj`) と lider を自前の X server (Xvfb) の窓で起動し、キー・クリック・.cs の保存 (ホットリロード)・窓を閉じる操作をして、窓の画像・ログ・終了コードを残す。liblub、player、cs-lib、tcs、lider を変えたあとに実際のアプリで動くことを示すとき、「動かして確かめて」と言われたときに使う。Linux で、画面が無くても動く。
---

# verify-lub

lub を利用者と同じ道筋で動かし、変更が実アプリで効いていることを証拠付きで示す手順。
操作は全部、このファイルの隣の `lubctl` で行う。

## 何を動かすか

主な面は `lub` CLI の player で、ゲームの project を `lub Game.csproj` で動かし、保存でホットリロードする道筋。
`docs/manual/01-getting-started.md` で利用者が最初にするのがこれで、lider、Web、外部の CMake も同じ player の library (`lub_vm_player`) の上で動くため、ここで確かめたことが他の面の土台になる。
`lub check`、`lub export`、lider の手順も features/ にある。

次は lubctl では動かさない。

- ブラウザの page (lub.neguse.net の lider、player.html、`lub export web` の index.html): `tests/lub-test` の `--label web`、`web-site`、`web-export` (web/README.md)。
- .NET モード (`dotnet run`) と tcs C モード: `tests/lub-test` のそれぞれの label。
- macOS、Windows、iOS、Android、XR。

## 準備

lubctl は checkout の build を使う。
初めてのときと、C、tcs、lider の native を変えたあとに作り直す。

```sh
git submodule update --init      # submodule の無い checkout (git worktree など) だけ
scripts/build-release.sh         # lub (build-release-linux/lub)
scripts/build-tcs-dotnet.sh      # tcs (build-tcs/tcs.dll)。player はこれで Game.csproj を変換する
lider/scripts/build-player.sh    # lider の手順だけが使う (要 cargo)
```

道具は Xvfb、xdotool、ImageMagick の `import`、python3、Mesa lavapipe、dotnet。
別の build ディレクトリは `LUB_BUILD`、別の tcs は `LUB_TCS` で渡す。

## Launch

1 回の確認を 1 つのセッション (ディレクトリ) にまとめる。
lubctl の最初の引数はいつもセッション。

```sh
S=$(mktemp -d)
L="$(git rev-parse --show-toplevel)/.claude/skills/verify-lub/lubctl"
$L $S doctor
P=$($L $S new)        # templates/game を $S/project にコピーし、その Game.csproj の path を出す
$L $S start $P        # 窓で起動し、描き始めるまで待つ
```

`start` は `ready: window <id> on :<n>, log <path>` を出して戻る。
ready は、窓が見えていて、ログに `backend selected:` がある (最初の変換が済み、graphics backend の準備ができた) こと。
最初の変換にエラーがあると、lub は窓を出さずに直した保存を待つので、`start` はエラーの行を出して exit 1 で戻る (アプリは動いたまま)。
`start` の残りの引数は `lub` の引数そのままで、`start 09_breakout` は samples/09_breakout を動かし、`--fixed-dt` なども渡せる。
lub は .csproj のあるディレクトリで起動する (ゲームは data/ をそこから読む)。sample の名前なら repo の root で起動する。
1 つのセッションで同時に動くアプリは 1 つで、`$L $S stop` で終わらせる。

セッションごとに Xvfb が立ち (display の番号は Xvfb が空きから選ぶ)、描画は Mesa lavapipe、音は出る先の無い null backend になる。
そのため利用者のデスクトップ、GPU、スピーカーには何も出ず、セッションを並べて動かせる。
lubctl が触るのは、そのセッションで起動したプロセスと display だけ。利用者が自分で起動した lub や lider は操作しない。
動かしている間は、同じ checkout の build を作り直さない。

## Doctor

```sh
$L $S doctor
```

読むだけで何も変えない。`FAIL` が 1 つでもあれば exit 1。
build が古いか (binary より新しい source があるか)、道具があるか、セッションの X server、アプリ、窓、ログの末尾を表示する。
最初に 1 回、何かおかしいと思ったらまずこれを見る。stale と出たら、その行の command で作り直す。

## Drive

| command | すること |
| --- | --- |
| `key <keysym>...` | 窓に focus してキーを押す。名前は xdotool のもの (`space`、`ctrl+s`、`F1`、`Return`、`BackSpace`) |
| `type <text>` | 文字を打つ |
| `click <x> <y> [button]` | 窓の中の点をクリックする (窓の左上が 0,0) |
| `shot <name>` | 窓を `$S/evidence/<name>.png` に保存し、その path を出す |
| `wait <regex> [count] [secs]` | アプリのログに一致する行が count 行になるまで待つ (既定 1 行、60 秒)。先にアプリが終われば失敗 |
| `note <text>` | `$S/evidence/commands.log` に 1 行書く |
| `run <lub args>` | lub を終わるまで動かし、出力と `exit <code>` を出す (`check`、`export`、`--capture`) |
| `start --exe <path>`、`run --exe <path>` | build の lub の代わりに、その実行ファイルを動かす (書き出した snapshot の player) |
| `lider <Game.csproj>` | lider でそのゲームを開き、ゲームの変換が済むまで待つ |
| `stop` | 窓を閉じ (close ボタンが送るのと同じ WM_DELETE_WINDOW)、`exit <code>` を出す |

.cs の保存は、利用者がエディタで保存するのと同じく、ファイルを書き換えて行う (`sed -i`、Edit tool)。
保存したら `note` で何を変えたかを残し、`wait` で結果のログ行を待ってから `shot` する。
ログ行で分かることを固定の sleep で待たない。

## Evidence

証拠は全部 `$S/evidence/` に入り、cleanup のあとも残る。

- `commands.log`: lubctl の操作と `note` を時刻付きで。
- `lub.log`、`lider.log` (2 回目からは `lub-2.log` のように番号付き): アプリの stdout と stderr。
- `<name>.png`: `shot` の窓。
- `run.log`: `run` の出力。
- `exit-code.txt`: `stop` で得た終了コード。
- `project.diff`: cleanup が書く、templates/game から project への最後の差分。

証明の基準:

- 利用者の道筋で動かす。ゲームに確認用のコードを足したり、内部の関数を直接呼んだりしない。
- 操作の前と後を両方残す (前の `shot`、操作、結果のログ行、後の `shot`)。
- 画面だけでなく、ログの行 (`lub: reloaded` など)、終了コード、書かれたファイルも合わせて示す。
- `shot` は動いているゲームの、その時刻の絵。ピクセルを比べるときは `run <csproj> --capture <png> --capture-frame N --fixed-dt S` を使う。lavapipe の上では同じ入力から同じバイト列になる。

## Cleanup

```sh
$L $S cleanup
```

そのセッションが起動したもの (アプリのプロセスグループと Xvfb) だけを止め、`$S/run/` と `$S/project/` を消し、`$S/evidence/` の一覧を出す。
evidence は消さない。残したい出力 (書き出した dir、capture) は `$S/evidence/` の下に書かせる。
失敗した試行のあとも毎回走らせる。
プロセスを名前で探して止めることはしない。
checkout の中にできる `samples/<name>/.lub/` と build のディレクトリは gitignore の生成物で、cleanup は触らない。

## Feature map

[features/README.md](features/README.md) に、確かめられる機能と、機能ごとの手順がある。
変更が触る機能の手順を、そこに書いてある入口の全部について行う。

## このハーネスで確かめられないこと

- 実 GPU と実デスクトップ (Wayland、window manager のある X) での表示。描画は lavapipe、窓は Xvfb。
- 窓の close ボタンそのもの。Xvfb には window manager が無いので、`stop` はボタンが送るのと同じ WM_DELETE_WINDOW を直接送る。
- 音が聞こえること。PulseAudio と ALSA を塞いで miniaudio の null backend にしているので、mixer は動くが音は出ない。
- ブラウザ、.NET モード、tcs C モード、macOS、Windows、モバイル、XR (「何を動かすか」に書いた行き先を使う)。
- release の kit から動かすこと (`scripts/package-release.sh`)。kit は `tests/lub-test --label kit --kit <archive>`。
