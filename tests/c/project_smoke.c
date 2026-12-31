// A program as files (src/project.h) and what the OS tells of them
// (src/watch.h), with real files that are written, renamed and deleted; and
// what lub reads in a .csproj (src/csproj.h).
#include "../../src/csproj.h"
#include "../../src/files.h"
#include "../../src/project.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>
#ifndef _WIN32
#include <unistd.h>
#endif
#ifdef __linux__
#include <sys/syscall.h>
#include <sys/wait.h>
#endif

static int failures;
static char root[512];

static void check(bool ok, const char *what) {
  if (ok)
    return;
  SDL_Log("FAIL: %s", what);
  failures++;
}

static void expect_text(const char *what, const char *got, const char *want) {
  if (!got)
    got = "(none)";
  if (strcmp(got, want) == 0)
    return;
  SDL_Log("FAIL: %s: got \"%s\", want \"%s\"", what, got, want);
  failures++;
}

static int compare_last_first(const void *a, const void *b) {
  return strcmp(*(char *const *)b, *(char *const *)a);
}

// SDL has no recursive delete. What is in a directory comes before it here.
static void remove_tree(const char *dir) {
  int count = 0;
  char **all = SDL_GlobDirectory(dir, NULL, 0, &count);
  if (all) {
    qsort(all, (size_t)count, sizeof all[0], compare_last_first);
    for (int i = 0; i < count; i++) {
      char path[1024];
      SDL_snprintf(path, sizeof path, "%s/%s", dir, all[i]);
      SDL_RemovePath(path);
    }
    SDL_free(all);
  }
  SDL_RemovePath(dir);
}

static const char *at(const char *name) {
  static char paths[4][1024];
  static int next;
  char *path = paths[next++ % 4];
  SDL_snprintf(path, sizeof paths[0], "%s/%s", root, name);
  return path;
}

static void write_file(const char *name, const char *text) {
  char path[1024];
  SDL_strlcpy(path, at(name), sizeof path);
  char *slash = strrchr(path, '/');
  *slash = 0;
  SDL_CreateDirectory(path);
  *slash = '/';
  check(SDL_SaveFile(path, text, strlen(text)), path);
}

// What the project says when it is asked as a game asks it: the names of the
// files that are new or different, and with a - in front of those that are
// gone, in order. "" when the OS tells nothing within two seconds.
static const char *change_of(Project *project) {
  static char text[4096];
  text[0] = 0;
  Uint64 end = SDL_GetTicks() + 2000;
  while (!project_may_have_changed(project)) {
    if (SDL_GetTicks() > end)
      return "";
    SDL_Delay(1);
  }
  // What one deed of a program does comes in several pieces on some OS
  char *names[256];
  int count = 0;
  for (int i = 0; i < 20; i++) {
    ProjectChange change = project_change(project, false);
    for (int32_t k = 0; k < change.error_count; k++)
      SDL_Log("  %s: %s", change.errors[k].path, change.errors[k].text);
    for (int32_t k = 0; k < change.count; k++) {
      const char *name = change.files[k].path;
      char *mine = NULL;
      SDL_asprintf(&mine, "%s%s", change.files[k].text ? "" : "-", name);
      names[count++] = mine;
    }
    if (count > 0 && i > 2)
      break;
    SDL_Delay(5);
  }
  for (int i = 1; i < count; i++)
    for (int k = i; k > 0 && strcmp(names[k - 1], names[k]) > 0; k--) {
      char *other = names[k];
      names[k] = names[k - 1];
      names[k - 1] = other;
    }
  for (int i = 0; i < count; i++) {
    SDL_strlcat(text, i ? " " : "", sizeof text);
    SDL_strlcat(text, names[i], sizeof text);
    SDL_free(names[i]);
  }
  return text;
}

static const SourceText *source_of(Project *project, const char *path) {
  int32_t count;
  const SourceText *sources = project_sources(project, &count);
  for (int32_t i = 0; i < count; i++)
    if (strcmp(sources[i].path, path) == 0)
      return &sources[i];
  static const SourceText none;
  return &none;
}

