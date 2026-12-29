// The WebGPU device that lub draws with.
// The browser gives it asynchronously and lub asks for it synchronously, so a page makes it before it starts lub (Module.preinitializedWebGPUDevice).
// Every page that `lub export web` writes has this file in it (src/export_web.c), so it is plain JavaScript that imports nothing.

const FEATURES = [
  "depth32float-stencil8", // The depth of the screen (wg_recreate_depth in src/backend_webgpu.c). Without it no frame is drawn
  "float32-filterable", // Linear filtering of float textures
  "timestamp-query", // GPU pass times
];

export async function makeDevice() {
  if (!navigator.gpu) throw new Error("this browser has no WebGPU");
  const adapter = await navigator.gpu.requestAdapter();
  if (!adapter) throw new Error("no WebGPU adapter");
  return adapter.requestDevice({
    requiredFeatures: FEATURES.filter((f) => adapter.features.has(f)),
  });
}
