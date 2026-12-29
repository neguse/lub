# lub の web のサイト

[lub.neguse.net](https://lub.neguse.net) の page 一式。サーバ不要・完全静的。

- `index.html` (`lider/main.ts`): サイトの入口。ブラウザの中でエディタ (lider、`../lider/`) を動かす。
  lider は lub のエディタの wasm (`build/wasm/edit/lub.js`。lub の wasm の build の `lub_edit`) に入っていて、page はそれを `edit` の引数で起動する。
  ゲームの C# も、page の中の lub が読む。
  project は MEMFS に置き、保存のたびに IndexedDB に写す。
  右下のメニューから、紹介と Doc の page、サンプル (`#sample=<名前>`)、zip の保存と読み込みを開く。`?gist=<id か URL>` で公開の gist を開く。
- `player.html` (`player/main.ts`): エディタを通らない tcs VM の player (`build/wasm/vm/lub.js`)。`tests/cs` の検査が使う。
  page を開いて postMessage で `.tcsb` と、ゲームが読む file を渡すと起動する (下の「player の page を動かす」)。
- `docs.html` (`docs/main.ts`): ガイド (`docs/manual/*.md`) と API reference (`cs-lib/Lub.ref.cs` の説明)。
- `intro/` (`intro/lub in Motion.csproj`): lub の紹介。lub のゲームとして書いた、動くスライドである。`.csproj` の名前が、page の題になる。
  page は `lub export web` が書いた 1 枚の HTML で、dev では vite のミドルウェアが要求ごとに書き出し、build では `dist/intro/index.html` に置く (`vite.config.ts`)。
  最後のスライドに自分のソースを映すので、`intro/*.cs` は 1 行を 98 文字までで書く。
  native で動かすときは `lub "web/intro/lub in Motion.csproj"`。
- `lider.html`: 前の lider の page の URL。query と hash を付けたまま入口へ移る。

lub が描く WebGPU の device は、どの page でも `lib/device.mjs` が作る。`lub export web` が書く page にも、同じファイルがそのまま入る (`src/export_web.c`)。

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
# 4. lub の Release のビルド … 紹介の page を書き出す
scripts/build-release.sh                # リポジトリルートで。macOS では --build-dir build-mac を付ける。Windows では scripts/build-release.ps1
```

## shader と MEMFS

shader compile は C 側 (`src/shader.cpp`) の `EM_JS` shim から `window.slangCompile(src, entry, stage)` (`lib/slang-bridge.ts`) を同期で呼び、`{wgsl, reflectJson}` を `'\x01'` 区切りで pack して戻す。
非同期なのは slang-wasm の読み込みだけなので、page は読み込みを済ませてから lub.js を起動する。
エラーは `'\x02' + msg` 形式で Slang diagnostic として err_buf に届く。

runtime の `Io` は MEMFS にあるファイルだけを読み、自分では取りに行かない。
ゲームはネイティブと同じく、`.tcsb` のある directory からの相対 path と mount で file を名指し、MEMFS の絶対 path は何も指さない (`docs/manual/09-io.md`)。
`.tcsb` の隣に同じ名前の `.csproj` を置けば、player はそこから mount の宣言を読む。入口の page は project の `.csproj` を `lub edit` に渡し、`/lider` を lider の `work/` にする。`.csproj` の無い project には、雛形 (`templates/game`) のものを足す。
page は main() の前に、ゲームが読み得るファイルを fetch して `FS.writeFile` で置く (page が lub.wasm を lub の runtime に渡すのを、取り終わるまで待つ)。
サンプルの file の一覧 (`sample-assets.json`。`samples/<name>/` の `.csproj` と `.cs` と、ゲームが読む file) は、dev では vite のミドルウェアが要求ごとに作り、build では `dist/` に書き出す (`vite.config.ts`)。
動いている間に MEMFS の file を書き換えると、ゲームが次に `Io` で読むときに新しい中身が返る (native と同じ)。入口の page では、lider が保存した `.cs` も MEMFS に書かれ、hot reload する。

## player の page を動かす

`setFiles` を 1 回送ると、file を MEMFS に置いて lub を起動する。`argv` は lub の引数である。`syncFiles` は、動いている間に file を置き直す。
canvas は page いっぱいに広がり、ゲームはその大きさで描く。`--capture` か `--control` を付けると、native と同じく `App.Config` の `Width` × `Height` で描き、canvas に引き伸ばす。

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

入口の page も、`?control` を付けて開くと同じ `window.lubControl` で動かせる。付けると lider に `--control` が付くので、命令を送るまで 1 frame も進まない。

- `send` は、前の答えの後に lub が書いた行を配列で返す。最後の行がその命令の答えで、前の行はその間の event である。
- `send` は、前の答えを待たずに続けて呼べる。答えは送った順に返る。
- ブラウザの描画の 1 回に 1 frame 進むので、`run` の N frame には描画 N 回の時間がかかる。
- lub が終わった後の `send` は `lub ended` で reject される。最後の答えの後に書いた行は、最初に reject された error の `lines` にある。

## コマンド

```bash
npm run dev               # Vite dev server (http://localhost:5173/)
npm run build             # 本番ビルド -> dist/
npm run gen-api           # docs サイト用 API reference JSON を再生成 (dev/build にも組み込み済)
npm run format            # prettier (format:check は CI 用)
npm run deploy            # build + cf deploy
npm run deploy:check      # dist/ を Cloudflare に置けるか調べる (ファイルは送らない)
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
| `web-site` | `Tests/WebSite.cs` | 入口の page。起動、保存した編集の反映、通らない build の診断、通らない project での起動、並べる表示、サンプル、メニューと Doc の page、エディタで保存した .cs の整形、同じ origin の 404。紹介の page を、最初から最後まで進める |
| `web-site` | `Tests/WebXr.cs` | 入口の page の lider を XR で。両目の絵とその色とずれ、見つめた窓の focus、両手の trigger と grip と stick とボタン、画面のキーボード、XR の始まりと終わり。headset は page に入れる偽物 (`Web/mock-headset.js`) |
| `web` | `Tests/Web.cs` | `tests/cs` の test を全部 player の page で走らせ、終了コードを確かめる。走らせない test とその理由は `tests/cs/tests.json` の `webSkip` |
| `web-export` | `Tests/WebExport.cs` | `lub export web` が書いた page を 1 枚だけで開き、テストが PASS を出すこと、ブラウザの console の error に出る行、shader の cache と写した file を確かめる。web の player (`build/wasm/vm/`) が要る |

## Browser requirements

- 対応ブラウザは `docs/manual/11-export-and-run.md`。
- ローカル開発: Vite dev server が emdawnwebgpu に必要な CORS/MIME 設定を済ませる。
- production bundle (`npm run build`) は `web/dist/` 配下。資源 (`wasm/`, `slang/`,
  `samples/` など) は `import.meta.env.BASE_URL` 基準で読むので、サブパスに置くときは
  `npx vite build --base /lub/` のように base を付けてビルドする(`vite preview --base /lub/`
  で確認できる)。

## 制約

- web の `--capture` は、指定した frame の swapchain を buffer に copy し、map が終わるまで次の frame を始めずに待ってから PNG を書く。
- sdlgpu backend は web 非対応。web は `webgpu` のみ。
- Cloudflare には、25 MiB を超えるファイルを置けない。CI と `scripts/pre-push.sh` は、build の後に `npm run deploy:check` で `dist/` を調べ、置けないファイルがあれば失敗する。
