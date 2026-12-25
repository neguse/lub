// `lub edit [<Game>.csproj] [options] [-- args]` (player_launch.h) runs the app
// that the player carries, lider (lider/README.md), with
//   its root     the pack that the player carries, or the directory that
//                `--mount lider=<dir>` gives: lider's source, which is built
//                and reloaded as any project is. The app is the .tcsb at its
//                top, or when there is none the .csproj there
//   work/        the game's directory, or without a game the mount that lider
//                declares (the directory that lub was started in)
//   dict/        the dictionary of its Japanese input, which is no part of the
//                pack: lider/data beside the directory of lub, where both a
//                release and a checkout have it
//   App.Args     the game's path as the app sees it, then what follows --
// --mount gives work/ and dict/ other directories. The game that the app opens
// has the mounts that its .csproj declares (src/files.h).
#include "api_internal.h"
#include "debug.h"
#include "files.h"
#include "log.h"
#include "opened.h"
#include "path_util.h"
#include "player_launch.h"
#include "vm_origin.h"
#include <SDL3/SDL.h>
#define SDL_MAIN_NOIMPL // main is where LUB_PLAYER_MAIN is
#include <lub/lub_player.h>
#include <string.h>

// The pack of the app, or no ops: the app is a file of this machine.
static FileSource pack;

// The directory in the line "<prefix>=<dir>" of --mount, into out. With `takes`
// the line goes. false when there is none.
static bool find_mount(LubHostOpts *host, const char *prefix, bool takes,
                       char *out, size_t size) {
  size_t prefix_size = strlen(prefix);
  char *line = (char *)host->mounts.ptr;
  while (host->mounts.len > 0 && *line) {
    char *end = strchr(line, '\n');
    if (strncmp(line, prefix, prefix_size) == 0 && line[prefix_size] == '=') {
      const char *dir = line + prefix_size + 1;
      SDL_snprintf(out, size, "%.*s", (int)(end - dir), dir);
      if (takes) {
        host->mounts.len -= (int32_t)(end + 1 - line);
        memmove(line, end + 1, strlen(end + 1) + 1);
      }
      return true;
    }
    line = end + 1;
  }
  return false;
}

static bool give_mount(LubHostOpts *host, const char *prefix, const char *dir) {
  char line[FILES_PATH_MAX + FILES_PREFIX_MAX];
  SDL_snprintf(line, sizeof line, "%s=%s", prefix, dir);
  return player_args_add_line(&host->defaults, line);
}

// The game: its directory is work/, and its path is the first argument.
static bool give_game(LubHostOpts *host, const char *word) {
  char game[FILES_PATH_MAX], work[FILES_PATH_MAX], given[FILES_PATH_MAX];
  files_from_cwd(word, game, sizeof game);
  if (!path_ends_with(game, ".csproj") || !launch_is_file(game)) {
    log_error("lub edit: %s is not a .csproj", word);
    return false;
  }
  host->game = lub_str_c(SDL_strdup(game));
  if (find_mount(host, "work", false, given, sizeof given)) {
    files_from_cwd(given, work, sizeof work);
  } else {
    files_project_dir(game, work, sizeof work);
    if (!give_mount(host, "work", work))
      return false;
  }
  size_t size = strlen(work);
  if (strncmp(game, work, size) != 0 || game[size] != '/') {
    log_error("lub edit: %s is not under the directory given to work/ (%s)",
              word, work);
    return false;
  }
  // Each argument ends with a NUL
  size_t first = strlen("work") + strlen(game + size) + 1;
  char *args = (char *)SDL_malloc(first + (size_t)host->args.len);
  if (!args)
    return false;
  SDL_snprintf(args, first, "work%s", game + size);
  if (host->args.len > 0)
    memcpy(args + first, host->args.ptr, (size_t)host->args.len);
  host->args = (LubStr){args, (int32_t)first + host->args.len};
  return true;
}

static void give_dictionary(LubHostOpts *host) {
  char dir[FILES_PATH_MAX];
  // The web has neither a directory of lub nor the dictionary
  const char *base = SDL_GetBasePath();
  SDL_PathInfo info;
  if (!base || find_mount(host, "dict", false, dir, sizeof dir))
    return;
  SDL_snprintf(dir, sizeof dir, "%s../lider/data", base);
  files_normalize(dir, dir, sizeof dir);
  if (SDL_GetPathInfo(dir, &info) && info.type == SDL_PATHTYPE_DIRECTORY)
    give_mount(host, "dict", dir);
}

// The name of the only file at the top of source that ends so. false when there
// is none, or more than one.
static bool find_only(const FileSource *source, const char *end, char *out,
                      size_t size) {
  FileList list;
  FileError error;
  int count = 0;
  if (!source->ops->list(source, "", &list, &error))
    return false;
  for (int i = 0; i < list.count; i++) {
    const FileEntry *entry = &list.entries[i];
    if (entry->stat.kind == FILE_REGULAR && path_ends_with(entry->name, end) &&
        !count++)
      SDL_strlcpy(out, entry->name, size);
  }
  files_list_free(&list);
  return count == 1;
}

static bool find_app(const FileSource *source, const char *where, char *out,
                     size_t size) {
  if (find_only(source, ".tcsb", out, size) ||
      find_only(source, ".csproj", out, size))
    return true;
  log_error(
      "lub edit: %s has no app to run: one .tcsb or one .csproj at its top",
      where);
  return false;
}

static Origin *open_editor(const RunOptions *options, const char **module) {
  *module = options->words[0];
  if (!pack.ops)
    return origin_of(*module, *module);
  size_t size;
  FileError error;
  char *bytes = pack.ops->read(&pack, *module, &size, &error);
  if (bytes)
    return module_of_bytes(bytes, size, *module);
  log_error("lub edit: %s", error.text);
  return NULL;
}

SDL_AppResult launch_edit(RunOptions *options, const LubPlayer *player) {
  static const RunKind kind = {open_editor, &opened_apps, &debug_hooks, NULL};
  static char app[FILES_PATH_MAX * 2];
  LubHostOpts *host = &options->host;
  if (options->word_count > 1) {
    log_error("lub edit: unknown argument %s (give one game)",
              options->words[1]);
    return SDL_APP_FAILURE;
  }
  char given[FILES_PATH_MAX], dir[FILES_PATH_MAX], name[FILES_PATH_MAX];
  bool is_given = find_mount(host, "lider", true, given, sizeof given);
  if (!is_given && !player->editor) {
    log_error(
        "lub edit: this lub has no editor in it (--mount lider=<dir> gives "
        "it one)");
    return SDL_APP_FAILURE;
  }
  if (options->word_count && !give_game(host, options->words[0]))
    return SDL_APP_FAILURE;
  give_dictionary(host);
  if (is_given) {
    FileSource source;
    files_from_cwd(given, dir, sizeof dir);
    files_host(&source, dir);
    if (!find_app(&source, given, name, sizeof name))
      return SDL_APP_FAILURE;
    path_join(dir, name, app, sizeof app);
    launch_place(host, app);
  } else {
    FileError error;
    if (!files_pack(&pack, player->editor, *player->editor_size, &error)) {
      log_error("lub edit: the editor in lub: %s", error.text);
      return SDL_APP_FAILURE;
    }
    if (!find_app(&pack, "the editor in lub", app, sizeof app))
      return SDL_APP_FAILURE;
    host->root_pack = player->editor;
    host->root_pack_size = *player->editor_size;
    if (find_only(&pack, ".csproj", name, sizeof name))
      host->project = lub_str_c(SDL_strdup(name)); // it declares the mounts
  }
  options->words[0] = app;
  return run_begin(options, &kind);
}
