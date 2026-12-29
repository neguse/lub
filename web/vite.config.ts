import { defineConfig } from "vite";
import { execFileSync } from "node:child_process";
import {
  readFileSync,
  existsSync,
  cpSync,
  mkdirSync,
  mkdtempSync,
  readdirSync,
  rmSync,
  writeFileSync,
} from "node:fs";
import { tmpdir } from "node:os";
import { resolve, extname, sep, basename, dirname } from "node:path";

// dotnet build output (bin/obj) and compile output (.lub) are not included in the deployed files
const ARTIFACT_DIRS = new Set(["bin", "obj", ".lub"]);

// Inventory of sample files (sample-assets.json).
// The runtime's Io reads only files in MEMFS, so the player page (player/main.ts) and the entry page that opens samples (lider/main.ts) place them into MEMFS before startup.
//   sources: the sample's .csproj and .cs
//   samples: the other files under samples/<name>/, which the sample may read
function listFiles(
  dir: string,
  rel: string,
  keep: (name: string) => boolean,
  out: string[],
) {
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    if (e.name.startsWith(".") || ARTIFACT_DIRS.has(e.name)) continue;
    const r = `${rel}/${e.name}`;
    if (e.isDirectory()) listFiles(resolve(dir, e.name), r, keep, out);
    else if (keep(e.name)) out.push(r);
  }
  return out;
}

const isSource = (name: string) => /\.(cs|csproj)$/.test(name);
const isAsset = (name: string) => !isSource(name);

function sampleAssets(): string {
  const root = resolve(import.meta.dirname, "../samples");
  const samples: Record<string, string[]> = {};
  const sources: Record<string, string[]> = {};
  for (const e of readdirSync(root, { withFileTypes: true })) {
    if (!e.isDirectory()) continue;
    const dir = resolve(root, e.name);
    samples[e.name] = listFiles(dir, `samples/${e.name}`, isAsset, []);
    sources[e.name] = listFiles(dir, `samples/${e.name}`, isSource, []);
  }
  return JSON.stringify({ samples, sources });
}

// Files the entry page (index.html; lider/main.ts) places in MEMFS (paths from lider/): the game examples used as project templates.
// lider itself is in the editor (wasm/edit/lub.{js,wasm}, lub_edit of the lub wasm build).
const LIDER_ROOT = resolve(import.meta.dirname, "../lider");
const LIDER_TREE = [
  "samples/flappy/*.csproj",
  "samples/flappy/*.cs",
  "samples/empty/*.cs",
];
// The font the entry page gives a gist's game that has none (the game reads it by relative path), fetched only then
const LIDER_FONT = "src/data/UDEVGothic-Regular.ttf";

function liderTree(): string[] {
  const out: string[] = [];
  for (const pattern of LIDER_TREE) {
    const dir = dirname(pattern);
    const name = basename(pattern);
    if (!name.startsWith("*")) {
      out.push(pattern);
      continue;
    }
    for (const e of readdirSync(resolve(LIDER_ROOT, dir)).sort())
      if (e.endsWith(name.slice(1))) out.push(`${dir}/${e}`);
  }
  return out;
}

// The page of the introduction (<base>intro/): a deck of slides that is itself a lub game (intro/), as `lub export web` writes it, in one file.
// The Release build of lub writes it, where the tests look for it, too (tests/lub-test/Site.cs).
const LUB = resolve(
  import.meta.dirname,
  "..",
  process.platform === "win32"
    ? "build-release/lub.exe"
    : process.platform === "darwin"
      ? "build-mac/lub"
      : "build-release-linux/lub",
);

function introPage(): string {
  const project = resolve(import.meta.dirname, "intro/Intro.csproj");
  const out = mkdtempSync(resolve(tmpdir(), "lub-intro-"));
  try {
    execFileSync(LUB, ["export", "web", project, "-o", out], {
      stdio: "inherit",
    });
    // lub names the page after the project
    return readFileSync(resolve(out, "index.html"), "utf-8").replace(
      "<title>Intro</title>",
      "<title>lub in Motion</title>",
    );
  } finally {
    rmSync(out, { recursive: true });
  }
}

