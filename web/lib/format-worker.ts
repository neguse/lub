// Worker that formats C# (format.ts). The .NET of the formatter (src/tcs-format) stays in this worker and takes the requests in order.
import type { FormatRequest } from "./format";

const ASSETS = import.meta.env.BASE_URL + "format/";

type Part = { name: string; integrity: string };

// A file that web/scripts/gen-format.mjs has cut, put together again as it arrives
async function fetchParts(parts: Part[]): Promise<Response> {
  const responses = await Promise.all(
    parts.map(async ({ name, integrity }) => {
      const response = await fetch(ASSETS + name, { integrity });
      if (!response.ok) throw new Error(`fetch ${name} -> ${response.status}`);
      return response;
    }),
  );
  const whole = new Blob(
    await Promise.all(responses.map((response) => response.blob())),
    { type: "application/wasm" },
  );
  return new Response(whole);
}

let formatter: Promise<any> | null = null;

async function start(): Promise<any> {
  const [{ dotnet }, parts] = await Promise.all([
    import(/* @vite-ignore */ ASSETS + "dotnet.js"),
    fetch(ASSETS + "parts.json").then((response) => {
      if (!response.ok)
        throw new Error(
          `fetch parts.json -> ${response.status}; run npm run gen-format`,
        );
      return response.json() as Promise<Record<string, Part[]>>;
    }),
  ]);
  const { getAssemblyExports, getConfig } = await dotnet
    .withResourceLoader((_type: string, name: string) =>
      parts[name] ? fetchParts(parts[name]) : undefined,
    )
    .create();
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
