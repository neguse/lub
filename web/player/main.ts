// Player page (player.html): runs the lub tcs VM player (wasm/vm/lub.js) with the given bytecode and files, without going through the editor.
// The tests/cs check (tests/lub-test/Tests/Web.cs) opens the page and starts it with postMessage.
//   1. Starts slang-wasm (lib/slang-bridge.ts) and sets window.slangCompile before the wasm main (shader_compile calls it synchronously from EM_JS).
//   2. Sends wasm print / printErr and the JS console to the parent window with postMessage (to itself when opened at top level).
//   3. Creates the WebGPU device and passes it to lub.js via Module.preinitializedWebGPUDevice.
//   4. Receives `setFiles` (start: files, entry, argv, env) and `syncFiles` (re-place files after start).
//   5. Places files a sample may read into MEMFS before main (the runtime's Io only looks at MEMFS).
//   6. With --control in argv, window.lubControl.send(line) drives the player with the lines of the protocol (docs/manual/11-export-and-run.md).
// The C side checks the entry's .batch and the module mtime every frame (src/vm_player.c), and Io checks the mtime when reading (src/api_io.c), so syncFiles only needs to rewrite the files.

import { initSlang } from "../lib/slang-bridge";

declare global {
  interface Window {
    FS?: any;
    Module?: any;
    _canvasWidth?: number;
    _canvasHeight?: number;
    slangCompile?: (
      src: string,
      entry: string,
      stage: number,
    ) => { wgsl: string; reflectJson: string } | { error: string };
    lubControl?: { send(line: string): Promise<string[]> };
  }
}

const canvas = document.getElementById("canvas") as HTMLCanvasElement;
// If the URL has ?w=&h=, MainTex is drawn at that size (wg_target_size in src/backend_webgpu.c).
// The game's Gfx.Size stays the SDL window size (Width / Height of App.Config) and does not match it.
// If absent, draws at the game window size, as the export page does.
// Either way, CSS fits the canvas into the page.
const _q = new URLSearchParams(location.search);
const _cw = parseInt(_q.get("w") || "", 10);
const _ch = parseInt(_q.get("h") || "", 10);
if (_cw > 0 && _ch > 0) {
  canvas.width = _cw;
  canvas.height = _ch;
  window._canvasWidth = _cw;
  window._canvasHeight = _ch;
}

function relayLog(msg: string, level: "log" | "err" | "warn" = "log") {
  try {
    parent.postMessage({ type: "log", msg: String(msg), level }, "*");
  } catch {}
}
const _origLog = console.log.bind(console);
const _origErr = console.error.bind(console);
const _origWarn = console.warn.bind(console);
console.log = (...a: any[]) => {
  _origLog(...a);
  relayLog(a.join(" "), "log");
};
console.error = (...a: any[]) => {
  _origErr(...a);
  relayLog(a.join(" "), "err");
};
console.warn = (...a: any[]) => {
  _origWarn(...a);
  relayLog(a.join(" "), "warn");
};

// Mirror uncaught rejections / errors to the parent so the page that opened
// the player sees them. The console.error hook above also relays these, but
// not all browsers report them as console.error first.
window.addEventListener("unhandledrejection", (e) => {
  relayLog(
    "[unhandledrejection] " + (e.reason?.message ?? String(e.reason)),
    "err",
  );
});
window.addEventListener("error", (e) => {
  const msg = e.message ?? String(e);
  if (msg === "Script error." || msg === "Script error") return;
  relayLog("[error] " + msg, "err");
});

// tcs VM player: wasm/vm/lub.js. The module (.tcsb) and the reload batch (.batch) arrive as base64
const wasmDir = "wasm/vm/";

function decodeBinary(path: string, content: string | Uint8Array) {
  if (typeof content !== "string") return content;
  if (!path.endsWith(".tcsb") && !path.endsWith(".batch")) return content;
  const raw = atob(content);
  const bytes = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  return bytes;
}

function writeFileEnsureDir(
  FS: any,
  path: string,
  content: string | Uint8Array,
) {
  if (!FS) return;
  content = decodeBinary(path, content);
  // path is samples/<rel> by convention. mkdir each prefix incrementally,
  // ignoring already-exists errors.
  const parts = path.split("/");
  let cur = "";
  for (let i = 0; i < parts.length - 1; ++i) {
    cur = cur ? cur + "/" + parts[i] : parts[i];
    try {
      FS.mkdir(cur);
    } catch {
      /* already exists */
    }
  }
  // If the path already exists (e.g. emscripten's preloaded data file
  // package mounted the same path) unlink first — FS.writeFile silently
  // overwrites only for files NOT created via FS_createDataFile with
  // canOwn=true. The safer route is unlink + write.
  try {
    FS.unlink(path);
  } catch {
    /* nothing to remove */
  }
  FS.writeFile(path, content);
}

