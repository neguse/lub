# 実行モードと配布

TinyC# で書いたゲームコードは、同じソースのまま 3 つの実行モードで動かせる。

## 3 つの実行モード

- `tcs VM` モード: バイトコード (`.tcsb`) にコンパイルしてプレイヤー上で動かす。`lub Game.csproj`・`lider`・Web 配布で使われ、開発時はホットリロードが効く。
- `tcs C` モード: `tcs c` で C コードへ変換し、`liblub` と静的リンクして単一のネイティブ実行ファイルにする。実行性能を重視する配布向け。
- `.NET` モード: `dotnet run` で実 `.NET` 上から共有ライブラリ `liblub` を呼ぶ。IDE の補完・デバッガの利用や、`tcs VM` との挙動比較に使える。

`.NET` モードで雛形プロジェクトを動かすときは、`Game.csproj` 内の `LubRoot` に lub アーカイブの展開先パスを指定する (既定では相対パス `../..` を参照する)。

## `lub` CLI のオプションと環境変数

```sh
lub <Entry>.csproj|<Entry>.tcsb [options]
lub check <Entry>.csproj
lub export <web|linux|windows|macos|ios|android> <entry> -o <dir>
```

| オプション / 環境変数 | 内容 |
| --- | --- |
| `--entry CLASS` | エントリクラス名を明示する |
| `--extension LIB` | ネイティブの VM 拡張ライブラリを読み込む |
| `--capture PNG` | 指定フレームの描画結果を PNG に保存して終了する |
| `--capture-frame N` | `--capture` で保存するフレーム番号 |
| `--fixed-dt S` | 毎フレームの `dt` を固定秒 (`0 < S <= 0.25`) にする (テスト・再現用) |
| `--readback-fixed-latency` | `Gfx.ReadTexture` の完了を常に 2 フレーム後に固定する |
| `--digest` | フレームごとの API 呼び出しダイジェストを出力する |
| `--headless` | 窓を出さず、音の device を開かず、OS の入力を読まずに動かす (下を参照) |
| `-h`, `--help` | ヘルプを表示して終了する |
| `LUB_BACKEND` | グラフィックスバックエンドと、描く device の組 (`<backend>[:<device>]`。下を参照) |
| `LUB_PROFILE=1` | CPU プロファイラを有効化 (`LUB_PROFILE_START_FRAME` / `FRAME` / `EVERY` / `LABEL`) |

`LUB_BACKEND` の backend は `d3d12` / `vulkan` / `metal` / `sdlgpu` / `openxr` のどれか。
device を省くと、その機械の GPU で描く。
device を付けると、その device で描く。

- `d3d12:warp`: Windows の CPU ラスタライザ (WARP) で描く。
- `vulkan:<名前>`、`sdlgpu:<名前>`: 入っている Vulkan の実装 (ICD) を名前で選ぶ。名前は `lavapipe` (Mesa の CPU ラスタライザ) と `swiftshader`。Vulkan loader が ICD を探す directory (`/usr/share/vulkan/icd.d` など) から探す。
- `vulkan:<path>`、`sdlgpu:<path>`: ICD の manifest (`.json`) を path で選ぶ。その directory に無い ICD (Chrome に入っている SwiftShader など) に使う。

ICD を選ぶと、lub は自分のプロセスの Vulkan loader にその ICD だけを読ませる。
見つからない device や、backend に合わない device (`metal:warp` など) を渡すと、lub は起動の時点で error で終わる。

### 窓を出さずに動かす (`--headless`)

`--headless` を付けると、lub は窓を出さず、音の device を開かず、OS の入力 (キーボード・マウス・ゲームパッド) を読まない。
それでも毎フレームが進み、描かれる。
display の無い機械 (CI など) でも、`DISPLAY` や `WAYLAND_DISPLAY` が無くても動く。

