/* ---- type descriptors ---- */
/* The type descriptors of the program (docs/tcs/object-model.md §4). The
   generated C carries them as bytes; tcs_types_load reads them once at startup
   and they stay for the life of the process */
static TcsType *tcs_types;
static uint32_t tcs_ntypes;
/* Per type: the strings of the member names of an enum, in the order of its
   members (NULL for the other kinds) */
static TcsString ***tcs_enum_strings;

/* A string that is not on the heap list, like a string literal of the
   generated C. Never freed */
static TcsString *tcs_static_string(const char *text) {
  size_t length = strlen(text);
  TcsGcHeader *hdr = malloc(sizeof(*hdr) + sizeof(TcsString) + length + 1);
  TcsString *string;
  if (hdr == NULL)
    tcs_fault(TCS_FAULT_ALLOCATION);
  memset(hdr, 0, sizeof(*hdr));
  hdr->size = sizeof(TcsString) + length;
  hdr->kind = TCS_KIND_RAW;
  hdr->flags = TCS_GC_STATIC;
  hdr->type_id = TCS_TYPEID_STRING;
  string = TCS_GC_PAYLOAD(hdr);
  string->length = length;
  memcpy(string->data, text, length + 1);
  return string;
}

/* Reads the table and lays the types out with the rules of the C structs (a
   class payload starts after type_id). A table that does not read is a compiler
   bug, so it stops the process */
static void tcs_types_load(const unsigned char *table, size_t size) {
  TcsReader r = {table, table + size, 0};
  char **strings = NULL;
  uint32_t nstrings = 0;
  uint32_t i, m;
  const char *err = tcs_model_read_strings(&r, &strings, &nstrings);
  if (!err)
    err = tcs_model_read(&r, (const char *const *)strings, nstrings,
                         &tcs_ntypes, &tcs_types);
  if (!err)
    err = tcs_model_layout(tcs_types, tcs_ntypes, (uint32_t)sizeof(uint32_t),
                           (uint32_t)sizeof(void *));
  if (err) {
    fprintf(stderr, "type table: %s\n", err);
    abort();
  }
  tcs_enum_strings =
      calloc(tcs_ntypes ? tcs_ntypes : 1, sizeof(*tcs_enum_strings));
  if (tcs_enum_strings == NULL)
    tcs_fault(TCS_FAULT_ALLOCATION);
  for (i = 0; i < tcs_ntypes; i++) {
    TcsType *t = &tcs_types[i];
    if (t->tkind != TCS_T_ENUM)
      continue;
    tcs_enum_strings[i] =
        calloc(t->members.count ? t->members.count : 1, sizeof(TcsString *));
    if (tcs_enum_strings[i] == NULL)
      tcs_fault(TCS_FAULT_ALLOCATION);
    for (m = 0; m < t->members.count; m++)
      tcs_enum_strings[i][m] = tcs_static_string(t->member_names[m]);
  }
}