type SampleAssets = { shared: string[]; samples: Record<string, string[]> };

// Fetches the sample files listed in sample-assets.json (vite.config.ts).
// Files that cannot be fetched are skipped and loading continues (the runtime returns missing when they are read).
async function fetchAssets(entry: string): Promise<[string, Uint8Array][]> {
  const base = import.meta.env.BASE_URL;
  let list: SampleAssets;
  try {
    const r = await fetch(base + "sample-assets.json");
    if (!r.ok) throw new Error(`${r.status} ${r.statusText}`);
    list = await r.json();
  } catch (e: any) {
    console.error("[player] sample-assets.json:", e?.message ?? e);
    return [];
  }
  const paths = [...(list.samples[entry] ?? []), ...list.shared];
  const got = await Promise.all(
    paths.map(async (p): Promise<[string, Uint8Array] | null> => {
      try {
        const r = await fetch(base + p);
        if (!r.ok) throw new Error(`${r.status} ${r.statusText}`);
        return [p, new Uint8Array(await r.arrayBuffer())];
      } catch (e: any) {
        console.error("[player] asset fetch failed:", p, e?.message ?? e);
        return null;
      }
    }),
  );
  return got.filter((f): f is [string, Uint8Array] => f !== null);
}

// WebGPU types come from @webgpu/types (not pulled in here to keep deps
// thin); the device object is opaque on the JS side anyway since we only
// hand it off to Emscripten as Module.preinitializedWebGPUDevice.
//
// We request the `depth32float-stencil8` feature because src/backend_webgpu.c
// (wg_recreate_depth) creates the swapchain depth texture in that format. Without the feature, wgpuDeviceCreateTexture
// throws "Use of the 'depth32float-stencil8' texture format requires the
// 'depth32float-stencil8' feature to be enabled".
async function initWebGPU(): Promise<any> {
  if (!("gpu" in navigator))
    throw new Error("WebGPU is not available in this browser");
  const adapter = await (navigator as any).gpu.requestAdapter();
  if (!adapter) throw new Error("No WebGPU adapter");
  const wantedFeatures: string[] = [];
  for (const f of [
    "depth32float-stencil8",
    "float32-filterable",
    "timestamp-query",
  ]) {
    if (adapter.features?.has?.(f)) wantedFeatures.push(f);
  }
  return await adapter.requestDevice({ requiredFeatures: wantedFeatures });
}

let pendingFiles: Record<string, string> | null = null;
let pendingEntry: string | null = null;
let pendingArgv: string[] | null = null;
let pendingEnv: Record<string, string> = {};
let wasmStarted = false;
// Buffers syncFiles until FS (window.FS is assigned inside the wasm main) is available.
// Dropping them would lose edits made before runtimeReady, so they are queued and flushed.
const pendingSyncBatches: Record<string, string>[] = [];

// Edited files arrive relative to samples/.
// Paths starting with "/" are placed as-is as absolute MEMFS paths (the path verify A9 uses to feed in the tests/cs bytecode and the files the test reads).
function fsPath(p: string): string {
  if (p.startsWith("/")) return p.slice(1);
  return p.startsWith("samples/") ? p : "samples/" + p;
}

function writeSyncBatch(FS: any, files: Record<string, string>) {
  for (const [p, c] of Object.entries(files)) {
    writeFileEnsureDir(FS, fsPath(p), c);
  }
}

// When the wasm main exposes FS, notifies the parent of runtimeReady and flushes the buffered syncs
function watchRuntimeReady() {
  const poll = setInterval(() => {
    const FS = (window as any).FS;
    if (!FS) return;
    clearInterval(poll);
    for (const files of pendingSyncBatches) writeSyncBatch(FS, files);
    pendingSyncBatches.length = 0;
    parent.postMessage({ type: "runtimeReady" }, "*");
  }, 50);
}

const slangReady = initSlang().catch((e: any) => {
  // Non-fatal: shader_compile() will return the canonical "slang-wasm not
  // loaded yet" diagnostic via the \x02 path. We just want it visible.
  console.error("[player] slang-wasm init failed:", e?.message ?? e);
});

// lub counts as running only while it proves it: its start by getting through every step of startLub, and then each animation frame by finishing one iteration of its frame loop (watchLoop).
// Anything else, however it comes about, ends lub for the page, so the page keeps no list of the ways lub can fail.

