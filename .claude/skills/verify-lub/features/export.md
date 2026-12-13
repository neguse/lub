# 書き出し

`lub export <platform> Game.csproj -o <dir>` は窓も GPU も使わずに OnInit と OnExport を 1 回動かし、その platform の player が動かす snapshot (bytecode、ゲームが読んだファイル、事前に変換した shader) を dir に書く。
native の snapshot は、隣に置いた player を引数なしで起動すると動く。
web では、player を埋め込んだ 1 枚の index.html も書く。

## Sub-features

- `export-native`: `lub export linux` が `Game.tcsb`、`data/`、`cache/shader/*.lubshader` を書き、`export: wrote <dir>` を出して exit 0。
- `export-run`: snapshot の隣に lub を置いて引数なしで起動すると、そのゲームが動く。
- `export-web`: `lub export web` が native と同じものに加えて `index.html` を書く。
- `export-nonempty`: 空でない dir には書かず、`export: <dir> is not empty` を出して exit 1。

## How to get to it (user POV)

- project のディレクトリで `lub export <web|linux|windows|macos|ios|android> Game.csproj -o dist/`。
- 書き出した dir に置いた player を引数なしで起動する (native)。
- 書き出した index.html をブラウザで開く (web)。これは lubctl では動かさない。

## Driving it with lubctl

Preconditions:

- `P=$($L $S new)` の直後。
- `export-web` だけ、web の player の build (`build/wasm/vm/lub.js` と `lub.wasm`) がある。無ければ `source ~/emsdk/emsdk_env.sh && emcmake cmake --preset wasm-release && cmake --build build/wasm -j` で作る。

- native: `$L $S run export linux $P -o $S/evidence/dist` の出力に `export: wrote .../dist` と `exit 0`。`ls $S/evidence/dist` が `cache data Game.tcsb`、`ls $S/evidence/dist/cache/shader` に `.lubshader` が 1 つ以上。
- snapshot を動かす: `cp build-release-linux/lub $S/evidence/dist/` のあと `$L $S start --exe $S/evidence/dist/lub`。`$L $S shot exported` に templates/game のゲームが出る。`$L $S stop` が `exit 0`。
- 空でない dir: 同じ `$L $S run export linux $P -o $S/evidence/dist` の出力に `export: .../dist is not empty` と `exit 1`。
- web: `$L $S run export web $P -o $S/evidence/web` の出力に `export: wrote .../web` と `exit 0`。`$S/evidence/web/index.html` がある (2 MB ほど)。
- web をブラウザで: lubctl ではなく `dotnet run -p:Web=true --project tests/lub-test -- --label web-export` が、書き出した page を headless chromium で開いて確かめる (tests/cs のゲームで、templates/game ではない)。

## Gotchas

- build の lub は checkout の中 (third_party/slang/lib、build-release-linux/deps/lib) を指す RUNPATH を持つので、コピーした lub が動くのはこの機械だけ。配れる形は release の kit (`scripts/package-release.sh`、`tests/lub-test --label kit`)。
- web の player が無いと `export: the web player (lub.js, lub.wasm) is neither in wasm/vm/ next to lub nor in build/wasm/vm/ of the lub checkout` で exit 1 になり、dir には途中まで書かれる。次は別の dir に書く。
- OnExport で宣言しなかった shader は cache に入らない。Slang を持たない web の player では、それを使うところで失敗する。
- `windows` の書き出しは dxcompiler が要るので Windows の lub で行う。
- `chromium --headless --screenshot` で index.html を開いても、WebGPU の adapter が無く黒い絵になる。ブラウザでの確認は web-export の label を使う。