- どの backend も、メインパスは lub が持つ画像 (メイン画像) に描く。窓があるときは、その画像を毎フレーム窓へ写して見せる。
- `--headless` か `--capture` のとき、メイン画像の大きさは `App.Config` の `Width` / `Height` (無ければ 1280x720) で、窓の大きさが変わっても変わらない。窓があれば、その画像を窓の大きさに引き伸ばして見せる。
- `--capture` と `--capture-frame` は、窓の有無によらずメイン画像を読む。
- `Input.Focused()` は常に true を返す。
- `LUB_BACKEND` の `d3d12` (`warp` を含む)・`vulkan`・`sdlgpu`・`metal` で使える。`openxr` は窓が無いと描けないので、起動の時点で error で終わる。

## 配布物の書き出し (`lub export`)

`lub export` は GPU やウィンドウを使わずに `OnInit` → `OnExport` を 1 回実行し、対象プラットフォーム向けの配布スナップショットを書き出す:

```sh
lub export <platform> Game.csproj -o dist/
```

`<platform>` には `web`・`linux`・`windows`・`macos`・`ios`・`android` のいずれかを指定する (`windows` は DXIL 生成に `dxcompiler` が必要なため、Windows 版の `lub` で実行する)。

出力ディレクトリには次がまとめられる:

- ゲームのバイトコード (`<Entry>.tcsb`)
- `OnInit` / `OnExport` 中に `Io.Load*` で読み込んだファイル (同じ相対パスに複製。ゲームディレクトリ外のパスは同梱されない)
- 対象プラットフォームのグラフィックスバックエンド向けに事前コンパイルしたシェーダ (`cache/shader/`)

`OnExport` で宣言されなかったシェーダはキャッシュに入らないため、Slang コンパイラを持たないプレイヤー (Web 等) では実行時にエラーになる。

ネイティブ配布では、出力したスナップショットと同じディレクトリにプレイヤー (`lub` 実行ファイルと必要な共有ライブラリ) を置くと、引数なしで起動したときに隣の `.tcsb` を自動で実行する。

## Web 配布 (WASM + WebGPU)

Web プレイヤーは `liblub` と `tcs VM` を WASM にしたもの (`lub.js` / `lub.wasm`) で、WebGPU で描画する。ゲームの C# コードはネイティブと同じまま動く。

`lub export web` は、スナップショットと Web プレイヤーを圧縮して埋め込んだ 1 枚の `index.html` を出力する。外部ファイルを読めない環境でも単体で動作する。

独自の Web ページへ組み込む場合は、生成された `index.html` にスクリプトを書き足すか、起動スクリプトを自分のページへ写して使う。起動処理は WebGPU デバイスを作ってプレイヤーへ渡し、ゲームが読むファイルを MEMFS に配置してから `lub.js` を読み込む。

### 対応ブラウザ

WebGPU に対応したブラウザ (Chrome / Edge / Safari / Firefox の WebGPU 有効版) で動作する。

## Web ページの JS とやり取りする (`Host`)

ページ側で `window.lubHost` を定義しておくと、ゲームから `Host` API でトピックとペイロードをやり取りできる。通信 (WebTransport 等) やクリップボードのようにプレイヤーが持たない機能はページ側の JS に置く:

```js
window.lubHost = {
  // ゲームの Host.Poll が先頭から 1 件ずつ取り出す (payload は Uint8Array か string)
  queue: [],
  // ゲームの Host.Send が届く (payload は UTF-8 の Uint8Array)
  onMessage(topic, payload) {},
};
```

- `Host.Available()`: `window.lubHost.onMessage` が関数のとき `true`。
- `Host.Send(topic, payload)`: `onMessage` を同期で呼ぶ。`onMessage` が無いときや `topic` が 255 バイトを超えるときは捨てる。
- `Host.Poll(out topic, out payload)`: `queue` の先頭を取り出す。空のときは `topic` が `null`。
- ネイティブ環境では `Available()` が `false` を返し、`Send` / `Poll` は何もしない。
