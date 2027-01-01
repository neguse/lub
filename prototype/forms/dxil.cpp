// Throwaway. What dxil.sh runs: every file, which is the HLSL of a stage,
// through dxc_compile of src/dxc.cpp.
#include "../../src/dxc.h"
#include <algorithm>
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <sstream>

int main(int count, char **files) {
  int refused = 0;
  double all = 0, most = 0;
  for (int i = 1; i < count; ++i) {
    std::ostringstream text;
    text << std::ifstream(files[i], std::ios::binary).rdbuf();
    std::string hlsl = text.str();
    SglShaderStage stage =
        hlsl.find(" vs_main(") != hlsl.npos   ? SGL_STAGE_VERTEX
        : hlsl.find(" fs_main(") != hlsl.npos ? SGL_STAGE_FRAGMENT
                                              : SGL_STAGE_COMPUTE;
    ShaderBlob dxil = {};
    char err[4096] = "";
    auto from = std::chrono::steady_clock::now();
    bool ok = dxc_compile(hlsl.c_str(), stage, &dxil, err, sizeof(err));
    double ms = std::chrono::duration<double, std::milli>(
                    std::chrono::steady_clock::now() - from)
                    .count();
    if (!ok) {
      printf("%s REFUSED: %s\n", files[i], err);
      refused++;
      continue;
    }
    // A container begins with DXBC and the 16 bytes of its digest, which are
    // all 0 in one that is not signed. D3D12 takes only a signed one
    const char *bytes = (const char *)dxil.spirv, none[16] = {};
    if (dxil.bytes < 20 || memcmp(bytes, "DXBC", 4) ||
        !memcmp(bytes + 4, none, 16)) {
      printf("%s: %zu bytes that are no signed container\n", files[i],
             dxil.bytes);
      refused++;
    }
    // The first call loads the library
    if (i > 1)
      all += ms, most = std::max(most, ms);
    free(dxil.spirv);
  }
  printf("%d stages, %d refused. Without the first one %.1f ms each, at most "
         "%.1f\n",
         count - 1, refused, all / std::max(1, count - 2), most);
  return refused != 0;
}
