// HLSL to DXIL (dxc.h) with dxcompiler, by the interface that dxcapi.h has.
//
// lub does not link the library. It is loaded for the first stage that needs
// it, so what takes its shaders from the shader cache runs without it.
#include "dxc.h"

#ifdef _WIN32
#include <windows.h>

#include <objidl.h>
#else
#include <dlfcn.h>
#endif
#include <dxcapi.h>

#include <memory>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <string>

namespace {

struct Release {
  void operator()(IUnknown *object) const { object->Release(); }
};
template <class T> using Owned = std::unique_ptr<T, Release>;

bool fail(char *err_buf, size_t err_buf_size, const char *what, HRESULT hr) {
  snprintf(err_buf, err_buf_size, "dxc: %s (0x%08lx)", what,
           (unsigned long)(uint32_t)hr);
  return false;
}

// The function of the library that makes its objects, nullptr when there is no
// library.
DxcCreateInstanceProc load_library() {
#ifdef _WIN32
  // It ships beside the module that this code is in, which in a program of .NET
  // is not where the program is. A program that has lub in it may keep it
  // elsewhere, and then it is where the OS looks for libraries.
  HMODULE self = nullptr;
  wchar_t path[MAX_PATH] = {};
  std::wstring beside;
  if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
                             GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                         (LPCWSTR)&dxc_compile, &self))
    beside.assign(path, GetModuleFileNameW(self, path, MAX_PATH));
  beside.resize(beside.rfind(L'\\') + 1);
  HMODULE library = LoadLibraryW((beside + L"dxcompiler.dll").c_str());
  if (!library)
    library = LoadLibraryW(L"dxcompiler.dll");
  return library ? (DxcCreateInstanceProc)(void *)GetProcAddress(
                       library, "DxcCreateInstance")
                 : nullptr;
#else
  void *library = dlopen("libdxcompiler.so", RTLD_NOW);
  return library ? (DxcCreateInstanceProc)dlsym(library, "DxcCreateInstance")
                 : nullptr;
#endif
}

} // namespace

extern "C" bool dxc_compile(const char *hlsl, SglShaderStage stage,
                            ShaderBlob *out, char *err_buf,
                            size_t err_buf_size) {
  // Kept until the process ends, like the library
  static IDxcCompiler3 *compiler;
  if (!compiler) {
    DxcCreateInstanceProc create = load_library();
    if (!create) {
      snprintf(err_buf, err_buf_size, "dxc: dxcompiler is not beside lub");
      return false;
    }
    HRESULT hr = create(CLSID_DxcCompiler, IID_PPV_ARGS(&compiler));
    if (FAILED(hr))
      return fail(err_buf, err_buf_size, "dxcompiler gives no compiler", hr);
  }

  // The kind of the stage in shader model 6.0, the oldest one that is DXIL, and
  // its function. Everything else is as dxc has it by default.
  const wchar_t *arguments[] = {L"-T",
                                stage == SGL_STAGE_VERTEX     ? L"vs_6_0"
                                : stage == SGL_STAGE_FRAGMENT ? L"ps_6_0"
                                                              : L"cs_6_0",
                                L"-E",
                                stage == SGL_STAGE_VERTEX     ? L"vs_main"
                                : stage == SGL_STAGE_FRAGMENT ? L"fs_main"
                                                              : L"cs_main"};
  DxcBuffer source = {hlsl, strlen(hlsl), DXC_CP_UTF8};
  IDxcResult *made = nullptr;
  HRESULT hr = compiler->Compile(&source, arguments,
                                 sizeof(arguments) / sizeof(arguments[0]),
                                 nullptr, IID_PPV_ARGS(&made));
  Owned<IDxcResult> result(made);
  if (FAILED(hr) || FAILED(result->GetStatus(&hr)))
    return fail(err_buf, err_buf_size, "the compiler did not run", hr);
  if (FAILED(hr)) {
    IDxcBlobUtf8 *text = nullptr;
    result->GetOutput(DXC_OUT_ERRORS, IID_PPV_ARGS(&text), nullptr);
    Owned<IDxcBlobUtf8> errors(text);
    if (!errors || !errors->GetStringLength())
      return fail(err_buf, err_buf_size, "refused without a reason", hr);
    snprintf(err_buf, err_buf_size, "dxc: %s", errors->GetStringPointer());
    return false;
  }
  IDxcBlob *code = nullptr;
  hr = result->GetOutput(DXC_OUT_OBJECT, IID_PPV_ARGS(&code), nullptr);
  Owned<IDxcBlob> dxil(code);
  if (FAILED(hr) || !dxil)
    return fail(err_buf, err_buf_size, "there is no code", hr);
  out->bytes = dxil->GetBufferSize();
  out->spirv = (uint32_t *)malloc(out->bytes);
  if (!out->spirv)
    return fail(err_buf, err_buf_size, "out of memory", E_OUTOFMEMORY);
  memcpy(out->spirv, dxil->GetBufferPointer(), out->bytes);
  return true;
}
