// Inserted into the player page before its scripts run (tests/lub-test/Tests/Web.cs).
// Pad for TestGamepad.
// navigator.getGamepads returns one pad with the standard mapping (SDL picks up pads that already exist at init).
// 500ms after it is first read, tilts the left stick to the left and presses South, the right trigger, and D-pad up.
// SDL sends only inputs that changed from the values at connection, so they are changed after connecting.
// SDL rereads the state only when the timestamp changes, so the timestamp advances on every read.
let start = 0;
// As with the real Gamepad API, values do not change within a single getGamepads result.
navigator.getGamepads = () => {
  if (!start) start = performance.now();
  const moved = performance.now() - start > 500;
  return [
    {
      id: "lub verify pad",
      index: 0,
      connected: true,
      mapping: "standard",
      timestamp: performance.now(),
      axes: [moved ? -1 : 0, 0, 0, 0],
      buttons: Array.from({ length: 17 }, (_, i) => {
        const pressed = moved && (i === 0 || i === 7 || i === 12);
        return { pressed, touched: pressed, value: pressed ? 1 : 0 };
      }),
    },
    null,
    null,
    null,
  ];
};
