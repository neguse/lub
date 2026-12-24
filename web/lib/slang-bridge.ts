// Loads @shader-slang/slang-wasm (vendored at /public/slang/) and exposes
// window.slangCompile so the C side's EM_JS bridge can drive it.
//
// Contract (defined in src/shader.cpp):
//   window.slangCompile(src: string, entry: string, stage: 0|1|2)
//     => {wgsl: string, reflectJson: string} | {error: string}
//   It must return synchronously: the wasm side calls it from inside a frame
//   and cannot wait. Only loading slang-wasm is async, so initSlang() has to
//   finish before lub.js starts.
//   stage: 0 = vertex, 1 = fragment, 2 = compute
//   wgsl is Slang's raw output; the C side fixes up bind groups and storage
//   access, as it does for WGSL from native Slang.
//
// We pin to the GitHub release shipped via `web/scripts/fetch-slang-wasm.sh`.
// The package isn't on npm — slang-playground vendors the same release.
//
// Slang stage codes match SlangCompiler.SLANG_STAGE_* in slang-playground:
//   1 = vertex, 5 = fragment, 6 = compute.
//
// API discovery notes (from interface.d.ts shipped in the release zip):
//   - default export is `MainModuleFactory(options?) => Promise<MainModule>`.
//   - MainModule.createGlobalSession() => GlobalSession
//   - MainModule.getCompileTargets() => [{name: "WGSL"|"SPIRV"|..., value: int}]
//   - globalSession.createSession(targetValueNumber) => Session
//   - session.loadModuleFromSource(src, modName, path) => Module
//   - module.findAndCheckEntryPoint(name, stage) => EntryPoint
//   - session.createCompositeComponentType([module, entryPoint]) => ComponentType
//   - composite.link() => ComponentType (linked program)
//   - linked.getEntryPointCode(0, 0) => string (WGSL code)
//   - linked.getLayout(0).toJsonObject() => reflection object
//
// Locator policy: we use the WASM file co-located with slang-wasm.js by
// pointing Emscripten's `locateFile` at <base>slang/. The .wasm sits
// next to the .js in /slang/. Without this, Emscripten's default resolver looks
// for slang-wasm.wasm relative to the page (player.html) which would
// 404.

type StageCode = 0 | 1 | 2;

// Slang's internal stage enum (matches slang.h SLANG_STAGE_*).
const SLANG_STAGE_VERTEX = 1;
const SLANG_STAGE_FRAGMENT = 5;
const SLANG_STAGE_COMPUTE = 6;

function stageToSlang(stage: StageCode): number {
  switch (stage) {
    case 0:
      return SLANG_STAGE_VERTEX;
    case 1:
      return SLANG_STAGE_FRAGMENT;
    case 2:
      return SLANG_STAGE_COMPUTE;
    default:
      throw new Error(`unknown stage code ${stage}`);
  }
}

// MainModule is loaded lazily so missing files (forgot to run fetch script)
// don't crash module evaluation. Errors surface through window.slangCompile's
// {error} response and reach the user as a Slang diagnostic.
let slangModulePromise: Promise<any> | null = null;
let globalSession: any = null;
let wgslTarget: number = -1;

async function loadSlangModule(): Promise<any> {
  if (slangModulePromise) return slangModulePromise;
  slangModulePromise = (async () => {
    // Dynamic import keeps slang-wasm.js out of the main editor bundle and
    // skips Rollup's static-import resolver entirely. We sneak the URL
    // through `new Function` so Vite/Rollup never see it as an `import`
    // expression at build time. At runtime the browser loads it from the
    // vendored copy in /public/slang/ (served under the site's base path).
    const slangDir = import.meta.env.BASE_URL + "slang/";
    const importer = new Function("u", "return import(u)");
    const mod = (await importer(slangDir + "slang-wasm.js")) as any;
    const factory = mod.default;
    if (typeof factory !== "function") {
      throw new Error("slang-wasm.js did not provide a default Module factory");
    }
    const main = await factory({
      // emscripten locator: maps slang-wasm.wasm -> <base>slang/slang-wasm.wasm.
      // Without this it would default to a path relative to the HTML doc.
      locateFile: (path: string) => {
        if (path.endsWith(".wasm")) return slangDir + path;
        return path;
      },
    });
    return main;
  })();
  return slangModulePromise;
}

