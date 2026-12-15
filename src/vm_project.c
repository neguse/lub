// .csproj inputs of the tcs VM player (vm_project.h).
#include "vm_project.h"
#include "path_util.h"
#include "state_dir.h"
#include "tcs_worker.h"
#include <string.h>

static bool file_exists(const char *path) {
  SDL_PathInfo info;
  return SDL_GetPathInfo(path, &info) && info.type == SDL_PATHTYPE_FILE;
}

static bool str_ends_with(const char *s, const char *suffix) {
  size_t ls = SDL_strlen(s), lf = SDL_strlen(suffix);
  return ls >= lf && SDL_strcmp(s + ls - lf, suffix) == 0;
}

// Normalizes separators to '/' and collapses "." and ".." components.
// Leading ".." cannot be collapsed, so it is kept.
// The first two separators of a UNC path (\\server\share) are kept as "//".
static void path_normalize(const char *in, char *out, size_t outsz) {
  char buf[1024];
  SDL_strlcpy(buf, in, sizeof(buf));
  for (char *c = buf; *c; c++)
    if (*c == '\\')
      *c = '/';
  bool unc = buf[0] == '/' && buf[1] == '/' && buf[2] != '/';
  bool absolute = buf[0] == '/';
  const char *seg[128];
  int n = 0;
  char *save = NULL;
  for (char *tok = SDL_strtok_r(buf, "/", &save); tok;
       tok = SDL_strtok_r(NULL, "/", &save)) {
    if (SDL_strcmp(tok, ".") == 0)
      continue;
    if (SDL_strcmp(tok, "..") == 0 && n > 0 && SDL_strcmp(seg[n - 1], "..")) {
      n--;
      continue;
    }
    if (n < 128)
      seg[n++] = tok;
  }
  size_t len = 0;
  out[0] = '\0';
  if (absolute)
    len = SDL_strlcpy(out, unc ? "//" : "/", outsz);
  for (int i = 0; i < n && len < outsz; i++)
    len += SDL_snprintf(out + len, outsz - len, "%s%s", i ? "/" : "", seg[i]);
  if (n == 0 && !absolute)
    SDL_strlcpy(out, ".", outsz);
}

static bool path_is_absolute(const char *p) {
  return p[0] == '/' || p[0] == '\\' || (p[0] && p[1] == ':');
}

// A relative path is joined to cwd before collapsing (to compare the same file
// regardless of how it is written)
static void path_absolute(const char *in, char *out, size_t outsz) {
  char joined[1400];
  char *cwd = path_is_absolute(in) ? NULL : SDL_GetCurrentDirectory();
  SDL_snprintf(joined, sizeof(joined), "%s%s", cwd ? cwd : "", in);
  SDL_free(cwd);
  path_normalize(joined, out, outsz);
}

bool tcs_resolve_cs_lib(char *out, size_t outsz) {
  const char *env = SDL_getenv("LUB_CS_LIB");
  if (env && env[0]) {
    SDL_PathInfo info;
    if (SDL_GetPathInfo(env, &info) && info.type == SDL_PATHTYPE_DIRECTORY) {
      SDL_strlcpy(out, env, outsz);
      return true;
    }
    SDL_Log("LUB_CS_LIB is not a directory: %s", env);
    return false;
  }
  const char *cands[2] = {"cs-lib", NULL};
  char exe_dir[900] = "";
  const char *base_path = SDL_GetBasePath();
  if (base_path) {
    char root[768];
    path_parent_dir(base_path, root, sizeof(root));
    SDL_snprintf(exe_dir, sizeof(exe_dir), "%s/cs-lib", root);
    cands[1] = exe_dir;
  }
  for (int i = 0; i < 2; i++) {
    SDL_PathInfo info;
    if (cands[i] && SDL_GetPathInfo(cands[i], &info) &&
        info.type == SDL_PATHTYPE_DIRECTORY) {
      SDL_strlcpy(out, cands[i], outsz);
      return true;
    }
  }
  return false;
}