static int count_of(const ProjectChange *change, const char *end) {
  int found = 0;
  for (int32_t i = 0; i < change->count; i++) {
    const char *path = change->files[i].path;
    if (strlen(path) >= strlen(end) &&
        strcmp(path + strlen(path) - strlen(end), end) == 0)
      found++;
  }
  return found;
}

// ---- What a .csproj says

static void attributes(void) {
  char out[256] = "";
  const char *tag = " Include=\"../A&amp;B/&#x41;&#66;&lt;&unknown;.csproj\"\n"
                    "  Lub\r\n=\n'Source' ";
  size_t size = strlen(tag);
  csproj_attr(tag, size, "Include", out, sizeof out);
  expect_text("Include", out, "../A&B/AB<&unknown;.csproj");
  csproj_attr(tag, size, "Lub", out, sizeof out);
  expect_text("Lub", out, "Source");
  const char *wide = " Include=\"&#x3042;&#12354;\"";
  csproj_attr(wide, strlen(wide), "Include", out, sizeof out);
  expect_text("characters by number", out, "\xE3\x81\x82\xE3\x81\x82");
}

static void mounts(void) {
  write_file("mounts/My.Game.csproj",
             "<Project>\n  <ItemGroup>\n"
             "    <LubMount Include=\"data\" Kind=\"AppData\" />\n"
             "    <!-- <LubMount Include=\"old\" Kind=\"WorkDir\" /> -->\n"
             "    <LubMount\n Kind='WorkDir' Include='work'/>\n"
             "    <LubMounts Include=\"not\" />\n"
             "  </ItemGroup>\n</Project>\n");
  write_file("mounts/Bad.csproj",
             "<Project><LubMount Include=\"x\" Kind=\"Home\" /></Project>");
  FileProject project;
  FileError why = {""};
  check(csproj_mounts(NULL, at("mounts/My.Game.csproj"), &project, &why),
        why.text);
  expect_text("the name is that of the file", project.name, "My.Game");
  check(project.count == 2 && project.mounts[0].kind == FILE_MOUNT_APP_DATA &&
            project.mounts[1].kind == FILE_MOUNT_WORK_DIR,
        "two mounts: data in AppData, work in WorkDir");
  expect_text("the first prefix", project.mounts[0].prefix, "data");
  expect_text("the second prefix", project.mounts[1].prefix, "work");
  check(!csproj_mounts(NULL, at("mounts/Bad.csproj"), &project, &why) &&
            strstr(why.text, "Kind=\"Home\""),
        "a Kind that lub does not know is taken");
}

// ---- Which files a program has

