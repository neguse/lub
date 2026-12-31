// The compiler that lub holds (src/compiler.h): a program from nothing, an
// edit, a mistake and its repair, a file that goes away, the forms of what the
// GPU runs, the names that can stand at a place, and the white space of a file.
// It runs in the directory of the repository and takes the standard library
// from there.
#include "../../src/compiler.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

static int failures;

static void check(bool ok, const char *what) {
  if (ok)
    return;
  SDL_Log("FAIL: %s", what);
  failures++;
}

#define MOST_FILES 128
static SourceText files[MOST_FILES];
static int32_t file_count;

static int compare_names(const void *a, const void *b) {
  return strcmp(*(char *const *)a, *(char *const *)b);
}

// In the order of the names, as lub gives them: the first file of a type says
// where it is declared.
static void add_library(const char *dir) {
  int count = 0;
  char **names = SDL_GlobDirectory(dir, "*.cs", 0, &count);
  SDL_qsort(names, (size_t)count, sizeof(names[0]), compare_names);
  for (int i = 0; i < count && file_count < MOST_FILES; i++) {
    if (strchr(names[i], '/') || strchr(names[i], '\\'))
      continue;
    char path[512];
    SDL_snprintf(path, sizeof(path), "%s/%s", dir, names[i]);
    SourceText *file = &files[file_count++];
    file->path = SDL_strdup(path);
    file->text = (const char *)SDL_LoadFile(path, &file->size);
    file->is_library = true;
  }
  SDL_free(names);
}

static SourceText source(const char *path, const char *text) {
  return (SourceText){path, text, text ? strlen(text) : 0, false};
}

static bool is_error(const Build *build, const char *path, int line, int column,
                     const char *text) {
  for (int32_t i = 0; i < build->error_count; i++) {
    const BuildError *e = &build->errors[i];
    SDL_Log("  %s(%d,%d): %s", e->path, (int)e->line, (int)e->column, e->text);
    if (!strcmp(e->path, path) && e->line == line && e->column == column &&
        strstr(e->text, text))
      return true;
  }
  return false;
}

static bool formats(Compiler *formatter, const char *text, bool is_library,
                    const char *wanted) {
  SourceText file = {"Format.cs", text, strlen(text), is_library};
  Build made = compiler_format(formatter, &file);
  if (made.error_count > 0)
    return false;
  return wanted ? made.bytes && made.size == strlen(wanted) &&
                      !memcmp(made.bytes, wanted, made.size)
                : !made.bytes;
}

// How often the text stands in the bytes.
static int count_in(const Build *build, const char *text) {
  size_t size = strlen(text);
  int count = 0;
  for (size_t i = 0; build->bytes && i + size <= build->size; i++)
    count += !memcmp(build->bytes + i, text, size);
  return count;
}

// A game with one function for each stage, in the forms that lub asks for.
static void check_forms(void) {
  int32_t count = file_count;
  add_library("cs-lib");
  add_library("cs-lib/lub");
  files[file_count++] =
      source("Game.cs",
             "using Lub;\nclass Game : IGame\n{\n    public void Init() { }\n"
             "    public void Frame(float dt) => Gpu.Draw(3,\n"
             "        (i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i),\n"
             "        x => new Color(x, dt, 1), new DrawOptions { });\n}\n");
  static const char *const spirv[] = {"spirv", NULL};
  static const char *const other[] = {"spirv", "other", NULL};
  Compiler *compiler = compiler_new(spirv);
  Build build = compiler_build(compiler, files, file_count);
  check(count_in(&build, "//tcs ") == 2 && count_in(&build, "\n//spirv\n") == 2,
        "the two stages do not come as spirv");
  SourceText edit = files[file_count - 1];
  edit.text = "using Lub;\nclass Game : IGame\n{\n    public void Init() { }\n"
              "    public void Frame(float dt) => Gpu.Draw(3,\n"
              "        (i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i),\n"
              "        x => new Color(dt, x, 1), new DrawOptions { });\n}\n";
  edit.size = strlen(edit.text);
  build = compiler_build(compiler, &edit, 1);
  check(count_in(&build, "//tcs ") == 1,
        "an edit of one stage brings the other one");
  compiler_free(compiler);
  compiler = compiler_new(other);
  build = compiler_build(compiler, files, file_count);
  check(!build.bytes && is_error(&build, "", 0, 0, "\"other\""),
        "a form that there is none of");
  compiler_free(compiler);
  file_count = count;
}