typedef struct SourceList {
  char **v;
  int n, cap;
} SourceList;

typedef struct SourceWalk {
  SourceList *list;
  const char *abs; // Directory being scanned (absolute / relative to cwd)
  const char *rel; // Relative to dir ("" = dir itself)
  int depth;
} SourceWalk;

static void walk_sources(SourceList *list, const char *abs, const char *rel,
                         int depth);

static SDL_EnumerationResult source_entry(void *userdata, const char *dirname,
                                          const char *fname) {
  (void)dirname;
  SourceWalk *w = (SourceWalk *)userdata;
  char abs[1024], rel[1024];
  SDL_snprintf(abs, sizeof(abs), "%s/%s", w->abs, fname);
  if (w->rel[0])
    SDL_snprintf(rel, sizeof(rel), "%s/%s", w->rel, fname);
  else
    SDL_strlcpy(rel, fname, sizeof(rel));
  SDL_PathInfo info;
  if (!SDL_GetPathInfo(abs, &info))
    return SDL_ENUM_CONTINUE;
  if (info.type == SDL_PATHTYPE_DIRECTORY) {
    // DefaultItemExcludes of dotnet (bin / obj / hidden directories).
    // bin / obj are excluded at any depth so that the generated files of nested
    // projects (obj/*.AssemblyInfo.cs) are not picked up
    if (fname[0] != '.' && SDL_strcmp(fname, "bin") != 0 &&
        SDL_strcmp(fname, "obj") != 0)
      walk_sources(w->list, abs, rel, w->depth + 1);
  } else if (info.type == SDL_PATHTYPE_FILE && str_ends_with(fname, ".cs")) {
    if (w->list->n == w->list->cap) {
      int cap = w->list->cap ? w->list->cap * 2 : 16;
      char **grown = (char **)SDL_realloc(w->list->v, cap * sizeof(char *));
      if (!grown)
        return SDL_ENUM_FAILURE;
      w->list->v = grown;
      w->list->cap = cap;
    }
    w->list->v[w->list->n++] = SDL_strdup(rel);
  }
  return SDL_ENUM_CONTINUE;
}

static void walk_sources(SourceList *list, const char *abs, const char *rel,
                         int depth) {
  if (depth > 32) // Prevents an endless loop on symlink cycles
    return;
  SourceWalk w = {list, abs, rel, depth};
  SDL_EnumerateDirectory(abs, source_entry, &w);
}

static int cmp_str(const void *a, const void *b) {
  return SDL_strcmp(*(char *const *)a, *(char *const *)b);
}

char **tcs_glob_sources(const char *dir, int *count) {
  SourceList list = {0};
  walk_sources(&list, dir, "", 0);
  if (list.n > 1)
    SDL_qsort(list.v, (size_t)list.n, sizeof(char *), cmp_str);
  *count = list.n;
  return list.v;
}

void tcs_free_sources(char **sources, int count) {
  for (int i = 0; i < count; i++)
    SDL_free(sources[i]);
  SDL_free(sources);
}

static bool xml_space(char c) {
  return c == ' ' || c == '\t' || c == '\r' || c == '\n';
}