static void sources(void) {
  // A project below the game's directory, named by its whole path
  char text[1500];
  SDL_snprintf(text, sizeof text,
               "<Project>\n  <ProjectReference Include=\"%s/game/lib/Lib.csproj"
               "\" Lub=\"Source\" />\n</Project>\n",
               root);
  write_file("game/Game.csproj", text);
  write_file("game/lib/Lib.csproj", "<Project />\n");
  write_file("game/Game.cs", "class Game { }");
  write_file("game/lib/Lib.cs", "");
  write_file("game/deep/down/Down.cs", "");
  const char *others[] = {"game/notes.txt",       "game/bin/Debug/X.cs",
                          "game/obj/Debug/Y.cs",  "game/deep/obj/Debug/W.cs",
                          "game/.lub/V.cs",       "game/deep/.hidden/H.cs",
                          "game/bin/Release/Z.cs"};
  for (size_t i = 0; i < SDL_arraysize(others); i++)
    write_file(others[i], "");
  Project *project = project_new(at("game/Game.csproj"));
  expect_text("the name of the game", project_name(project), "Game");
  check(project_may_have_changed(project), "a project begins with a look");
  ProjectChange change = project_change(project, true);
  check(change.error_count == 0, "a program without mistakes");
  check(count_of(&change, "lib/Lib.cs") == 1, "a file in two ways is one");
  int own = 0, engine = 0, standard = 0;
  for (int32_t i = 0; i < change.count; i++) {
    const SourceText *file = &change.files[i];
    bool is_engine = strncmp(file->path, "cs-lib/", 7) == 0,
         is_standard = strncmp(file->path, "tcs-system/", 11) == 0,
         is_own = !is_engine && !is_standard;
    own += is_own;
    engine += is_engine;
    standard += is_standard;
    check(file->is_library == !is_own, "what lub carries is a library");
  }
  check(own == 3, "Game.cs, lib/Lib.cs and deep/down/Down.cs");
  check(engine > 5 && standard > 10, "the engine and the standard library");
  check(count_of(&change, "tcs-system/tcs/Primitives.ref.cs") == 1 &&
            count_of(&change, "cs-lib/Lub.ref.cs") == 1,
        "files that lub carries, by their names");
  expect_text("the text", source_of(project, "Game.cs")->text,
              "class Game { }");
  project_free(project);

  // Characters by name, and line breaks around the =
  write_file("other/Other.csproj",
             "<Project>\n  <ProjectReference Include=\"../A&amp;B/Lib.csproj\" "
             "Lub=\n\"Source\" />\n  <ProjectReference Include=\"../no.csproj\""
             " />\n</Project>\n");
  write_file("A&B/Lib.csproj", "<Project />\n");
  write_file("A&B/AB.cs", "");
  project = project_new(at("other/Other.csproj"));
  change = project_change(project, true);
  check(change.error_count == 0 && count_of(&change, "../A&B/AB.cs") == 1,
        "the sources of another project");
  project_free(project);

  // A project in the directory above has the files of the game as well
  write_file("above/game/Under.csproj",
             "<Project><ProjectReference Include=\"../Shared.csproj\" "
             "Lub=\"Source\" /></Project>\n");
  write_file("above/game/Under.cs", "");
  write_file("above/Shared.csproj", "<Project />\n");
  write_file("above/Shared.cs", "");
  project = project_new(at("above/game/Under.csproj"));
  change = project_change(project, true);
  check(count_of(&change, "Under.cs") == 1 &&
            source_of(project, "Under.cs")->text,
        "a file of the game that the project above has too");
  check(source_of(project, "../Shared.cs")->text != NULL,
        "a file of the project above");
  project_free(project);

  // An editor may be there before the first look
  project = project_new(at("above/game/Under.csproj"));
  project_edit(project, "../Shared.cs", "draft");
  project_edit(project, "../../X.cs", "draft");
  project_edit(project, "cs-lib/Lub.ref.cs", "draft");
  project_change(project, true);
  expect_text("a draft from the start",
              source_of(project, "../Shared.cs")->text, "draft");
  check(!source_of(project, "../../X.cs")->text, "a draft of another program");
  check(source_of(project, "cs-lib/Lub.ref.cs")->is_library &&
            strcmp(source_of(project, "cs-lib/Lub.ref.cs")->text, "draft") != 0,
        "a draft of the library");
  project_free(project);

  // What would make it another program on .NET
  write_file("chosen/Chosen.csproj",
             "<Project>\n  <Compile Remove=\"old/**\" />\n"
             "  <Compile Update=\"A.cs\" DependentUpon=\"B.cs\" />\n"
             "</Project>\n");
  project = project_new(at("chosen/Chosen.csproj"));
  change = project_change(project, true);
  check(change.error_count == 1 && change.count == 0 &&
            strstr(change.errors[0].text, "Compile Remove=\"old/**\""),
        "a .csproj that chooses its sources");
  project_free(project);

  // A project that is not there, until it is
  write_file("late/Late.csproj",
             "<Project><ProjectReference Include=\"../later/Later.csproj\" "
             "Lub=\"Source\" /></Project>\n");
  write_file("late/Late.cs", "");
  project = project_new(at("late/Late.csproj"));
  change = project_change(project, true);
  check(change.error_count == 1 && change.count == 0 &&
            strcmp(change.errors[0].path, "Late.csproj") == 0 &&
            strstr(change.errors[0].text, "later/Later.csproj"),
        "a reference to nothing is a mistake of the .csproj");
  write_file("later/Later.cs", "");
  write_file("later/Later.csproj", "<Project />");
  const char *names = change_of(project);
  check(strstr(names, "../later/Later.cs") && strstr(names, "Late.cs"),
        "a project that came later");
  project_free(project);
}

