#pragma once
// The file layer: the one answer to "where is this path really" for every path
// a game gives (Io, App.Use, App.Inputs, glTF, native extensions) and for the
// inputs of a build.
//
// A game names a place only in its view (FileView), never on the machine:
//   relative      the root of the app: the directory of its project. A path
//                 that goes above the root (../x) names nothing
//   <prefix>/...  the directory or pack mounted on that prefix. The path is
//                 folded first, so <prefix>/../x is x of the root, and a path
//                 that folds above the root names nothing
//   absolute      nothing
//
// lub's own reads (the build, the tcs worker, the saves) pass no view: a
// relative path is under a mount, and an absolute path is the machine's.
// A path resolves to exactly one source. Nothing is searched and nothing is
// layered. save/<name>/... is not a path of this layer (src/api_io.c).
// Command-line arguments are not game paths: files_from_cwd turns them into
// absolute paths against the working directory.
//
// The mounts are the process's and are set once at startup (files_mount):
// cs-lib, then each mount the started project declares, at the target lub
// chooses for its kind, then --mount, which gives any prefix a directory. They
// never change after, so the main thread and the tcs worker read them without
// a lock. The app lub starts sees all of them. An app another app opens
// (App.Use) sees its own project and cs-lib only, so that content cannot gain
// a mount by writing a .csproj and opening it; the one exception is the game
// lub edit opens, whose .csproj lub was given on its command line: lub reads
// its declarations at startup, as `lub Game.csproj` does, and gives them to
// the app whose project is that game's directory.
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define FILES_PATH_MAX 1024
#define FILES_PREFIX_MAX 64
#define FILES_MOUNTS_MAX 8

typedef enum FileKind {
  FILE_MISSING,
  FILE_REGULAR,
  FILE_DIRECTORY,
} FileKind;

typedef struct FileStat {
  FileKind kind;
  uint64_t size;
  // Changes when the content may have changed. Callers compare it and never
  // read meaning into it: a host file's is its modification time (where an OS
  // change notification would go), a packed file's its CRC-32.
  int64_t version;
} FileStat;

typedef struct FileError {
  char text[512];
} FileError;

// One entry of a directory
typedef struct FileEntry {
  char *name;
  FileKind kind;
} FileEntry;

// The entries of a directory, ascending by name (files_list_free frees them)
typedef struct FileList {
  FileEntry *entries;
  int count;
} FileList;

typedef struct FileSource FileSource;

// What a source answers. path is relative to the source's top, '/'-separated,
// with no "." segment and no leading '/' ("" is the top); for the machine's
// file system it is absolute.
typedef struct FileSourceOps {
  bool (*stat)(const FileSource *s, const char *path, FileStat *out);
  // The whole file, NUL-terminated (the NUL is not counted in *len). Free
  // with files_free.
  char *(*read)(const FileSource *s, const char *path, size_t *len,
                FileError *err);
  bool (*list)(const FileSource *s, const char *path, FileList *out,
               FileError *err);
  // The absolute path of the file on this machine, or false when the source
  // has none
  bool (*real_path)(const FileSource *s, const char *path, char *out,
                    size_t cap);
  // Replaces the file with data (its parent directories are made)
  bool (*write)(const FileSource *s, const char *path, const void *data,
                size_t len, FileError *err);
  // Removes a file or an empty directory
  bool (*remove)(const FileSource *s, const char *path, FileError *err);
} FileSourceOps;

// A directory of this machine. It answers everything
typedef struct FileHost {
  char dir[FILES_PATH_MAX]; // absolute, without a trailing '/'
} FileHost;

// One file of a pack: its bytes are in the blob
typedef struct FilePackEntry {
  const char *name; // '/'-separated, not NUL-terminated
  size_t name_len;
  const uint8_t *data;
  uint32_t size;
  uint32_t crc; // CRC-32 of the data, from the zip: the version
} FilePackEntry;

// A set of files in one blob: a zip whose entries are stored (not
// compressed). It is read-only, and it has no real path.
typedef struct FilePack {
  const FilePackEntry *entries; // ascending by name
  int count;
} FilePack;

struct FileSource {
  const FileSourceOps *ops; // the host's or the pack's: which member is set
  union {
    FileHost host;
    FilePack pack;
  };
};

// A source on a prefix: the first segment of a relative path
typedef struct FileMount {
  char prefix[FILES_PREFIX_MAX];
  FileSource source;
} FileMount;

typedef struct FileMounts {
  FileMount items[FILES_MOUNTS_MAX];
  int count;
} FileMounts;

// What a game can name (the paths at the top of this file)
typedef struct FileView {
  // A host directory, or the pack an app lub embeds is in (lub edit's lider)
  FileSource root;
  const FileMounts *mounts;
} FileView;