// Decodes the character references in an attribute value (&amp; &lt; &gt;
// &quot; &apos; &#N; &#xN;) and writes the result to out. A '&' that cannot be
// decoded is kept as is.
static bool xml_decode(const char *in, size_t len, char *out, size_t outsz) {
  static const struct {
    const char *name;
    char c;
  } named[] = {{"amp;", '&'},
               {"lt;", '<'},
               {"gt;", '>'},
               {"quot;", '"'},
               {"apos;", '\''}};
  size_t o = 0;
  for (size_t i = 0; i < len;) {
    char utf8[4];
    size_t n = 1;
    utf8[0] = in[i];
    size_t used = 1;
    if (in[i] == '&') {
      const char *semi = NULL;
      for (size_t k = i + 1; k < len && !semi; k++)
        if (in[k] == ';')
          semi = in + k;
      size_t ref_len = semi ? (size_t)(semi - (in + i)) + 1 : 0;
      for (size_t k = 0; semi && k < SDL_arraysize(named); k++) {
        size_t nl = SDL_strlen(named[k].name);
        if (ref_len == nl + 1 &&
            SDL_strncmp(in + i + 1, named[k].name, nl) == 0) {
          utf8[0] = named[k].c;
          used = ref_len;
          break;
        }
      }
      if (semi && used == 1 && ref_len > 3 && in[i + 1] == '#') {
        bool hex = in[i + 2] == 'x' || in[i + 2] == 'X';
        Uint32 cp = 0;
        bool digits = true;
        for (size_t k = i + (hex ? 3 : 2); k < i + ref_len - 1 && digits; k++) {
          char c = in[k];
          int d = c >= '0' && c <= '9'          ? c - '0'
                  : hex && c >= 'a' && c <= 'f' ? c - 'a' + 10
                  : hex && c >= 'A' && c <= 'F' ? c - 'A' + 10
                                                : -1;
          digits = d >= 0 && cp <= 0x10FFFF;
          cp = cp * (hex ? 16 : 10) + (Uint32)(d < 0 ? 0 : d);
        }
        if (digits && cp > 0 && cp <= 0x10FFFF) {
          used = ref_len;
          if (cp < 0x80) {
            utf8[0] = (char)cp;
          } else if (cp < 0x800) {
            utf8[0] = (char)(0xC0 | (cp >> 6));
            utf8[1] = (char)(0x80 | (cp & 0x3F));
            n = 2;
          } else if (cp < 0x10000) {
            utf8[0] = (char)(0xE0 | (cp >> 12));
            utf8[1] = (char)(0x80 | ((cp >> 6) & 0x3F));
            utf8[2] = (char)(0x80 | (cp & 0x3F));
            n = 3;
          } else {
            utf8[0] = (char)(0xF0 | (cp >> 18));
            utf8[1] = (char)(0x80 | ((cp >> 12) & 0x3F));
            utf8[2] = (char)(0x80 | ((cp >> 6) & 0x3F));
            utf8[3] = (char)(0x80 | (cp & 0x3F));
            n = 4;
          }
        }
      }
    }
    if (o + n >= outsz)
      return false;
    SDL_memcpy(out + o, utf8, n);
    o += n;
    i += used;
  }
  out[o] = '\0';
  return true;
}

// Decodes the value of attribute name from tag (from right after the element
// name up to before '>') and writes it to out. XML whitespace, including
// newlines, may appear before and after '='.
static bool xml_attr(const char *tag, size_t len, const char *name, char *out,
                     size_t outsz) {
  size_t name_len = SDL_strlen(name);
  for (size_t i = 1; i + name_len < len; i++) {
    if (!xml_space(tag[i - 1]) || SDL_strncmp(tag + i, name, name_len) != 0)
      continue;
    size_t j = i + name_len;
    while (j < len && xml_space(tag[j]))
      j++;
    if (j >= len || tag[j] != '=')
      continue;
    j++;
    while (j < len && xml_space(tag[j]))
      j++;
    if (j >= len || (tag[j] != '"' && tag[j] != '\''))
      continue;
    char quote = tag[j++];
    size_t start = j;
    while (j < len && tag[j] != quote)
      j++;
    if (j >= len)
      return false;
    return xml_decode(tag + start, j - start, out, outsz);
  }
  return false;
}

static bool add_dir(VmProject *proj, const char *dir) {
  for (int i = 0; i < proj->ndirs; i++)
    if (SDL_strcmp(proj->dirs[i], dir) == 0)
      return false;
  if (proj->ndirs >= VM_PROJECT_MAX_DIRS) {
    SDL_Log("lub: too many referenced projects; ignoring %s", dir);
    return false;
  }
  SDL_strlcpy(proj->dirs[proj->ndirs++], dir, sizeof(proj->dirs[0]));
  return true;
}

