// Site entry (index.html): runs lider in the browser.
// lider is in the editor, lub_edit of the lub wasm build (wasm/edit/lub.{js,wasm}), which the page starts as `lub edit <the project's .csproj> -- <lider's arguments>` (lider/src/Core/Options.cs).
// The game (project) is a directory with a .csproj in MEMFS, under HOME. lub builds it with the tcs inside of it.
// HOME is work/ to lider, so lider names the project, the drafts and the file to open by work/<path from HOME>.
// A .cs file that lider saves is formatted by the page before lub builds from it (formatSaves).
// Project files are copied to IndexedDB on every save, and the next open starts from there.
// Opening with ?gist=<gist id or URL> makes the files of the public gist the project and starts with only the game, without showing lider (F1 to edit).
// That project is copied to a per-gist key and is not written to the regular project.
// Opening with #sample=<sample name> makes the lub sample (samples/<name>) the project ("サンプル" in the menu).
// That project is also copied to a per-sample key.
// Opening with ?control starts lub with --control: no frame runs but by window.lubControl.send (../lib/control.ts).
import { unzipSync, zipSync } from "fflate";
import { controlRefuse } from "../lib/control";
import { initSlang } from "../lib/slang-bridge";
import { startLub } from "../lib/start";
import { formatCs } from "../lib/format";
import templateCsproj from "../../templates/game/Game.csproj?raw";

const BASE = import.meta.env.BASE_URL;
// Files placed in MEMFS (LIDER_TREE in vite.config.ts) and their list
const FS_URL = BASE + "lider-fs/";
const FS_LIST_URL = BASE + "lider-fs.json";
// List of lub sample files (sampleAssets in vite.config.ts)
const SAMPLES_URL = BASE + "sample-assets.json";
// The editor: lub with lider in it
const PLAYER_URL = BASE + "wasm/edit/";
// Where the page starts lider (its work/)
const HOME = "/lider";
// How lider names a path from HOME (the directory the page starts lider in)
const work = (p: string) => `work/${p}`;
// Location of the project being edited (path from HOME). Samples are placed in samples/<name>
let PROJECT_DIR = "project";
let GAME = `${HOME}/${PROJECT_DIR}`;
const DRAFTS_DIR = "drafts";
const DRAFTS = `${HOME}/${DRAFTS_DIR}`;
const FLAPPY = "samples/flappy/";
const EMPTY = "samples/empty/";
const POLL_MS = 50;
// Number of columns that fit in the window (leaving room on the right to show values)
const FORMAT_WIDTH = 88;
const DB_NAME = "lider";
const DB_STORE = "projects";
// Called without authentication, so the number of calls per IP per hour is limited
const GIST_API = "https://api.github.com/gists";
// Text font, which the game reads by relative path (given to a gist's game that has none)
const FONT = "UDEVGothic-Regular.ttf";
const FONT_URL = FS_URL + "src/data/" + FONT;

type Files = Map<string, Uint8Array>;

// IndexedDB keys the project and drafts are copied to
type Keys = { project: string; drafts: string };
const OWN: Keys = { project: "current", drafts: "drafts" };

function gistKeys(id: string): Keys {
  return { project: `gist:${id}`, drafts: `gist:${id}:drafts` };
}

function sampleKeys(name: string): Keys {
  return { project: `sample:${name}`, drafts: `sample:${name}:drafts` };
}

// sample-assets.json: the program (sources) and the data (samples) of each sample. Paths are from the lub root
type SampleList = {
  samples: Record<string, string[]>;
  sources: Record<string, string[]>;
};

let sampleList: Promise<SampleList> | null = null;

function fetchSampleList(): Promise<SampleList> {
  if (!sampleList)
    sampleList = fetch(SAMPLES_URL).then(async (r) => {
      if (!r.ok) throw new Error(`fetch ${SAMPLES_URL} -> ${r.status}`);
      return r.json();
    });
  return sampleList;
}

// Names of the samples (in name order)
async function sampleNames(): Promise<string[]> {
  const list = await fetchSampleList();
  return Object.keys(list.sources)
    .filter((n) => list.sources[n].length > 0)
    .sort();
}

