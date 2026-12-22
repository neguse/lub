// watch.h for each OS. What an OS can not watch is polled: `polls`.
#ifndef _GNU_SOURCE
#define _GNU_SOURCE
#endif
#include "watch.h"
#include <SDL3/SDL.h>

#define POLL_MS 100

#if defined(__linux__)
#include <errno.h>
#include <sys/inotify.h>
#include <sys/vfs.h>
#include <unistd.h>

struct Watch {
  bool polls;
  Uint64 polled;
  int queue;
};

static bool open_watch(Watch *w) {
  w->queue = inotify_init1(IN_NONBLOCK | IN_CLOEXEC);
  return w->queue >= 0;
}

static void close_watch(Watch *w) {
  if (w->queue >= 0)
    close(w->queue);
}

// The kernel tells nothing of what other machines do to a file.
static bool is_remote(const char *path) {
  struct statfs about;
  if (statfs(path, &about) != 0)
    return false;
  switch ((unsigned)about.f_type) {
  case 0x6969u:     // NFS
  case 0x517Bu:     // SMB
  case 0xFF534D42u: // CIFS
  case 0xFE534D42u: // SMB 2
  case 0x01021997u: // 9P, the drives of Windows in WSL
  case 0x65735546u: // FUSE
  case 0x786F4256u: // VirtualBox
  case 0x00C36400u: // Ceph
  case 0x5346414Fu: // AFS
    return true;
  default:
    return false;
  }
}

void watch_directory(Watch *w, const char *path) {
  if (w->polls)
    return;
  // A file that is written tells of it when it is closed, not for every piece.
  // A directory that is gone takes its watch with it.
  uint32_t of = IN_CLOSE_WRITE | IN_CREATE | IN_DELETE | IN_MOVED_FROM |
                IN_MOVED_TO | IN_MOVE_SELF | IN_DELETE_SELF | IN_ONLYDIR;
  if (is_remote(path) ||
      (inotify_add_watch(w->queue, path, of) < 0 && errno == ENOSPC))
    w->polls = true;
}

void watch_file(Watch *w, const char *path) {
  (void)w;
  (void)path;
}

static bool ask(Watch *w) {
  bool changed = false;
  _Alignas(struct inotify_event) char events[8192];
  ssize_t size;
  while ((size = read(w->queue, events, sizeof events)) > 0) {
    for (char *at = events; at < events + size;) {
      const struct inotify_event *event = (const void *)at;
      at += sizeof *event + event->len;
      // IN_IGNORED: a watch is over, after what it told
      if (!(event->mask & IN_IGNORED))
        changed = true;
    }
  }
  return changed;
}

#elif defined(__APPLE__) || defined(__FreeBSD__) || defined(__OpenBSD__) ||    \
    defined(__NetBSD__)
#include <errno.h>
#include <fcntl.h>
#include <string.h>
#include <sys/event.h>
#include <sys/mount.h>
#include <sys/param.h>
#include <sys/resource.h>
#include <sys/types.h>
#include <unistd.h>
#ifndef O_EVTONLY
#define O_EVTONLY O_RDONLY
#endif

// kqueue has no watch for what is in the files of a directory: each file and
// each directory is open for as long as it is watched.
typedef struct Opened {
  char *path;
  int file; // -1: it is gone, and the place is free
} Opened;

struct Watch {
  bool polls;
  Uint64 polled;
  int queue;
  Opened *opened;
  int count, space;
  int next; // the files are looked at in the same order each time
};

static bool open_watch(Watch *w) {
  w->queue = kqueue();
  if (w->queue < 0)
    return false;
  fcntl(w->queue, F_SETFD, FD_CLOEXEC);
  // A program begins with room for 256 open files on macOS
  struct rlimit room;
  if (getrlimit(RLIMIT_NOFILE, &room) == 0 && room.rlim_cur < 8192) {
    room.rlim_cur = room.rlim_max < 8192 ? room.rlim_max : 8192;
    setrlimit(RLIMIT_NOFILE, &room);
  }
  return true;
}