static void check_format(void) {
  const char *const good = "class A\n{\n    int a = 1; // あ\n}\n";
  Compiler *formatter = compiler_new(NULL);
  check(formats(formatter, "  ", false, ""),
        "a file of white space does not become empty");
  check(formats(formatter, "class A{\n  int a=1; // あ\n}\n", false, good),
        "a file is not formatted");
  check(formats(formatter, good, false, NULL), "a formatted file changes");
  check(formats(formatter, "class A{\r\n}\r\n", false, "class A\r\n{\r\n}\r\n"),
        "the line ends are not those of the file");
  const char *const library = "static partial class A\n{\n"
                              "public static partial void Do( );\n}\n";
  check(formats(formatter, library, true,
                "static partial class A\n{\n"
                "    public static partial void Do();\n}\n"),
        "a file of a library is not formatted");
  SourceText wrong = source("Wrong.cs", "class A{\n  int a=;\n}\n");
  Build made = compiler_format(formatter, &wrong);
  check(!made.bytes && made.error_count == 1 && made.errors[0].line == 2,
        "a file with a mistake is formatted");
  check(formats(formatter, "class  A { }\n", false, "class A { }\n"),
        "nothing is formatted after a mistake");
  compiler_free(formatter);
}

static const NameText *name_of(const NameTexts *all, const char *name) {
  for (int32_t i = 0; i < all->count; i++)
    if (!strcmp(all->names[i].name, name))
      return &all->names[i];
  return NULL;
}

static bool is_name(const NameTexts *all, const char *name, const char *kind,
                    const char *type, const char *path, int32_t line,
                    int32_t column) {
  const NameText *it = name_of(all, name);
  if (!it)
    return false;
  SDL_Log("  %s(%d,%d): %s%s: %s %s, %s", it->path, (int)it->line,
          (int)it->column, it->name, it->parameters, it->kind, it->type,
          it->fits ? "fits" : "");
  return !strcmp(it->kind, kind) && !strcmp(it->type, type) &&
         !strcmp(it->path, path) && it->line == line && it->column == column;
}

// The library is in `files`, and the program goes behind it
static void check_names(int32_t library_count) {
  files[library_count] =
      source("Game.cs", "class Bat\n{\n    /// あ\n    public int Life = 3;\n"
                        "    public bool Hits(Bat other) => true;\n}\n"
                        "class Game\n{\n    void Step(Bat bat)\n    {\n"
                        "        int life = bat.\n    }\n}\n");
  Compiler *asked = compiler_new(NULL);
  NameTexts found =
      compiler_names(asked, "Game.cs", 11, 24, files, library_count + 1);
  check(!compiler_is_new(asked), "the compiler has forgotten the question");
  check(found.count > 0 && found.error_count == 0, "no names behind a point");
  check(is_name(&found, "Life", "field", "int", "Game.cs", 4, 16), "a field");
  check(is_name(&found, "Hits", "method", "bool", "Game.cs", 5, 17),
        "a method");
  const NameText *life = name_of(&found, "Life"),
                 *hits = name_of(&found, "Hits");
  check(life && life->fits && !strcmp(life->doc, "あ") && !*life->parameters,
        "what is told of a field");
  check(hits && !hits->fits && !strcmp(hits->parameters, "(Bat other)") &&
            !strcmp(hits->then, "(") && !*life->then,
        "what is told of a method");
  check(!found.call && !found.only_names, "no call is open");
  check(!name_of(&found, "bat"), "a local stands behind a point");

  // Only what changed since the last question is given
  SourceText edit =
      source("Game.cs", "class Game\n{\n    void Step(Bat bat)\n    {\n"
                        "        ba\n        nothing.\n    }\n}\n");
  found = compiler_names(asked, "Game.cs", 5, 9, &edit, 1);
  check(is_name(&found, "bat", "local", "", "Game.cs", 3, 19),
        "a parameter of a type that is gone");
  check(is_name(&found, "Math", "static class", "", "src/tcs-system/Math.cs",
                name_of(&found, "Math") ? name_of(&found, "Math")->line : 0,
                name_of(&found, "Math") ? name_of(&found, "Math")->column : 0),
        "a type of the library");
  check(!name_of(&found, "Bat"), "a type that is gone is still there");

  found = compiler_names(asked, "Game.cs", 6, 17, NULL, 0);
  check(found.count == 0 && found.error_count == 1 &&
            strstr(found.errors[0].text, "nothing"),
        "why there are no names");

  SourceText call =
      source("Game.cs", "class Bat { }\nclass Game\n{\n    /// あ\n"
                        "    static int Hit(Bat bat, int power = 2) => 1;\n"
                        "    void Step(Bat bat)\n    {\n"
                        "        Hit(bat, \n    }\n}\n");
  found = compiler_names(asked, "Game.cs", 8, 13, &call, 1);
  check(found.only_names && found.call && found.call->at == 0 &&
            !strcmp(found.call->name, "Hit") &&
            found.call->parameter_count == 2 &&
            !strcmp(found.call->parameters[0], "Bat bat") &&
            !strcmp(found.call->parameters[1], "int power = 2") &&
            !strcmp(found.call->doc, "あ") && found.call->others == 0,
        "the call that a place is in");
  found = compiler_names(asked, "Game.cs", 8, 18, NULL, 0);
  check(!found.only_names && found.call && found.call->at == 1,
        "the second argument of a call");

  // One that is no text does not hide the others
  SourceText beside[] = {{"Old.cs", "\xff\xfe", 2, false},
                         source("Game.cs",
                                "class Game\n{\n    void Step(int "
                                "speed)\n    {\n        \n    }\n}\n")};
  found = compiler_names(asked, "Game.cs", 5, 9, beside, 2);
  check(name_of(&found, "speed") != NULL,
        "a file that is not UTF-8 hides the names of the others");
  found = compiler_names(asked, "Notes.cs", 1, 1, NULL, 0);
  check(found.count == 0 && found.error_count == 0,
        "a file that is not in the program has names");
  compiler_free(asked);
}