// Files of a sample. Paths are from the sample directory
async function fetchSample(name: string): Promise<Files> {
  const list = await fetchSampleList();
  if (!list.sources[name]?.length)
    throw new Error(
      `sample error: サンプル ${name} がありません (#sample= に渡せる名前: ${(await sampleNames()).join(", ")})`,
    );
  const prefix = `samples/${name}/`;
  const got = await Promise.all(
    [...list.sources[name], ...list.samples[name]].map(
      async (p): Promise<[string, Uint8Array]> => [
        p.slice(prefix.length),
        await fetchBytes(BASE + p),
      ],
    ),
  );
  return new Map(got);
}

let leaving = false;

const canvas = document.getElementById("canvas") as HTMLCanvasElement;
const status = document.getElementById("status")!;

let idleTimer = 0;

function say(text: string) {
  status.textContent = text;
  // If there is no problem, clears it after it has had time to be read
  status.classList.remove("idle");
  clearTimeout(idleTimer);
  if (!text.includes("error"))
    idleTimer = setTimeout(() => status.classList.add("idle"), 2500);
  console.log("[lider]", text);
}

function fail(text: string): never {
  status.classList.add("error");
  say(text);
  throw new Error(text);
}

function isSource(path: string) {
  return path.endsWith(".cs") && !path.endsWith(".ref.cs");
}

async function fetchBytes(url: string): Promise<Uint8Array> {
  const r = await fetch(url);
  if (!r.ok) throw new Error(`fetch ${url} -> ${r.status}`);
  return new Uint8Array(await r.arrayBuffer());
}

async function fetchTree(paths: string[]): Promise<Map<string, Uint8Array>> {
  const got = await Promise.all(
    paths.map(
      async (p): Promise<[string, Uint8Array]> => [
        p,
        await fetchBytes(FS_URL + p),
      ],
    ),
  );
  return new Map(got);
}

async function fetchList(): Promise<string[]> {
  const r = await fetch(FS_LIST_URL);
  if (!r.ok) throw new Error(`fetch ${FS_LIST_URL} -> ${r.status}`);
  return r.json();
}

function openDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const r = indexedDB.open(DB_NAME, 1);
    r.onupgradeneeded = () => r.result.createObjectStore(DB_STORE);
    r.onsuccess = () => resolve(r.result);
    r.onerror = () => reject(r.error);
  });
}

async function storeRequest<T>(
  mode: IDBTransactionMode,
  use: (s: IDBObjectStore) => IDBRequest<T>,
): Promise<T> {
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const r = use(db.transaction(DB_STORE, mode).objectStore(DB_STORE));
    r.onsuccess = () => resolve(r.result);
    r.onerror = () => reject(r.error);
  });
}

function loadFiles(key: string): Promise<Files | undefined> {
  return storeRequest("readonly", (s) => s.get(key));
}

function saveFiles(key: string, files: Files) {
  return storeRequest("readwrite", (s) => s.put(files, key));
}

// Whether a class of the project is a game: one that says `: IGame`
function hasGame(files: Files): boolean {
  const text = new TextDecoder();
  return [...files].some(
    ([p, b]) => isSource(p) && /\bIGame\b/.test(text.decode(b)),
  );
}

// The project's .csproj, which is at its top. A project without one gets that of the template (lub runs its only game, whatever the name)
function findProject(files: Files): string {
  const found = [...files.keys()].filter((p) => /^[^/]+\.csproj$/.test(p));
  if (found.length > 0) return found.sort()[0];
  files.set("Game.csproj", new TextEncoder().encode(templateCsproj));
  return "Game.csproj";
}

// The file to begin with: that of the game's class
function firstFile(files: Files, csproj: string): string {
  const named = csproj.replace(/\.csproj$/, ".cs");
  if (files.has(named)) return named;
  const sources = [...files.keys()].filter(isSource).sort();
  return (
    sources.find((p) => hasGame(new Map([[p, files.get(p)!]]))) ??
    sources[0] ??
    ""
  );
}

// The gist id from a ?gist= value (a gist id, or a URL like https://gist.github.com/<owner>/<id>). null if it cannot be parsed
function gistId(value: string): string | null {
  let id = value.trim();
  if (id.includes("/")) {
    let path: string;
    try {
      path = new URL(id.includes("://") ? id : `https://${id}`).pathname;
    } catch {
      return null;
    }
    // /<owner>/<id>/..., /<id>, the API's /gists/<id>
    const parts = path.split("/").filter((s) => s);
    id = (parts.length >= 2 ? parts[1] : parts[0]) ?? "";
  }
  id = id.replace(/\.git$/, "");
  return /^[0-9a-f]+$/i.test(id) ? id.toLowerCase() : null;
}

