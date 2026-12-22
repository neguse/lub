// Inserted into the entry page before its scripts run (tests/lub-test/Tests/WebXr.cs).
// A headset with two controllers for lider, which the test moves through window.headset.
// start() puts it on the Emscripten Module and end() takes it away, as web/xr.mjs does with a session. Each eye is half of the canvas of the page.
// Positions are in meters in the space of the session: +X right, +Y up, -Z forward. Hand 0 is the left one, hand 1 the right one.
const EYES_APART = 0.063;
// Tangents of the angles that an eye sees: more to its outer side than toward the nose
const OUTER = 1;
const INNER = 0.8;

const rotate = (q, v) => {
  const x = q.y * v.z - q.z * v.y,
    y = q.z * v.x - q.x * v.z,
    z = q.x * v.y - q.y * v.x;
  return {
    x: v.x + 2 * (q.w * x + q.y * z - q.z * y),
    y: v.y + 2 * (q.w * y + q.z * x - q.x * z),
    z: v.z + 2 * (q.w * z + q.x * y - q.y * x),
  };
};
// The orientation that looks along yaw (to the right) and pitch (up)
const facing = (yaw, pitch) => {
  const [sy, cy, sp, cp] = [
    Math.sin(-yaw / 2),
    Math.cos(-yaw / 2),
    Math.sin(pitch / 2),
    Math.cos(pitch / 2),
  ];
  return { x: cy * sp, y: sy * cp, z: -sy * sp, w: cy * cp };
};
// The matrix (column by column) from the space of the session to that of a pose
const inverse = (position, q) => {
  const back = { x: -q.x, y: -q.y, z: -q.z, w: q.w };
  const at = rotate(back, position);
  return [
    ...[
      { x: 1, y: 0, z: 0 },
      { x: 0, y: 1, z: 0 },
      { x: 0, y: 0, z: 1 },
    ].flatMap((axis) => {
      const v = rotate(back, axis);
      return [v.x, v.y, v.z, 0];
    }),
    -at.x,
    -at.y,
    -at.z,
    1,
  ];
};

const canvas = () => document.getElementById("canvas");
const head = {
  position: { x: 0, y: 1.6, z: 0 },
  orientation: facing(0, 0),
};

function view(side) {
  const { width, height } = canvas();
  const [left, right] = side < 0 ? [-OUTER, INNER] : [-INNER, OUTER];
  // A pixel is a square
  const up = ((right - left) / 2) * (height / (width / 2));
  const to = rotate(head.orientation, {
    x: (side * EYES_APART) / 2,
    y: 0,
    z: 0,
  });
  const position = {
    x: head.position.x + to.x,
    y: head.position.y + to.y,
    z: head.position.z + to.z,
  };
  return {
    transform: {
      position,
      orientation: head.orientation,
      inverse: { matrix: inverse(position, head.orientation) },
    },
    // The engine makes the depth itself
    projectionMatrix: [
      ...[2 / (right - left), 0, 0, 0],
      ...[0, 1 / up, 0, 0],
      ...[(right + left) / (right - left), 0, -1, -1],
      ...[0, 0, -0.1, 0],
    ],
  };
}

const hand = (side) => {
  const position = { x: side * 0.2, y: 1.3, z: -0.25 };
  const pose = { position, orientation: facing(0, 0) };
  return {
    // Where the hand is, also while its pose is lost
    position,
    active: true,
    stickX: 0,
    stickY: 0,
    trigger: 0,
    grip: 0,
    primary: false,
    secondary: false,
    menu: false,
    stickClick: false,
    aimPose: pose,
    gripPose: pose,
  };
};

let module;
let session = null;
// Frames in which both eyes were drawn
let frames = 0;
const hands = [hand(-1), hand(1)];
const headset = {
  head,
  hands,
  start() {
    session = {
      views: [view(-1), view(1)],
      width: canvas().width / 2,
      height: canvas().height,
      focused: true,
      inputs: hands,
      // The engine sets it in every frame
      set rendered(both) {
        if (both) frames++;
      },
    };
    module.lubXR = session;
  },
  end() {
    session = module.lubXR = null;
  },
  frames: () => frames,
  // Turns the head
  look(yaw, pitch = 0) {
    head.orientation = facing(yaw, pitch);
    session.views = [view(-1), view(1)];
  },
  // Points a hand at a point
  aim(index, at) {
    const { position } = hands[index];
    const [x, y, z] = [at.x - position.x, at.y - position.y, at.z - position.z];
    const pose = {
      position,
      orientation: facing(Math.atan2(x, -z), Math.atan2(y, Math.hypot(x, z))),
    };
    hands[index].aimPose = hands[index].gripPose = pose;
  },
  // Holds both hands farther apart by meters, without turning them, until they aim again
  spread(meters) {
    for (const [index, side] of [-1, 1].entries()) {
      const { position, gripPose } = hands[index];
      const at = { ...position, x: position.x + (side * meters) / 2 };
      hands[index].gripPose = { ...gripPose, position: at };
    }
  },
  // A controller that is held but not seen has no pose
  lose(index) {
    hands[index].aimPose = hands[index].gripPose = null;
  },
  // Pulls or pushes what the engine reads of a hand (trigger, grip, stickX, stickY, primary, secondary, ...)
  set(index, values) {
    Object.assign(hands[index], values);
  },
  // The point that both eyes see at these places of their pictures (x to the right and y down, 0 to 1)
  pointOf(left, right) {
    const [l, r] = [
      left.x * (OUTER + INNER) - OUTER,
      right.x * (OUTER + INNER) - INNER,
    ];
    const far = EYES_APART / (l - r);
    const up = 1 / session.views[0].projectionMatrix[5];
    const to = rotate(head.orientation, {
      x: (far * (l + r)) / 2,
      y: far * up * (1 - left.y - right.y),
      z: -far,
    });
    return {
      x: head.position.x + to.x,
      y: head.position.y + to.y,
      z: head.position.z + to.z,
    };
  },
};
window.headset = headset;
Object.defineProperty(window, "Module", {
  configurable: true,
  get: () => module,
  set(value) {
    module = value;
    // lider then tells which file has the focus and where the cursor is seen
    module.arguments?.push("--caret-log");
  },
});
