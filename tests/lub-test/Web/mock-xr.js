// Inserted into the player page before its scripts run (tests/lub-test/Tests/Web.cs).
// XR session for TestXrCapture and TestXrColors.
// Puts lubXR on the Emscripten Module from the start, so the XR path is used from player startup.
// One eye is 32x64, and the 64x64 canvas the page sets is both eyes side by side.
const transform = {
  position: { x: 0, y: 0, z: 0 },
  orientation: { x: 0, y: 0, z: 0, w: 1 },
  inverse: { matrix: [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1] },
};
const view = {
  transform,
  projectionMatrix: [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1],
};
const lubXR = {
  views: [view, view],
  width: 32,
  height: 64,
  focused: true,
  inputs: [null, null],
  rendered: false,
};
let module;
Object.defineProperty(window, "Module", {
  configurable: true,
  get: () => module,
  set(value) {
    module = value;
    module.lubXR = lubXR;
  },
});
