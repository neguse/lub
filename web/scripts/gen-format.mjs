// Builds the formatter of the site (src/tcs-format: CSharpier as WebAssembly) into web/format-assets/, which the site serves as /format (vite.config.ts).
//   node web/scripts/gen-format.mjs
// Needs the .NET SDK and its workload wasm-tools. Not in public/, because Vite does not let a script import from there.
import {
  copyFileSync,
  mkdirSync,
  readdirSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from "node:fs";
import { createHash } from "node:crypto";
import { join } from "node:path";
import { execFileSync } from "node:child_process";

const WEB = join(import.meta.dirname, "..");
const PROJECT = join(WEB, "..", "src", "tcs-format");
const PUBLISHED = join(WEB, "..", "build-format");
const OUT = join(WEB, "format-assets");
// No file that the server gets may be larger than 25 MiB (Cloudflare Assets)
const LARGEST = 25 * 1024 * 1024;
const PART = 8 * 1024 * 1024;

rmSync(PUBLISHED, { recursive: true, force: true });
execFileSync(
  "dotnet",
  ["publish", PROJECT, "-c", "Release", "-nologo", "-o", PUBLISHED],
  { stdio: "inherit" },
);

rmSync(OUT, { recursive: true, force: true });
mkdirSync(OUT, { recursive: true });
const framework = join(PUBLISHED, "wwwroot", "_framework");
// The files that are cut: name -> its parts in order, each with the hash that fetch checks
const parts = {};
let bytes = 0;
for (const name of readdirSync(framework)) {
  const content = readFileSync(join(framework, name));
  bytes += content.length;
  if (content.length <= LARGEST) {
    copyFileSync(join(framework, name), join(OUT, name));
    continue;
  }
  parts[name] = [];
  for (let at = 0; at < content.length; at += PART) {
    const part = content.subarray(at, at + PART);
    const hash = createHash("sha256").update(part).digest();
    const file = `${name}.${parts[name].length}.${hash.toString("hex").slice(0, 16)}.wasm`;
    writeFileSync(join(OUT, file), part);
    parts[name].push({
      name: file,
      integrity: `sha256-${hash.toString("base64")}`,
    });
  }
}
writeFileSync(join(OUT, "parts.json"), JSON.stringify(parts));
console.log(`${OUT}: ${(bytes / 1048576).toFixed(1)} MB`);