// How many files of a program are none of what lub carries.
static int own_of(Project *project) {
  int32_t count;
  const SourceText *sources = project_sources(project, &count);
  int own = 0;
  for (int32_t i = 0; i < count; i++)
    own += sources[i].text && !sources[i].is_library;
  return own;
}

// Projects in a root of the machine. drive is what is in front of its /.
static void in_root(const char *drive) {
  char path[64];
  SDL_snprintf(path, sizeof path, "%s/low/Low.csproj", drive);
  Project *project = project_new(path);
  ProjectChange change = project_change(project, true);
  check(change.error_count == 0, "a project in the root");
  check(own_of(project) == 3, "a file below the root is one");
  expect_text("the game below", source_of(project, "Low.cs")->text, "low");
  expect_text("the root above", source_of(project, "../Top.cs")->text, "top");
  expect_text("beside it", source_of(project, "../side/Side.cs")->text, "side");
  project_edit(project, "../Top.cs", "draft");
  project_change(project, false);
  expect_text("a draft in the root", source_of(project, "../Top.cs")->text,
              "draft");
  check(own_of(project) == 3, "a draft in the root is no other file");
  project_free(project);

  SDL_snprintf(path, sizeof path, "%s/Top.csproj", drive);
  project = project_new(path);
  project_change(project, true);
  check(own_of(project) == 3, "a game in the root");
  project_edit(project, "low/Low.cs", "draft");
  project_change(project, false);
  expect_text("a draft below the root", source_of(project, "low/Low.cs")->text,
              "draft");
  check(own_of(project) == 3, "a draft below the root is no other file");
  project_free(project);
}

// A directory as a root: for a process of its own on Linux, and by the letter
// of a drive on Windows. The other OS let only an administrator do so.
static void roots(void) {
  write_file("top/Top.csproj",
             "<Project><ProjectReference Include=\"side/Side.csproj\" "
             "Lub=\"Source\" /></Project>\n");
  write_file("top/Top.cs", "top");
  write_file("top/side/Side.csproj", "<Project />\n");
  write_file("top/side/Side.cs", "side");
  write_file("top/low/Low.csproj",
             "<Project><ProjectReference Include=\"../Top.csproj\" "
             "Lub=\"Source\" /></Project>\n");
  write_file("top/low/Low.cs", "low");
#if defined(__linux__)
  enum { NEW_USER = 0x10000000, NOT_ALLOWED = 77 };
  pid_t child = fork();
  if (child == 0) {
    if (syscall(SYS_unshare, NEW_USER) != 0 || chroot(at("top")) != 0 ||
        chdir("/") != 0)
      _exit(NOT_ALLOWED);
    failures = 0;
    in_root("");
    _exit(failures ? 1 : 0);
  }
  int status = 0;
  check(child > 0 && waitpid(child, &status, 0) == child && WIFEXITED(status),
        "a process with a root of its own");
  if (WEXITSTATUS(status) == NOT_ALLOWED)
    SDL_Log("this system gives a process no root of its own");
  else
    check(WEXITSTATUS(status) == 0, "projects in the root");
#elif defined(_WIN32)
  char drive[] = "Z:", command[1200];
  while (drive[0] > 'D' && SDL_GetPathInfo(drive, NULL))
    drive[0]--;
  SDL_snprintf(command, sizeof command, "subst %s \"%s\"", drive, at("top"));
  for (char *c = strchr(command, '"'); *c; c++)
    if (*c == '/')
      *c = '\\';
  check(system(command) == 0, "a drive");
  in_root(drive);
  SDL_snprintf(command, sizeof command, "subst %s /D", drive);
  check(system(command) == 0, "no drive");
#endif
}

// ---- What changes while the game runs