// Follows the marked ProjectReferences of a csproj (including references of the
// referenced projects; each project only once)
static bool collect_refs(VmProject *proj, const char *csproj, int depth) {
  if (depth > 16) // Prevents an endless loop on reference cycles
    return true;
  size_t len = 0;
  char *text = (char *)SDL_LoadFile(csproj, &len);
  if (!text)
    return true;
  char dir[512];
  path_dirname(csproj, dir, sizeof(dir));
  bool ok = true;
  static const char TAG[] = "<ProjectReference";
  const char *p = text;
  while ((p = SDL_strstr(p, TAG)) != NULL) {
    // Elements inside a comment (<!-- ... -->) are not read
    const char *comment = SDL_strstr(text, "<!--");
    bool commented = false;
    while (comment && comment < p) {
      const char *end = SDL_strstr(comment + 4, "-->");
      if (!end || end > p) {
        commented = true;
        p = end ? end + 3 : text + len;
        break;
      }
      comment = SDL_strstr(end + 3, "<!--");
    }
    if (commented)
      continue;
    p += sizeof(TAG) - 1;
    const char *close = SDL_strchr(p, '>');
    if (!close)
      break;
    size_t tag_len = (size_t)(close - p);
    char role[32], include[512];
    bool source = false;
    if (xml_attr(p, tag_len, "Lub", role, sizeof(role))) {
      source = SDL_strcasecmp(role, "Source") == 0;
      if (!source)
        SDL_Log("%s: unknown Lub=\"%s\" on a ProjectReference (use Source)",
                csproj, role);
    }
    if (source && xml_attr(p, tag_len, "Include", include, sizeof(include))) {
      if (SDL_strstr(include, "$(")) {
        SDL_Log("%s: skipping ProjectReference %s (lub does not expand "
                "MSBuild properties)",
                csproj, include);
      } else {
        char joined[1100], norm[512], ref_dir[512];
        if (path_is_absolute(include))
          SDL_strlcpy(joined, include, sizeof(joined));
        else
          SDL_snprintf(joined, sizeof(joined), "%s/%s", dir, include);
        path_normalize(joined, norm, sizeof(norm));
        if (!file_exists(norm)) {
          SDL_Log("%s: ProjectReference %s does not exist (%s)", csproj,
                  include, norm);
          ok = false;
        } else {
          path_dirname(norm, ref_dir, sizeof(ref_dir));
          char abs_dir[512];
          path_absolute(ref_dir, abs_dir, sizeof(abs_dir));
          if (add_dir(proj, abs_dir))
            ok = collect_refs(proj, norm, depth + 1) && ok;
        }
      }
    }
    p = close;
  }
  SDL_free(text);
  return ok;
}

bool vm_project_open(VmProject *proj, const char *csproj) {
  SDL_zerop(proj);
  path_basename_noext(csproj, proj->entry, sizeof(proj->entry));
  char dir[512], abs_dir[512];
  path_dirname(csproj, dir, sizeof(dir));
  path_absolute(dir, abs_dir, sizeof(abs_dir));
  add_dir(proj, abs_dir);
  // The build goes into .lub/ of the project, or with a state directory into
  // build/<project dir name>-<hash of the project dir>/ of it, so that runs of
  // the same project at once do not share it (src/state_dir.h). tcs creates it
  // when it writes the first build. lub check writes nothing
  char lub_dir[640];
  const char *state = state_dir();
  if (state) {
    const char *name = SDL_strrchr(abs_dir, '/');
    name = name && name[1] ? name + 1 : "project";
    Uint32 hash = 0x811c9dc5u; // FNV-1a
    for (const char *c = abs_dir; *c; c++)
      hash = (hash ^ (unsigned char)*c) * 0x01000193u;
    SDL_snprintf(lub_dir, sizeof(lub_dir), "%s/build/%s-%08x", state, name,
                 (unsigned)hash);
  } else
    SDL_snprintf(lub_dir, sizeof(lub_dir), "%s/.lub", abs_dir);
  SDL_snprintf(proj->out_tcsb, sizeof(proj->out_tcsb), "%s/%s.tcsb", lub_dir,
               proj->entry);
  if (tcs_resolve_cs_lib(proj->cs_lib, sizeof(proj->cs_lib))) {
    char abs_lib[900];
    path_absolute(proj->cs_lib, abs_lib, sizeof(abs_lib));
    SDL_strlcpy(proj->cs_lib, abs_lib, sizeof(proj->cs_lib));
    SDL_snprintf(proj->stub, sizeof(proj->stub), "%s/lub_stub.cs",
                 proj->cs_lib);
    if (!file_exists(proj->stub))
      proj->stub[0] = '\0';
  }
  if (!proj->stub[0])
    SDL_Log("cs-lib/lub_stub.cs not found (set LUB_CS_LIB to the cs-lib "
            "directory); compiling without lub API stub");
  char abs_csproj[640];
  path_absolute(csproj, abs_csproj, sizeof(abs_csproj));
  return collect_refs(proj, abs_csproj, 0);
}

