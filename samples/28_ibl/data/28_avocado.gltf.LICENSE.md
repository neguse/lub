# 28_avocado.gltf / 28_avocado.bin

Geometry from the Khronos **Avocado** glTF sample asset, the same as `samples/12_sfb/data/12_avocado.gltf`.

- Source: https://github.com/KhronosGroup/glTF-Sample-Assets/tree/main/Models/Avocado
- © 2017, Public.
- License: **CC0 1.0 Universal** (public domain) —
  https://creativecommons.org/publicdomain/zero/1.0/legalcode

Only the geometry (`.gltf` + `.bin`: POSITION / NORMAL / TEXCOORD_0 / TANGENT) is here; the original baseColor / normal / roughnessMetallic PNG textures are **not** included. The sample paints its own color, normal and roughness on the GPU (`Materials.cs`).
The `.gltf` `buffers[0].uri` was renamed to `28_avocado.bin` to match.
