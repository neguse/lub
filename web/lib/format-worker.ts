// Worker that formats C# (format.ts). The .NET of the formatter (src/tcs-format) stays in this worker and takes the requests in order.
import type { FormatRequest } from "./format";

const ASSETS = import.meta.env.BASE_URL + "format/";

let formatter: Promise<any> | null = null;

async function start(): Promise<any> {
  const { dotnet } = await import(/* @vite-ignore */ ASSETS + "dotnet.js");
  const { getAssemblyExports, getConfig } = await dotnet.create();
  return (await getAssemblyExports(getConfig().mainAssemblyName)).Formatter;
}

let queue = Promise.resolve();
// Not onmessage: dotnet.js takes a worker that has set it at import time for one of its own, and create() never ends.
self.addEventListener("message", ({ data }: MessageEvent<FormatRequest>) => {
  queue = queue.then(async () => {
    const { id, text, width } = data;
    let running;
    try {
      running = await (formatter ??= start());
    } catch (error) {
      // .NET starts once in a worker, so format.ts makes a new one
      self.postMessage({ id, error: String(error), fatal: true });
      return;
    }
    try {
      self.postMessage({ id, result: running.Format(text, width) });
    } catch (error) {
      self.postMessage({ id, error: (error as Error)?.stack ?? String(error) });
    }
  });
});