static void close_watch(Watch *w) {
  for (int i = 0; i < w->count; i++) {
    if (w->opened[i].file >= 0)
      close(w->opened[i].file);
    SDL_free(w->opened[i].path);
  }
  SDL_free(w->opened);
  if (w->queue >= 0)
    close(w->queue);
}

static void add(Watch *w, const char *path) {
  if (w->polls)
    return;
  int place = -1;
  for (int i = 0; i < w->count; i++) {
    int at = (w->next + i) % w->count;
    if (strcmp(w->opened[at].path, path) != 0)
      continue;
    w->next = at + 1;
    if (w->opened[at].file >= 0)
      return;
    place = at;
    break;
  }
  int file = open(path, O_EVTONLY | O_CLOEXEC);
  if (file < 0) {
    if (errno == EMFILE || errno == ENFILE)
      w->polls = true;
    return;
  }
  bool is_told = true;
#ifdef __APPLE__
  struct statfs about;
  is_told = fstatfs(file, &about) != 0 || (about.f_flags & MNT_LOCAL) != 0;
#endif
  if (place < 0) {
    if (w->count == w->space) {
      int space = w->space ? w->space * 2 : 64;
      Opened *more =
          (Opened *)SDL_realloc(w->opened, sizeof(Opened) * (size_t)space);
      if (!more) {
        close(file);
        w->polls = true;
        return;
      }
      w->opened = more;
      w->space = space;
    }
    place = w->count++;
    w->opened[place].path = SDL_strdup(path);
  }
  w->opened[place].file = file;
  struct kevent wanted;
  EV_SET(&wanted, file, EVFILT_VNODE, EV_ADD | EV_CLEAR,
         NOTE_WRITE | NOTE_EXTEND | NOTE_DELETE | NOTE_RENAME | NOTE_REVOKE, 0,
         NULL);
  if (!is_told || kevent(w->queue, &wanted, 1, NULL, 0, NULL) != 0)
    w->polls = true;
}

void watch_directory(Watch *w, const char *path) { add(w, path); }
void watch_file(Watch *w, const char *path) { add(w, path); }

static bool ask(Watch *w) {
  bool changed = false;
  struct kevent events[64];
  struct timespec now = {0, 0};
  int count;
  while ((count = kevent(w->queue, NULL, 0, events, 64, &now)) > 0) {
    changed = true;
    for (int i = 0; i < count; i++) {
      if (!(events[i].fflags & (NOTE_DELETE | NOTE_RENAME | NOTE_REVOKE)))
        continue;
      // Another file has the path now, or none
      for (int k = 0; k < w->count; k++) {
        if (w->opened[k].file != (int)events[i].ident)
          continue;
        close(w->opened[k].file);
        w->opened[k].file = -1;
      }
    }
  }
  return changed;
}

#elif defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// One handle for a directory and all below it: an open directory keeps those
// above it from being renamed.
typedef struct Tree {
  char *path;
  HANDLE directory;
  OVERLAPPED waiting;
  // For names nobody reads. The system wants a DWORD in front
  DWORD told[1024];
} Tree;

struct Watch {
  bool polls;
  Uint64 polled;
  Tree **trees;
  int count;
};

static bool open_watch(Watch *w) {
  (void)w;
  return true;
}

static void close_tree(Tree *tree) {
  if (tree->directory != INVALID_HANDLE_VALUE) {
    DWORD size;
    if (CancelIo(tree->directory))
      GetOverlappedResult(tree->directory, &tree->waiting, &size, TRUE);
    CloseHandle(tree->directory);
  }
  if (tree->waiting.hEvent)
    CloseHandle(tree->waiting.hEvent);
  SDL_free(tree->path);
  SDL_free(tree);
}

static void close_watch(Watch *w) {
  for (int i = 0; i < w->count; i++)
    close_tree(w->trees[i]);
  SDL_free(w->trees);
}

static bool wait_for(Tree *tree) {
  ResetEvent(tree->waiting.hEvent);
  return ReadDirectoryChangesW(
      tree->directory, tree->told, sizeof tree->told, TRUE,
      FILE_NOTIFY_CHANGE_FILE_NAME | FILE_NOTIFY_CHANGE_DIR_NAME |
          FILE_NOTIFY_CHANGE_SIZE | FILE_NOTIFY_CHANGE_LAST_WRITE,
      NULL, &tree->waiting, NULL);
}