// The kinds of target lub chooses for a mount a project declares
typedef enum FileMountKind {
  // The user's data directory of the app: $XDG_DATA_HOME/<app> (else
  // ~/.local/share/<app>) on Linux, %LOCALAPPDATA%\<app> on Windows,
  // ~/Library/Application Support/<app> on macOS, where SDL keeps an app's
  // files elsewhere. With a state directory, appdata/<app> in it
  FILE_MOUNT_APP_DATA,
  // The directory lub was started in
  FILE_MOUNT_WORK_DIR,
} FileMountKind;

// A mount a project declares: <LubMount Include="<prefix>" Kind="..." />
typedef struct FileMountDecl {
  char prefix[FILES_PREFIX_MAX];
  FileMountKind kind;
} FileMountDecl;

// What a project declares (src/csproj.h)
typedef struct FileProject {
  char app[FILES_PREFIX_MAX]; // the name AppData goes under
  FileMountDecl mounts[FILES_MOUNTS_MAX];
  int count;
} FileProject;

// cs-lib as a zip of stored entries (cmake/Pack.cmake)
extern const unsigned char lub_cs_lib_pack[];
extern const size_t lub_cs_lib_pack_size;

// What files_mount sets up
typedef struct FileMounting {
  // What the started app declares (NULL: none)
  const FileProject *project;
  // Lines "<prefix>=<dir>" the started app gets besides what it declares
  // (lub edit: lider's work/ and dict/; NULL: none). An override of the
  // prefix wins over a line
  const char *defaults;
  // Lines "<prefix>=<dir>" (--mount; NULL: none). dir is relative to the
  // working directory
  const char *overrides;
  // The state directory or NULL (AppData goes into it)
  const char *state;
  // lub edit: the project directory of the game it opens (NULL: none), and
  // what that game declares (NULL: none)
  const char *game_dir;
  const FileProject *game;
} FileMounting;

// Sets the mounts of the process, once, before anything reads. The started
// app gets cs-lib on the pack embedded in lub, then the mounts it declares,
// then its defaults, then each override, which gives the prefix a host
// directory in place of what it had, or adds it. lub edit's game gets cs-lib,
// the mounts it declares, and the overrides of those prefixes and of cs-lib. A
// declared mount an override gives is not looked up, so its default directory
// is not made. false with err for a malformed line, a prefix given twice, a dir
// that is not a directory, a target lub cannot find, or a second call.
bool files_mount(const FileMounting *m, FileError *err);

// The view of an app whose root is dir (absolute): with every mount for the
// app lub starts; for one another app opens, with the mounts of lub edit's
// game when dir is that game's project directory, else with cs-lib only
void files_view(FileView *out, const char *dir, bool opened);

// The view of the app lub starts when its root is a pack (lub edit's lider).
// The pack stays the caller's and must outlive the view.
void files_view_pack(FileView *out, const FileSource *pack);

// A pack as a source. The blob stays the caller's and must outlive the source.
// false with err when the blob is not a zip, or an entry is compressed.
bool files_pack(FileSource *out, const void *blob, size_t len, FileError *err);

// A host directory as a source. dir is absolute.
void files_host(FileSource *out, const char *dir);

// The directory of a project, made absolute against the working directory:
// the directory of a .csproj or a .tcsb, or of the directory that holds
// `.lub/` when the .tcsb is a build in it (where lub and lider build a
// project).
void files_project_dir(const char *entry, char *out, size_t cap);

// A command-line argument as an absolute path, against the working directory
// ("." and ".." folded, '\' read as '/').
void files_from_cwd(const char *arg, char *out, size_t cap);

// Folds "." and "..", and reads '\' as '/'. A leading ".." of a relative path
// is kept.
void files_normalize(const char *in, char *out, size_t cap);

// The operations on a path. view is the game's, or NULL for lub's own reads
// (the tcs worker, lub check, the saves): a relative path outside every mount
// then fails.
bool files_stat(const FileView *view, const char *path, FileStat *out);
// Whether path names a place in view: false, with why in err, for an absolute
// path and one that goes above the root (with view NULL, a relative path
// outside every mount)
bool files_names(const FileView *view, const char *path, FileError *err);
// Whether path is under a mount of view (cs-lib/..., or a declared prefix)
bool files_mounted(const FileView *view, const char *path);
// Free the result with files_free (SDL_free)
char *files_read(const FileView *view, const char *path, size_t *len,
                 FileError *err);
bool files_list(const FileView *view, const char *path, FileList *out,
                FileError *err);
void files_list_free(FileList *list);
void files_free(void *bytes);
bool files_real_path(const FileView *view, const char *path, char *out,
                     size_t cap);
// The path in view of real, an absolute path of this machine: under the mount
// or the root whose directory holds it most closely. A path that is not
// absolute is already a path of the view (cs-lib/... of the pack) and is
// copied. false when no directory of view holds it.
bool files_view_path(const FileView *view, const char *real, char *out,
                     size_t cap);
bool files_write(const FileView *view, const char *path, const void *data,
                 size_t len, FileError *err);
bool files_remove(const FileView *view, const char *path, FileError *err);
