# Third-Party Licenses

lub bundles or links the following third-party components.

## Vendored single-header / sources

| Component | Path | License | Source |
|-----------|------|---------|--------|
| stb_image / stb_image_write | third_party/stb/ | Public Domain / MIT (dual) | https://github.com/nothings/stb |
| cgltf | third_party/cgltf/cgltf.h | MIT | https://github.com/jkuhlmann/cgltf |
| Slang headers | third_party/slang/include/ | Apache-2.0 WITH LLVM-exception | https://github.com/shader-slang/slang |
| nlohmann/json | third_party/nlohmann/json.hpp | MIT | https://github.com/nlohmann/json |
| Dear ImGui (v1.91.9b) | third_party/imgui/ | MIT | https://github.com/ocornut/imgui |
| miniaudio (v0.11.25) | third_party/miniaudio/miniaudio.h | Public Domain / MIT-0 (dual) | https://github.com/mackron/miniaudio |
| stb_truetype | third_party/stb/stb_truetype.h | Public Domain / MIT (dual) | https://github.com/nothings/stb |
| stb_vorbis (v1.22) | third_party/stb/stb_vorbis.c | Public Domain / MIT (dual) | https://github.com/nothings/stb |
| libtess2 | third_party/libtess2/ | SGI Free Software License B 2.0 | https://github.com/memononen/libtess2 |
| CORE-MATH (commit 0bbf26a。tcs の Math の超越関数の元) | src/tcs-runtime/math/ の sincosf.c、tanf.c、atan2f.c、log10f.c と src/tcs-system/TcsMath.*.cs | MIT (下の「tcs が元にしたコードの license」) | https://core-math.gitlabpages.inria.fr/ |
| musl 1.2.6 の src/math (Arm の optimized-routines 由来。tcs の Math の超越関数の元) | src/tcs-runtime/math/ の exppowf.c、logf.c、log2f.c と src/tcs-system/TcsMath.*.cs | MIT (下の「tcs が元にしたコードの license」) | https://musl.libc.org/ |
| Ryu (commit 4c0618b の ryu/f2s.c と ryu/f2s_full_table.h。tcs の float の文字列化の元) | src/tcs-runtime/fmt/f2s.c | Boost-1.0 (Apache-2.0 との選択。下の「tcs が元にしたコードの license」) | https://github.com/ulfjack/ryu |

## Fetched at configure/install time (gitignored)

| Component | Path | License | Source |
|-----------|------|---------|--------|
| Slang prebuilt | third_party/slang/{lib,bin}/ | Apache-2.0 WITH LLVM-exception | https://github.com/shader-slang/slang/releases |
| slang-wasm | web/public/slang/slang-wasm.{js,wasm} | Apache-2.0 WITH LLVM-exception | https://github.com/shader-slang/slang/releases |
| DirectX Shader Compiler (Windows の dxcompiler.dll) | third_party/slang/bin/dxcompiler.dll | NCSA (LLVM) ほか。zip の LICENSE-LLVM.txt、LICENSE-MIT.txt、LICENSE-MS.txt (third_party/slang/bin/dxc-LICENSE-*.txt に写す) | https://github.com/microsoft/DirectXShaderCompiler/releases |
| DirectX 12 Agility SDK (Windows の D3D12Core.dll) | third_party/d3d12agility/ | Microsoft の再配布できる license (package の LICENSE.txt) | https://www.nuget.org/packages/Microsoft.Direct3D.D3D12 |
| mozc dictionary_oss (lider のかな漢字変換の辞書。release の一式の lider/data/mozc.dict) | lider/data/mozc.dict (lider/scripts/build-dict.sh が作る) | IPAdic license + BSD-3-Clause (mozc) + 沖縄辞書 (public domain)。mozc-README.txt と mozc-LICENSE.txt を辞書の隣に置く | https://github.com/google/mozc |

## Git submodules (source build)

| Component | Path | License | Source |
|-----------|------|---------|--------|
| SDL3 00268e7 (release-3.4.x の release-3.4.22 の 36 commit 後) | third_party/SDL/ | zlib | https://github.com/libsdl-org/SDL |
| Box2D 4f5245d (v3.2.0 の 8 commit 後) | third_party/box2d/ | MIT | https://github.com/erincatto/box2d |
| Box3D c49bcc6 (v0.1.0 の 54 commit 後) | third_party/box3d/ | MIT | https://github.com/erincatto/box3d |
| OpenXR SDK 1.1.63 | third_party/openxr/ | Apache-2.0 / MIT | https://github.com/KhronosGroup/OpenXR-SDK |
| JsonCpp (OpenXR loader) | third_party/openxr/src/external/jsoncpp/ | MIT | https://github.com/open-source-parsers/jsoncpp |
| jamo (lider のかな漢字変換。lub に link する) | third_party/jamo/ | MIT | https://github.com/neguse/jamo |