int main(void) {
  add_library("src/tcs-system");
  add_library("src/tcs-system/tcs");
  check(file_count > 10, "the standard library is not there");
  check_forms();
  check_names(file_count);
  files[file_count++] =
      source("Game.cs", "static class Game\n{\n    static void Main()\n    {\n"
                        "        Console.WriteLine($\"{Other.Two()}\");\n"
                        "    }\n}\n");
  files[file_count++] =
      source("Other.cs", "static class Other\n{\n"
                         "    public static int Two() => 2;\n}\n");

  Compiler *compiler = compiler_new(NULL);
  check(compiler_is_new(compiler), "a compiler begins with nothing");
  Build build = compiler_build(compiler, files, file_count);
  check(build.bytes && build.error_count == 0, "the program is not built");
  check(build.size > 4 && !memcmp(build.bytes, "tcsb", 4), "no module came");
  check(!compiler_is_new(compiler), "the compiler has forgotten the program");
  size_t whole = build.size;

  // An edit of one function: only that has to go to the VM
  SourceText edit =
      source("Other.cs", "static class Other\n{\n"
                         "    public static int Two() => 3;\n}\n");
  build = compiler_build(compiler, &edit, 1);
  check(build.bytes && build.error_count == 0, "the edit is not built");
  check(build.size * 4 < whole, "an edit brings the whole program");
  SDL_Log("whole %zu bytes, edit %zu bytes", whole, build.size);

  // Nothing in the other file changed, and the mistake is in it all the same
  edit = source("Other.cs", "static class Other\n{\n"
                            "    public static bool Two() => tru;\n}\n");
  build = compiler_build(compiler, &edit, 1);
  check(!build.bytes, "a mistake is built");
  check(is_error(&build, "Other.cs", 3, 33, "tru"), "where the mistake is");
  edit =
      source("Other.cs", "static class Other\n{\n"
                         "    /* あ */ public static int Two() => tru;\n}\n");
  build = compiler_build(compiler, &edit, 1);
  check(is_error(&build, "Other.cs", 3, 40, "tru"), "columns are characters");

  edit = source("Other.cs", NULL);
  build = compiler_build(compiler, &edit, 1);
  check(!build.bytes && is_error(&build, "Game.cs", 5, 30, "Other"),
        "a file that is gone is still there");

  SourceText two[] = {
      source("New.cs", "static class New\n{\n"
                       "    public static int Two() => 2;\n}\n"),
      source("Game.cs",
             "static class Game\n{\n    static void Main()\n    {\n"
             "        Console.WriteLine($\"{New.Two()}\");\n    }\n}\n")};
  build = compiler_build(compiler, two, 2);
  check(build.bytes && build.error_count == 0, "the repair is not built");

  // What is no text is a mistake of its file only: the rest that comes with it
  // is taken
  SourceText damaged[] = {
      {"New.cs", "\xff\xfe", 2, false},
      source("Game.cs",
             "static class Game\n{\n    static void Main()\n    {\n"
             "        Console.WriteLine($\"{New.Three()}\");\n    }\n}\n")};
  build = compiler_build(compiler, damaged, 2);
  check(!build.bytes && build.error_count == 1 &&
            is_error(&build, "New.cs", 1, 1, "UTF-8"),
        "bytes that are not UTF-8");
  edit = source("New.cs", "static class New\n{\n"
                          "    public static int Three() => 3;\n}\n");
  build = compiler_build(compiler, &edit, 1);
  check(build.bytes && build.error_count == 0,
        "what came beside bytes that are not UTF-8 is lost");
  compiler_free(compiler);

  check_format();

  if (failures) {
    SDL_Log("compiler_smoke: %d failure(s)", failures);
    return 1;
  }
  SDL_Log("PASS: compiler_smoke");
  return 0;
}