typedef struct TextBuf {
  char *p;
  size_t len, cap;
} TextBuf;

static void text_add(TextBuf *b, const char *s) {
  size_t n = SDL_strlen(s);
  if (b->len + n + 2 > b->cap) {
    size_t cap = b->cap ? b->cap * 2 : 4096;
    while (cap < b->len + n + 2)
      cap *= 2;
    char *grown = (char *)SDL_realloc(b->p, cap);
    if (!grown)
      return;
    b->p = grown;
    b->cap = cap;
  }
  SDL_memcpy(b->p + b->len, s, n);
  b->len += n;
  b->p[b->len++] = '\n';
  b->p[b->len] = '\0';
}

// Whether b has the line s
static bool text_has(const TextBuf *b, const char *s) {
  size_t n = SDL_strlen(s);
  for (const char *line = b->p; line && *line;) {
    const char *nl = SDL_strchr(line, '\n');
    size_t len = nl ? (size_t)(nl - line) : SDL_strlen(line);
    if (len == n && SDL_memcmp(line, s, n) == 0)
      return true;
    line = nl ? nl + 1 : NULL;
  }
  return false;
}

// Adds *.cs under dir: *.ref.cs to refs, everything else to inputs.
// If a referenced directory is under another directory, the same file is found
// twice, so it is added only once (dir is normalized to an absolute path, so
// the same file gives the same string)
static void scan_dir(const char *dir, TextBuf *inputs, TextBuf *refs,
                     bool skip_stub) {
  int count = 0;
  char **found = tcs_glob_sources(dir, &count);
  for (int i = 0; i < count; i++) {
    char full[1400];
    SDL_snprintf(full, sizeof(full), "%s/%s", dir, found[i]);
    const char *base = SDL_strrchr(found[i], '/');
    base = base ? base + 1 : found[i];
    if (skip_stub && SDL_strcmp(base, "lub_stub.cs") == 0)
      continue;
    TextBuf *to = str_ends_with(found[i], ".ref.cs") ? refs : inputs;
    if (!text_has(to, full))
      text_add(to, full);
  }
  tcs_free_sources(found, count);
}

// Native library next to X.ref.cs (X.so / X.dylib / X.dll, or libX.* if
// missing)
static void find_extensions(VmProject *proj) {
#if defined(_WIN32)
  static const char *const suffix = ".dll";
#elif defined(__APPLE__)
  static const char *const suffix = ".dylib";
#else
  static const char *const suffix = ".so";
#endif
  for (const char *line = proj->refs_text; line && *line;) {
    const char *nl = SDL_strchr(line, '\n');
    size_t len = nl ? (size_t)(nl - line) : SDL_strlen(line);
    if (len > 7 && proj->nextensions < VM_PROJECT_MAX_DIRS) {
      char stem[640], dir[640], cand[700];
      SDL_snprintf(stem, sizeof stem, "%.*s", (int)(len - 7),
                   line); // Strips ".ref.cs"
      SDL_snprintf(cand, sizeof cand, "%s%s", stem, suffix);
      if (!file_exists(cand)) {
        path_dirname(stem, dir, sizeof dir);
        const char *base = SDL_strrchr(stem, '/');
        SDL_snprintf(cand, sizeof cand, "%s/lib%s%s", dir,
                     base ? base + 1 : stem, suffix);
      }
      if (file_exists(cand))
        SDL_strlcpy(proj->extensions[proj->nextensions++], cand,
                    sizeof(proj->extensions[0]));
    }
    line = nl ? nl + 1 : NULL;
  }
}

