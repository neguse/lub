/* The C of lider's Jamo (lider/src/Jamo.ref.cs): the session API of jamo
 * (third_party/jamo, kana-kanji conversion). lub links it into the players that
 * carry lider (lub_editor in CMakeLists.txt). There is one engine and one
 * session per process. The session holds the state of the input (kana,
 * conversion, candidates, clauses, learning), and this file only passes it on.
 * The web (emscripten) has no threads: there Preload does nothing, and Open
 * loads the dictionary on the spot. */
#include <lub/lub_extension.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#include <windows.h>
#else
#include <pthread.h>
#endif

#include <jamo.h>

static jamo_engine_t *engine;
static jamo_session_t *session;

/* Starts loading the dictionary (a few seconds for mozc.dict) early on a
 * background thread. The thread writes only to preload_engine, and Open waits
 * before reading it */
static int preload_started;
static jamo_engine_t *preload_engine;
static char *preload_dict;

static void preload_run(void) {
  preload_engine = jamo_engine_open(preload_dict);
}

/* Starts the background thread (1 if started) and waits for it to finish */
#ifdef _WIN32
static HANDLE preload_thread;

static DWORD WINAPI preload_main(LPVOID arg) {
  (void)arg;
  preload_run();
  return 0;
}

static int preload_start(void) {
  preload_thread = CreateThread(NULL, 0, preload_main, NULL, 0, NULL);
  return preload_thread != NULL;
}

static void preload_join(void) {
  WaitForSingleObject(preload_thread, INFINITE);
  CloseHandle(preload_thread);
}
#else
static pthread_t preload_thread;

static void *preload_main(void *arg) {
  (void)arg;
  preload_run();
  return NULL;
}

static int preload_start(void) {
  return pthread_create(&preload_thread, NULL, preload_main, NULL) == 0;
}

static void preload_join(void) { pthread_join(preload_thread, NULL); }
#endif

/* A jamo string is good until the next call of jamo. NULL is "" for lider */
static TcsString *text_of(TcsHeap *heap, const char *text) {
  return tcs_string_z(heap, text ? text : "");
}

#define TEXT(i) ((*(TcsString **)arguments[i])->bytes)
#define INT(i) (*(int32_t *)arguments[i])
/* A clause or a candidate that is there; jamo itself refuses what is too large
 */
#define INDEX(i) ((uint32_t)INT(i))

#define UNUSED (void)heap, (void)into, (void)arguments, (void)types

LUB_NATIVE(Jamo_Preload) {
  UNUSED;
  char path[1024];
  if (engine || preload_started ||
      !lub_real_path(heap, TEXT(0), path, sizeof path))
    return;
  preload_dict = (char *)malloc(strlen(path) + 1);
  if (!preload_dict)
    return;
  strcpy(preload_dict, path);
  preload_started = preload_start();
  if (!preload_started) {
    free(preload_dict);
    preload_dict = NULL;
  }
}

LUB_NATIVE(Jamo_Open) {
  UNUSED;
  char path[1024];
  if (!engine && preload_started) {
    preload_join(); /* Waits here if loading is still in progress */
    preload_started = 0;
    engine = preload_engine;
    free(preload_dict);
    preload_dict = NULL;
  }
  if (!engine && lub_real_path(heap, TEXT(0), path, sizeof path))
    engine = jamo_engine_open(path);
  if (engine && !session)
    session = jamo_session_new(engine);
  *(bool *)into = session != NULL;
}

LUB_NATIVE(Jamo_LoadUserData) {
  UNUSED;
  char path[1024];
  if (session && lub_real_path(heap, TEXT(0), path, sizeof path))
    jamo_engine_load_user_data(engine, path);
}

LUB_NATIVE(Jamo_SaveUserData) {
  UNUSED;
  char path[1024];
  if (session && lub_real_path(heap, TEXT(0), path, sizeof path))
    jamo_engine_save_user_data(engine, path);
}

LUB_NATIVE(Jamo_Converting) {
  UNUSED;
  *(bool *)into =
      session && jamo_session_state(session) == JAMO_STATE_CONVERTING;
}

LUB_NATIVE(Jamo_Input) {
  UNUSED;
  if (session)
    jamo_session_input(session, TEXT(0));
}

LUB_NATIVE(Jamo_Backspace) {
  UNUSED;
  if (session)
    jamo_session_backspace(session);
}

LUB_NATIVE(Jamo_DeleteForward) {
  UNUSED;
  if (session)
    jamo_session_delete_forward(session);
}

LUB_NATIVE(Jamo_MoveCursor) {
  UNUSED;
  if (session)
    jamo_session_move_cursor(session, INT(0));
}