async function fetchGitHub(url: string): Promise<Response> {
  try {
    return await fetch(url);
  } catch (e: any) {
    throw new Error(`gist error: GitHub に繋がりません (${e?.message ?? e})`);
  }
}

// Files of a public gist (gist files have no dirs).
// The contents are in the API response, but large files that were cut off (truncated) are fetched from raw_url
async function fetchGist(id: string): Promise<Files> {
  const r = await fetchGitHub(`${GIST_API}/${id}`);
  if (r.status === 404)
    throw new Error(
      `gist error: gist ${id} が見つかりません (公開の gist の id か URL を ?gist= に渡してください)`,
    );
  if (!r.ok && r.headers.get("x-ratelimit-remaining") === "0") {
    const reset = new Date(
      Number(r.headers.get("x-ratelimit-reset")) * 1000,
    ).toLocaleTimeString();
    throw new Error(
      `gist error: GitHub の API を呼べる回数 (1 時間に ${r.headers.get("x-ratelimit-limit")} 回) を使い切りました。${reset} を過ぎてから開き直してください`,
    );
  }
  if (!r.ok)
    throw new Error(`gist error: gist ${id} を読めません (HTTP ${r.status})`);
  const gist: {
    files: Record<
      string,
      { content?: string; truncated?: boolean; raw_url: string }
    >;
  } = await r.json();
  const text = new TextEncoder();
  const files: Files = new Map(
    await Promise.all(
      Object.entries(gist.files).map(
        async ([name, f]): Promise<[string, Uint8Array]> => {
          if (!f.truncated) return [name, text.encode(f.content ?? "")];
          const raw = await fetchGitHub(f.raw_url);
          if (!raw.ok)
            throw new Error(
              `gist error: gist の ${name} を読めません (HTTP ${raw.status})`,
            );
          return [name, new Uint8Array(await raw.arrayBuffer())];
        },
      ),
    ),
  );
  if (!hasGame(files))
    throw new Error(
      `gist error: gist ${id} に IGame のクラスがありません (class Game : IGame のように書いたもの)`,
    );
  return files;
}

function projectPaths(project: Files) {
  return new Map([...project].map(([p, b]) => [`${PROJECT_DIR}/${p}`, b]));
}

function resizeCanvas() {
  const ratio = window.devicePixelRatio || 1;
  canvas.width = Math.floor(canvas.clientWidth * ratio);
  canvas.height = Math.floor(canvas.clientHeight * ratio);
  (window as any)._canvasWidth = canvas.width;
  (window as any)._canvasHeight = canvas.height;
}

// Runs lider and has lider open the project's game.
// If not active, starts without showing lider (F1 shows it)
function start(
  device: any,
  tree: Files,
  csproj: string,
  open: string,
  active: boolean,
  controlled: boolean,
): Promise<any> {
  const m: any = {
    canvas,
    preinitializedWebGPUDevice: device,
    print: (t: string) => console.log(t),
    printErr: (t: string) => console.error(t),
    arguments: [
      "edit",
      `${PROJECT_DIR}/${csproj}`,
      "--mount",
      `work=${HOME}`,
      ...(controlled ? ["--control"] : []),
      "--",
      "--root",
      work(PROJECT_DIR),
      "--open",
      work(`${PROJECT_DIR}/${open}`),
      "--follow-disk",
      "--drafts",
      work(DRAFTS_DIR),
      "--pixel-ratio",
      String(window.devicePixelRatio || 1),
      ...(active ? ["--active"] : []),
    ],
    preRun: [
      () => {
        // Places the project files under HOME
        m.FS.mkdirTree(DRAFTS);
        for (const [p, b] of tree) writeFile(m.FS, `${HOME}/${p}`, b);
        // The directory lider is started in (its mount work/)
        m.FS.chdir(HOME);
      },
    ],
  };
  return startLub(PLAYER_URL, m);
}

function writeFile(FS: any, path: string, content: Uint8Array | string) {
  FS.mkdirTree(path.slice(0, path.lastIndexOf("/")));
  FS.writeFile(path, content);
}

function mtime(FS: any, path: string): number {
  return FS.stat(path).mtime.getTime();
}