export async function initSlang(): Promise<void> {
  const main = await loadSlangModule();
  (window as any).slangCompile = (
    src: string,
    entry: string,
    stage: StageCode,
  ) => {
    if (!globalSession) {
      const err = openGlobalSession(main);
      if (err) return { error: err };
    }
    return compileOne(main, src, entry, stage);
  };
}

// The global session is opened at the first compile, not at load: opening it
// takes a while, and a game that never compiles a shader does not pay for it.
function openGlobalSession(main: any): string | null {
  globalSession = main.createGlobalSession();
  if (!globalSession) {
    const err = main.getLastError?.();
    return "Slang createGlobalSession failed: " + (err?.message ?? "<unknown>");
  }
  // Look up the integer code for "WGSL" once and cache it.
  const targets = main.getCompileTargets() as { name: string; value: number }[];
  for (const t of targets) {
    if (t.name === "WGSL") {
      wgslTarget = t.value;
      break;
    }
  }
  if (wgslTarget < 0)
    return (
      "Slang has no WGSL target (targets: " +
      targets.map((t) => t.name).join(",") +
      ")"
    );
  return null;
}

function compileOne(
  main: any,
  src: string,
  entry: string,
  stage: StageCode,
): { wgsl: string; reflectJson: string } | { error: string } {
  // The session owns everything that comes out of it (module, entry point,
  // composite, linked program, layout), and deleting it frees all of that.
  // Only the session may be deleted: slang-wasm hands the layout out as a plain
  // pointer into the session, so a delete of the layout frees memory that the
  // session frees again, and the runtime aborts.
  let session: any = null;
  try {
    session = globalSession.createSession(wgslTarget);
    if (!session) {
      const err = main.getLastError?.();
      return {
        error: "createSession failed: " + (err?.message ?? "<unknown>"),
      };
    }
    const userModule = session.loadModuleFromSource(src, "user", "user.slang");
    if (!userModule) {
      const err = main.getLastError?.();
      return {
        error: "loadModuleFromSource failed: " + (err?.message ?? "<unknown>"),
      };
    }
    const slangStage = stageToSlang(stage);
    const entryPoint = userModule.findAndCheckEntryPoint(entry, slangStage);
    if (!entryPoint) {
      const err = main.getLastError?.();
      return {
        error:
          "findAndCheckEntryPoint(" +
          entry +
          ") failed: " +
          (err?.message ?? "<unknown>"),
      };
    }
    const composite = session.createCompositeComponentType([
      userModule,
      entryPoint,
    ]);
    if (!composite) {
      const err = main.getLastError?.();
      return {
        error:
          "createCompositeComponentType failed: " +
          (err?.message ?? "<unknown>"),
      };
    }
    const linked = composite.link();
    if (!linked) {
      const err = main.getLastError?.();
      return { error: "link failed: " + (err?.message ?? "<unknown>") };
    }
    // getEntryPointCode(entryPointIndex=0, targetIndex=0). With a single-entry
    // composite, index 0 always corresponds to the entry we just added.
    const wgsl: string = linked.getEntryPointCode(0, 0);
    if (!wgsl || wgsl === "Error" || wgsl.length === 0) {
      const err = main.getLastError?.();
      return {
        error:
          "getEntryPointCode returned empty: " + (err?.message ?? "<unknown>"),
      };
    }
    let reflectObj: any = {};
    try {
      const layout = linked.getLayout(0);
      if (layout) reflectObj = layout.toJsonObject() ?? {};
    } catch (e) {
      // Reflection failure is non-fatal — we still got WGSL. The reflection
      // mapper degrades gracefully on missing fields.
      console.warn("[slang-bridge] reflection extraction threw:", e);
    }
    const reflectJson = JSON.stringify(reflectObj);
    // Debug: dump each compile's WGSL + reflection so a maintainer can see
    // the schema in the browser console. Toggle via the URL hash.
    if (location.hash.includes("debug-slang")) {
      console.log("[slang-bridge] WGSL for", entry, "\n", wgsl);
      console.log("[slang-bridge] reflection for", entry, "\n", reflectJson);
    }
    return { wgsl, reflectJson };
  } catch (e: any) {
    return { error: "slangCompile threw: " + (e?.message ?? String(e)) };
  } finally {
    session?.delete();
  }
}
