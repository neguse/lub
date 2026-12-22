# ドキュメント方針

lub のドキュメントは全て「live doc」つまり履歴を含まず lub がどうあるべきかを示している状態を保つ。
一時的に doc と code のずれ(設計と実装のタイムラグ等)があることは許容するが、極力整合している状態を保つ。
ドキュメントは平易な語で書く。開発 jargon(spike 等)・圧縮英語・強調記法(bold)は使わない。
複数個所に同じ内容の記述が出現しないようにする。ただし粒度が違う場合(概要と詳細等)は許容する。
ドキュメントファイルには実装に直接紐づかない内容(哲学、手順、ベンチマーク結果等)を記述し、実装に紐づく内容はコードコメントとして記述する。
ドキュメント同士のリンクは入口からの案内に絞り、相互リンクを増やさない。

`docs/manual` の C# の例は、`tcs check` が受け入れるものだけを書き、`scripts/tcs-test.sh docs/manual` で確かめる。
ファイル 1 つなら `csharp`、クラスの中だけなら `csharp members`、`Frame` の中だけなら `csharp statements` と、囲みの 1 行目に書く。後ろの語はサイトにも GitHub にも出ない。
`: IGame` のクラスがあるファイルから新しいプログラムが始まり、下の例でも、その型と、続く `csharp` の型を使える。
error になる例には、その行の終わりに `// error: ` と、出る文を書く。その行にその error が出ることも確かめられる。

## 用語

1 つの概念に 1 つの語を当て、紛らわしい別名や広すぎる語は使わない。

| 用語 | 意味 | 使わない・混ぜない表現 |
| --- | --- | --- |
| 実行モード (`exec mode`) | C# ゲームの動かし方 (`tcs VM` / `tcs C` / `.NET`) | 実行経路、AOT |
| `Lub API` / `Lubx API` | エンジンの最小限 API と C# 便利層 | core API、実装ライブラリ |
| `liblub` | `Lub API` の C/C++ 実装ライブラリ (描画・物理・音・入力・IO・グラフィックスバックエンド) | 単独の `runtime`、`本体` |
| グラフィックスバックエンド (`graphics backend`) | GPU 描画実装 (`d3d12` / `vulkan` / `metal` / `sdlgpu` / `webgpu`) | 修飾なしの `backend` |
| プラットフォーム (`platform`) | 動作先 (`Windows` / `macOS` / `Linux` / `iOS` / `Android` / `Web`) | — |
| ターゲット (`target`) | ビルド・配布の組 (`linux-x64`、`macos-arm64` 等) | — |
| プレイヤー (`player`) | `liblub` + `tcs VM` でバイトコード (`.tcsb`) を動かす最小限の実行ライブラリ (`lub_vm_player`) | `host` と混ぜない |
| ホスト (`host`) | プレイヤーを外側から動かす環境との窓口 (Web ページの JS 等、`Lub.Host`) | プレイヤーや VM→C 呼び出しと混ぜない |

広すぎる語 (`runtime` 単体など) は使わず、`liblub`・`lub` CLI・`tcs-runtime` のように具体的に書く。

## 検査

`scripts/docs-lint.sh` によりコミット前フックや CI で検査を行う。