// Project files. Directories starting with '.' (.lub, where lider puts its compiled output) are not part of the project
function readProject(FS: any, dir = GAME, out: Files = new Map()): Files {
  for (const name of FS.readdir(dir)) {
    if (name === "." || name === "..") continue;
    if (name.startsWith(".") && FS.isDir(FS.stat(`${dir}/${name}`).mode))
      continue;
    const path = `${dir}/${name}`;
    if (FS.isDir(FS.stat(path).mode)) readProject(FS, path, out);
    else out.set(path.slice(GAME.length + 1), FS.readFile(path));
  }
  return out;
}

// mtimes of the project files (directories starting with '.' are skipped).
// The contents are not read, so changes can be checked cheaply even for projects with large data
function mtimes(
  FS: any,
  dir = GAME,
  out: Map<string, number> = new Map(),
): Map<string, number> {
  for (const name of FS.readdir(dir)) {
    if (name === "." || name === "..") continue;
    const path = `${dir}/${name}`;
    const stat = FS.stat(path);
    if (FS.isDir(stat.mode)) {
      if (!name.startsWith(".")) mtimes(FS, path, out);
    } else out.set(path.slice(GAME.length + 1), stat.mtime.getTime());
  }
  return out;
}

function sameTimes(a: Map<string, number>, b: Map<string, number>) {
  return a.size === b.size && [...a].every(([p, t]) => b.get(p) === t);
}

// Copies saved files to IndexedDB. Does not wait for compilation, so they persist even if the page is closed mid-compile
function persist(FS: any, keys: Keys) {
  let seen = mtimes(FS);
  let seenDrafts = draftTimes(FS, readDrafts(FS));
  setInterval(() => {
    if (leaving) return;
    const now = mtimes(FS);
    if (!sameTimes(seen, now)) {
      seen = now;
      saveFiles(keys.project, readProject(FS)).catch((e) =>
        say(`保存できません: ${e}`),
      );
    }
    const drafts = readDrafts(FS);
    const nowDrafts = draftTimes(FS, drafts);
    if (!sameTimes(seenDrafts, nowDrafts)) {
      seenDrafts = nowDrafts;
      saveFiles(keys.drafts, drafts).catch((e) =>
        say(`下書きを残せません: ${e}`),
      );
    }
  }, POLL_MS);
}

function readDrafts(FS: any): Files {
  const out: Files = new Map();
  for (const name of FS.readdir(DRAFTS))
    if (name !== "." && name !== "..")
      out.set(name, FS.readFile(`${DRAFTS}/${name}`));
  return out;
}

function draftTimes(FS: any, files: Files) {
  return new Map(
    [...files.keys()].map((p) => [p, mtime(FS, `${DRAFTS}/${p}`)]),
  );
}

// Formats the .cs files that lider saves, before lub builds the game from them, so that a save is one build. lider takes the formatted text over (--follow-disk).
// lub asks filesReady before it looks for changed files (src/watch.c). While a file is with the formatter the answer is no.
// A file saved before the formatter is loaded, or where it does not run, stays as it was typed.
function formatSaves(m: any) {
  // The version (mtime) of each file that needs no formatting
  const seen = mtimes(m.FS);
  let runs = false;
  let formatting = 0;
  formatCs("", FORMAT_WIDTH).then(
    () => {
      runs = true;
      console.log("[lider] formatter ready");
    },
    (e) => console.warn("[lider] 整形できないので、整形しない:", e),
  );
  m.filesReady = () => {
    const now = mtimes(m.FS);
    for (const [p, t] of now) {
      if (seen.get(p) === t) continue;
      seen.set(p, t);
      if (!runs || !isSource(p)) continue;
      formatting++;
      format(m, p, seen).finally(() => formatting--);
    }
    for (const p of [...seen.keys()]) if (!now.has(p)) seen.delete(p);
    return formatting === 0;
  };
}

async function format(m: any, path: string, seen: Map<string, number>) {
  const file = `${GAME}/${path}`;
  const read = () => m.FS.readFile(file, { encoding: "utf8" });
  try {
    const text = read();
    const formatted = await formatCs(text, FORMAT_WIDTH);
    // What was saved in the meantime is newer, and filesReady sees it
    if (formatted === text || read() !== text) return;
    m.FS.writeFile(file, formatted);
    seen.set(path, mtime(m.FS, file));
  } catch (e) {
    console.warn(`[lider] ${path} を整形できない:`, e);
  }
}

function template(tree: Files, prefix: string): Files {
  return new Map(
    [...tree]
      .filter(([p]) => p.startsWith(prefix))
      .map(([p, b]) => [p.slice(prefix.length), b]),
  );
}