static void changes(void) {
  write_file("edit/Edit.csproj", "<Project />\n");
  write_file("edit/A.cs", "1");
  write_file("edit/sub/B.cs", "1");
  Project *project = project_new(at("edit/Edit.csproj"));
  project_change(project, true);
  // Whatever writing the files has left behind
  SDL_Delay(150);
  while (project_may_have_changed(project))
    project_change(project, false);

  write_file("edit/A.cs", "2");
  expect_text("in place", change_of(project), "A.cs");
  expect_text("in place, the text", source_of(project, "A.cs")->text, "2");
  // The same size in the same moment
  write_file("edit/A.cs", "3");
  expect_text("at once again", change_of(project), "A.cs");
  expect_text("the text again", source_of(project, "A.cs")->text, "3");

  write_file("edit/A.cs~", "4");
  check(SDL_RenamePath(at("edit/A.cs~"), at("edit/A.cs")), "a rename");
  expect_text("by rename", change_of(project), "A.cs");
  expect_text("by rename, the text", source_of(project, "A.cs")->text, "4");
  write_file("edit/A.cs", "5");
  expect_text("in place after a rename", change_of(project), "A.cs");

  write_file("edit/sub/C.cs", "1");
  expect_text("a new file", change_of(project), "sub/C.cs");
  SDL_RemovePath(at("edit/sub/C.cs"));
  expect_text("a file less", change_of(project), "-sub/C.cs");
  SDL_RenamePath(at("edit/sub/B.cs"), at("edit/sub/D.cs"));
  expect_text("another name", change_of(project), "-sub/B.cs sub/D.cs");

  // Directories: what was in one before it was watched, and what comes after
  write_file("edit/new/deep/E.cs", "1");
  expect_text("a new directory", change_of(project), "new/deep/E.cs");
  write_file("edit/new/deep/F.cs", "1");
  write_file("edit/new/G.cs", "1");
  expect_text("files in a new directory", change_of(project),
              "new/G.cs new/deep/F.cs");
  SDL_RenamePath(at("edit/new"), at("edit/moved"));
  expect_text("a directory that moves", change_of(project),
              "-new/G.cs -new/deep/E.cs -new/deep/F.cs "
              "moved/G.cs moved/deep/E.cs moved/deep/F.cs");
  write_file("edit/moved/deep/E.cs", "2");
  expect_text("a file in a directory that moved", change_of(project),
              "moved/deep/E.cs");
  remove_tree(at("edit/moved"));
  expect_text("a directory less", change_of(project),
              "-moved/G.cs -moved/deep/E.cs -moved/deep/F.cs");

  // Writing the same, and files of no program
  write_file("edit/A.cs", "5");
  write_file("edit/obj/X.cs", "1");
  write_file("edit/notes.txt", "1");
  expect_text("nothing to say", change_of(project), "");

  // An editor's text stands in front of the disk
  project_edit(project, "A.cs", "draft");
  expect_text("a draft", change_of(project), "A.cs");
  expect_text("its text", source_of(project, "A.cs")->text, "draft");
  write_file("edit/A.cs", "6");
  expect_text("the disk behind a draft", change_of(project), "");
  project_edit(project, "A.cs", NULL);
  expect_text("no draft", change_of(project), "A.cs");
  expect_text("the disk again", source_of(project, "A.cs")->text, "6");
  project_edit(project, "New.cs", "new");
  expect_text("a draft of a file that is not there", change_of(project),
              "New.cs");
  project_edit(project, "New.cs", NULL);
  expect_text("and without it", change_of(project), "-New.cs");

  write_file("more/More.csproj", "<Project />");
  write_file("more/More.cs", "1");
  write_file("edit/Edit.csproj",
             "<Project><ProjectReference Include=\"../more/More.csproj\" "
             "Lub=\"Source\" /></Project>");
  expect_text("a reference more", change_of(project), "../more/More.cs");
  write_file("more/More.cs", "2");
  expect_text("a file of another project", change_of(project),
              "../more/More.cs");
  project_edit(project, "../more/More.cs", "draft");
  expect_text("a draft of it", change_of(project), "../more/More.cs");
  project_edit(project, "../more/New.cs", "draft");
  expect_text("a draft of a new one", change_of(project), "../more/New.cs");

  // On the disk these would not be of the program either
  static const char *const others[] = {
      ".",
      "",
      "notes.txt",
      "obj/X.cs",
      "sub/.hidden/X.cs",
      "../X.cs",
      "../elsewhere/X.cs",
      "cs-lib/Lub.ref.cs",
      "../more/bin/X.cs",
  };
  for (size_t i = 0; i < SDL_arraysize(others); i++) {
    project_edit(project, others[i], "draft");
    expect_text(others[i], change_of(project), "");
  }

  // Nothing reads a file again that has been as it is for some seconds
  SDL_Delay(3500);
  write_file("edit/notes.txt", "2");
  expect_text("a look at old files", change_of(project), "");
  SDL_RenamePath(at("edit/sub/D.cs"), at("edit/sub/D.txt"));
  expect_text("a file that goes away", change_of(project), "-sub/D.cs");
  SDL_RenamePath(at("edit/sub/D.txt"), at("edit/sub/D.cs"));
  expect_text("and comes back", change_of(project), "sub/D.cs");
  expect_text("its text", source_of(project, "sub/D.cs")->text, "1");
  // The same before anyone looks. It is still watched then
  SDL_RenamePath(at("edit/sub/D.cs"), at("edit/sub/D.txt"));
  SDL_RenamePath(at("edit/sub/D.txt"), at("edit/sub/D.cs"));
  expect_text("away and back at once", change_of(project), "");
  write_file("edit/sub/D.cs", "2");
  expect_text("in place after it was away", change_of(project), "sub/D.cs");
  write_file("edit/sub/D.cs", "");
  expect_text("a file that is made empty", change_of(project), "sub/D.cs");

  // Nothing happens now, and asking costs next to nothing
  while (project_may_have_changed(project))
    project_change(project, false);
  Uint64 begin = SDL_GetPerformanceCounter();
  int told = 0;
  for (int i = 0; i < 1000; i++)
    told += project_may_have_changed(project);
  double each = (double)(SDL_GetPerformanceCounter() - begin) * 1e3 /
                (double)SDL_GetPerformanceFrequency();
  check(told == 0, "a change while nothing happens");
  SDL_Log("a question while nothing happens: %.2f us", each);
  project_free(project);
}

