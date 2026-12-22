// Formats C# with CSharpier, which runs as .NET wasm in a worker of its own (format-worker.ts).
// If the worker dies, the requests that wait fail, and the next request starts a new one.

export type FormatRequest = { id: number; text: string; width: number };

let worker: Worker | null = null;
let nextId = 0;
const waiting = new Map<
  number,
  { resolve: (text: string) => void; reject: (error: Error) => void }
>();

function ensure(): Worker {
  if (worker) return worker;
  const current = new Worker(new URL("./format-worker.ts", import.meta.url), {
    type: "module",
  });
  worker = current;
  const fail = (error: Error) => {
    if (worker !== current) return;
    current.terminate();
    worker = null;
    for (const request of waiting.values()) request.reject(error);
    waiting.clear();
  };
  current.onmessage = ({ data }) => {
    if (data.fatal) {
      fail(new Error(data.error));
      return;
    }
    const request = waiting.get(data.id);
    if (!request) return;
    waiting.delete(data.id);
    if (data.error) request.reject(new Error(data.error));
    else request.resolve(data.result);
  };
  current.onerror = () => fail(new Error("the C# formatter worker failed"));
  return current;
}

/** C# in lines of at most width columns. Text with a syntax error comes back as it was. */
export function formatCs(text: string, width: number): Promise<string> {
  const current = ensure();
  const id = ++nextId;
  return new Promise<string>((resolve, reject) => {
    waiting.set(id, { resolve, reject });
    current.postMessage({ id, text, width } satisfies FormatRequest);
  });
}