// Collects the inputs (*.cs) and the declaration-only references (*.ref.cs).
// Returns whether the csproj directory and the referenced directories
// (excluding cs-lib) had inputs.
static bool collect_sources(const VmProject *proj, TextBuf *inputs,
                            TextBuf *refs) {
  for (int i = 0; i < proj->ndirs; i++)
    scan_dir(proj->dirs[i], inputs, refs, false);
  bool own = inputs->len > 0;
  if (proj->cs_lib[0])
    scan_dir(proj->cs_lib, inputs, refs, true);
  return own;
}

bool vm_project_scan(VmProject *proj) {
  TextBuf inputs = {0}, refs = {0};
  collect_sources(proj, &inputs, &refs);
  if (!proj->refs_text) {
    proj->refs_text = refs.p ? refs.p : SDL_strdup("");
    refs.p = NULL;
    find_extensions(proj);
  } else if (!proj->refs_stale &&
             SDL_strcmp(proj->refs_text, refs.p ? refs.p : "") != 0) {
    proj->refs_stale = true;
    SDL_Log("lub: the set of *.ref.cs changed; restart lub to use it");
  }
  SDL_free(refs.p);
  const char *text = inputs.p ? inputs.p : "";
  bool changed = !proj->list_text || SDL_strcmp(proj->list_text, text) != 0;
  if (changed) {
    SDL_free(proj->list_text);
    proj->list_text = SDL_strdup(text);
  }
  SDL_free(inputs.p);
  return changed;
}

// Splits newline-separated text in place and appends it from args[n] on (with
// prefix in front)
static int split_lines(char *text, const char *prefix, const char **args,
                       int n) {
  for (char *line = text; line && *line;) {
    char *nl = SDL_strchr(line, '\n');
    if (nl)
      *nl = '\0';
    if (prefix)
      args[n++] = prefix;
    args[n++] = line;
    line = nl ? nl + 1 : NULL;
  }
  return n;
}

static int count_lines(const char *text) {
  int n = 0;
  for (const char *c = text; c && *c; c++)
    n += *c == '\n';
  return n;
}

bool vm_project_check(const char *csproj) {
  if (!file_exists(csproj)) {
    SDL_Log("lub check: %s does not exist", csproj);
    return false;
  }
  VmProject proj;
  bool ok = vm_project_open(&proj, csproj);
  TextBuf inputs = {0}, refs = {0};
  if (!collect_sources(&proj, &inputs, &refs)) {
    SDL_Log("no .cs sources under %s", proj.dirs[0]);
    ok = false;
  }
  if (ok) {
    int max = count_lines(inputs.p) + 2 * count_lines(refs.p) + 2;
    const char **args = (const char **)SDL_malloc(sizeof(*args) * (size_t)max);
    if (args) {
      int n = split_lines(inputs.p, NULL, args, 0);
      if (proj.stub[0]) {
        args[n++] = "--ref";
        args[n++] = proj.stub;
      }
      n = split_lines(refs.p, "--ref", args, n);
      ok = tcs_check_run(args, n);
      SDL_free(args);
    } else {
      ok = false;
    }
  }
  SDL_free(inputs.p);
  SDL_free(refs.p);
  vm_project_close(&proj);
  return ok;
}

void vm_project_close(VmProject *proj) {
  SDL_free(proj->list_text);
  SDL_free(proj->refs_text);
  proj->list_text = proj->refs_text = NULL;
}