static bool is_below(const char *path, const char *tree) {
  size_t size = SDL_strlen(tree);
  return SDL_strncasecmp(path, tree, size) == 0 &&
         (path[size] == 0 || path[size] == '/' || path[size] == '\\' ||
          (size > 0 && tree[size - 1] == '/'));
}

static bool is_remote(const wchar_t *path) {
  wchar_t drive[MAX_PATH];
  return GetVolumePathNameW(path, drive, MAX_PATH) &&
         GetDriveTypeW(drive) == DRIVE_REMOTE;
}

void watch_directory(Watch *w, const char *path) {
  if (w->polls)
    return;
  for (int i = 0; i < w->count; i++)
    if (is_below(path, w->trees[i]->path))
      return;
  Tree **more =
      (Tree **)SDL_realloc(w->trees, sizeof(Tree *) * (size_t)(w->count + 1));
  Tree *tree = (Tree *)SDL_calloc(1, sizeof(Tree));
  wchar_t *wide = (wchar_t *)SDL_iconv_string("UTF-16LE", "UTF-8", path,
                                              SDL_strlen(path) + 1);
  if (more)
    w->trees = more;
  if (!more || !tree || !wide || is_remote(wide)) {
    w->polls = true;
    SDL_free(wide);
    SDL_free(tree);
    return;
  }
  tree->path = SDL_strdup(path);
  tree->waiting.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
  tree->directory = CreateFileW(
      wide, FILE_LIST_DIRECTORY,
      FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL,
      OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OVERLAPPED, NULL);
  SDL_free(wide);
  if (tree->directory == INVALID_HANDLE_VALUE || !wait_for(tree)) {
    // One that is not there yet: whoever lists it sees that too
    if (tree->directory != INVALID_HANDLE_VALUE) {
      CloseHandle(tree->directory);
      tree->directory = INVALID_HANDLE_VALUE;
      w->polls = true;
    }
    close_tree(tree);
    return;
  }
  w->trees[w->count++] = tree;
}

void watch_file(Watch *w, const char *path) {
  (void)w;
  (void)path;
}

static bool ask(Watch *w) {
  bool changed = false;
  for (int i = 0; i < w->count; i++) {
    Tree *tree = w->trees[i];
    if (!HasOverlappedIoCompleted(&tree->waiting))
      continue;
    changed = true;
    DWORD size;
    if (GetOverlappedResult(tree->directory, &tree->waiting, &size, FALSE) &&
        wait_for(tree))
      continue;
    // The directory is gone. One that comes back is watched anew
    CloseHandle(tree->directory);
    tree->directory = INVALID_HANDLE_VALUE;
    close_tree(tree);
    w->trees[i--] = w->trees[--w->count];
  }
  return changed;
}

#else
#include <emscripten.h>

struct Watch {
  bool polls;
  Uint64 polled;
};

// clang-format off
EM_JS(bool, page_is_done, (void), {
  return !Module["filesReady"] || Module["filesReady"]();
});
// clang-format on

static bool open_watch(Watch *w) {
  (void)w;
  return false;
}

static void close_watch(Watch *w) { (void)w; }

void watch_directory(Watch *w, const char *path) {
  (void)w;
  (void)path;
}

void watch_file(Watch *w, const char *path) {
  (void)w;
  (void)path;
}

static bool ask(Watch *w) {
  (void)w;
  return false;
}
#endif

Watch *watch_new(void) {
  Watch *w = (Watch *)SDL_calloc(1, sizeof(Watch));
  if (w)
    w->polls = !open_watch(w);
  return w;
}

void watch_free(Watch *w) {
  if (!w)
    return;
  close_watch(w);
  SDL_free(w);
}

bool watch_changed(Watch *w) {
  if (!w->polls)
    return ask(w);
  Uint64 now = SDL_GetTicks();
  if (now - w->polled < POLL_MS)
    return false;
#ifdef __EMSCRIPTEN__
  if (!page_is_done())
    return false;
#endif
  w->polled = now;
  return true;
}
