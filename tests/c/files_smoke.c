// Smoke test for the file layer (src/files.h): how a path is folded, the pack
// reader over the cs-lib embedded in lub and over a zip it must refuse, and the
// mounts.
#include "../../src/files.h"
#include <SDL3/SDL.h>
#include <string.h>

static int failures;

static void expect(const char *what, bool ok) {
  if (!ok) {
    SDL_Log("FAIL: %s", what);
    failures++;
  }
}

static void expect_str(const char *what, const char *got, const char *want) {
  if (strcmp(got, want) != 0) {
    SDL_Log("FAIL: %s: got \"%s\", want \"%s\"", what, got, want);
    failures++;
  }
}

static void test_normalize(void) {
  char out[512];
  files_normalize("\\\\server\\share\\x\\..\\Lib.csproj", out, sizeof(out));
  expect_str("UNC", out, "//server/share/Lib.csproj");
  files_normalize("//server/share/./Lib.csproj", out, sizeof(out));
  expect_str("UNC with /", out, "//server/share/Lib.csproj");
  files_normalize("/a//b/../c", out, sizeof(out));
  expect_str("absolute", out, "/a/c");
  files_normalize("///a", out, sizeof(out));
  expect_str("three slashes", out, "/a");
  files_normalize("a/./b/../../..", out, sizeof(out));
  expect_str("relative", out, "..");
}

static void test_project_dir(void) {
  char out[512];
  files_project_dir("/g/Game.csproj", out, sizeof(out));
  expect_str("csproj", out, "/g");
  files_project_dir("/g/Game.tcsb", out, sizeof(out));
  expect_str("tcsb", out, "/g");
  files_project_dir("/g/.lub/Game.tcsb", out, sizeof(out));
  expect_str("tcsb built in .lub", out, "/g");
}

// a/x.txt, deflated (method 8)
static const unsigned char k_deflated[] = {
    0x50, 0x4b, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00,
    0x21, 0x5c, 0xd2, 0x2c, 0x2f, 0xe9, 0x10, 0x00, 0x00, 0x00, 0x58, 0x00,
    0x00, 0x00, 0x07, 0x00, 0x00, 0x00, 0x61, 0x2f, 0x78, 0x2e, 0x74, 0x78,
    0x74, 0x4b, 0xce, 0xcf, 0x2d, 0x28, 0x4a, 0x2d, 0x2e, 0x4e, 0x4d, 0x51,
    0x48, 0xa6, 0x26, 0x13, 0x00, 0x50, 0x4b, 0x01, 0x02, 0x14, 0x03, 0x14,
    0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00, 0x21, 0x5c, 0xd2, 0x2c, 0x2f,
    0xe9, 0x10, 0x00, 0x00, 0x00, 0x58, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00,
    0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80, 0x01, 0x00,
    0x00, 0x00, 0x00, 0x61, 0x2f, 0x78, 0x2e, 0x74, 0x78, 0x74, 0x50, 0x4b,
    0x05, 0x06, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x35, 0x00,
    0x00, 0x00, 0x35, 0x00, 0x00, 0x00, 0x00, 0x00};

static void test_pack(void) {
  FileSource pack;
  FileError err;
  expect("the zip of cs-lib reads as a pack",
         files_pack(&pack, lub_cs_lib_pack, lub_cs_lib_pack_size, &err));
  FileStat st;
  expect("lubx/Text.cs is a file",
         pack.ops->stat(&pack, "lubx/Text.cs", &st) && st.kind == FILE_REGULAR);
  expect("lubx is a directory",
         pack.ops->stat(&pack, "lubx", &st) && st.kind == FILE_DIRECTORY);
  expect("lubx/Missing.cs is missing",
         !pack.ops->stat(&pack, "lubx/Missing.cs", &st));
  FileList top;
  expect("the top lists", pack.ops->list(&pack, "", &top, &err));
  expect("the top is lub/, lub_stub.cs, lubx/",
         top.count == 3 && !strcmp(top.entries[0].name, "lub") &&
             top.entries[0].kind == FILE_DIRECTORY &&
             !strcmp(top.entries[1].name, "lub_stub.cs") &&
             top.entries[1].kind == FILE_REGULAR &&
             !strcmp(top.entries[2].name, "lubx"));
  files_list_free(&top);

  FileSource refused;
  bool read = files_pack(&refused, k_deflated, sizeof k_deflated, &err);
  expect("a compressed entry is refused", !read);
  if (!read)
    expect_str("the reason", err.text,
               "a/x.txt in the pack is compressed (method 8): a pack holds "
               "only stored entries");
}

// The process's mounts: cs-lib is the pack until --mount gives it a directory
static void test_mount(void) {
  FileError err;
  expect("--mount cs-lib=<a directory> mounts",
         files_mount("cs-lib=tests/c\n", &err));
  char real[512];
  expect("cs-lib has a real path",
         files_real_path(NULL, "cs-lib/files_smoke.c", real, sizeof(real)));
  char want[512];
  files_from_cwd("tests/c/files_smoke.c", want, sizeof(want));
  expect_str("cs-lib/... is in the directory", real, want);
  expect("the mounts are set once", !files_mount("", &err));
  expect("a relative path without a root fails",
         !files_real_path(NULL, "Game.cs", real, sizeof(real)));
}

int main(void) {
  test_normalize();
  test_project_dir();
  test_pack();
  test_mount();
  if (failures) {
    SDL_Log("files_smoke: %d failure(s)", failures);
    return 1;
  }
  SDL_Log("PASS: files_smoke");
  return 0;
}
