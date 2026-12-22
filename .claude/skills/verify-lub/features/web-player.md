# Web の player

browser の player page (`web/player.html`) は、lub を wasm で動かし、`--control` を付けて起動すると、標準入力の代わりに `window.lubControl.send(line)` で同じ命令を受け、同じ形の行を返す。描く device が違うので画像は native と同じ byte にはならないが、行は同じになる。

## Sub-features

- `web-start`: `setFiles` の `argv` に `--control` を入れて起動する。
- `web-send`: `send` が命令の答えまでの行の配列を返す。
- `web-end`: `quit` の後の `send` は `lub ended` で reject される。

## How to get to it (user POV)

- site の player page を開き、postMessage の `setFiles` で `.tcsb` を渡す。
- `lub export web` で書き出した page (features には無い。その page には `window.lubControl` が無い)。

## Driving it with Playwright

この feature は `drive.py` では動かせない。browser と、wasm の build と site の build が要る。手順と前提は CI の `web-build` と `web-verify` の job (`.github/workflows/ci.yml`) にあり、この skill ではまだ通していない。

Preconditions:

- emsdk で `emcmake cmake --preset wasm-release` と `cmake --build build/wasm` が通る。
- `web/` で `npm ci`、`npm run gen-tcs -- --publish` (dotnet の `wasm-tools` workload が要る)、`npm run build`。
- `npm run preview -- --port 4173` で site が出ている。
- 確かめるゲームの `.tcsb` (`$LUB export linux Game.csproj -o $R/dist` が作る `$R/dist/Game.tcsb`)。

- **起動.** headless の Chromium (Playwright) で `http://localhost:4173/player.html` を開き、`window.postMessage({ type: "setFiles", files: { "/control/Game.tcsb": <base64 の文字列> }, entry: "Game", argv: ["control/Game.tcsb", "--control", "--fixed-dt", "0.02"], env: {} }, "*")`。
- **命令.** `await window.lubControl.send('{"cmd":"run","frames":10,"capture":"/ten.png"}')` の最後の要素が `{"ok":true,"frame":10}`。PNG は `window.FS.readFile("/ten.png")`。
- **同じ答え.** 同じ命令の列を native の `drive.py` に流した transcript の `<` の行と、`send` が返した行が同じ順で同じ。
- **終わる.** `quit` の後の `send` が `lub ended` で reject される。
- 既存の確かめは `dotnet run -p:Web=true --project tests/lub-test -- --label web --web-url http://localhost:4173/` の `web.control`。

## Gotchas

- 確かめる page は `player.html` だけ。site の lider の page と `lub export web` の page には `window.lubControl` が無い。
- browser に WebGPU が要る。headless の Chromium では SwiftShader で描く (Playwright の既定)。
- page の script から `Module.pauseMainLoop` を呼ぶと、page は lub が終わったとみなす。
- tcs C を web で動かす player (`scripts/web-tcs-host-build.sh`) には `--control` が無い。
