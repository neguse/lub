// Reading a .csproj (src/csproj.h).
#include "csproj.h"
#include <SDL3/SDL.h>
#include <string.h>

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

bool csproj_attr(const char *tag, size_t len, const char *name, char *out,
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

bool csproj_items(const char *text, const char *element, CsprojItemFn fn,
                  void *user) {
  char open[96];
  SDL_snprintf(open, sizeof(open), "<%s", element);
  size_t open_len = SDL_strlen(open), len = SDL_strlen(text);
  const char *p = text;
  while ((p = SDL_strstr(p, open)) != NULL) {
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
    p += open_len;
    // <ProjectReferences is another element than <ProjectReference
    if (!xml_space(*p) && *p != '/' && *p != '>')
      continue;
    const char *close = SDL_strchr(p, '>');
    if (!close)
      break;
    if (!fn(user, p, (size_t)(close - p)))
      return false;
    p = close;
  }
  return true;
}

typedef struct MountsRead {
  const char *csproj;
  FileProject *out;
  FileError *err;
} MountsRead;

static bool mount_item(void *user, const char *tag, size_t len) {
  MountsRead *r = (MountsRead *)user;
  char prefix[FILES_PREFIX_MAX * 2] = "", kind[64] = "";
  if (!csproj_attr(tag, len, "Include", prefix, sizeof(prefix)) ||
      !csproj_attr(tag, len, "Kind", kind, sizeof(kind))) {
    SDL_snprintf(r->err->text, sizeof(r->err->text),
                 "%s: a LubMount needs Include (the prefix) and Kind "
                 "(AppData or WorkDir)",
                 r->csproj);
    return false;
  }
  static const struct {
    const char *name;
    FileMountKind kind;
  } kinds[] = {{"AppData", FILE_MOUNT_APP_DATA},
               {"WorkDir", FILE_MOUNT_WORK_DIR}};
  for (size_t i = 0; i < SDL_arraysize(kinds); i++) {
    if (SDL_strcmp(kind, kinds[i].name) != 0)
      continue;
    if (r->out->count == FILES_MOUNTS_MAX) {
      SDL_snprintf(r->err->text, sizeof(r->err->text),
                   "%s: too many LubMount items", r->csproj);
      return false;
    }
    FileMountDecl *d = &r->out->mounts[r->out->count++];
    SDL_strlcpy(d->prefix, prefix, sizeof(d->prefix));
    d->kind = kinds[i].kind;
    return true;
  }
  SDL_snprintf(r->err->text, sizeof(r->err->text),
               "%s: LubMount %s has Kind=\"%s\"; lub knows AppData and "
               "WorkDir",
               r->csproj, prefix, kind);
  return false;
}

bool csproj_mounts(const FileSource *source, const char *csproj,
                   FileProject *out, FileError *err) {
  SDL_zerop(out);
  // The name of the app: the name of its project, lowercased
  const char *slash = SDL_strrchr(csproj, '/'), *bs = SDL_strrchr(csproj, '\\');
  const char *base = slash && (!bs || slash > bs) ? slash + 1
                     : bs                         ? bs + 1
                                                  : csproj;
  const char *dot = SDL_strrchr(base, '.');
  size_t n = dot && dot > base ? (size_t)(dot - base) : SDL_strlen(base);
  if (n >= sizeof(out->app))
    n = sizeof(out->app) - 1;
  for (size_t i = 0; i < n; i++)
    out->app[i] = (char)SDL_tolower((unsigned char)base[i]);
  out->app[n] = '\0';
  size_t len = 0;
  char *text = source ? source->ops->read(source, csproj, &len, err)
                      : (char *)SDL_LoadFile(csproj, &len);
  if (!text) {
    if (!source)
      SDL_snprintf(err->text, sizeof(err->text), "cannot read %s: %s", csproj,
                   SDL_GetError());
    return false;
  }
  MountsRead r = {csproj, out, err};
  bool ok = csproj_items(text, "LubMount", mount_item, &r);
  SDL_free(text);
  return ok;
}