LUB_NATIVE(Jamo_Transform) {
  UNUSED;
  static const int32_t kinds[] = {
      JAMO_TRANSFORM_HIRAGANA, JAMO_TRANSFORM_KATAKANA,
      JAMO_TRANSFORM_HALF_ALPHA, JAMO_TRANSFORM_WIDE_ALPHA};
  if (session && INT(0) >= 0 && INT(0) <= 3)
    jamo_session_transform(session, kinds[INT(0)]);
}

LUB_NATIVE(Jamo_Preedit) {
  UNUSED;
  *(TcsString **)into =
      text_of(heap, session ? jamo_session_preedit(session) : NULL);
}

LUB_NATIVE(Jamo_FocusedRange) {
  UNUSED;
  uint32_t from = 0, length = 0;
  if (session)
    jamo_session_focused_range(session, &from, &length);
  ((int32_t *)into)[0] = (int32_t)from;
  ((int32_t *)into)[1] = (int32_t)length;
}

LUB_NATIVE(Jamo_Convert) {
  UNUSED;
  *(bool *)into = session && jamo_session_convert(session, INDEX(0)) == JAMO_OK;
}

LUB_NATIVE(Jamo_ClauseCount) {
  UNUSED;
  *(int32_t *)into = session ? (int32_t)jamo_session_clause_count(session) : 0;
}

LUB_NATIVE(Jamo_CandidateCount) {
  UNUSED;
  int32_t count = session && INT(0) >= 0
                      ? jamo_session_candidate_count(session, INDEX(0))
                      : 0;
  *(int32_t *)into = count < 0 ? 0 : count;
}

LUB_NATIVE(Jamo_Candidate) {
  UNUSED;
  bool is_there = session && INT(0) >= 0 && INT(1) >= 0;
  *(TcsString **)into = text_of(
      heap,
      is_there ? jamo_session_candidate(session, INDEX(0), INDEX(1)) : NULL);
}

LUB_NATIVE(Jamo_Selected) {
  UNUSED;
  int32_t selected =
      session && INT(0) >= 0 ? jamo_session_selected(session, INDEX(0)) : -1;
  *(int32_t *)into = selected < 0 ? -1 : selected;
}

LUB_NATIVE(Jamo_Select) {
  UNUSED;
  if (session && INT(0) >= 0 && INT(1) >= 0)
    jamo_session_select(session, INDEX(0), INDEX(1));
}

LUB_NATIVE(Jamo_Focus) {
  UNUSED;
  int32_t focus = session ? jamo_session_focus(session) : -1;
  *(int32_t *)into = focus < 0 ? -1 : focus;
}

LUB_NATIVE(Jamo_SetFocus) {
  UNUSED;
  if (session && INT(0) >= 0)
    jamo_session_set_focus(session, INDEX(0));
}

LUB_NATIVE(Jamo_Resize) {
  UNUSED;
  if (session)
    jamo_session_resize(session, INT(0), INDEX(1));
}

LUB_NATIVE(Jamo_Revert) {
  UNUSED;
  if (session)
    jamo_session_revert(session);
}

LUB_NATIVE(Jamo_Commit) {
  UNUSED;
  *(TcsString **)into =
      text_of(heap, session ? jamo_session_commit(session) : NULL);
}

LUB_NATIVE(Jamo_Reset) {
  UNUSED;
  if (session)
    jamo_session_reset(session);
}

LUB_EXTENSION(Jamo, LUB_FUNCTION(Jamo_Preload), LUB_FUNCTION(Jamo_Open),
              LUB_FUNCTION(Jamo_LoadUserData), LUB_FUNCTION(Jamo_SaveUserData),
              LUB_FUNCTION(Jamo_Converting), LUB_FUNCTION(Jamo_Input),
              LUB_FUNCTION(Jamo_Backspace), LUB_FUNCTION(Jamo_DeleteForward),
              LUB_FUNCTION(Jamo_MoveCursor), LUB_FUNCTION(Jamo_Transform),
              LUB_FUNCTION(Jamo_Preedit), LUB_FUNCTION(Jamo_FocusedRange),
              LUB_FUNCTION(Jamo_Convert), LUB_FUNCTION(Jamo_ClauseCount),
              LUB_FUNCTION(Jamo_CandidateCount), LUB_FUNCTION(Jamo_Candidate),
              LUB_FUNCTION(Jamo_Selected), LUB_FUNCTION(Jamo_Select),
              LUB_FUNCTION(Jamo_Focus), LUB_FUNCTION(Jamo_SetFocus),
              LUB_FUNCTION(Jamo_Resize), LUB_FUNCTION(Jamo_Revert),
              LUB_FUNCTION(Jamo_Commit), LUB_FUNCTION(Jamo_Reset))
