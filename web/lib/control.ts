// --control in a page: window.lubControl is the program's end of the protocol, as stdin and stdout are on native (docs/manual/11-export-and-run.md).
// send(line) gives lub one command line, and resolves with the lines lub writes from the answer before it up to its answer (the last one):
// the events of the frames it ran, then the answer. Lines lub writes before the first answer (those of Init) come with the first command.
// One answer comes per line, in order, so the page matches answers to commands by order.
// send may be called at any time: lines wait here until lub takes them, at the start of the next iteration of its frame loop.
// So a run of N frames is answered after N animation frames at least.
// Once lub ended, every send without an answer and every later send rejects: the first with the lines lub wrote after its last answer, as on native,
// where a program reads them from stdout before its end.

declare global {
  interface Window {
    lubControl?: { send(line: string): Promise<string[]> };
  }
}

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
// Why sends reject (lub was started without --control, or it ended), once they do
let controlRefused: string | null = null;

// Module.onControlLine: a line that lub wrote
export function controlLine(line: string) {
  if (controlRefused) return;
  controlLines.push(line);
  if (!line.startsWith('{"ok":')) return;
  controlTaken--;
  controlSends.shift()!.resolve(controlLines.splice(0));
}

// From here on every send rejects, those without an answer first. The first why stays
export function controlRefuse(why: string) {
  if (controlRefused) return;
  controlRefused = why;
  controlTaken = 0;
  for (const send of controlSends.splice(0)) send.reject(controlRefusal());
}

export function controlIsRefused(): boolean {
  return controlRefused !== null;
}

// The error of a send refused: the first takes the lines lub wrote after its last answer
function controlRefusal(): Error {
  return Object.assign(new Error(controlRefused!), {
    lines: controlLines.splice(0),
  });
}

// Module.preMainLoop: at the start of each iteration of lub's frame loop, gives lub the lines it has not taken, in order.
// Each line goes as its UTF-8 bytes with their length, so a U+0000 in it reaches lub as on stdin.
// The bytes are copied into lub's heap, not onto its stack (ccall's "array"): the stack is 1 MB, and a longer line would overrun it.
// A line lub has no memory for never reaches it: that send alone rejects, and the answers of the others keep their order.
// An error out of lub here is one out of the iteration: the loop stops, and so lub has ended (./start.ts).
const encoder = new TextEncoder();
export function controlGive(M: any) {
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
