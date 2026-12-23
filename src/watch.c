// watch.h for each OS. What an OS can not watch is polled: `polls`.
#ifndef _GNU_SOURCE
#define _GNU_SOURCE
#endif
#include "watch.h"
#include <SDL3/SDL.h>

#define POLL_MS 100

// Polls from here on. What was open for the OS is given back, so that the files
// can be read when nothing more can be opened.
static void give_up(Watch *watch);

#if !defined(_WIN32) && !defined(__EMSCRIPTEN__)
#include <sys/stat.h>

// What a link leads to changes at another place, and so does where it leads.
static bool is_link(const char *path) {
  struct stat about;
  return lstat(path, &about) == 0 && S_ISLNK(about.st_mode);
}
#endif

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
    give_up(w);
}

// Its directory tells of a file, but not of one that a link in it leads to.
void watch_file(Watch *w, const char *path) {
  if (!w->polls && is_link(path))
    give_up(w);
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
  int file; // -1: there was nothing with this path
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
  w->opened = NULL;
  w->count = 0;
  if (w->queue >= 0)
    close(w->queue);
}

// Watches what has the path now, if anything has.
static void open_path(Watch *w, Opened *opened) {
  int file = open(opened->path, O_EVTONLY | O_CLOEXEC);
  if (file < 0 && errno != EMFILE && errno != ENFILE)
    return;
  if (file < 0 || is_link(opened->path)) {
    if (file >= 0)
      close(file);
    give_up(w);
    return;
  }
  opened->file = file;
  bool is_told = true;
#ifdef __APPLE__
  struct statfs about;
  is_told = fstatfs(file, &about) != 0 || (about.f_flags & MNT_LOCAL) != 0;
#endif
  // To make a file empty is no write, but a change of its attributes
  struct kevent wanted;
  EV_SET(&wanted, file, EVFILT_VNODE, EV_ADD | EV_CLEAR,
         NOTE_WRITE | NOTE_EXTEND | NOTE_ATTRIB | NOTE_DELETE | NOTE_RENAME |
             NOTE_REVOKE,
         0, NULL);
  if (!is_told || kevent(w->queue, &wanted, 1, NULL, 0, NULL) != 0)
    give_up(w);
}

static void add(Watch *w, const char *path) {
  if (w->polls)
    return;
  for (int i = 0; i < w->count; i++) {
    int at = (w->next + i) % w->count;
    if (strcmp(w->opened[at].path, path) != 0)
      continue;
    w->next = at + 1;
    if (w->opened[at].file < 0)
      open_path(w, &w->opened[at]);
    return;
  }
  if (w->count == w->space) {
    int space = w->space ? w->space * 2 : 64;
    Opened *more =
        (Opened *)SDL_realloc(w->opened, sizeof(Opened) * (size_t)space);
    if (!more) {
      give_up(w);
      return;
    }
    w->opened = more;
    w->space = space;
  }
  char *copy = SDL_strdup(path);
  if (!copy) {
    give_up(w);
    return;
  }
  w->opened[w->count] = (Opened){copy, -1};
  open_path(w, &w->opened[w->count++]);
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
      for (int k = 0; k < w->count; k++) {
        if (w->opened[k].file != (int)events[i].ident)
          continue;
        close(w->opened[k].file);
        w->opened[k].file = -1;
      }
    }
  }
  // Another file may have the path of one that is gone. Whoever looks and finds
  // it as it was does not ask for it again
  for (int i = 0; changed && i < w->count; i++)
    if (w->opened[i].file < 0)
      open_path(w, &w->opened[i]);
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
  w->trees = NULL;
  w->count = 0;
}

static bool wait_for(Tree *tree) {
  ResetEvent(tree->waiting.hEvent);
  if (ReadDirectoryChangesW(
          tree->directory, tree->told, sizeof tree->told, TRUE,
          FILE_NOTIFY_CHANGE_FILE_NAME | FILE_NOTIFY_CHANGE_DIR_NAME |
              FILE_NOTIFY_CHANGE_SIZE | FILE_NOTIFY_CHANGE_LAST_WRITE,
          NULL, &tree->waiting, NULL))
    return true;
  // Nothing is on its way that close_tree could wait for
  CloseHandle(tree->directory);
  tree->directory = INVALID_HANDLE_VALUE;
  return false;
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

static bool is_link(const wchar_t *path) {
  WIN32_FIND_DATAW about;
  HANDLE found = FindFirstFileW(path, &about);
  if (found == INVALID_HANDLE_VALUE)
    return false;
  FindClose(found);
  return (about.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) &&
         IsReparseTagNameSurrogate(about.dwReserved0);
}

// Whether the system tells of what is in the directory.
static bool watch_tree(Watch *w, const char *path, const wchar_t *wide) {
  // It goes down to a link, and not to where that leads
  for (int i = 0; i < w->count; i++)
    if (is_below(path, w->trees[i]->path))
      return !is_link(wide);
  if (is_remote(wide))
    return false;
  HANDLE directory = CreateFileW(
      wide, FILE_LIST_DIRECTORY,
      FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL,
      OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OVERLAPPED, NULL);
  // One that is not there yet: whoever lists it sees that too
  if (directory == INVALID_HANDLE_VALUE)
    return true;
  Tree **more =
      (Tree **)SDL_realloc(w->trees, sizeof(Tree *) * (size_t)(w->count + 1));
  if (more)
    w->trees = more;
  Tree *tree = (Tree *)SDL_calloc(1, sizeof(Tree));
  if (!more || !tree) {
    SDL_free(tree);
    CloseHandle(directory);
    return false;
  }
  tree->path = SDL_strdup(path);
  tree->directory = directory;
  tree->waiting.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
  w->trees[w->count++] = tree;
  return wait_for(tree) && tree->path;
}

static wchar_t *widen(const char *path) {
  return (wchar_t *)SDL_iconv_string("UTF-16LE", "UTF-8", path,
                                     SDL_strlen(path) + 1);
}

void watch_directory(Watch *w, const char *path) {
  if (w->polls)
    return;
  wchar_t *wide = widen(path);
  if (!wide || !watch_tree(w, path, wide))
    give_up(w);
  SDL_free(wide);
}

void watch_file(Watch *w, const char *path) {
  if (w->polls)
    return;
  wchar_t *wide = widen(path);
  if (!wide || is_link(wide))
    give_up(w);
  SDL_free(wide);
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

static void give_up(Watch *w) {
  close_watch(w);
  w->polls = true;
}

Watch *watch_new(void) {
  Watch *w = (Watch *)SDL_calloc(1, sizeof(Watch));
  if (w && !open_watch(w))
    give_up(w);
  return w;
}

void watch_free(Watch *w) {
  if (!w)
    return;
  if (!w->polls)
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
