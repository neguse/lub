// Smoke test for the file layer (src/files.h): how a path is folded, the pack
// reader over the cs-lib embedded in lub and over a zip it must refuse, the
// mounts and the views of the apps.
#include "../../src/files.h"
#include "../../src/path_util.h"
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
  files_normalize("C:\\game\\..", out, sizeof(out));
  expect_str("the root of a drive", out, "C:/");
}

static void test_project_dir(void) {
  char out[512];
  files_project_dir("/g/Game.csproj", out, sizeof(out));
  expect_str("csproj", out, "/g");
  files_project_dir("/g/Game.tcsb", out, sizeof(out));
  expect_str("tcsb", out, "/g");
  files_project_dir("/Game.csproj", out, sizeof(out));
  expect_str("a game at the root", out, "/");
  files_project_dir("C:/Game.csproj", out, sizeof(out));
  expect_str("a game at the root of a drive", out, "C:/");
}

static void test_join(void) {
  char out[16];
  path_join("/g", "Game.cs", out, sizeof(out));
  expect_str("a name in a directory", out, "/g/Game.cs");
  path_join("/", "g/Game.cs", out, sizeof(out));
  expect_str("a name in the root", out, "/g/Game.cs");
  path_join("C:/", "Game.cs", out, sizeof(out));
  expect_str("a name in the root of a drive", out, "C:/Game.cs");
  path_join("", "Game.cs", out, sizeof(out));
  expect_str("a name in no directory", out, "Game.cs");
  expect("a path that just fits", path_join("/g", "Game.cs", out, 11));
  expect("a path that is too long", !path_join("/g", "Game.cs", out, 10));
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
  expect("the top is Lub.ref.cs, lub/, lubx/",
         top.count == 3 && !strcmp(top.entries[0].name, "Lub.ref.cs") &&
             top.entries[0].stat.kind == FILE_REGULAR &&
             !strcmp(top.entries[1].name, "lub") &&
             top.entries[1].stat.kind == FILE_DIRECTORY &&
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

// A fresh directory under the temporary directory of the machine
static void temporary(char *out, size_t cap) {
  const char *tmp = SDL_getenv("TMPDIR");
  if (!tmp || !*tmp)
    tmp = SDL_getenv("TEMP");
  if (!tmp || !*tmp)
    tmp = "/tmp";
  char raw[1024];
  SDL_snprintf(raw, sizeof(raw), "%s/lub-files-smoke-%" SDL_PRIu64, tmp,
               SDL_GetTicksNS());
  // As lub names it: '/'-separated and folded
  files_normalize(raw, out, cap);
}

// The process's mounts: tcs-system is a pack, and so is cs-lib until --mount
// gives it a directory; a declared mount goes to the directory lub chooses for
// its kind, unless --mount gives its prefix one; --mount can give any other
// prefix. The app lub starts sees them all, an app another app opens sees the
// libraries only, except the game lub edit opens, which sees the libraries,
// what it declares, and the --mount of those prefixes
static void test_mount(void) {
  FileError err;
  char state[512], cwd[512], want[1024], real[1024], tests[512];
  temporary(state, sizeof(state));
  files_from_cwd(".", cwd, sizeof(cwd));
  files_from_cwd("tests", tests, sizeof(tests));
  FileProject project = {"Files",
                         {{"data", FILE_MOUNT_APP_DATA},
                          {"work", FILE_MOUNT_WORK_DIR},
                          {"given", FILE_MOUNT_APP_DATA}},
                         3};
  FileProject game = {
      "A-Game-Whose-Name-Is-Longer-Than-What-The-Directory-Of-Its-AppData-"
      "Takes",
      {{"userdata", FILE_MOUNT_APP_DATA}, {"given", FILE_MOUNT_APP_DATA}},
      2};
  char game_dir[512];
  files_from_cwd("tests/vm", game_dir, sizeof(game_dir));
  FileMounting m = {&project,
                    "work=src\nlub=src\n",
                    "cs-lib=tests/c\ngiven=tests/c\nmore=src\nwork=.\n"
                    "one=src\ntwo=src\nthree=src\nfour=src\n",
                    state,
                    game_dir,
                    &game};
  expect("the mounts are set", files_mount(&m, &err));
  expect("cs-lib has a real path",
         files_real_path(NULL, "cs-lib/files_smoke.c", real, sizeof(real)));
  files_from_cwd("tests/c/files_smoke.c", want, sizeof(want));
  expect_str("cs-lib/... is in the directory", real, want);
  FileMounting none = {0};
  expect("the mounts are set once", !files_mount(&none, &err));
  expect("a relative path without a root fails",
         !files_real_path(NULL, "Game.cs", real, sizeof(real)));

  FileView started, opened;
  files_view(&started, tests, false);
  files_view(&opened, tests, true);
  expect("AppData has a real path",
         files_real_path(&started, "data/x.txt", real, sizeof(real)));
  SDL_snprintf(want, sizeof(want), "%s/appdata/files/x.txt", state);
  expect_str("AppData is appdata/<the name in small letters>", real, want);
  SDL_snprintf(want, sizeof(want), "%s/appdata/files", state);
  SDL_PathInfo info;
  expect("AppData is made",
         SDL_GetPathInfo(want, &info) && info.type == SDL_PATHTYPE_DIRECTORY);
  files_real_path(&started, "work/CMakeLists.txt", real, sizeof(real));
  SDL_snprintf(want, sizeof(want), "%s/CMakeLists.txt", cwd);
  expect_str("WorkDir is the working directory", real, want);
  files_real_path(&started, "given/files_smoke.c", real, sizeof(real));
  files_from_cwd("tests/c/files_smoke.c", want, sizeof(want));
  expect_str("--mount gives a declared prefix its directory", real, want);
  files_real_path(&started, "more/files.h", real, sizeof(real));
  files_from_cwd("src/files.h", want, sizeof(want));
  expect_str("--mount gives a prefix nothing declares", real, want);
  expect("there is room for many of them",
         files_real_path(&started, "four/files.h", real, sizeof(real)));
  files_from_cwd("tests/c/files_smoke.c", want, sizeof(want));

  // <prefix>/.. folds first: it is the root, and a path that folds above the
  // root names nothing
  files_real_path(&started, "work/../c/files_smoke.c", real, sizeof(real));
  expect_str("work/.. is the root", real, want);
  expect("work/../../x names nothing",
         !files_names(&started, "work/../../x", &err) &&
             SDL_strstr(err.text, "outside the project"));
  // A game names no place of the machine; lub's own reads do
  files_from_cwd("CMakeLists.txt", want, sizeof(want));
  expect("an absolute path names nothing in a view",
         !files_names(&started, want, &err) &&
             SDL_strstr(err.text, "is absolute") &&
             !files_real_path(&opened, want, real, sizeof(real)));
  FileStat st;
  expect("an absolute path is the machine's without a view",
         files_stat(NULL, want, &st) && st.kind == FILE_REGULAR);
  files_from_cwd("tests/c/files_smoke.c", want, sizeof(want));

  expect("data/ is a mount of the started app",
         files_mounted(&started, "data/x.txt"));
  expect("a declared prefix stays declared when --mount gives its directory",
         files_mounted(&started, "given/x")->declared &&
             files_mounted(&started, "cs-lib/x")->declared &&
             !files_mounted(&started, "more/x")->declared);
  expect("data/ of an opened app is in its project",
         !files_mounted(&opened, "data/x.txt") &&
             files_real_path(&opened, "data/x.txt", real, sizeof(real)));
  SDL_snprintf(want, sizeof(want), "%s/data/x.txt", tests);
  expect_str("data/x.txt of an opened app", real, want);
  expect("an opened app has the libraries",
         files_mounted(&opened, "cs-lib/x") &&
             files_mounted(&opened, "tcs-system/x"));
  size_t size = 0;
  char *list = files_read(&started, "tcs-system/List.ref.cs", &size, &err);
  expect("the standard library can be read", list && size > 0);
  files_free(list);
  expect("the libraries are known by their paths",
         files_is_library("cs-lib/Lub.ref.cs") &&
             files_is_library("tcs-system/Math.cs") &&
             !files_is_library("cs-library/x.cs") &&
             !files_is_library("src/tcs-system/Math.cs"));

  // The game lub edit opens: what it declares, and the --mount of those
  // prefixes and of cs-lib, not what the started app has
  FileView edited;
  files_view(&edited, game_dir, true);
  files_real_path(&edited, "userdata/x.txt", real, sizeof(real));
  static const char cut[] =
      "appdata/"
      "a-game-whose-name-is-longer-than-what-the-directory-of-its-appd";
  SDL_snprintf(want, sizeof(want), "%s/%s/x.txt", state, cut);
  expect_str("the game's AppData, whose name is cut", real, want);
  files_real_path(&edited, "given/files_smoke.c", real, sizeof(real));
  files_from_cwd("tests/c/files_smoke.c", want, sizeof(want));
  expect_str("--mount gives the game's declared prefix", real, want);
  files_real_path(&edited, "cs-lib/files_smoke.c", real, sizeof(real));
  expect_str("--mount gives the game cs-lib", real, want);
  expect("the game has no mount of the started app's",
         !files_mounted(&edited, "work/x") &&
             !files_mounted(&edited, "more/x") &&
             !files_mounted(&edited, "data/x"));
  expect("the started app has no mount of the game's",
         !files_mounted(&started, "userdata/x"));
  expect("an app opened elsewhere has the libraries only",
         !files_mounted(&opened, "userdata/x") &&
             !files_mounted(&opened, "given/x"));

  // A root that is a pack: read from it, no real path
  FileSource pack;
  expect("the pack opens",
         files_pack(&pack, lub_cs_lib_pack, lub_cs_lib_pack_size, &err));
  FileView packed;
  files_view_pack(&packed, &pack);
  size_t len = 0;
  char *text = files_read(&packed, "Lub.ref.cs", &len, &err);
  expect("a file of the pack root reads", text && len > 0);
  files_free(text);
  expect("a file of the pack root has no real path",
         !files_real_path(&packed, "Lub.ref.cs", real, sizeof(real)));
  const char *made[] = {"appdata/files", cut, "appdata"};
  for (size_t i = 0; i < SDL_arraysize(made); i++) {
    SDL_snprintf(want, sizeof(want), "%s/%s", state, made[i]);
    SDL_RemovePath(want);
  }
  SDL_RemovePath(state);
}

int main(void) {
  test_normalize();
  test_project_dir();
  test_join();
  test_pack();
  test_mount();
  if (failures) {
    SDL_Log("files_smoke: %d failure(s)", failures);
    return 1;
  }
  SDL_Log("PASS: files_smoke");
  return 0;
}
