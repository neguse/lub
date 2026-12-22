# lub の web のサイト

[lub.neguse.net](https://lub.neguse.net) の page 一式。サーバ不要・完全静的。

- `index.html` (`lider/main.ts`): サイトの入口。ブラウザの中でエディタ (lider、`../lider/`) を動かす。
  lider は lub のエディタの wasm (`build/wasm/edit/lub.js`。lub の wasm の build の `lub_edit`) に入っていて、page はそれを `edit` の引数で起動する。
  ゲームの C# も、page の中の lub が読む。
  project は MEMFS に置き、保存のたびに IndexedDB に写す。保存された `.cs` は page が整形して書き戻す (`lib/format.ts`)。
  右下のメニューから、Doc の page、サンプル (`#sample=<名前>`)、zip の保存と読み込みを開く。`?gist=<id か URL>` で公開の gist を開く。
- `player.html` (`player/main.ts`): エディタを通らない tcs VM の player (`build/wasm/vm/lub.js`)。`tests/cs` の検査が使う。
  page を開いて postMessage で `.tcsb` と、ゲームが読む file を渡すと起動する (下の「player の page を動かす」)。
- `docs.html` (`docs/main.ts`): ガイド (`docs/manual/*.md`) と API reference (`cs-lib/Lub.ref.cs` の説明)。
- `lider.html`: 前の lider の page の URL。query と hash を付けたまま入口へ移る。

## 前提アセット(ローカルビルド由来・gitignore)

`npm run dev` / `build` の前に用意する:

```bash
# 1. lub の player の wasm (build/wasm/vm/lub.{js,wasm}) … リポジトリルートで C ビルド
source ~/emsdk/emsdk_env.sh             # emcc / emcmake を PATH に
emcmake cmake --preset wasm-release
cmake --build build/wasm -j
# 2. lub のエディタの wasm (build/wasm/edit/lub.{js,wasm}) … lider と tcs を組み込んだ lub
cmake --build build/wasm --target lub_edit  # 要 rustup の wasm32-unknown-emscripten と dotnet
# 3. slang-wasm (web/public/slang/…) … シェーダコンパイラ
npm run fetch-slang                     # postinstall でも走る
# 4. 整形の .NET wasm 一式 (web/tcs-wasm-assets/) … 要 dotnet SDK + wasm-tools workload
npm run gen-tcs -- --publish
```

`gen-tcs -- --publish` は AOT を有効にする。
25MiB を超える native Wasm は 8MiB 以下のファイルに分け、`native-wasm.json` に URL と内容の hash を記録する。
worker は各ファイルを検証してから結合した stream を .NET に渡すため、Cloudflare Assets のファイルサイズ上限内で静的配信できる。

## shader と MEMFS

shader compile は C 側 (`src/shader.cpp`) の `EM_JS` shim から `window.slangCompile(src, entry, stage)` (`lib/slang-bridge.ts`) を同期で呼び、`{wgsl, reflectJson}` を `'\x01'` 区切りで pack して戻す。
非同期なのは slang-wasm の読み込みだけなので、page は読み込みを済ませてから lub.js を起動する。
エラーは `'\x02' + msg` 形式で Slang diagnostic として err_buf に届く。

runtime の `Io` は MEMFS にあるファイルだけを読み、自分では取りに行かない。
ゲームはネイティブと同じく、`.tcsb` のある directory からの相対 path と mount で file を名指し、MEMFS の絶対 path は何も指さない (`docs/manual/09-io.md`)。
`.tcsb` の隣に同じ名前の `.csproj` を置けば、player はそこから mount の宣言を読む。入口の page は lider を `/lider` で起動する (lider の `work/` が `/lider` になる)。サンプルの page は `.csproj` を置かず、サンプルは mount を持たない。
page は main() の前に、ゲームが読み得るファイルを fetch して `FS.writeFile` で置く (page が lub.wasm を lub の runtime に渡すのを、取り終わるまで待つ)。
サンプルの file の一覧 (`sample-assets.json`。`samples/<name>/**` の data と `.cs`、entry class) は、dev では vite のミドルウェアが要求ごとに作り、build では `dist/` に書き出す (`vite.config.ts`)。
動いている間に MEMFS の file を書き換えると、ゲームが次に `Io` で読むときに新しい中身が返る (native と同じ)。入口の page では、lider が保存した `.cs` も MEMFS に書かれ、hot reload する。

## player の page を動かす

`setFiles` を 1 回送ると、file を MEMFS に置いて lub を起動する。`argv` は lub の引数である。`syncFiles` は、動いている間に file を置き直す。

`argv` に `--control` を入れると、native の標準入力の代わりに `window.lubControl.send(line)` が命令を受ける。命令と答えは native と同じで、`docs/manual/11-export-and-run.md` にある。

```js
window.postMessage({
  type: "setFiles",
  files: { "/control/Game.tcsb": module }, // .tcsb は base64 の文字列か Uint8Array
  entry: "Game",
  argv: ["control/Game.tcsb", "--control", "--fixed-dt", "0.02"],
  env: {},
}, "*");
const lines = await window.lubControl.send('{"cmd":"run","frames":10,"capture":"/ten.png"}');
const png = window.FS.readFile("/ten.png");
```

- `send` は、前の答えの後に lub が書いた行を配列で返す。最後の行がその命令の答えで、前の行はその間の event である。
- `send` は、前の答えを待たずに続けて呼べる。答えは送った順に返る。
- ブラウザの描画の 1 回に 1 frame 進むので、`run` の N frame には描画 N 回の時間がかかる。
- lub が終わった後の `send` は `lub ended` で reject される。最後の答えの後に書いた行は、最初に reject された error の `lines` にある。

## コマンド

```bash
npm run dev               # Vite dev server (http://localhost:5173/)
npm run build             # 本番ビルド -> dist/
npm run gen-api           # docs サイト用 API reference JSON を再生成 (dev/build にも組み込み済)
npm run gen-tcs -- --publish  # 整形の .NET wasm を再生成 (tcs 変更時)
npm run format            # prettier (format:check は CI 用)
npm run deploy            # build + wrangler deploy
```

## Headless verification

page の検査はテストのランナー (`tests/lub-test`) にある。どれも chromium (swiftshader の WebGPU) を Playwright の .NET 版で動かすので、ランナーを `-p:Web=true` を付けて build する。
ブラウザの解決順は `CHROMIUM_PATH` → Playwright の版固定 chromium → system chromium。
サイトを先に起動しておき (`npm run dev` か `npm run preview`)、address を `--web-url` で渡す。

```bash
dotnet run -p:Web=true --project tests/lub-test -- --label web-site --web-url http://localhost:5173/
```

| label | file | 中身 |
| --- | --- | --- |
| `web-site` | `Tests/WebSite.cs` | 入口の page。起動、保存した編集の反映、通らない build の診断、通らない project での起動、並べる表示、サンプル、メニューと Doc の page、保存した .cs の整形 (.NET の wasm)、同じ origin の 404 |
| `web` | `Tests/Web.cs` | `tests/cs` の test を全部 player の page で走らせ、終了コードを確かめる。走らせない test とその理由は `tests/cs/tests.json` の `webSkip` |
| `web-export` | `Tests/WebExport.cs` | `lub export web` が書いた page を 1 枚だけで開き、テストが PASS を出すことと、shader の cache と写した file を確かめる。web の player (`build/wasm/vm/`) が要る |
| `web-tcs` | `Tests/WebTcsPlayer.cs` | tcs で C にしたゲームの web の player (`scripts/web-tcs-host-build.sh` が `build/wasm-tcs/` に作る) が、page の終了で最後の frame (`App.Quitting()` が true) を 1 回だけ走らせて止まる |

## Browser requirements

- 対応ブラウザは `docs/manual/11-export-and-run.md`。
- ローカル開発: Vite dev server が emdawnwebgpu に必要な CORS/MIME 設定を済ませる。
- production bundle (`npm run build`) は `web/dist/` 配下。資源 (`wasm/`, `slang/`,
  `samples/` など) は `import.meta.env.BASE_URL` 基準で読むので、サブパスに置くときは
  `npx vite build --base /lub/` のように base を付けてビルドする(`vite preview --base /lub/`
  で確認できる)。

## 制約

- shader に syntax error がある場合: 既存の shader を維持して Slang diagnostic を log に流すのみ (次の保存で復帰)。初回 compile 失敗のみ load を止める。
- web の `--capture` は、指定した frame の swapchain を buffer に copy し、map が終わるまで次の frame を始めずに待ってから PNG を書く。
- sdlgpu backend は web 非対応。web は `webgpu` のみ。