async function fetchTemplate(prefix: string): Promise<Files> {
  const paths = await fetchList();
  return template(
    await fetchTree(paths.filter((p) => p.startsWith(prefix))),
    prefix,
  );
}

async function replaceProject(keys: Keys, files: Files) {
  // Until the reload, do not write back the project and drafts from before the removal
  leaving = true;
  await saveFiles(keys.project, files);
  await saveFiles(keys.drafts, new Map());
  location.reload();
}

function bindReset(
  id: string,
  label: string,
  keys: Keys,
  files: () => Promise<Files>,
) {
  document.getElementById(id)!.addEventListener("click", async () => {
    if (confirm(`今の project を消して${label}。よろしいですか？`))
      await replaceProject(keys, await files());
  });
}

// Refetches the gist. If it cannot be fetched (rate limit etc.), keeps the current project and shows the reason
async function refetchGist(id: string): Promise<Files> {
  try {
    return await fetchGist(id);
  } catch (e: any) {
    say(e.message);
    throw e;
  }
}

async function importZip(file: File, keys: Keys) {
  if (
    !confirm(`今の project を消して ${file.name} を開きます。よろしいですか？`)
  )
    return;
  const all = unzipSync(new Uint8Array(await file.arrayBuffer()));
  const files: Files = new Map(
    Object.entries(all).filter(([p]) => !p.endsWith("/")),
  );
  if (!hasGame(files)) {
    say(`${file.name} に IGame のクラスがありません`);
    return;
  }
  await replaceProject(keys, files);
}

function download(name: string, bytes: Uint8Array) {
  const a = document.createElement("a");
  a.href = URL.createObjectURL(new Blob([bytes as BlobPart]));
  a.download = name;
  a.click();
  URL.revokeObjectURL(a.href);
}

// Hooked up before starting the game so the buttons work even for a broken project. m is null until the game starts
function bindTools(
  getModule: () => any,
  keys: Keys,
  gist: string | null,
  sample: string | null,
) {
  const tools = document.getElementById("tools")!;
  document
    .getElementById("toggle")!
    .addEventListener("click", () => tools.classList.toggle("open"));
  // Clicking outside the menu or choosing an item closes it
  window.addEventListener(
    "pointerdown",
    (e) => {
      if (
        !document.getElementById("toggle")!.contains(e.target as Node) &&
        !document.getElementById("menu")!.contains(e.target as Node)
      )
        tools.classList.remove("open");
    },
    { capture: true },
  );
  document
    .getElementById("menu")!
    .addEventListener("click", () => tools.classList.remove("open"));
  bindReset("flappy", "Flappy に戻します", keys, () => fetchTemplate(FLAPPY));
  bindReset("empty", "空から始めます", keys, () => fetchTemplate(EMPTY));
  if (gist) {
    document.getElementById("gist")!.hidden = false;
    bindReset("gist", "gist に戻します", keys, () => refetchGist(gist));
  }
  if (sample) {
    // Running at the sample location, so it does not switch to another project (return to your own project from the menu)
    for (const id of ["flappy", "empty", "import"])
      document.getElementById(id)!.hidden = true;
    document.getElementById("sample")!.hidden = false;
    document.getElementById("own")!.hidden = false;
    bindReset("sample", "サンプルに戻します", keys, () => fetchSample(sample));
  }
  // List of samples (click to expand or collapse). Choosing one reopens with #sample=
  const samples = document.getElementById("samples")!;
  document.getElementById("samples-toggle")!.addEventListener("click", (e) => {
    e.stopPropagation();
    samples.hidden = !samples.hidden;
  });
  sampleNames().then(
    (names) => {
      for (const name of names) {
        const a = document.createElement("a");
        a.href = `#sample=${encodeURIComponent(name)}`;
        a.textContent = name;
        if (name === sample) a.classList.add("current");
        samples.appendChild(a);
      }
    },
    (e) => console.warn("[lider] サンプルの一覧を読めません:", e),
  );
  document.getElementById("export")!.addEventListener("click", async () => {
    const m = getModule();
    const files = m ? readProject(m.FS) : await loadFiles(keys.project);
    if (files)
      download("lider-project.zip", zipSync(Object.fromEntries(files)));
    canvas.focus();
  });
  const picker = document.createElement("input");
  picker.type = "file";
  picker.accept = ".zip";
  picker.addEventListener("change", () => {
    if (picker.files?.[0]) importZip(picker.files[0], keys);
  });
  document
    .getElementById("import")!
    .addEventListener("click", () => picker.click());
  window.addEventListener("dragover", (e) => e.preventDefault());
  window.addEventListener("drop", async (e) => {
    e.preventDefault();
    const m = getModule();
    for (const file of Array.from(e.dataTransfer?.files ?? [])) {
      if (file.name.endsWith(".zip")) await importZip(file, keys);
      else if (m) {
        writeFile(
          m.FS,
          `${GAME}/${file.name}`,
          new Uint8Array(await file.arrayBuffer()),
        );
        say(`取り込みました: ${file.name}`);
      }
    }
    canvas.focus();
  });
}