// A link to a directory. On Windows a junction, which needs no right that not
// everybody has.
static bool link_directory(const char *to, const char *from) {
#ifdef _WIN32
  char command[2200];
  SDL_snprintf(command, sizeof command, "mklink /J \"%s\" \"%s\" > nul", from,
               to);
  for (char *c = strchr(command, '"'); *c; c++)
    if (*c == '/')
      *c = '\\';
  return system(command) == 0;
#else
  return symlink(to, from) == 0;
#endif
}

// A source that a link leads to is written at another place.
static void links(void) {
  write_file("links/Links.csproj", "<Project />\n");
  write_file("elsewhere/dir/A.cs", "1");
  check(link_directory(at("elsewhere/dir"), at("links/dir")), "a link");
  Project *project = project_new(at("links/Links.csproj"));
  project_change(project, true);
  expect_text("a file in a directory by a link",
              source_of(project, "dir/A.cs")->text, "1");
  SDL_Delay(150);
  while (project_may_have_changed(project))
    project_change(project, false);
  write_file("elsewhere/dir/A.cs", "2");
  expect_text("written where the link leads", change_of(project), "dir/A.cs");
#ifndef _WIN32
  write_file("elsewhere/B.cs", "1");
  check(symlink(at("elsewhere/B.cs"), at("links/B.cs")) == 0, "a link");
  expect_text("a file by a link", change_of(project), "B.cs");
  SDL_Delay(150);
  while (project_may_have_changed(project))
    project_change(project, false);
  write_file("elsewhere/B.cs", "2");
  expect_text("written where that leads", change_of(project), "B.cs");
#endif
  project_free(project);
}

static bool git(const char *arguments) {
  char command[2048];
  SDL_snprintf(command, sizeof command,
               "git -C \"%s/tree\" -c user.name=t -c user.email=t@t.invalid "
               "-c commit.gpgsign=false -c core.hooksPath=/dev/null %s",
               root, arguments);
  return system(command) == 0;
}