## Ported behavior

| Component | Path | License | Source |
|-----------|------|---------|--------|
| Lite XL 2.1.8 (doc、選択、検索、keymap、色分け、あいまいな一致の振る舞いを C# に写したもの) | lider/src/Editor/、lider/src/Core/Utf8.cs | MIT | https://github.com/lite-xl/lite-xl |

## Bundled sample assets

| Asset | Path | License | Source |
|-------|------|---------|--------|
| Box.glb | samples/data/08_box.glb | CC0 (Public Domain) | https://github.com/KhronosGroup/glTF-Sample-Assets |
| Sponza | samples/14_sponza/data/Sponza/ | Cryengine Limited License Agreement | https://github.com/KhronosGroup/glTF-Sample-Assets/tree/main/Models/Sponza |
| M PLUS 1p Regular (kana+ASCII subset) | samples/2[1-5]_*/data/fonts/MPLUS1p-subset.ttf, tests/cs/data/fonts/MPLUS1p-subset.ttf, tests/vm/alloc/child/data/fonts/MPLUS1p-subset.ttf | OFL-1.1 (MPLUS1p-OFL.txt beside each copy) | https://github.com/google/fonts/tree/main/ofl/mplus1p |
| UDEV Gothic 2.2.0 (Regular。lider の font。lub に埋め込む。release の一式では license を third_party/udev-gothic/ に置く) | lider/src/data/UDEVGothic-Regular.ttf | OFL-1.1 (lider/src/data/UDEVGothic-LICENSE.txt。元にした BIZ UDGothic と JetBrains Mono は UDEVGothic-LICENSE_BIZUDGothic.txt と UDEVGothic-LICENSE_JetBrainsMono.txt) | https://github.com/yuru7/udev-gothic |

## Client-side C# formatter (web site)

The web site formats the C# that the editor saves, in the browser, with a
.NET WebAssembly bundle of CSharpier (`src/tcs-format`). The bundle is
generated by `web/scripts/gen-tcs-assets.mjs` into `web/tcs-wasm-assets/`
(gitignored) and deployed with the site.

| Component | Path (generated) | License | Source |
|-----------|------------------|---------|--------|
| Formatting entry (tcs-format) | web/tcs-wasm-assets/_framework/tcs-format.wasm | MIT | `src/tcs-format/` (this repository) |
| .NET runtime for WebAssembly (dotnet.js, dotnet.native.wasm, System.*.wasm) | web/tcs-wasm-assets/_framework/ | MIT | https://github.com/dotnet/runtime |
| Roslyn (Microsoft.CodeAnalysis*.wasm) | web/tcs-wasm-assets/_framework/ | MIT | https://github.com/dotnet/roslyn |
| CSharpier (CSharpier.Core.wasm) | web/tcs-wasm-assets/_framework/ | MIT | https://github.com/belav/csharpier |

各依存先のフルテキストは `third_party/<component>/LICENSE` または上記 Source URL を参照。

Steam Frame の ARM64 配布物では `python3 tools/package-frame-licenses.py <native-directory>`
で同梱用の `THIRD_PARTY_NOTICES.txt` を生成する。Slang の内蔵依存の通知は
`third_party/slang/THIRD_PARTY_NOTICES.txt` にあり、対象バイナリは生成時に照合する。

## tcs が元にしたコードの license

### CORE-MATH

Copyright (c) 2022-2025 Alexei Sibidanov.
Copyright (c) 2022-2023 Alexei Sibidanov.
Copyright (c) 2022-2025 Alexei Sibidanov and Paul Zimmermann.
Copyright (c) 2022-2026 Alexei Sibidanov <sibid@uvic.ca>.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

### musl (Arm)

Copyright (c) 2017-2018, Arm Limited.

Copyright © 2005-2020 Rich Felker, et al.

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### Ryu

Copyright 2018 Ulf Adams

Boost Software License - Version 1.0 - August 17th, 2003

Permission is hereby granted, free of charge, to any person or organization
obtaining a copy of the software and accompanying documentation covered by
this license (the "Software") to use, reproduce, display, distribute,
execute, and transmit the Software, and to prepare derivative works of the
Software, and to permit third-parties to whom the Software is furnished to
do so, all subject to the following:

The copyright notices in the Software and this entire statement, including
the above license grant, this restriction and the following disclaimer,
must be included in all copies of the Software, in whole or in part, and
all derivative works of the Software, unless such copies or derivative
works are solely in the form of machine-executable object code generated by
a source language processor.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE, TITLE AND NON-INFRINGEMENT. IN NO EVENT
SHALL THE COPYRIGHT HOLDERS OR ANYONE DISTRIBUTING THE SOFTWARE BE LIABLE
FOR ANY DAMAGES OR OTHER LIABILITY, WHETHER IN CONTRACT, TORT OR OTHERWISE,
ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
