// gen-api-docs.mjs — generates the API reference data.
// Output: web/public/api-docs.json { guides: [...], packages: [...] }
//   node web/scripts/gen-api-docs.mjs
//
// - The API description is the text of the declarations in cs-lib/Lub.ref.cs.
//   tools/lub-gen puts it into web/gen/lub-api-docs.json (scripts/gen-api.sh):
//   the signature + doc (markdown). The shape is ApiDocs in web/docs/main.ts.
// - Guides are docs/manual/*.md.
//   The numeric prefix of the file name sets the display order.
// - doc comment / guide markdown is converted to HTML at build time
//   (the client only sets innerHTML). Type-name code spans like `Gfx`
//   are automatically linked to the anchor of that type.
import { readFileSync, writeFileSync, readdirSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import MarkdownIt from "markdown-it";

const HERE = dirname(fileURLToPath(import.meta.url));
const WEB = join(HERE, "..");
const REPO = join(WEB, "..");
const OUT = join(WEB, "public", "api-docs.json");
const API_DOCS = join(WEB, "gen", "lub-api-docs.json");

// ---------------------------------------------------------------------------
// 1) Type name → anchor (for auto-linking code spans in docs)
// ---------------------------------------------------------------------------
const shortNames = new Map(); // shortName -> [path...]
function addShortName(path) {
  const short = path.split(".").pop();
  if (!shortNames.has(short)) shortNames.set(short, []);
  shortNames.get(short).push(path);
}

function resolveTypeLink(word) {
  // Resolves the leading type name of "Gfx" / "Gfx.UseShader" / "Lub.Gfx" to an anchor.
  const m = word.match(/^(?:Lub\.)?([A-Z]\w*)/);
  if (!m) return null;
  const paths = shortNames.get(m[1]) || [];
  if (paths.length === 0) return null;
  return paths.find((p) => p.startsWith("Lub.")) || paths[0];
}

// ---------------------------------------------------------------------------
// 2) doc comment / markdown → HTML
// ---------------------------------------------------------------------------
const md = new MarkdownIt({ html: false, linkify: true });

// If a code span is a known type name, links it to that anchor.
const defaultCodeInline =
  md.renderer.rules.code_inline ||
  ((tokens, idx, options, env, self) => self.renderToken(tokens, idx, options));
md.renderer.rules.code_inline = (tokens, idx, options, env, self) => {
  const content = tokens[idx].content;
  const path = resolveTypeLink(content);
  const rendered = defaultCodeInline(tokens, idx, options, env, self);
  if (path && env.selfPath !== path) {
    return `<a class="tlink" href="#${path}">${rendered}</a>`;
  }
  return rendered;
};

// A link from one page of the manual to another goes to its section:
// all of them are on one page of the site.
const defaultLinkOpen =
  md.renderer.rules.link_open ||
  ((tokens, idx, options, env, self) => self.renderToken(tokens, idx, options));
md.renderer.rules.link_open = (tokens, idx, options, env, self) => {
  const page = tokens[idx].attrGet("href").match(/^(\d\d-[\w-]+)\.md$/);
  if (page) tokens[idx].attrSet("href", `#g-${page[1]}`);
  return defaultLinkOpen(tokens, idx, options, env, self);
};

// ---------------------------------------------------------------------------
// 3) The API (already in the shape of ApiDocs in web/docs/main.ts).
//    doc markdown to HTML
// ---------------------------------------------------------------------------
const data = JSON.parse(readFileSync(API_DOCS, "utf8"));
for (const pkg of data.packages)
  for (const m of pkg.modules) for (const t of m.types) addShortName(t.path);
for (const pkg of data.packages)
  for (const m of pkg.modules)
    for (const t of m.types) {
      t.doc = t.doc ? md.render(t.doc, { selfPath: t.path }) : "";
      for (const mm of t.members)
        mm.doc = mm.doc ? md.render(mm.doc, { selfPath: t.path }) : "";
    }
const packages = data.packages;

// ---------------------------------------------------------------------------
// 4) Guides (docs/manual/*.md)
// ---------------------------------------------------------------------------
const manualDir = join(REPO, "docs", "manual");
const guides = [];
for (const f of readdirSync(manualDir).sort()) {
  if (!f.endsWith(".md")) continue;
  const src = readFileSync(join(manualDir, f), "utf8");
  const title = (src.match(/^#\s+(.+)$/m) || [])[1] || f;
  guides.push({
    id: f.replace(/\.md$/, ""),
    title,
    html: md.render(src, {}),
  });
}

// ---------------------------------------------------------------------------
// 5) Output
// ---------------------------------------------------------------------------
writeFileSync(OUT, JSON.stringify({ guides, packages }));
const allTypes = packages.flatMap((p) => p.modules.flatMap((m) => m.types));
const nMembers = allTypes.reduce((s, t) => s + t.members.length, 0);
const nModules = packages
  .map((p) => `${p.modules.length} ${p.name}`)
  .join(" / ");
console.error(
  `gen-api-docs: ${guides.length} guides + ${nModules} modules (${allTypes.length} types, ${nMembers} members) -> ${OUT}`,
);
