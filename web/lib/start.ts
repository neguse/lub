// Starts lub on a page, once, and knows when it has ended.
// lub counts as running only while it proves it: its start by getting through every step of startLub, and then each animation frame by finishing one iteration of its frame loop (watchLoop).
// Anything else, however it comes about, ends lub for the page, so the page keeps no list of the ways lub can fail.
import {
  controlGive,
  controlIsRefused,
  controlLine,
  controlRefuse,
} from "./control";

type Handover = {
  imports: WebAssembly.Imports;
  receive: (instance: WebAssembly.Instance, module: WebAssembly.Module) => void;
};

// Starts the lub.js and lub.wasm in dir (a URL that ends in "/"). config is what lub's Module begins with, and ready is what its preRun waits for.
// Resolves with the Module once main has returned; rejects if any step does not get there
// (lub.js or lub.wasm not loaded, a lub.js that does not run to its end, an error out of lub's runtime or its main), as a failed start ends lub on native.
// The page then says so to the sends that wait (controlRefuse), as for a step of its own that fails before this one.
export async function startLub(
  dir: string,
  config: any,
  ready?: Promise<unknown>,
): Promise<any> {
  // lub.js calls instantiateWasm when it has run to its end, with what lub.wasm needs; the page instantiates lub.wasm and hands it back (receive).
  // A lub.js that throws, is cut short, or is not lub's runtime never calls it.
  let handover = null as Handover | null;
  const M: any = Object.assign(config, {
    instantiateWasm: (
      imports: Handover["imports"],
      receive: Handover["receive"],
    ) => {
      handover = { imports, receive };
      return {};
    },
    preMainLoop: () => controlGive(M),
    postMainLoop: () => {
      iterated = true;
    },
    onControlLine: controlLine,
  });
  (window as any).Module = M;
  const s = document.createElement("script");
  s.src = dir + "lub.js";
  await new Promise((done) => {
    s.onload = s.onerror = done;
    document.body.appendChild(s);
  });
  if (!handover) throw new Error(s.src + " did not start lub's runtime");
  const { instance, module } = await WebAssembly.instantiateStreaming(
    fetch(dir + "lub.wasm"),
    handover.imports,
  );
  await ready;
  // lub's runtime starts and runs main, here: main returns once lub's frame loop is set, or once lub has ended. An error out of them throws out of receive
  handover.receive(instance, module);
  requestAnimationFrame(watchLoop);
  return M;
}

// lub's frame loop runs one iteration in each animation frame (SDL runs it with requestAnimationFrame, and under --control lub keeps it there
// whatever SDL_MAIN_CALLBACK_RATE says: src/controller.c), and the page checks each frame after it:
// main asked for lub's first frame before startLub resolved and the page asked for its own, and each keeps its place as both ask again every frame.
// A frame with no iteration means the loop stopped, however it did (quit, App.Quit, a start that failed in main, abort, an error out of an iteration,
// a script that paused it with Module.pauseMainLoop), so lub has ended.
let iterated = false;
function watchLoop() {
  if (controlIsRefused()) return;
  if (!iterated) return controlRefuse("lub ended");
  iterated = false;
  requestAnimationFrame(watchLoop);
}

// A trap in what the browser calls outside of the frame loop (the pixels of a capture that arrive) does not stop the loop, but lub is broken from there on, and what it was at is never done
function trapped(error: unknown) {
  if (error instanceof WebAssembly.RuntimeError) controlRefuse("lub ended");
}
window.addEventListener("error", (e) => trapped(e.error));
window.addEventListener("unhandledrejection", (e) => trapped(e.reason));