static void checkout(void) {
  write_file("tree/Tree.csproj", "<Project />\n");
  for (int i = 0; i < 20; i++) {
    char name[64];
    SDL_snprintf(name, sizeof name, "tree/dir%d/F%02d.cs", i % 4, i);
    write_file(name, "1");
  }
  write_file("tree/Old.cs", "1");
  if (!git("init -q -b one") || !git("add .") || !git("commit -q -m one")) {
    SDL_Log("no git here: a checkout is not tried");
    return;
  }
  git("checkout -q -b two");
  for (int i = 0; i < 20; i++) {
    char name[64];
    SDL_snprintf(name, sizeof name, "tree/dir%d/F%02d.cs", i % 4, i);
    write_file(name, "2");
  }
  SDL_RemovePath(at("tree/Old.cs"));
  write_file("tree/fresh/New.cs", "2");
  git("add -A .");
  git("commit -q -m two");
  Project *project = project_new(at("tree/Tree.csproj"));
  project_change(project, true);
  check(git("checkout -q one"), "git checkout one");
  int changed = 0;
  bool has_old = false, has_new = false;
  for (Uint64 end = SDL_GetTicks() + 1000; SDL_GetTicks() < end && changed < 22;
       SDL_Delay(1)) {
    if (!project_may_have_changed(project))
      continue;
    ProjectChange change = project_change(project, false);
    changed += change.count;
    has_old = has_old || (count_of(&change, "Old.cs") == 1 &&
                          source_of(project, "Old.cs")->text);
    has_new = has_new || (count_of(&change, "/New.cs") == 1 &&
                          !source_of(project, "fresh/New.cs")->text);
  }
  check(changed == 22 && has_old && has_new, "22 files by git checkout");
  expect_text("the text", source_of(project, "dir3/F19.cs")->text, "1");
  project_free(project);
}

#ifdef __linux__
// cs-lib as a directory of the disk, for those who write it
static void library_on_disk(void) {
  write_file("lib/Own.cs", "1");
  write_file("with/With.csproj", "<Project />\n");
  char overrides[1200];
  SDL_snprintf(overrides, sizeof overrides, "cs-lib=%s\n", at("lib"));
  FileError why;
  check(files_mount(&(FileMounting){.overrides = overrides}, &why),
        "a directory for cs-lib");
  Project *project = project_new(at("with/With.csproj"));
  project_change(project, true);
  project_edit(project, "cs-lib/Own.cs", "draft");
  expect_text("a draft of the library", change_of(project), "cs-lib/Own.cs");
  const SourceText *own = source_of(project, "cs-lib/Own.cs");
  expect_text("its text", own->text, "draft");
  check(own->is_library, "with a draft it is no library any more");
  project_edit(project, "cs-lib/Own.cs", NULL);
  expect_text("the library without it", change_of(project), "cs-lib/Own.cs");
  expect_text("the disk again", source_of(project, "cs-lib/Own.cs")->text, "1");
  project_free(project);
}
#endif

int main(void) {
  SDL_snprintf(root, sizeof root, "%sproject_fixture", SDL_GetBasePath());
  char clean[512];
  files_normalize(root, clean, sizeof clean);
  SDL_strlcpy(root, clean, sizeof root);
  remove_tree(root);
#ifdef __linux__
  // The mounts are set once in a process
  pid_t child = fork();
  if (child == 0) {
    library_on_disk();
    _exit(failures ? 1 : 0);
  }
  int status = 0;
  check(child > 0 && waitpid(child, &status, 0) == child && WIFEXITED(status) &&
            WEXITSTATUS(status) == 0,
        "a library on the disk");
#endif
  FileError why;
  check(files_mount(&(FileMounting){0}, &why), "the mounts");
  attributes();
  mounts();
  sources();
  roots();
  changes();
  links();
  checkout();
  remove_tree(root);
  if (failures) {
    SDL_Log("project_smoke: %d failure(s)", failures);
    return 1;
  }
  SDL_Log("PASS: project_smoke");
  return 0;
}
