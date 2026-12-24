// Built into Cpp.so. The same as ext.c, written in C++.
#include <algorithm>
#include <lub/lub_extension.h>
#include <numeric>
#include <string>

LUB_NATIVE(Cpp_Sum) {
  (void)heap;
  (void)types;
  const TcsList *list = *static_cast<TcsList **>(arguments[0]);
  const auto *numbers = static_cast<const int32_t *>(list->items);
  *static_cast<int32_t *>(into) =
      std::accumulate(numbers, numbers + list->count, int32_t{0});
}

LUB_NATIVE(Cpp_Upper) {
  (void)types;
  const TcsString *of = *static_cast<TcsString **>(arguments[0]);
  std::string text(of->bytes, static_cast<size_t>(of->count));
  std::transform(text.begin(), text.end(), text.begin(), [](char c) {
    return c >= 'a' && c <= 'z' ? static_cast<char>(c - 'a' + 'A') : c;
  });
  *static_cast<TcsString **>(into) =
      tcs_string(heap, text.data(), static_cast<int32_t>(text.size()));
}

LUB_EXTENSION(Cpp, LUB_FUNCTION(Cpp_Sum), LUB_FUNCTION(Cpp_Upper))
