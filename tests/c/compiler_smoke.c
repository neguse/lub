// The compiler that lub holds (src/compiler.h): a program from nothing, an
// edit, a mistake and its repair, a file that goes away, the forms of what the
// GPU runs, and the white space of a file. It runs in the directory of the
// repository and takes the standard library from there.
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

static void add_library(const char *dir) {
  int count = 0;
  char **names = SDL_GlobDirectory(dir, "*.cs", 0, &count);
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
             "        i => new Corner<float>(new Vec4(i, 0, 0, 1), i),\n"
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
              "        i => new Corner<float>(new Vec4(i, 0, 0, 1), i),\n"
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

int main(void) {
  add_library("src/tcs-system");
  add_library("src/tcs-system/tcs");
  check(file_count > 10, "the standard library is not there");
  check_forms();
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

  // What is no text
  SourceText damaged = {"New.cs", "\xff\xfe", 2, false};
  build = compiler_build(compiler, &damaged, 1);
  check(!build.bytes && build.error_count == 1, "bytes that are not UTF-8");
  compiler_free(compiler);

  check_format();

  if (failures) {
    SDL_Log("compiler_smoke: %d failure(s)", failures);
    return 1;
  }
  SDL_Log("PASS: compiler_smoke");
  return 0;
}
