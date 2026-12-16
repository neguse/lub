#pragma once
// The file layer: the one answer to "where is this path really" for every path
// a game gives (Io, App.Use, App.Inputs) and for the inputs of a build.
//
//   relative      the root of the app: the directory of its project. A path
//                 that goes above the root (../x) names nothing
//   <prefix>/...  the source mounted on that prefix
//   absolute      the machine's file system
//
// A path resolves to exactly one source. Nothing is searched and nothing is
// layered. save/<name>/... is not a path of this layer (src/api_io.c).
// Command-line arguments are not game paths: files_from_cwd turns them into
// absolute paths against the working directory.
//
// The mounts are set once at startup (files_mount) and never change after, so
// the main thread and the tcs worker read them without a lock. The root is the
// app's (App.root), fixed when the app is made.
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

// The mounts of the process: cs-lib on the pack embedded in lub, unless
// --mount gives its prefix a host directory
typedef struct FileMounts {
  FileMount items[FILES_MOUNTS_MAX];
  int count;
} FileMounts;

// cs-lib as a zip of stored entries (cmake/CsLibPack.cmake)
extern const unsigned char lub_cs_lib_pack[];
extern const size_t lub_cs_lib_pack_size;

// Sets the mounts of the process, once, before anything reads: cs-lib on the
// pack embedded in lub, then each line "<prefix>=<dir>" of overrides (--mount),
// which gives the prefix a host directory in place of what it had. dir is
// relative to the working directory. false with err for a malformed line, a
// prefix given twice, a dir that is not a directory, or a second call.
bool files_mount(const char *overrides, FileError *err);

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

// The operations on a path a game gives. root is the app's root, or NULL where
// there is no app (the tcs worker, lub check): a relative path outside every
// mount then fails.
bool files_stat(const FileSource *root, const char *path, FileStat *out);
// true when a relative path goes above its root, where it names nothing
bool files_climbs(const char *path);
// Free the result with files_free (SDL_free)
char *files_read(const FileSource *root, const char *path, size_t *len,
                 FileError *err);
bool files_list(const FileSource *root, const char *path, FileList *out,
                FileError *err);
void files_list_free(FileList *list);
void files_free(void *bytes);
bool files_real_path(const FileSource *root, const char *path, char *out,
                     size_t cap);
bool files_write(const FileSource *root, const char *path, const void *data,
                 size_t len, FileError *err);
bool files_remove(const FileSource *root, const char *path, FileError *err);