export default defineConfig({
  publicDir: "public",
  // The 3 pages index (the entry that runs lider) / player / docs, and lider.html, which redirects the old lider page URL to index.
  // The introduction is not among them: lub makes that page, and vite only puts it in its place.
  // Missing paths return 404 instead of the SPA fallback 200 (index.html).
  // This matches the behavior of the deployment target (Cloudflare assets), so the strict 404 of web verify can catch wrong paths inside base.
  appType: "mpa",
  server: { fs: { allow: [".."] } },
  build: {
    outDir: "dist",
    // Keeps the page script loadable even in browsers without WebGPU so it can report that it is unavailable (vite's default target can be newer than old Safari)
    target: "es2020",
    rollupOptions: {
      // Bundles scripts per HTML entry (if not specified, only index.html is built)
      input: {
        main: resolve(import.meta.dirname, "index.html"),
        player: resolve(import.meta.dirname, "player.html"),
        docs: resolve(import.meta.dirname, "docs.html"),
        lider: resolve(import.meta.dirname, "lider.html"),
      },
    },
  },
  plugins: [
    {
      name: "serve-samples-and-wasm",
      configureServer(server) {
        const textExts = new Set([
          ".cs",
          ".slang",
          ".txt",
          ".glsl",
          ".wgsl",
          ".json",
        ]);
        function serveDir(prefix: string, baseDir: string) {
          server.middlewares.use(prefix, (req, res, next) => {
            // vite's dynamic import appends ?import, so the query is dropped
            const urlPath = (req.url || "").split("?")[0];
            const filePath = resolve(baseDir, urlPath.slice(1));
            // Path traversal guard: filePath must be inside baseDir.
            if (!filePath.startsWith(baseDir + sep) && filePath !== baseDir)
              return next();
            if (!existsSync(filePath)) return next();
            const ext = extname(filePath).toLowerCase();
            if (textExts.has(ext)) {
              res.setHeader("Content-Type", "text/plain; charset=utf-8");
              res.end(readFileSync(filePath, "utf-8"));
            } else if (ext === ".wasm") {
              res.setHeader("Content-Type", "application/wasm");
              res.end(readFileSync(filePath));
            } else if (ext === ".js" || ext === ".mjs") {
              res.setHeader("Content-Type", "application/javascript");
              res.end(readFileSync(filePath));
            } else {
              res.setHeader("Content-Type", "application/octet-stream");
              res.end(readFileSync(filePath));
            }
          });
        }
        // Serves at the same URLs as build (<base>samples/ etc.) even with --base.
        const base = server.config.base;
        server.middlewares.use(base + "sample-assets.json", (_req, res) => {
          res.setHeader("Content-Type", "application/json");
          res.end(sampleAssets());
        });
        serveDir(base + "samples", resolve(import.meta.dirname, "../samples"));
        serveDir(base + "cs-lib", resolve(import.meta.dirname, "../cs-lib"));
        serveDir(base + "wasm", resolve(import.meta.dirname, "../build/wasm"));
        // Files of the entry page are returned as they are (the same bytes as the build copy)
        function serveFiles(prefix: string, files: () => Map<string, string>) {
          server.middlewares.use(prefix, (req, res, next) => {
            const file = files().get((req.url || "").split("?")[0].slice(1));
            if (!file || !existsSync(file)) return next();
            res.setHeader(
              "Content-Type",
              file.endsWith(".wasm")
                ? "application/wasm"
                : file.endsWith(".js")
                  ? "application/javascript"
                  : "application/octet-stream",
            );
            res.end(readFileSync(file));
          });
        }
        // Written anew for each request, so that a reload shows what was saved
        server.middlewares.use(base + "intro/", (req, res, next) => {
          if ((req.url || "").split("?")[0] !== "/") return next();
          res.setHeader("Content-Type", "text/html; charset=utf-8");
          res.end(introPage());
        });
        server.middlewares.use(base + "lider-fs.json", (_req, res) => {
          res.setHeader("Content-Type", "application/json");
          res.end(JSON.stringify(liderTree()));
        });
        serveFiles(
          base + "lider-fs",
          () =>
            new Map(
              [...liderTree(), LIDER_FONT].map((p) => [
                p,
                resolve(LIDER_ROOT, p),
              ]),
            ),
        );
      },
      closeBundle() {
        const noArtifacts = (src: string) => !ARTIFACT_DIRS.has(basename(src));
        cpSync("../samples", "dist/samples", {
          recursive: true,
          filter: noArtifacts,
        });
        writeFileSync("dist/sample-assets.json", sampleAssets());
        cpSync("../cs-lib", "dist/cs-lib", {
          recursive: true,
          filter: noArtifacts,
        });
        // tcs VM player, and the editor (lub with lider) of the entry page
        for (const dir of ["vm", "edit"]) {
          mkdirSync(`dist/wasm/${dir}`, { recursive: true });
          for (const f of ["lub.js", "lub.wasm"])
            cpSync(`../build/wasm/${dir}/${f}`, `dist/wasm/${dir}/${f}`);
        }
        // Entry page
        const tree = liderTree();
        for (const p of [...tree, LIDER_FONT]) {
          mkdirSync(dirname(`dist/lider-fs/${p}`), { recursive: true });
          cpSync(resolve(LIDER_ROOT, p), `dist/lider-fs/${p}`);
        }
        writeFileSync("dist/lider-fs.json", JSON.stringify(tree));
        mkdirSync("dist/intro");
        writeFileSync("dist/intro/index.html", introPage());
      },
    },
  ],
});
