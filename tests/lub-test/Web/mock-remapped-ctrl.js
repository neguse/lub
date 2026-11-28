// Inserted into the player page before its scripts run (tests/lub-test/Tests/Web.cs).
// Keys for TestKeyMods.
// As in an environment where CapsLock is mapped to Ctrl, sends a keydown with key "Control" and code "CapsLock", then presses and releases "s" while holding Ctrl.
// Events sent before the player sets up its listener on window are not delivered, so they are sent every frame until the test ends.
const send = (type, key, code, ctrl) =>
  window.dispatchEvent(
    new KeyboardEvent(type, {
      key,
      code,
      ctrlKey: ctrl,
      bubbles: true,
      cancelable: true,
    }),
  );
const press = () => {
  send("keydown", "Control", "CapsLock", true);
  send("keydown", "s", "KeyS", true);
  send("keyup", "s", "KeyS", true);
  send("keyup", "Control", "CapsLock", false);
  requestAnimationFrame(press);
};
requestAnimationFrame(press);