type Handover = {
  imports: WebAssembly.Imports;
  receive: (instance: WebAssembly.Instance, module: WebAssembly.Module) => void;
};

// Starts lub once, with what the first setFiles gave. Resolves once main has returned; rejects if any step does not get there
// (no WebGPU, lub.js or lub.wasm not loaded, a lub.js that does not run to its end, an error out of lub's runtime or its main), as a failed start ends lub on native.
async function startLub() {
  const assets = fetchAssets(pendingEntry || "");
  const device = await initWebGPU();
  const _seenErrors = new Set<string>();
  device.addEventListener("uncapturederror", (e: any) => {
    const msg = String(e.error?.message ?? e.error);
    if (_seenErrors.has(msg)) return;
    _seenErrors.add(msg);
    console.error("[webgpu-validation]", msg);
  });
  await slangReady;

  // lub.js calls instantiateWasm when it has run to its end, with what lub.wasm needs; the page instantiates lub.wasm and hands it back (receive).
  // A lub.js that throws, is cut short, or is not lub's runtime never calls it.
  let handover = null as Handover | null;
  let files: [string, string | Uint8Array][] = [];
  const moduleConfig: any = {
    canvas,
    preinitializedWebGPUDevice: device,
    print: (t: string) => relayLog(t, "log"),
    printErr: (t: string) => relayLog(t, "err"),
    arguments: pendingArgv ?? [pendingEntry || "01_triangle"],
    instantiateWasm: (
      imports: Handover["imports"],
      receive: Handover["receive"],
    ) => {
      handover = { imports, receive };
      return {};
    },
    // Runs before main: places the fetched assets and the given files (the given ones last, so they win over the fetched copies)
    preRun: [
      () => {
        try {
          for (const [p, c] of files) writeFileEnsureDir(moduleConfig.FS, p, c);
        } catch (e: any) {
          console.error("[player] overlay threw:", e?.message ?? String(e));
        }
      },
    ],
    preMainLoop: controlGive,
    postMainLoop: () => {
      lubIterated = true;
    },
    onControlLine: controlLine,
  };
  const env = Object.entries(pendingEnv);
  if (env.length > 0) {
    // At preRun, the runtime's ENV is already exported to Module, and environ has not been materialized yet (before main()).
    // Writing here makes it visible to C getenv.
    moduleConfig.preRun.push(function () {
      const ENV = moduleConfig.ENV;
      if (!ENV) {
        console.error("[player] env given but ENV is not exported");
        return;
      }
      for (const [k, v] of env) ENV[k] = v;
    });
  }
  window.Module = moduleConfig;
  const s = document.createElement("script");
  s.src = import.meta.env.BASE_URL + wasmDir + "lub.js";
  await new Promise((done) => {
    s.onload = s.onerror = done;
    document.body.appendChild(s);
  });
  watchRuntimeReady();
  if (!handover) throw new Error(s.src + " did not start lub's runtime");
  const wasm = await fetch(import.meta.env.BASE_URL + wasmDir + "lub.wasm");
  if (!wasm.ok)
    throw new Error(`${wasm.url}: ${wasm.status} ${wasm.statusText}`);
  const { instance, module } = await WebAssembly.instantiate(
    await wasm.arrayBuffer(),
    handover.imports,
  );
  const fetched = await assets;
  const given = Object.entries(pendingFiles || {}).map(
    ([p, c]): [string, string] => [fsPath(p), c],
  );
  files = [...fetched, ...given];
  console.log(
    "[player] postPreload overlayed",
    fetched.length,
    "assets and",
    given.length,
    "given files",
  );
  // lub's runtime starts and runs main, here: main returns once lub's frame loop is set, or once lub has ended. An error out of them throws out of receive
  handover.receive(instance, module);
}

// lub's frame loop runs one iteration in each animation frame (SDL runs it with requestAnimationFrame, and under --control lub keeps it there
// whatever SDL_MAIN_CALLBACK_RATE says: src/controller.c), and the page checks each frame after it:
// main asked for lub's first frame before startLub resolved and the page asked for its own, and each keeps its place as both ask again every frame.
// A frame with no iteration means the loop stopped, however it did (quit, App.Quit, a start that failed in main, abort, an error out of an iteration,
// a script that paused it with Module.pauseMainLoop), so lub has ended.
let lubIterated = false;
function watchLoop() {
  if (controlRefused) return;
  if (!lubIterated) return controlRefuse("lub ended");
  lubIterated = false;
  requestAnimationFrame(watchLoop);
}

