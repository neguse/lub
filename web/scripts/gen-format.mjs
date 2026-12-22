// Builds the formatter of the site (src/tcs-format: CSharpier as WebAssembly) into web/format-assets/, which the site serves as /format (vite.config.ts).
//   node web/scripts/gen-format.mjs
// Needs the .NET SDK and its workload wasm-tools. Not in public/, because Vite does not let a script import from there.
import { cpSync, readdirSync, rmSync, statSync } from "node:fs";
import { join } from "node:path";
import { execFileSync } from "node:child_process";

const WEB = join(import.meta.dirname, "..");
const PROJECT = join(WEB, "..", "src", "tcs-format");
const PUBLISHED = join(WEB, "..", "build-format");
const OUT = join(WEB, "format-assets");
// Cloudflare Assets, which serves the site, takes no larger file
const LARGEST = 25 * 1024 * 1024;

rmSync(PUBLISHED, { recursive: true, force: true });
execFileSync(
  "dotnet",
  ["publish", PROJECT, "-c", "Release", "-nologo", "-o", PUBLISHED],
  { stdio: "inherit" },
);

rmSync(OUT, { recursive: true, force: true });
cpSync(join(PUBLISHED, "wwwroot", "_framework"), OUT, { recursive: true });
let bytes = 0;
for (const name of readdirSync(OUT)) {
  const { size } = statSync(join(OUT, name));
  if (size > LARGEST) throw new Error(`${name} is too large: ${size} bytes`);
  bytes += size;
}
console.log(`${OUT}: ${(bytes / 1048576).toFixed(1)} MB`);