// Started without showing lider, so show how to bring it up. Removed when F1 is pressed
function showHint() {
  const hint = document.getElementById("hint")!;
  hint.hidden = false;
  window.addEventListener("keydown", (e) => {
    if (e.key === "F1") hint.hidden = true;
  });
}

async function main() {
  const search = new URLSearchParams(location.search);
  const controlled = search.has("control");
  if (!controlled) controlRefuse("the page was not opened with ?control");
  if (!(navigator as any).gpu) fail("このブラウザは WebGPU が使えません");
  const param = search.get("gist");
  const gist =
    param === null
      ? null
      : (gistId(param) ??
        fail(
          `gist error: ?gist= の値 (${param}) から gist の id が読めません`,
        ));
  const sample = new URLSearchParams(location.hash.slice(1)).get("sample");
  if (sample) {
    PROJECT_DIR = `samples/${sample}`;
    GAME = `${HOME}/${PROJECT_DIR}`;
  }
  // Another sample (or your own project) starts by reopening the page
  window.addEventListener("hashchange", () => location.reload());
  const keys = sample ? sampleKeys(sample) : gist ? gistKeys(gist) : OWN;
  let m: any = null;
  bindTools(() => m, keys, gist, sample);
  say("読み込み中...");
  const paths = await fetchList();
  const [all, adapter, saved, drafts] = await Promise.all([
    fetchTree(paths),
    (navigator as any).gpu.requestAdapter(),
    // For gists and samples, start from the original if there is no copy
    loadFiles(keys.project).then(
      (p) =>
        p ??
        (sample ? fetchSample(sample) : gist ? fetchGist(gist) : undefined),
    ),
    loadFiles(keys.drafts),
    initSlang(),
  ]);
  if (!adapter) fail("WebGPU の adapter を取れません");
  const device = await adapter.requestDevice({
    requiredFeatures: ["depth32float-stencil8", "float32-filterable"].filter(
      (f) => adapter.features.has(f),
    ),
  });
  device.addEventListener("uncapturederror", (e: any) => {
    console.error("[webgpu]", e.error?.message ?? e.error);
  });
  // The game examples are project templates and are not placed in MEMFS
  const project = saved ?? template(all, FLAPPY);
  if (gist && !project.has(FONT)) project.set(FONT, await fetchBytes(FONT_URL));
  const csproj = findProject(project);
  resizeCanvas();
  // Right-drag moves the window, so the browser menu is not shown
  canvas.addEventListener("contextmenu", (e) => e.preventDefault());
  // Keeps the browser from taking keys pressed with Alt (window operations), Ctrl+P (print), Ctrl+- (zoom out), Ctrl+B and Ctrl+E (browser panels), and F1 (help)
  window.addEventListener(
    "keydown",
    (e) => {
      if (
        e.altKey ||
        (e.ctrlKey &&
          (e.key === "p" || e.key === "-" || e.key === "b" || e.key === "e")) ||
        e.key === "F1"
      )
        e.preventDefault();
    },
    { capture: true },
  );
  window.addEventListener("resize", resizeCanvas);
  m = await start(
    device,
    new Map([
      ...projectPaths(project),
      ...[...(drafts ?? [])].map(
        ([p, b]) => [`${DRAFTS_DIR}/${p}`, b] as [string, Uint8Array],
      ),
    ]),
    csproj,
    firstFile(project, csproj),
    !gist,
    controlled,
  );
  // The SDL window starts at the App.Config size, so the canvas size is passed in (Gfx.Size returns it)
  window.dispatchEvent(new Event("resize"));
  canvas.focus();
  persist(m.FS, keys);
  formatSaves(m);
  if (gist) showHint();
  say("ready");
}

main().catch((e) => {
  controlRefuse("lub ended");
  status.classList.add("error");
  say(String(e?.message ?? e));
});