// --control: the program's end of the protocol, as stdin and stdout are on native.
// send(line) gives lub one command line, and resolves with the lines lub writes from the answer before it up to its answer (the last one):
// the events of the frames it ran, then the answer. Lines lub writes before the first answer (OnInit) come with the first command.
// One answer comes per line, in order, so the page matches answers to commands by order.
// send may be called at any time: lines wait here until lub takes them, at the start of the next iteration of its frame loop.
// So a run of N frames is answered after N animation frames at least.
// Once lub ended, every send without an answer and every later send rejects: the first with the lines lub wrote after its last answer, as on native,
// where a program reads them from stdout before its end.
type ControlSend = {
  line: string;
  resolve: (lines: string[]) => void;
  reject: (error: Error) => void;
};
// Every send that has no answer yet, in order. lub has taken the lines of the first controlTaken
const controlSends: ControlSend[] = [];
let controlTaken = 0;
// The lines lub wrote since its last answer
const controlLines: string[] = [];
// Why sends reject (the player was started without --control, or lub ended), once they do
let controlRefused: string | null = null;

function controlLine(line: string) {
  if (controlRefused) return;
  controlLines.push(line);
  if (!line.startsWith('{"ok":')) return;
  controlTaken--;
  controlSends.shift()!.resolve(controlLines.splice(0));
}

function controlRefuse(why: string) {
  if (controlRefused) return;
  controlRefused = why;
  controlTaken = 0;
  for (const send of controlSends.splice(0)) send.reject(controlRefusal());
}

// The error of a send refused: the first takes the lines lub wrote after its last answer
function controlRefusal(): Error {
  return Object.assign(new Error(controlRefused!), {
    lines: controlLines.splice(0),
  });
}

// At the start of each iteration of lub's frame loop, gives lub the lines it has not taken, in order.
// Each line goes as its UTF-8 bytes with their length, so a U+0000 in it reaches lub as on stdin.
// The bytes are copied into lub's heap, not onto its stack (ccall's "array"): the stack is 1 MB, and a longer line would overrun it.
// A line lub has no memory for never reaches it: that send alone rejects, and the answers of the others keep their order.
// An error out of lub here is one out of the iteration: the loop stops, and watchLoop ends lub.
const encoder = new TextEncoder();
function controlGive() {
  const M = window.Module;
  while (controlTaken < controlSends.length) {
    const send = controlSends[controlTaken];
    const bytes = encoder.encode(send.line);
    const at: number = M._malloc(Math.max(bytes.length, 1));
    let taken = false;
    if (at) {
      M.HEAPU8.set(bytes, at);
      taken = M._lub_control(at, bytes.length) !== 0;
      M._free(at);
    }
    if (taken) {
      controlTaken++;
    } else {
      controlSends.splice(controlTaken, 1);
      send.reject(new Error("lub has no memory for the line"));
    }
  }
}

window.lubControl = {
  send(line: string): Promise<string[]> {
    if (line.includes("\n"))
      return Promise.reject(new Error("a command is one line"));
    if (controlRefused) return Promise.reject(controlRefusal());
    return new Promise<string[]>((resolve, reject) =>
      controlSends.push({ line, resolve, reject }),
    );
  },
};

window.addEventListener("message", (e: MessageEvent) => {
  const d = (e.data || {}) as {
    type?: string;
    files?: Record<string, string>;
    entry?: string;
    argv?: string[];
    env?: Record<string, string>;
  };
  if (d.type === "setFiles") {
    // The first setFiles starts lub. A later one would not start another, so it changes nothing: not the files, nor whether sends are taken
    if (wasmStarted) {
      console.error("[player] the player has started: setFiles is ignored");
      return;
    }
    wasmStarted = true;
    pendingFiles = d.files || {};
    pendingEntry = d.entry || null;
    pendingArgv = d.argv ?? null;
    pendingEnv = d.env ?? {};
    if (!pendingArgv?.includes("--control"))
      controlRefuse("the player was not started with --control");
    startLub().then(
      () => requestAnimationFrame(watchLoop),
      (e: any) => {
        console.error("[player] lub did not start:", e?.message ?? e);
        controlRefuse("lub ended");
      },
    );
  } else if (d.type === "syncFiles") {
    const FS = window.FS;
    if (!FS) {
      // Before wasm starts: queue instead of dropping, and flush on runtimeReady
      pendingSyncBatches.push(d.files || {});
      return;
    }
    writeSyncBatch(FS, d.files || {});
    // mtime poll on C side picks it up next frame.
  }
});

parent.postMessage({ type: "playerReady" }, "*");
