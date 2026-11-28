// Inserted into the player page before its scripts run (tests/lub-test/Tests/Web.cs).
// Script inserted first into every page.
// wasm print / printErr (relayLog in player/main.ts) is postMessaged to itself in a top-level page, so it is received and buffered.
// Receives the WebGPU device, buffers validation errors, and counts GPUBuffer / GPUTexture destroys.
window.__lub = {
  log: [],
  gpuErrors: [],
  device: null,
  destroyed: { buffer: 0, texture: 0 },
};
window.addEventListener("message", (e) => {
  if (e.data?.type === "log") window.__lub.log.push(String(e.data.msg));
});
const requestDevice = GPUAdapter.prototype.requestDevice;
GPUAdapter.prototype.requestDevice = async function (...args) {
  const device = await requestDevice.apply(this, args);
  window.__lub.device = device;
  device.addEventListener("uncapturederror", (e) =>
    window.__lub.gpuErrors.push(String(e.error?.message ?? e.error)),
  );
  return device;
};
for (const [cls, key] of [
  ["GPUBuffer", "buffer"],
  ["GPUTexture", "texture"],
]) {
  const destroy = globalThis[cls].prototype.destroy;
  globalThis[cls].prototype.destroy = function (...args) {
    window.__lub.destroyed[key]++;
    return destroy.apply(this, args);
  };
}
