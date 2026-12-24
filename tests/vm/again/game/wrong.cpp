// Built into Wrong.so, a library that forgot its LUB_EXTENSION. Its static in
// an inline function, as std::make_shared has one, is one for the whole
// process, and a library with such a thing stays loaded on Linux.
inline int once() {
  static int times;
  return ++times;
}

extern "C" int More_Twice(int x);
extern "C" int More_Twice(int x) { return once() * x * 2; }
