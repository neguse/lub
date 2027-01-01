// Written by tools/lub-gen; scripts/gen-api.sh writes it again.
// The functions of the engine on .NET. A value made of numbers goes across as it is; everything else is written into a struct of
// LubNative, which lies in memory like the one of the same name in include/lub/lub_api.h.
#nullable enable

namespace Lub {
    using System.Runtime.CompilerServices;
    using System.Runtime.InteropServices;
    using TinySystem;
    static unsafe partial class App {
        public static partial void Config(ConfigOptions options) {
            using var call = LubCall.Begin();
            LubNative.LubConfigOptions a_options;
            LubConvert.In_ConfigOptions(call, options, out a_options);
            call.Done(LubNative.lub_app_config(call.Context, &a_options));
        }
        public static partial void Quit(int code) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_app_quit(call.Context, code));
        }
        public static partial bool Quitting() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_app_quitting(call.Context, &r_out));
            return r_out;
        }
        public static partial bool Exporting() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_app_exporting(call.Context, &r_out));
            return r_out;
        }
        public static partial bool JustLoaded() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_app_just_loaded(call.Context, &r_out));
            return r_out;
        }
        public static partial string? TakeError() {
            using var call = LubCall.Begin();
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_app_take_error(call.Context, &r_out))) return null;
            return LubCall.String(r_out);
        }
        public static partial List<string> Args() {
            using var call = LubCall.Begin();
            LubNative.LubStr* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_app_args(call.Context, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubCall.String);
        }
        public static partial void Restart(AppRef app) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_app_restart(call.Context, app));
        }
        public static partial AppRef Use(string key, string module, string entry) {
            using var call = LubCall.Begin();
            AppRef r_out = default;
            call.Done(LubNative.lub_app_use(call.Context, call.Text(key), call.Text(module), call.Text(entry), &r_out));
            return r_out;
        }
        public static partial void Edit(AppRef app, string path, string? text) {
            using var call = LubCall.Begin();
            var has_a_text = false;
            LubNative.LubStr a_text = default;
            if (text is { } some2) {
                has_a_text = true;
                a_text = call.Text(some2);
            }
            call.Done(LubNative.lub_app_edit(call.Context, app, call.Text(path), has_a_text ? &a_text : null));
        }
        public static partial bool Step(AppRef app, TextureRef target, float dt, StepInput input) {
            using var call = LubCall.Begin();
            LubNative.LubStepInput a_input;
            LubConvert.In_StepInput(call, input, out a_input);
            bool r_out = default;
            call.Done(LubNative.lub_app_step(call.Context, app, target, dt, &a_input, &r_out));
            return r_out;
        }
        public static partial AppStatus Status(AppRef app) {
            using var call = LubCall.Begin();
            LubNative.LubAppStatus r_out = default;
            call.Done(LubNative.lub_app_status(call.Context, app, &r_out));
            return LubConvert.Out_AppStatus(r_out);
        }
        public static partial string? Save(AppRef app, int slot) {
            using var call = LubCall.Begin();
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_app_save(call.Context, app, slot, &r_out))) return null;
            return LubCall.String(r_out);
        }
        public static partial string? Load(AppRef app, int slot) {
            using var call = LubCall.Begin();
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_app_load(call.Context, app, slot, &r_out))) return null;
            return LubCall.String(r_out);
        }
        public static partial void Drop(int slot) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_app_drop(call.Context, slot));
        }
        public static partial int SavedBytes() {
            using var call = LubCall.Begin();
            int r_out = default;
            call.Done(LubNative.lub_app_saved_bytes(call.Context, &r_out));
            return r_out;
        }
    }
    static unsafe partial class Xr {
        public static partial bool Active() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_xr_active(call.Context, &r_out));
            return r_out;
        }
        public static partial bool Focused() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_xr_focused(call.Context, &r_out));
            return r_out;
        }
        public static partial XrView? View(XrEye eye, float near, float far) {
            using var call = LubCall.Begin();
            XrView r_out = default;
            if (!call.Done(LubNative.lub_xr_view(call.Context, eye, near, far, &r_out))) return null;
            return r_out;
        }
        public static partial XrInput? Input(XrHand hand) {
            using var call = LubCall.Begin();
            LubNative.LubXrInput r_out = default;
            if (!call.Done(LubNative.lub_xr_input(call.Context, hand, &r_out))) return null;
            return LubConvert.Out_XrInput(r_out);
        }
    }
    static unsafe partial class Gfx {
        public static partial void BeginPass(PassOptions options) {
            using var call = LubCall.Begin();
            LubNative.LubPassOptions a_options;
            LubConvert.In_PassOptions(call, options, out a_options);
            call.Done(LubNative.lub_gfx_begin_pass(call.Context, &a_options));
        }
        public static partial void EndPass() {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_gfx_end_pass(call.Context));
        }
        public static partial ShaderRef UseShader(string key, string vertex, string fragment) {
            using var call = LubCall.Begin();
            ShaderRef r_out = default;
            call.Done(LubNative.lub_gfx_use_shader(call.Context, call.Text(key), call.Text(vertex), call.Text(fragment), &r_out));
            return r_out;
        }
        public static partial ShaderRef UseShaderMade(string key, string vertex, string fragment, int version) {
            using var call = LubCall.Begin();
            ShaderRef r_out = default;
            call.Done(LubNative.lub_gfx_use_shader_made(call.Context, call.Text(key), call.Text(vertex), call.Text(fragment), version, &r_out));
            return r_out;
        }
        public static partial ShaderRef UseComputeShader(string key, string source) {
            using var call = LubCall.Begin();
            ShaderRef r_out = default;
            call.Done(LubNative.lub_gfx_use_compute_shader(call.Context, call.Text(key), call.Text(source), &r_out));
            return r_out;
        }
        public static partial ShaderRef UseComputeShaderMade(string key, string source, int version) {
            using var call = LubCall.Begin();
            ShaderRef r_out = default;
            call.Done(LubNative.lub_gfx_use_compute_shader_made(call.Context, call.Text(key), call.Text(source), version, &r_out));
            return r_out;
        }
        public static partial BufferRef UseBuffer<T>(string key, List<T> data, int version) where T : struct {
            using var call = LubCall.Begin();
            if (!LubNumbers<T>.Are) throw new Exception("Gfx.UseBuffer: data must hold numbers, or record structs of numbers alone");
            BufferRef r_out = default;
            call.Done(LubNative.lub_gfx_use_buffer(call.Context, call.Text(key), call.PinAny(data), data.Count, Unsafe.SizeOf<T>(), version, &r_out));
            return r_out;
        }
        public static partial BufferRef UseIndices(string key, List<int> indices, int version) {
            using var call = LubCall.Begin();
            BufferRef r_out = default;
            call.Done(LubNative.lub_gfx_use_indices(call.Context, call.Text(key), call.Pin(indices), indices.Count, version, &r_out));
            return r_out;
        }
        public static partial BufferRef UseBufferEmpty(string key, int bytes) {
            using var call = LubCall.Begin();
            BufferRef r_out = default;
            call.Done(LubNative.lub_gfx_use_buffer_empty(call.Context, call.Text(key), bytes, &r_out));
            return r_out;
        }
        public static partial BufferRef UseBufferMade(string key, int bytes, int version) {
            using var call = LubCall.Begin();
            BufferRef r_out = default;
            call.Done(LubNative.lub_gfx_use_buffer_made(call.Context, call.Text(key), bytes, version, &r_out));
            return r_out;
        }
        public static partial BufferRef? KeepBuffer(string key, int version) {
            using var call = LubCall.Begin();
            BufferRef r_out = default;
            if (!call.Done(LubNative.lub_gfx_keep_buffer(call.Context, call.Text(key), version, &r_out))) return null;
            return r_out;
        }
        public static partial FrameRange FrameData<T>(List<T> data) where T : struct {
            using var call = LubCall.Begin();
            if (!LubNumbers<T>.Are) throw new Exception("Gfx.FrameData: data must hold numbers, or record structs of numbers alone");
            FrameRange r_out = default;
            call.Done(LubNative.lub_gfx_frame_data(call.Context, call.PinAny(data), data.Count, Unsafe.SizeOf<T>(), &r_out));
            return r_out;
        }
        public static partial FrameRange FrameIndices(List<int> indices) {
            using var call = LubCall.Begin();
            FrameRange r_out = default;
            call.Done(LubNative.lub_gfx_frame_indices(call.Context, call.Pin(indices), indices.Count, &r_out));
            return r_out;
        }
        public static partial TextureRef UseTexture(string key, int width, int height, GfxPixelFormat format, ByteSource pixels, int version, TextureOptions options) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_pixels;
            LubConvert.In_ByteSource(call, pixels, out a_pixels);
            LubNative.LubTextureOptions a_options;
            LubConvert.In_TextureOptions(call, options, out a_options);
            TextureRef r_out = default;
            call.Done(LubNative.lub_gfx_use_texture(call.Context, call.Text(key), width, height, format, &a_pixels, version, &a_options, &r_out));
            return r_out;
        }
        public static partial TextureRef UseTextureEmpty(string key, int width, int height, GfxPixelFormat format, TextureOptions options) {
            using var call = LubCall.Begin();
            LubNative.LubTextureOptions a_options;
            LubConvert.In_TextureOptions(call, options, out a_options);
            TextureRef r_out = default;
            call.Done(LubNative.lub_gfx_use_texture_empty(call.Context, call.Text(key), width, height, format, &a_options, &r_out));
            return r_out;
        }
        public static partial TextureRef? KeepTexture(string key, int version) {
            using var call = LubCall.Begin();
            TextureRef r_out = default;
            if (!call.Done(LubNative.lub_gfx_keep_texture(call.Context, call.Text(key), version, &r_out))) return null;
            return r_out;
        }
        public static partial void Draw(ShaderRef shader, int count, List<Binding> bindings, DrawOptions options, int instances) {
            using var call = LubCall.Begin();
            var all9 = call.Room<LubNative.LubBinding>(bindings.Count);
            for (var i9 = 0; i9 < bindings.Count; i9++) {
                LubConvert.In_Binding(call, bindings[i9], out all9[i9]);
            }
            LubNative.LubDrawOptions a_options;
            LubConvert.In_DrawOptions(call, options, out a_options);
            call.Done(LubNative.lub_gfx_draw(call.Context, shader, count, all9, bindings.Count, &a_options, instances));
        }
        public static partial void DrawMade(GpuCode corner, GpuCode pixel, int count, List<Binding> more, DrawOptions options, int instances) {
            using var call = LubCall.Begin();
            LubNative.LubGpuCode a_corner;
            LubConvert.In_GpuCode(call, corner, out a_corner);
            LubNative.LubGpuCode a_pixel;
            LubConvert.In_GpuCode(call, pixel, out a_pixel);
            var all12 = call.Room<LubNative.LubBinding>(more.Count);
            for (var i12 = 0; i12 < more.Count; i12++) {
                LubConvert.In_Binding(call, more[i12], out all12[i12]);
            }
            LubNative.LubDrawOptions a_options;
            LubConvert.In_DrawOptions(call, options, out a_options);
            call.Done(LubNative.lub_gfx_draw_made(call.Context, &a_corner, &a_pixel, count, all12, more.Count, &a_options, instances));
        }
        public static partial void Dispatch(ShaderRef shader, int x, int y, int z, List<Binding> bindings) {
            using var call = LubCall.Begin();
            var all13 = call.Room<LubNative.LubBinding>(bindings.Count);
            for (var i13 = 0; i13 < bindings.Count; i13++) {
                LubConvert.In_Binding(call, bindings[i13], out all13[i13]);
            }
            call.Done(LubNative.lub_gfx_dispatch(call.Context, shader, x, y, z, all13, bindings.Count));
        }
        public static partial (int Width, int Height) Size() {
            using var call = LubCall.Begin();
            int r_width = default;
            int r_height = default;
            call.Done(LubNative.lub_gfx_size(call.Context, &r_width, &r_height));
            return (r_width, r_height);
        }
        public static partial void RequestRead(string key, TextureRef texture, int id) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_gfx_request_read(call.Context, call.Text(key), texture, id));
        }
        public static partial TextureRead? TakeRead(string key) {
            using var call = LubCall.Begin();
            TextureRead r_out = default;
            if (!call.Done(LubNative.lub_gfx_take_read(call.Context, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial void Pick(AppRef app, TextureRef target, int x, int y) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_gfx_pick(call.Context, app, target, x, y));
        }
        public static partial PickHit? PickResult(AppRef app) {
            using var call = LubCall.Begin();
            LubNative.LubPickHit r_out = default;
            if (!call.Done(LubNative.lub_gfx_pick_result(call.Context, app, &r_out))) return null;
            return LubConvert.Out_PickHit(r_out);
        }
    }
    static unsafe partial class Input {
        public static partial bool KeyDown(Key key) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_key_down(call.Context, key, &r_out));
            return r_out;
        }
        public static partial bool KeyPressed(Key key) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_key_pressed(call.Context, key, &r_out));
            return r_out;
        }
        public static partial bool KeyReleased(Key key) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_key_released(call.Context, key, &r_out));
            return r_out;
        }
        public static partial bool MouseDown(MouseButton button) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_mouse_down(call.Context, button, &r_out));
            return r_out;
        }
        public static partial bool MousePressed(MouseButton button) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_mouse_pressed(call.Context, button, &r_out));
            return r_out;
        }
        public static partial bool MouseReleased(MouseButton button) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_mouse_released(call.Context, button, &r_out));
            return r_out;
        }
        public static partial Vec2 MousePos() {
            using var call = LubCall.Begin();
            Vec2 r_out = default;
            call.Done(LubNative.lub_input_mouse_pos(call.Context, &r_out));
            return r_out;
        }
        public static partial Vec2 MouseDelta() {
            using var call = LubCall.Begin();
            Vec2 r_out = default;
            call.Done(LubNative.lub_input_mouse_delta(call.Context, &r_out));
            return r_out;
        }
        public static partial List<InputEvent> Events() {
            using var call = LubCall.Begin();
            LubNative.LubInputEvent* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_input_events(call.Context, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_InputEvent);
        }
        public static partial bool Focused() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_focused(call.Context, &r_out));
            return r_out;
        }
        public static partial void CaptureMouse(bool captured) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_input_capture_mouse(call.Context, captured ? (byte)1 : (byte)0));
        }
        public static partial bool MouseCaptured() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_mouse_captured(call.Context, &r_out));
            return r_out;
        }
        public static partial bool GamepadConnected(int slot) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_gamepad_connected(call.Context, slot, &r_out));
            return r_out;
        }
        public static partial float GamepadAxis(int slot, InputPadAxis axis) {
            using var call = LubCall.Begin();
            float r_out = default;
            call.Done(LubNative.lub_input_gamepad_axis(call.Context, slot, axis, &r_out));
            return r_out;
        }
        public static partial bool GamepadDown(int slot, InputPadButton button) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_gamepad_down(call.Context, slot, button, &r_out));
            return r_out;
        }
        public static partial bool GamepadPressed(int slot, InputPadButton button) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_gamepad_pressed(call.Context, slot, button, &r_out));
            return r_out;
        }
        public static partial bool GamepadReleased(int slot, InputPadButton button) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_input_gamepad_released(call.Context, slot, button, &r_out));
            return r_out;
        }
    }
    unsafe partial record struct Bytes {
        public partial byte At(int index) {
            using var call = LubCall.Begin();
            byte r_out = default;
            call.Done(LubNative.lub_bytes_at(call.Context, this, index, &r_out));
            return r_out;
        }
        public partial List<byte> ToList() {
            using var call = LubCall.Begin();
            byte* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_bytes_to_list(call.Context, this, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count);
        }
    }
    static unsafe partial class Io {
        public static partial LoadedText LoadText(string path) {
            using var call = LubCall.Begin();
            LubNative.LubLoadedText r_out = default;
            call.Done(LubNative.lub_io_load_text(call.Context, call.Text(path), &r_out));
            return LubConvert.Out_LoadedText(r_out);
        }
        public static partial LoadedBytes LoadBytes(string path) {
            using var call = LubCall.Begin();
            LubNative.LubLoadedBytes r_out = default;
            call.Done(LubNative.lub_io_load_bytes(call.Context, call.Text(path), &r_out));
            return LubConvert.Out_LoadedBytes(r_out);
        }
        public static partial LoadedGltf LoadGltf(string path) {
            using var call = LubCall.Begin();
            LubNative.LubLoadedGltf r_out = default;
            call.Done(LubNative.lub_io_load_gltf(call.Context, call.Text(path), &r_out));
            return LubConvert.Out_LoadedGltf(r_out);
        }
        public static partial string? SaveText(string path, string text) {
            using var call = LubCall.Begin();
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_io_save_text(call.Context, call.Text(path), call.Text(text), &r_out))) return null;
            return LubCall.String(r_out);
        }
        public static partial FileStat Stat(string path) {
            using var call = LubCall.Begin();
            FileStat r_out = default;
            call.Done(LubNative.lub_io_stat(call.Context, call.Text(path), &r_out));
            return r_out;
        }
        public static partial List<IoEntry>? ListDirectory(string path) {
            using var call = LubCall.Begin();
            LubNative.LubIoEntry* r_out = null;
            int r_out_count = 0;
            if (!call.Done(LubNative.lub_io_list_directory(call.Context, call.Text(path), &r_out, &r_out_count))) return null;
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_IoEntry);
        }
        public static partial string? Remove(string path) {
            using var call = LubCall.Begin();
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_io_remove(call.Context, call.Text(path), &r_out))) return null;
            return LubCall.String(r_out);
        }
        public static partial string? RealPath(string path) {
            using var call = LubCall.Begin();
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_io_real_path(call.Context, call.Text(path), &r_out))) return null;
            return LubCall.String(r_out);
        }
    }
    static unsafe partial class Png {
        public static partial LoadedImage Load(string path) {
            using var call = LubCall.Begin();
            LubNative.LubLoadedImage r_out = default;
            call.Done(LubNative.lub_png_load(call.Context, call.Text(path), &r_out));
            return LubConvert.Out_LoadedImage(r_out);
        }
        public static partial string? Save(string path, ByteSource pixels, int width, int height, int stride) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_pixels;
            LubConvert.In_ByteSource(call, pixels, out a_pixels);
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_png_save(call.Context, call.Text(path), &a_pixels, width, height, stride, &r_out))) return null;
            return LubCall.String(r_out);
        }
    }
    static unsafe partial class Mesh {
        public static partial MeshData SurfaceNets(List<float> grid, int nx, int ny, int nz, float cell, Vec3 origin) {
            using var call = LubCall.Begin();
            LubNative.LubMeshData r_out = default;
            call.Done(LubNative.lub_mesh_surface_nets(call.Context, call.Pin(grid), grid.Count, nx, ny, nz, cell, origin, &r_out));
            return LubConvert.Out_MeshData(r_out);
        }
        public static partial MeshData SdfMesh(List<SdfNode> nodes, int root, int n, float skinK) {
            using var call = LubCall.Begin();
            var all14 = call.Room<LubNative.LubSdfNode>(nodes.Count);
            for (var i14 = 0; i14 < nodes.Count; i14++) {
                LubConvert.In_SdfNode(call, nodes[i14], out all14[i14]);
            }
            LubNative.LubMeshData r_out = default;
            call.Done(LubNative.lub_mesh_sdf_mesh(call.Context, all14, nodes.Count, root, n, skinK, &r_out));
            return LubConvert.Out_MeshData(r_out);
        }
        public static partial MeshData PartsMesh(List<MeshPart> parts) {
            using var call = LubCall.Begin();
            LubNative.LubMeshData r_out = default;
            call.Done(LubNative.lub_mesh_parts_mesh(call.Context, call.Pin(parts), parts.Count, &r_out));
            return LubConvert.Out_MeshData(r_out);
        }
        public static partial List<float> Interleave(MeshData mesh, MeshLayout layout) {
            using var call = LubCall.Begin();
            LubNative.LubMeshData a_mesh;
            LubConvert.In_MeshData(call, mesh, out a_mesh);
            float* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_mesh_interleave(call.Context, &a_mesh, layout, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count);
        }
    }
    static unsafe partial class Font {
        public static partial FontMetrics? Metrics(ByteSource font) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_font;
            LubConvert.In_ByteSource(call, font, out a_font);
            FontMetrics r_out = default;
            if (!call.Done(LubNative.lub_font_metrics(call.Context, &a_font, &r_out))) return null;
            return r_out;
        }
        public static partial GlyphBitmap? Glyph(ByteSource font, int codepoint, float px) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_font;
            LubConvert.In_ByteSource(call, font, out a_font);
            LubNative.LubGlyphBitmap r_out = default;
            if (!call.Done(LubNative.lub_font_glyph(call.Context, &a_font, codepoint, px, &r_out))) return null;
            return LubConvert.Out_GlyphBitmap(r_out);
        }
        public static partial GlyphMesh? GlyphMesh(ByteSource font, int codepoint, float tolerance) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_font;
            LubConvert.In_ByteSource(call, font, out a_font);
            LubNative.LubGlyphMesh r_out = default;
            if (!call.Done(LubNative.lub_font_glyph_mesh(call.Context, &a_font, codepoint, tolerance, &r_out))) return null;
            return LubConvert.Out_GlyphMesh(r_out);
        }
        public static partial float Kern(ByteSource font, int left, int right) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_font;
            LubConvert.In_ByteSource(call, font, out a_font);
            float r_out = default;
            call.Done(LubNative.lub_font_kern(call.Context, &a_font, left, right, &r_out));
            return r_out;
        }
    }
    static unsafe partial class Ui {
        public static partial (float Width, float Height) Size() {
            using var call = LubCall.Begin();
            float r_width = default;
            float r_height = default;
            call.Done(LubNative.lub_ui_size(call.Context, &r_width, &r_height));
            return (r_width, r_height);
        }
        public static partial void Render() {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_ui_render(call.Context));
        }
        public static partial bool BeginWindow(string title) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_ui_begin_window(call.Context, call.Text(title), &r_out));
            return r_out;
        }
        public static partial void EndWindow() {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_ui_end_window(call.Context));
        }
        public static partial void Text(string text) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_ui_text(call.Context, call.Text(text)));
        }
        public static partial bool Button(string label) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_ui_button(call.Context, call.Text(label), &r_out));
            return r_out;
        }
        public static partial bool Checkbox(string label, bool value) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_ui_checkbox(call.Context, call.Text(label), value ? (byte)1 : (byte)0, &r_out));
            return r_out;
        }
        public static partial float SliderFloat(string label, float value, float min, float max) {
            using var call = LubCall.Begin();
            float r_out = default;
            call.Done(LubNative.lub_ui_slider_float(call.Context, call.Text(label), value, min, max, &r_out));
            return r_out;
        }
        public static partial int SliderInt(string label, int value, int min, int max) {
            using var call = LubCall.Begin();
            int r_out = default;
            call.Done(LubNative.lub_ui_slider_int(call.Context, call.Text(label), value, min, max, &r_out));
            return r_out;
        }
        public static partial float DragFloat(string label, float value, float speed, float min, float max) {
            using var call = LubCall.Begin();
            float r_out = default;
            call.Done(LubNative.lub_ui_drag_float(call.Context, call.Text(label), value, speed, min, max, &r_out));
            return r_out;
        }
        public static partial Color ColorEdit(string label, Color value) {
            using var call = LubCall.Begin();
            Color r_out = default;
            call.Done(LubNative.lub_ui_color_edit(call.Context, call.Text(label), value, &r_out));
            return r_out;
        }
        public static partial void Separator() {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_ui_separator(call.Context));
        }
        public static partial void SameLine() {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_ui_same_line(call.Context));
        }
        public static partial bool TreeNode(string label, bool defaultOpen) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_ui_tree_node(call.Context, call.Text(label), defaultOpen ? (byte)1 : (byte)0, &r_out));
            return r_out;
        }
        public static partial void TreePop() {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_ui_tree_pop(call.Context));
        }
        public static partial void SetNextWindow(float x, float y, float width, float height) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_ui_set_next_window(call.Context, x, y, width, height));
        }
        public static partial bool WantCaptureMouse() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_ui_want_capture_mouse(call.Context, &r_out));
            return r_out;
        }
    }
    static unsafe partial class Host {
        public static partial bool Available() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_host_available(call.Context, &r_out));
            return r_out;
        }
        public static partial void Send(string topic, string payload) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_host_send(call.Context, call.Text(topic), call.Text(payload)));
        }
        public static partial HostMessage? Poll() {
            using var call = LubCall.Begin();
            LubNative.LubHostMessage r_out = default;
            if (!call.Done(LubNative.lub_host_poll(call.Context, &r_out))) return null;
            return LubConvert.Out_HostMessage(r_out);
        }
    }
    static unsafe partial class Audio {
        public static partial SoundRef UseSound(string key, SampleSource samples, int channels, int rate, int version) {
            using var call = LubCall.Begin();
            LubNative.LubSampleSource a_samples;
            LubConvert.In_SampleSource(call, samples, out a_samples);
            SoundRef r_out = default;
            call.Done(LubNative.lub_audio_use_sound(call.Context, call.Text(key), &a_samples, channels, rate, version, &r_out));
            return r_out;
        }
        public static partial SoundRef? KeepSound(string key, int version) {
            using var call = LubCall.Begin();
            SoundRef r_out = default;
            if (!call.Done(LubNative.lub_audio_keep_sound(call.Context, call.Text(key), version, &r_out))) return null;
            return r_out;
        }
        public static partial DecodedAudio? Decode(ByteSource file) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_file;
            LubConvert.In_ByteSource(call, file, out a_file);
            DecodedAudio r_out = default;
            if (!call.Done(LubNative.lub_audio_decode(call.Context, &a_file, &r_out))) return null;
            return r_out;
        }
        public static partial void Play(SoundRef sound, float volume, float pitch, float pan) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_audio_play(call.Context, sound, volume, pitch, pan));
        }
        public static partial void Voice(string key, SoundRef sound, float volume, float pitch, float pan, bool loop) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_audio_voice(call.Context, call.Text(key), sound, volume, pitch, pan, loop ? (byte)1 : (byte)0));
        }
        public static partial bool VoicePlaying(string key) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_audio_voice_playing(call.Context, call.Text(key), &r_out));
            return r_out;
        }
        public static partial void MasterVolume(float volume) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_audio_master_volume(call.Context, volume));
        }
        public static partial AudioInfo Info() {
            using var call = LubCall.Begin();
            AudioInfo r_out = default;
            call.Done(LubNative.lub_audio_info(call.Context, &r_out));
            return r_out;
        }
    }
    static unsafe partial class Sys {
        public static partial bool IsWeb() {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_sys_is_web(call.Context, &r_out));
            return r_out;
        }
        public static partial float ActualFps() {
            using var call = LubCall.Begin();
            float r_out = default;
            call.Done(LubNative.lub_sys_actual_fps(call.Context, &r_out));
            return r_out;
        }
        public static partial float Seconds() {
            using var call = LubCall.Begin();
            float r_out = default;
            call.Done(LubNative.lub_sys_seconds(call.Context, &r_out));
            return r_out;
        }
        public static partial List<string> TakeTrace(AppRef app) {
            using var call = LubCall.Begin();
            LubNative.LubStr* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_take_trace(call.Context, app, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubCall.String);
        }
        public static partial List<string> TakeTraceFor(AppRef app, string key) {
            using var call = LubCall.Begin();
            LubNative.LubStr* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_take_trace_for(call.Context, app, call.Text(key), &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubCall.String);
        }
        public static partial List<TraceValue> TakeValues(AppRef app) {
            using var call = LubCall.Begin();
            LubNative.LubTraceValue* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_take_values(call.Context, app, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_TraceValue);
        }
        public static partial List<InspectNode> Inspect(AppRef app, string path, int offset, int count) {
            using var call = LubCall.Begin();
            LubNative.LubInspectNode* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_inspect(call.Context, app, call.Text(path), offset, count, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_InspectNode);
        }
        public static partial List<InspectInstance> InspectInstances(AppRef app, int maxDepth, int maxChildren) {
            using var call = LubCall.Begin();
            LubNative.LubInspectInstance* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_inspect_instances(call.Context, app, maxDepth, maxChildren, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_InspectInstance);
        }
        public static partial void InspectPin(AppRef app, string key, string path) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_sys_inspect_pin(call.Context, app, call.Text(key), call.Text(path)));
        }
        public static partial bool InspectPinned(AppRef app, string key, string id) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_sys_inspect_pinned(call.Context, app, call.Text(key), call.Text(id), &r_out));
            return r_out;
        }
        public static partial string? InspectSet(AppRef app, string path, string text) {
            using var call = LubCall.Begin();
            LubNative.LubStr r_out = default;
            if (!call.Done(LubNative.lub_sys_inspect_set(call.Context, app, call.Text(path), call.Text(text), &r_out))) return null;
            return LubCall.String(r_out);
        }
        public static partial void ProfileLines(AppRef app, bool on) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_sys_profile_lines(call.Context, app, on ? (byte)1 : (byte)0));
        }
        public static partial List<ProfileLine> TakeProfile(AppRef app) {
            using var call = LubCall.Begin();
            LubNative.LubProfileLine* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_take_profile(call.Context, app, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ProfileLine);
        }
        public static partial List<GcPause> TakeGcPauses(AppRef app) {
            using var call = LubCall.Begin();
            GcPause* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_take_gc_pauses(call.Context, app, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count);
        }
        public static partial List<KeptObject> TakeKept(AppRef app) {
            using var call = LubCall.Begin();
            LubNative.LubKeptObject* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_take_kept(call.Context, app, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_KeptObject);
        }
        public static partial List<GpuPass> TakeGpuPasses(AppRef app) {
            using var call = LubCall.Begin();
            LubNative.LubGpuPass* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_sys_take_gpu_passes(call.Context, app, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_GpuPass);
        }
    }
    static unsafe partial class Profiler {
        public static partial void BeginScope(string name) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_profiler_begin_scope(call.Context, call.Text(name)));
        }
        public static partial void EndScope(string name) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_profiler_end_scope(call.Context, call.Text(name)));
        }
    }
    static unsafe partial class Phys2d {
        public static partial WorldRef2d World(string key, WorldOptions2d options) {
            using var call = LubCall.Begin();
            LubNative.LubWorldOptions2d a_options;
            LubConvert.In_WorldOptions2d(call, options, out a_options);
            WorldRef2d r_out = default;
            call.Done(LubNative.lub_phys2d_world(call.Context, call.Text(key), &a_options, &r_out));
            return r_out;
        }
        public static partial void Begin(WorldRef2d world, bool prune) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_begin(call.Context, world, prune ? (byte)1 : (byte)0));
        }
        public static partial BodyRef2d Body(WorldRef2d world, string key, BodyOptions2d options) {
            using var call = LubCall.Begin();
            LubNative.LubBodyOptions2d a_options;
            LubConvert.In_BodyOptions2d(call, options, out a_options);
            BodyRef2d r_out = default;
            call.Done(LubNative.lub_phys2d_body(call.Context, world, call.Text(key), &a_options, &r_out));
            return r_out;
        }
        public static partial void Shape(BodyRef2d body, string key, Shape2d form, ShapeOptions options) {
            using var call = LubCall.Begin();
            LubNative.LubShape2d a_form;
            LubConvert.In_Shape2d(call, form, out a_form);
            LubNative.LubShapeOptions a_options;
            LubConvert.In_ShapeOptions(call, options, out a_options);
            call.Done(LubNative.lub_phys2d_shape(call.Context, body, call.Text(key), &a_form, &a_options));
        }
        public static partial void Chain(BodyRef2d body, string key, List<Vec2> points, ChainOptions2d options) {
            using var call = LubCall.Begin();
            LubNative.LubChainOptions2d a_options;
            LubConvert.In_ChainOptions2d(call, options, out a_options);
            call.Done(LubNative.lub_phys2d_chain(call.Context, body, call.Text(key), call.Pin(points), points.Count, &a_options));
        }
        public static partial void Joint(WorldRef2d world, string key, JointOptions2d options) {
            using var call = LubCall.Begin();
            LubNative.LubJointOptions2d a_options;
            LubConvert.In_JointOptions2d(call, options, out a_options);
            call.Done(LubNative.lub_phys2d_joint(call.Context, world, call.Text(key), &a_options));
        }
        public static partial void Step(WorldRef2d world, float dt, Func<ShapeView2d, ShapeView2d, bool>? filter, Func<Contact2d, bool>? preSolve, Func<MaterialValue, MaterialValue, float>? friction, Func<MaterialValue, MaterialValue, float>? restitution) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_step(call.Context, world, dt, filter is null ? null : &LubConvert.Call_Phys2d_Step_filter, call.Callback(filter), preSolve is null ? null : &LubConvert.Call_Phys2d_Step_preSolve, call.Callback(preSolve), friction is null ? null : &LubConvert.Call_Phys2d_Step_friction, call.Callback(friction), restitution is null ? null : &LubConvert.Call_Phys2d_Step_restitution, call.Callback(restitution)));
        }
        public static partial BodyRef2d? FindBody(WorldRef2d world, string key) {
            using var call = LubCall.Begin();
            BodyRef2d r_out = default;
            if (!call.Done(LubNative.lub_phys2d_find_body(call.Context, world, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial ShapeRef2d? FindShape(BodyRef2d body, string key) {
            using var call = LubCall.Begin();
            ShapeRef2d r_out = default;
            if (!call.Done(LubNative.lub_phys2d_find_shape(call.Context, body, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial ChainRef2d? FindChain(BodyRef2d body, string key) {
            using var call = LubCall.Begin();
            ChainRef2d r_out = default;
            if (!call.Done(LubNative.lub_phys2d_find_chain(call.Context, body, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial JointRef2d? FindJoint(WorldRef2d world, string key) {
            using var call = LubCall.Begin();
            JointRef2d r_out = default;
            if (!call.Done(LubNative.lub_phys2d_find_joint(call.Context, world, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial BodyState2d BodyState(BodyRef2d body) {
            using var call = LubCall.Begin();
            BodyState2d r_out = default;
            call.Done(LubNative.lub_phys2d_body_state(call.Context, body, &r_out));
            return r_out;
        }
        public static partial MassData2d Mass(BodyRef2d body) {
            using var call = LubCall.Begin();
            MassData2d r_out = default;
            call.Done(LubNative.lub_phys2d_mass(call.Context, body, &r_out));
            return r_out;
        }
        public static partial Vec2 WorldPoint(BodyRef2d body, Vec2 point) {
            using var call = LubCall.Begin();
            Vec2 r_out = default;
            call.Done(LubNative.lub_phys2d_world_point(call.Context, body, point, &r_out));
            return r_out;
        }
        public static partial Vec2 LocalPoint(BodyRef2d body, Vec2 point) {
            using var call = LubCall.Begin();
            Vec2 r_out = default;
            call.Done(LubNative.lub_phys2d_local_point(call.Context, body, point, &r_out));
            return r_out;
        }
        public static partial Vec2 VelocityAt(BodyRef2d body, Vec2 point) {
            using var call = LubCall.Begin();
            Vec2 r_out = default;
            call.Done(LubNative.lub_phys2d_velocity_at(call.Context, body, point, &r_out));
            return r_out;
        }
        public static partial List<ShapeView2d> BodyShapes(BodyRef2d body) {
            using var call = LubCall.Begin();
            LubNative.LubShapeView2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_body_shapes(call.Context, body, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ShapeView2d);
        }
        public static partial List<JointView2d> BodyJoints(BodyRef2d body) {
            using var call = LubCall.Begin();
            LubNative.LubJointView2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_body_joints(call.Context, body, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_JointView2d);
        }
        public static partial List<Contact2d> BodyContacts(BodyRef2d body) {
            using var call = LubCall.Begin();
            LubNative.LubContact2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_body_contacts(call.Context, body, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_Contact2d);
        }
        public static partial List<ShapeView2d> ChainSegments(ChainRef2d chain) {
            using var call = LubCall.Begin();
            LubNative.LubShapeView2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_chain_segments(call.Context, chain, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ShapeView2d);
        }
        public static partial JointInfo2d JointInfo(JointRef2d joint) {
            using var call = LubCall.Begin();
            LubNative.LubJointInfo2d r_out = default;
            call.Done(LubNative.lub_phys2d_joint_info(call.Context, joint, &r_out));
            return LubConvert.Out_JointInfo2d(r_out);
        }
        public static partial ShapeInfo2d ShapeInfo(ShapeRef2d shape) {
            using var call = LubCall.Begin();
            LubNative.LubShapeInfo2d r_out = default;
            call.Done(LubNative.lub_phys2d_shape_info(call.Context, shape, &r_out));
            return LubConvert.Out_ShapeInfo2d(r_out);
        }
        public static partial bool ShapeTestPoint(ShapeRef2d shape, Vec2 point) {
            using var call = LubCall.Begin();
            bool r_out = default;
            call.Done(LubNative.lub_phys2d_shape_test_point(call.Context, shape, point, &r_out));
            return r_out;
        }
        public static partial Vec2 ShapeClosestPoint(ShapeRef2d shape, Vec2 point) {
            using var call = LubCall.Begin();
            Vec2 r_out = default;
            call.Done(LubNative.lub_phys2d_shape_closest_point(call.Context, shape, point, &r_out));
            return r_out;
        }
        public static partial RayHit2d? ShapeRaycast(ShapeRef2d shape, Vec2 from, Vec2 translation) {
            using var call = LubCall.Begin();
            LubNative.LubRayHit2d r_out = default;
            if (!call.Done(LubNative.lub_phys2d_shape_raycast(call.Context, shape, from, translation, &r_out))) return null;
            return LubConvert.Out_RayHit2d(r_out);
        }
        public static partial WorldInfo2d WorldInfo(WorldRef2d world) {
            using var call = LubCall.Begin();
            WorldInfo2d r_out = default;
            call.Done(LubNative.lub_phys2d_world_info(call.Context, world, &r_out));
            return r_out;
        }
        public static partial StepInfo StepInfo(WorldRef2d world) {
            using var call = LubCall.Begin();
            StepInfo r_out = default;
            call.Done(LubNative.lub_phys2d_step_info(call.Context, world, &r_out));
            return r_out;
        }
        public static partial List<ContactEvent2d> Contacts(WorldRef2d world, Phys2dEventKind kind) {
            using var call = LubCall.Begin();
            LubNative.LubContactEvent2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_contacts(call.Context, world, kind, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ContactEvent2d);
        }
        public static partial List<SensorEvent2d> Sensors(WorldRef2d world, Phys2dEventKind kind) {
            using var call = LubCall.Begin();
            LubNative.LubSensorEvent2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_sensors(call.Context, world, kind, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_SensorEvent2d);
        }
        public static partial List<BodyEvent2d> BodyEvents(WorldRef2d world) {
            using var call = LubCall.Begin();
            LubNative.LubBodyEvent2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_body_events(call.Context, world, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_BodyEvent2d);
        }
        public static partial RayHit2d? Raycast(WorldRef2d world, Vec2 from, Vec2 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubRayHit2d r_out = default;
            if (!call.Done(LubNative.lub_phys2d_raycast(call.Context, world, from, translation, filter, &r_out))) return null;
            return LubConvert.Out_RayHit2d(r_out);
        }
        public static partial List<RayHit2d> RaycastAll(WorldRef2d world, Vec2 from, Vec2 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubRayHit2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_raycast_all(call.Context, world, from, translation, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_RayHit2d);
        }
        public static partial RayHit2d? ShapeCast(WorldRef2d world, Shape2d form, Vec2 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubShape2d a_form;
            LubConvert.In_Shape2d(call, form, out a_form);
            LubNative.LubRayHit2d r_out = default;
            if (!call.Done(LubNative.lub_phys2d_shape_cast(call.Context, world, &a_form, translation, filter, &r_out))) return null;
            return LubConvert.Out_RayHit2d(r_out);
        }
        public static partial List<RayHit2d> ShapeCastAll(WorldRef2d world, Shape2d form, Vec2 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubShape2d a_form;
            LubConvert.In_Shape2d(call, form, out a_form);
            LubNative.LubRayHit2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_shape_cast_all(call.Context, world, &a_form, translation, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_RayHit2d);
        }
        public static partial List<ShapeView2d> OverlapBounds(WorldRef2d world, Bounds2d bounds, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubShapeView2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_overlap_bounds(call.Context, world, bounds, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ShapeView2d);
        }
        public static partial float CastMover(WorldRef2d world, CapsuleShape2d mover, Vec2 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            float r_out = default;
            call.Done(LubNative.lub_phys2d_cast_mover(call.Context, world, mover, translation, filter, &r_out));
            return r_out;
        }
        public static partial List<MoverPlane2d> CollideMover(WorldRef2d world, CapsuleShape2d mover, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubMoverPlane2d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys2d_collide_mover(call.Context, world, mover, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_MoverPlane2d);
        }
        public static partial void Explode(WorldRef2d world, Vec2 position, float radius, float falloff, float impulsePerLength, long mask) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_explode(call.Context, world, position, radius, falloff, impulsePerLength, mask));
        }
        public static partial DebugShapes2d Debug(WorldRef2d world, DebugOptions2d options) {
            using var call = LubCall.Begin();
            LubNative.LubDebugOptions2d a_options;
            LubConvert.In_DebugOptions2d(call, options, out a_options);
            LubNative.LubDebugShapes2d r_out = default;
            call.Done(LubNative.lub_phys2d_debug(call.Context, world, &a_options, &r_out));
            return LubConvert.Out_DebugShapes2d(r_out);
        }
        public static partial PhysicsProfile Profile(WorldRef2d world) {
            using var call = LubCall.Begin();
            PhysicsProfile r_out = default;
            call.Done(LubNative.lub_phys2d_profile(call.Context, world, &r_out));
            return r_out;
        }
        public static partial PhysicsCounters Counters(WorldRef2d world) {
            using var call = LubCall.Begin();
            PhysicsCounters r_out = default;
            call.Done(LubNative.lub_phys2d_counters(call.Context, world, &r_out));
            return r_out;
        }
        public static partial void AddForce(BodyRef2d body, Vec2 force, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_add_force(call.Context, body, force, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddForceAt(BodyRef2d body, Vec2 force, Vec2 point, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_add_force_at(call.Context, body, force, point, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddImpulse(BodyRef2d body, Vec2 impulse, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_add_impulse(call.Context, body, impulse, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddImpulseAt(BodyRef2d body, Vec2 impulse, Vec2 point, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_add_impulse_at(call.Context, body, impulse, point, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddTorque(BodyRef2d body, float torque, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_add_torque(call.Context, body, torque, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddAngularImpulse(BodyRef2d body, float impulse, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_add_angular_impulse(call.Context, body, impulse, wake ? (byte)1 : (byte)0));
        }
        public static partial void SetVelocity(BodyRef2d body, Vec2 velocity, float angularVelocity, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_set_velocity(call.Context, body, velocity, angularVelocity, wake ? (byte)1 : (byte)0));
        }
        public static partial void Teleport(BodyRef2d body, Vec2 position, float angle, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_teleport(call.Context, body, position, angle, wake ? (byte)1 : (byte)0));
        }
        public static partial void SetTarget(BodyRef2d body, Vec2 position, float angle, float seconds, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_set_target(call.Context, body, position, angle, seconds, wake ? (byte)1 : (byte)0));
        }
        public static partial void SetMass(BodyRef2d body, float mass, float inertia, Vec2 center, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys2d_set_mass(call.Context, body, mass, inertia, center, wake ? (byte)1 : (byte)0));
        }
    }
    static unsafe partial class Phys3d {
        public static partial WorldRef3d World(string key, WorldOptions3d options) {
            using var call = LubCall.Begin();
            LubNative.LubWorldOptions3d a_options;
            LubConvert.In_WorldOptions3d(call, options, out a_options);
            WorldRef3d r_out = default;
            call.Done(LubNative.lub_phys3d_world(call.Context, call.Text(key), &a_options, &r_out));
            return r_out;
        }
        public static partial void Begin(WorldRef3d world, bool prune) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_begin(call.Context, world, prune ? (byte)1 : (byte)0));
        }
        public static partial BodyRef3d Body(WorldRef3d world, string key, BodyOptions3d options) {
            using var call = LubCall.Begin();
            LubNative.LubBodyOptions3d a_options;
            LubConvert.In_BodyOptions3d(call, options, out a_options);
            BodyRef3d r_out = default;
            call.Done(LubNative.lub_phys3d_body(call.Context, world, call.Text(key), &a_options, &r_out));
            return r_out;
        }
        public static partial void Shape(BodyRef3d body, string key, Shape3d form, ShapeOptions options) {
            using var call = LubCall.Begin();
            LubNative.LubShape3d a_form;
            LubConvert.In_Shape3d(call, form, out a_form);
            LubNative.LubShapeOptions a_options;
            LubConvert.In_ShapeOptions(call, options, out a_options);
            call.Done(LubNative.lub_phys3d_shape(call.Context, body, call.Text(key), &a_form, &a_options));
        }
        public static partial void Joint(WorldRef3d world, string key, JointOptions3d options) {
            using var call = LubCall.Begin();
            LubNative.LubJointOptions3d a_options;
            LubConvert.In_JointOptions3d(call, options, out a_options);
            call.Done(LubNative.lub_phys3d_joint(call.Context, world, call.Text(key), &a_options));
        }
        public static partial void Step(WorldRef3d world, float dt, Func<ShapeView3d, ShapeView3d, bool>? filter, Func<Contact3d, bool>? preSolve, Func<MaterialValue, MaterialValue, float>? friction, Func<MaterialValue, MaterialValue, float>? restitution) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_step(call.Context, world, dt, filter is null ? null : &LubConvert.Call_Phys3d_Step_filter, call.Callback(filter), preSolve is null ? null : &LubConvert.Call_Phys3d_Step_preSolve, call.Callback(preSolve), friction is null ? null : &LubConvert.Call_Phys3d_Step_friction, call.Callback(friction), restitution is null ? null : &LubConvert.Call_Phys3d_Step_restitution, call.Callback(restitution)));
        }
        public static partial BodyRef3d? FindBody(WorldRef3d world, string key) {
            using var call = LubCall.Begin();
            BodyRef3d r_out = default;
            if (!call.Done(LubNative.lub_phys3d_find_body(call.Context, world, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial ShapeRef3d? FindShape(BodyRef3d body, string key) {
            using var call = LubCall.Begin();
            ShapeRef3d r_out = default;
            if (!call.Done(LubNative.lub_phys3d_find_shape(call.Context, body, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial JointRef3d? FindJoint(WorldRef3d world, string key) {
            using var call = LubCall.Begin();
            JointRef3d r_out = default;
            if (!call.Done(LubNative.lub_phys3d_find_joint(call.Context, world, call.Text(key), &r_out))) return null;
            return r_out;
        }
        public static partial BodyState3d BodyState(BodyRef3d body) {
            using var call = LubCall.Begin();
            BodyState3d r_out = default;
            call.Done(LubNative.lub_phys3d_body_state(call.Context, body, &r_out));
            return r_out;
        }
        public static partial MassData3d Mass(BodyRef3d body) {
            using var call = LubCall.Begin();
            MassData3d r_out = default;
            call.Done(LubNative.lub_phys3d_mass(call.Context, body, &r_out));
            return r_out;
        }
        public static partial Vec3 WorldPoint(BodyRef3d body, Vec3 point) {
            using var call = LubCall.Begin();
            Vec3 r_out = default;
            call.Done(LubNative.lub_phys3d_world_point(call.Context, body, point, &r_out));
            return r_out;
        }
        public static partial Vec3 LocalPoint(BodyRef3d body, Vec3 point) {
            using var call = LubCall.Begin();
            Vec3 r_out = default;
            call.Done(LubNative.lub_phys3d_local_point(call.Context, body, point, &r_out));
            return r_out;
        }
        public static partial Vec3 VelocityAt(BodyRef3d body, Vec3 point) {
            using var call = LubCall.Begin();
            Vec3 r_out = default;
            call.Done(LubNative.lub_phys3d_velocity_at(call.Context, body, point, &r_out));
            return r_out;
        }
        public static partial List<ShapeView3d> BodyShapes(BodyRef3d body) {
            using var call = LubCall.Begin();
            LubNative.LubShapeView3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_body_shapes(call.Context, body, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ShapeView3d);
        }
        public static partial List<JointView3d> BodyJoints(BodyRef3d body) {
            using var call = LubCall.Begin();
            LubNative.LubJointView3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_body_joints(call.Context, body, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_JointView3d);
        }
        public static partial List<Contact3d> BodyContacts(BodyRef3d body) {
            using var call = LubCall.Begin();
            LubNative.LubContact3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_body_contacts(call.Context, body, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_Contact3d);
        }
        public static partial JointInfo3d JointInfo(JointRef3d joint) {
            using var call = LubCall.Begin();
            LubNative.LubJointInfo3d r_out = default;
            call.Done(LubNative.lub_phys3d_joint_info(call.Context, joint, &r_out));
            return LubConvert.Out_JointInfo3d(r_out);
        }
        public static partial ShapeInfo3d ShapeInfo(ShapeRef3d shape) {
            using var call = LubCall.Begin();
            LubNative.LubShapeInfo3d r_out = default;
            call.Done(LubNative.lub_phys3d_shape_info(call.Context, shape, &r_out));
            return LubConvert.Out_ShapeInfo3d(r_out);
        }
        public static partial Vec3 ShapeClosestPoint(ShapeRef3d shape, Vec3 point) {
            using var call = LubCall.Begin();
            Vec3 r_out = default;
            call.Done(LubNative.lub_phys3d_shape_closest_point(call.Context, shape, point, &r_out));
            return r_out;
        }
        public static partial RayHit3d? ShapeRaycast(ShapeRef3d shape, Vec3 from, Vec3 translation) {
            using var call = LubCall.Begin();
            LubNative.LubRayHit3d r_out = default;
            if (!call.Done(LubNative.lub_phys3d_shape_raycast(call.Context, shape, from, translation, &r_out))) return null;
            return LubConvert.Out_RayHit3d(r_out);
        }
        public static partial WorldInfo3d WorldInfo(WorldRef3d world) {
            using var call = LubCall.Begin();
            WorldInfo3d r_out = default;
            call.Done(LubNative.lub_phys3d_world_info(call.Context, world, &r_out));
            return r_out;
        }
        public static partial StepInfo StepInfo(WorldRef3d world) {
            using var call = LubCall.Begin();
            StepInfo r_out = default;
            call.Done(LubNative.lub_phys3d_step_info(call.Context, world, &r_out));
            return r_out;
        }
        public static partial List<ContactEvent3d> Contacts(WorldRef3d world, Phys3dEventKind kind) {
            using var call = LubCall.Begin();
            LubNative.LubContactEvent3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_contacts(call.Context, world, kind, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ContactEvent3d);
        }
        public static partial List<SensorEvent3d> Sensors(WorldRef3d world, Phys3dEventKind kind) {
            using var call = LubCall.Begin();
            LubNative.LubSensorEvent3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_sensors(call.Context, world, kind, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_SensorEvent3d);
        }
        public static partial List<BodyEvent3d> BodyEvents(WorldRef3d world) {
            using var call = LubCall.Begin();
            LubNative.LubBodyEvent3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_body_events(call.Context, world, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_BodyEvent3d);
        }
        public static partial List<JointView3d> JointEvents(WorldRef3d world) {
            using var call = LubCall.Begin();
            LubNative.LubJointView3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_joint_events(call.Context, world, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_JointView3d);
        }
        public static partial RayHit3d? Raycast(WorldRef3d world, Vec3 from, Vec3 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubRayHit3d r_out = default;
            if (!call.Done(LubNative.lub_phys3d_raycast(call.Context, world, from, translation, filter, &r_out))) return null;
            return LubConvert.Out_RayHit3d(r_out);
        }
        public static partial List<RayHit3d> RaycastAll(WorldRef3d world, Vec3 from, Vec3 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubRayHit3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_raycast_all(call.Context, world, from, translation, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_RayHit3d);
        }
        public static partial RayHit3d? ShapeCast(WorldRef3d world, SolidShape3d form, Vec3 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubSolidShape3d a_form;
            LubConvert.In_SolidShape3d(call, form, out a_form);
            LubNative.LubRayHit3d r_out = default;
            if (!call.Done(LubNative.lub_phys3d_shape_cast(call.Context, world, &a_form, translation, filter, &r_out))) return null;
            return LubConvert.Out_RayHit3d(r_out);
        }
        public static partial List<RayHit3d> ShapeCastAll(WorldRef3d world, SolidShape3d form, Vec3 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubSolidShape3d a_form;
            LubConvert.In_SolidShape3d(call, form, out a_form);
            LubNative.LubRayHit3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_shape_cast_all(call.Context, world, &a_form, translation, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_RayHit3d);
        }
        public static partial List<ShapeView3d> OverlapBounds(WorldRef3d world, Bounds3d bounds, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubShapeView3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_overlap_bounds(call.Context, world, bounds, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ShapeView3d);
        }
        public static partial List<ShapeView3d> OverlapShape(WorldRef3d world, SolidShape3d form, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubSolidShape3d a_form;
            LubConvert.In_SolidShape3d(call, form, out a_form);
            LubNative.LubShapeView3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_overlap_shape(call.Context, world, &a_form, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_ShapeView3d);
        }
        public static partial float CastMover(WorldRef3d world, CapsuleShape3d mover, Vec3 translation, CollisionFilter filter) {
            using var call = LubCall.Begin();
            float r_out = default;
            call.Done(LubNative.lub_phys3d_cast_mover(call.Context, world, mover, translation, filter, &r_out));
            return r_out;
        }
        public static partial List<MoverPlane3d> CollideMover(WorldRef3d world, CapsuleShape3d mover, CollisionFilter filter) {
            using var call = LubCall.Begin();
            LubNative.LubMoverPlane3d* r_out = null;
            int r_out_count = 0;
            call.Done(LubNative.lub_phys3d_collide_mover(call.Context, world, mover, filter, &r_out, &r_out_count));
            return LubCall.List(r_out, r_out_count, &LubConvert.Out_MoverPlane3d);
        }
        public static partial PhysicsProfile Profile(WorldRef3d world) {
            using var call = LubCall.Begin();
            PhysicsProfile r_out = default;
            call.Done(LubNative.lub_phys3d_profile(call.Context, world, &r_out));
            return r_out;
        }
        public static partial PhysicsCounters Counters(WorldRef3d world) {
            using var call = LubCall.Begin();
            PhysicsCounters r_out = default;
            call.Done(LubNative.lub_phys3d_counters(call.Context, world, &r_out));
            return r_out;
        }
        public static partial void AddForce(BodyRef3d body, Vec3 force, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_add_force(call.Context, body, force, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddForceAt(BodyRef3d body, Vec3 force, Vec3 point, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_add_force_at(call.Context, body, force, point, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddImpulse(BodyRef3d body, Vec3 impulse, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_add_impulse(call.Context, body, impulse, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddImpulseAt(BodyRef3d body, Vec3 impulse, Vec3 point, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_add_impulse_at(call.Context, body, impulse, point, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddTorque(BodyRef3d body, Vec3 torque, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_add_torque(call.Context, body, torque, wake ? (byte)1 : (byte)0));
        }
        public static partial void AddAngularImpulse(BodyRef3d body, Vec3 impulse, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_add_angular_impulse(call.Context, body, impulse, wake ? (byte)1 : (byte)0));
        }
        public static partial void SetVelocity(BodyRef3d body, Vec3 velocity, Vec3 angularVelocity, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_set_velocity(call.Context, body, velocity, angularVelocity, wake ? (byte)1 : (byte)0));
        }
        public static partial void Teleport(BodyRef3d body, Vec3 position, Quat rotation, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_teleport(call.Context, body, position, rotation, wake ? (byte)1 : (byte)0));
        }
        public static partial void SetTarget(BodyRef3d body, Vec3 position, Quat rotation, float seconds, bool wake) {
            using var call = LubCall.Begin();
            call.Done(LubNative.lub_phys3d_set_target(call.Context, body, position, rotation, seconds, wake ? (byte)1 : (byte)0));
        }
    }
}
namespace Lubx {
    using Lub;
    using System.Runtime.CompilerServices;
    using System.Runtime.InteropServices;
    using TinySystem;
    static unsafe partial class Vorbis {
        public static partial DecodedAudio? Decode(ByteSource file) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_file;
            LubConvert.In_ByteSource(call, file, out a_file);
            DecodedAudio r_out = default;
            if (!call.Done(LubNative.lubx_vorbis_decode(call.Context, &a_file, &r_out))) return null;
            return r_out;
        }
        public static partial SoundRef? UseSound(string key, ByteSource file, int version) {
            using var call = LubCall.Begin();
            LubNative.LubByteSource a_file;
            LubConvert.In_ByteSource(call, file, out a_file);
            SoundRef r_out = default;
            if (!call.Done(LubNative.lubx_vorbis_use_sound(call.Context, call.Text(key), &a_file, version, &r_out))) return null;
            return r_out;
        }
    }
}

namespace Lub {
    using System.Runtime.CompilerServices;
    using System.Runtime.InteropServices;
    using TinySystem;
    static unsafe partial class LubNative
    {
    internal struct LubConfigOptions {
    public LubNative.LubStr backend;
    public int width;
    public int height;
    public bool has_max_pixel_density; public float max_pixel_density;
    public int resource_sweep_after_frames;
    public int readback_depth;
    public bool readback_fixed_latency;
}

internal struct LubInputEvent {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public KeyDownEvent key_down_event;
        [FieldOffset(0)] public KeyUpEvent key_up_event;
        [FieldOffset(0)] public MouseDownEvent mouse_down_event;
        [FieldOffset(0)] public MouseUpEvent mouse_up_event;
        [FieldOffset(0)] public MouseMoveEvent mouse_move_event;
        [FieldOffset(0)] public MouseWheelEvent mouse_wheel_event;
        [FieldOffset(0)] public WindowResizeEvent window_resize_event;
    }
}

internal struct LubStepInput {
    public bool keyboard;
    public bool mouse;
    public bool gamepad;
    public bool has_mouse_at; public Vec2 mouse_at;
    public LubNative.LubInputEvent* events; public int events_count;
    public bool xr;
    public StepEye* eyes; public int eyes_count;
    public bool has_keep; public int keep;
    public bool has_replay; public int replay;
}

internal struct LubBuildError {
    public LubNative.LubStr path;
    public int line;
    public int column;
    public LubNative.LubStr text;
}

internal struct LubReloadNote {
    public LubNative.LubStr path;
    public int more;
    public LubNative.LubStr declared;
    public LubNative.LubStr text;
}

internal struct LubAppStatus {
    public bool running;
    public int reloads;
    public int restarts;
    public LubNative.LubBuildError* build_errors; public int build_errors_count;
    public LubNative.LubReloadNote* reload_notes; public int reload_notes_count;
    public bool has_exit_code; public int exit_code;
}

internal struct LubXrInput {
    public bool active;
    public Vec2 stick;
    public float trigger;
    public float grip;
    public bool primary;
    public bool secondary;
    public bool menu;
    public bool stick_click;
    public bool has_aim_pose; public XrPose aim_pose;
    public bool has_grip_pose; public XrPose grip_pose;
}

internal struct LubPassOptions {
    public bool has_target; public TextureRef target;
    public Color clear_color;
    public ColorTarget* extra_targets; public int extra_targets_count;
    public bool has_depth_target; public TextureRef depth_target;
    public float clear_depth;
    public GfxLoadAction load;
}

internal struct LubByteSource {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public LubNative.LubItems<byte> byte_list;
        [FieldOffset(0)] public Bytes bytes;
    }
}

internal struct LubTextureOptions {
    public GfxFilter filter;
    public GfxWrap wrap;
    public bool target;
    public bool storage;
}

internal struct LubBindingValue {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public float @float;
        [FieldOffset(0)] public Vec2 vec2;
        [FieldOffset(0)] public Vec3 vec3;
        [FieldOffset(0)] public Vec4 vec4;
        [FieldOffset(0)] public Color color;
        [FieldOffset(0)] public Mat4 mat4;
        [FieldOffset(0)] public LubNative.LubItems<float> float_list;
        [FieldOffset(0)] public TextureRef texture_ref;
        [FieldOffset(0)] public BufferRef buffer_ref;
        [FieldOffset(0)] public FrameRange frame_range;
    }
}

internal struct LubBinding {
    public LubNative.LubStr name;
    public LubNative.LubBindingValue value;
}

internal struct LubDrawOptions {
    public bool has_blend; public Blend blend;
    public GfxCull cull;
    public GfxPrimitive primitive;
    public bool depth;
    public bool depth_write;
}

internal struct LubGpuCode {
    public LubNative.LubStr key;
    public LubNative.LubStr text;
    public int version;
    public float* words; public int words_count;
    public LubNative.LubBinding* bindings; public int bindings_count;
}

internal struct LubPickCaller {
    public LubNative.LubStr site;
    public LubNative.LubStr self;
}

internal struct LubPickHit {
    public int draw;
    public LubNative.LubPickCaller* callers; public int callers_count;
}

internal struct LubLoadedText {
    public bool has_text; public LubNative.LubStr text;
    public int version;
    public IoStatus status;
    public bool has_error; public LubNative.LubStr error;
}

internal struct LubLoadedBytes {
    public bool has_data; public Bytes data;
    public int version;
    public IoStatus status;
    public bool has_error; public LubNative.LubStr error;
}

internal struct LubSdfBone {
    public LubNative.LubStr name;
    public Vec3 pivot;
}

internal struct LubMeshData {
    public Vec3* positions; public int positions_count;
    public Vec3* normals; public int normals_count;
    public int* indices; public int indices_count;
    public Vec2* uvs; public int uvs_count;
    public Vec4* tangents; public int tangents_count;
    public Vec3* colors; public int colors_count;
    public Vec2* metal_rough; public int metal_rough_count;
    public int* joints; public int joints_count;
    public float* weights; public int weights_count;
    public LubNative.LubSdfBone* bones; public int bones_count;
    public Vec3 bounds_min;
    public Vec3 bounds_max;
    public float cell;
}

internal struct LubGltfMaterial {
    public bool has_name; public LubNative.LubStr name;
    public Color base_color;
    public float metallic;
    public float roughness;
    public float normal_scale;
    public GltfAlphaMode alpha_mode;
    public float alpha_cutoff;
    public bool double_sided;
    public bool has_base_color_path; public LubNative.LubStr base_color_path;
    public bool has_metallic_roughness_path; public LubNative.LubStr metallic_roughness_path;
    public bool has_normal_path; public LubNative.LubStr normal_path;
}

internal struct LubGltfPrimitive {
    public LubNative.LubMeshData mesh;
    public int material_index;
    public bool has_material; public LubNative.LubGltfMaterial material;
}

internal struct LubLoadedGltf {
    public LubNative.LubGltfPrimitive* primitives; public int primitives_count;
    public int version;
    public IoStatus status;
    public bool has_error; public LubNative.LubStr error;
}

internal struct LubIoEntry {
    public LubNative.LubStr name;
    public IoKind kind;
}

internal struct LubLoadedImage {
    public bool has_pixels; public Bytes pixels;
    public int width;
    public int height;
    public GfxPixelFormat format;
    public int stride;
    public int version;
    public IoStatus status;
    public bool has_error; public LubNative.LubStr error;
}

internal struct LubSdfNode {
    public MeshSdfOp op;
    public int a;
    public int b;
    public float* @params; public int @params_count;
    public LubNative.LubStr name;
}

internal struct LubGlyphBitmap {
    public int width;
    public int height;
    public int offset_x;
    public int offset_y;
    public float advance;
    public byte* coverage; public int coverage_count;
}

internal struct LubGlyphMesh {
    public LubNative.LubMeshData mesh;
    public float advance;
}

internal struct LubHostMessage {
    public LubNative.LubStr topic;
    public LubNative.LubStr payload;
}

internal struct LubSampleSource {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public LubNative.LubItems<float> float_list;
        [FieldOffset(0)] public Bytes bytes;
    }
}

internal struct LubTraceValue {
    public LubNative.LubStr site;
    public LubNative.LubStr text;
}

internal struct LubInspectNode {
    public LubNative.LubStr path;
    public LubNative.LubStr name;
    public LubNative.LubStr text;
    public LubNative.LubStr type;
    public LubNative.LubStr id;
    public int count;
    public bool cycle;
}

internal struct LubInspectInstance {
    public LubNative.LubStr type;
    public LubNative.LubStr path;
    public LubNative.LubStr id;
}

internal struct LubProfileLine {
    public LubNative.LubStr site;
    public float seconds;
    public int bytes;
    public int allocs;
}

internal struct LubKeptObject {
    public LubNative.LubStr site;
    public LubNative.LubStr holder;
    public int count;
    public int bytes;
}

internal struct LubGpuPass {
    public LubNative.LubStr site;
    public LubNative.LubStr target;
    public bool has_seconds; public float seconds;
    public int draws;
}

internal struct LubWorldOptions2d {
    public int version;
    public Vec2 gravity;
    public float fixed_dt;
    public int substeps;
    public int max_steps;
    public bool sleep;
    public bool continuous;
    public float hit_event_threshold;
}

internal struct LubBodyOptions2d {
    public int version;
    public Phys2dBodyType type;
    public Vec2 position;
    public float angle;
    public Vec2 velocity;
    public float angular_velocity;
    public bool awake;
    public bool fixed_rotation;
    public bool bullet;
    public bool enabled;
    public bool sleep;
    public float sleep_threshold;
    public float gravity_scale;
    public float linear_damping;
    public float angular_damping;
}

internal struct LubBoxShape2d {
    public Vec2 half_size;
    public Vec2 center;
    public float angle;
}

internal struct LubCircleShape2d {
    public float radius;
    public Vec2 center;
}

internal struct LubPolygonShape2d {
    public Vec2* points; public int points_count;
    public float radius;
}

internal struct LubShape2d {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public LubNative.LubBoxShape2d box_shape2d;
        [FieldOffset(0)] public LubNative.LubCircleShape2d circle_shape2d;
        [FieldOffset(0)] public CapsuleShape2d capsule_shape2d;
        [FieldOffset(0)] public SegmentShape2d segment_shape2d;
        [FieldOffset(0)] public LubNative.LubPolygonShape2d polygon_shape2d;
    }
}

internal struct LubShapeOptions {
    public int version;
    public float density;
    public float friction;
    public float restitution;
    public LubNative.LubStr tag;
    public LubNative.LubStr material_name;
    public int material_id;
    public CollisionFilter filter;
    public bool sensor;
    public bool contact_events;
    public bool hit_events;
    public bool sensor_events;
    public bool pre_solve;
}

internal struct LubChainOptions2d {
    public int version;
    public bool loop;
    public float friction;
    public float restitution;
    public int material_id;
    public SurfaceMaterial* materials; public int materials_count;
    public LubNative.LubStr tag;
    public LubNative.LubStr material_name;
    public CollisionFilter filter;
    public bool sensor_events;
}

internal struct LubDistanceJoint2d {
    public float length;
    public bool has_spring; public JointSpring spring;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
}

internal struct LubMotorJoint2d {
    public Vec2 velocity;
    public float angular_velocity;
    public float max_force;
    public float max_torque;
    public JointSpring linear_spring;
    public JointSpring angular_spring;
    public float max_spring_force;
    public float max_spring_torque;
}

internal struct LubPrismaticJoint2d {
    public Vec2 axis;
    public bool has_spring; public JointSpring spring;
    public float target;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
}

internal struct LubRevoluteJoint2d {
    public bool has_spring; public JointSpring spring;
    public float target_angle;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
}

internal struct LubWeldJoint2d {
    public bool has_linear_spring; public JointSpring linear_spring;
    public bool has_angular_spring; public JointSpring angular_spring;
}

internal struct LubWheelJoint2d {
    public Vec2 axis;
    public bool has_spring; public JointSpring spring;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
}

internal struct LubJointKind2d {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public LubNative.LubDistanceJoint2d distance_joint2d;
        [FieldOffset(0)] public FilterJoint2d filter_joint2d;
        [FieldOffset(0)] public LubNative.LubMotorJoint2d motor_joint2d;
        [FieldOffset(0)] public LubNative.LubPrismaticJoint2d prismatic_joint2d;
        [FieldOffset(0)] public LubNative.LubRevoluteJoint2d revolute_joint2d;
        [FieldOffset(0)] public LubNative.LubWeldJoint2d weld_joint2d;
        [FieldOffset(0)] public LubNative.LubWheelJoint2d wheel_joint2d;
    }
}

internal struct LubJointOptions2d {
    public int version;
    public BodyRef2d body_a;
    public BodyRef2d body_b;
    public Vec2 anchor_a;
    public Vec2 anchor_b;
    public float rest_angle;
    public bool collide_connected;
    public LubNative.LubJointKind2d kind;
}

internal struct LubShapeView2d {
    public LubNative.LubStr body;
    public LubNative.LubStr shape;
    public LubNative.LubStr chain;
    public LubNative.LubStr tag;
    public LubNative.LubStr material_name;
    public int material_id;
    public bool valid;
}

internal struct LubContact2d {
    public LubNative.LubShapeView2d a;
    public LubNative.LubShapeView2d b;
    public Vec2 normal;
    public int point_count;
    public Vec2 point;
    public float separation;
}

internal struct LubJointView2d {
    public LubNative.LubStr joint;
    public Phys2dJointType type;
    public LubNative.LubStr a;
    public LubNative.LubStr b;
}

internal struct LubJointInfo2d {
    public LubNative.LubJointView2d view;
    public Vec2 force;
    public float torque;
    public float linear_separation;
    public float angular_separation;
    public bool has_angle; public float angle;
    public bool has_translation; public float translation;
    public bool has_speed; public float speed;
    public bool has_length; public float length;
    public bool has_motor_force; public float motor_force;
    public bool has_motor_torque; public float motor_torque;
}

internal struct LubShapeInfo2d {
    public LubNative.LubShapeView2d view;
    public Phys2dShapeKind kind;
    public float density;
    public float friction;
    public float restitution;
    public CollisionFilter filter;
    public bool sensor;
    public bool contact_events;
    public bool hit_events;
    public bool sensor_events;
    public bool pre_solve;
    public Bounds2d bounds;
}

internal struct LubRayHit2d {
    public LubNative.LubShapeView2d shape;
    public Vec2 point;
    public Vec2 normal;
    public float fraction;
}

internal struct LubContactEvent2d {
    public LubNative.LubShapeView2d a;
    public LubNative.LubShapeView2d b;
    public Vec2 point;
    public Vec2 normal;
    public float approach_speed;
}

internal struct LubSensorEvent2d {
    public LubNative.LubShapeView2d sensor;
    public LubNative.LubShapeView2d visitor;
}

internal struct LubBodyEvent2d {
    public LubNative.LubStr body;
    public Vec2 position;
    public float angle;
    public bool fell_asleep;
}

internal struct LubMoverPlane2d {
    public LubNative.LubShapeView2d shape;
    public Vec2 point;
    public Vec2 normal;
    public float depth;
}

internal struct LubDebugOptions2d {
    public bool shapes;
    public bool joints;
    public bool joint_extras;
    public bool bounds;
    public bool mass;
    public bool contacts;
    public bool graph_colors;
    public bool contact_normals;
    public bool contact_forces;
    public bool friction_forces;
    public bool islands;
    public bool has_area; public Bounds2d area;
}

internal struct LubDebugPolygon2d {
    public Vec2* points; public int points_count;
    public bool solid;
    public Color color;
}

internal struct LubDebugShapes2d {
    public DebugSegment2d* segments; public int segments_count;
    public DebugCircle2d* circles; public int circles_count;
    public DebugCapsule2d* capsules; public int capsules_count;
    public LubNative.LubDebugPolygon2d* polygons; public int polygons_count;
    public DebugPoint2d* points; public int points_count;
}

internal struct LubWorldOptions3d {
    public int version;
    public Vec3 gravity;
    public float fixed_dt;
    public int substeps;
    public int max_steps;
    public bool sleep;
    public bool continuous;
    public float hit_event_threshold;
}

internal struct LubBodyOptions3d {
    public int version;
    public Phys3dBodyType type;
    public Vec3 position;
    public Quat rotation;
    public Vec3 velocity;
    public Vec3 angular_velocity;
    public bool awake;
    public bool fixed_rotation;
    public bool bullet;
    public bool enabled;
    public bool sleep;
    public float sleep_threshold;
    public float gravity_scale;
    public float linear_damping;
    public float angular_damping;
}

internal struct LubSphereShape3d {
    public float radius;
    public Vec3 center;
}

internal struct LubBoxShape3d {
    public Vec3 half_size;
    public Vec3 center;
    public Quat rotation;
}

internal struct LubCylinderShape3d {
    public float height;
    public float radius;
    public float center_y;
    public int sides;
}

internal struct LubConeShape3d {
    public float height;
    public float bottom_radius;
    public float top_radius;
    public int sides;
}

internal struct LubHullShape3d {
    public Vec3* points; public int points_count;
    public int max_vertices;
}

internal struct LubMeshShape3d {
    public Vec3* positions; public int positions_count;
    public int* indices; public int indices_count;
    public Vec3 scale;
    public bool weld_vertices;
    public float weld_tolerance;
    public bool median_split;
    public bool identify_edges;
    public SurfaceMaterial* materials; public int materials_count;
    public int* material_indices; public int material_indices_count;
}

internal struct LubHeightFieldShape3d {
    public float* heights; public int heights_count;
    public int x_count;
    public int z_count;
    public Vec3 scale;
    public bool clockwise_winding;
}

internal struct LubSolidShape3d {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public LubNative.LubSphereShape3d sphere_shape3d;
        [FieldOffset(0)] public LubNative.LubBoxShape3d box_shape3d;
        [FieldOffset(0)] public CapsuleShape3d capsule_shape3d;
    }
}

internal struct LubCompoundPart3d {
    public LubNative.LubSolidShape3d form;
    public SurfaceMaterial material;
}

internal struct LubCompoundShape3d {
    public LubNative.LubCompoundPart3d* parts; public int parts_count;
}

internal struct LubShape3d {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public LubNative.LubSphereShape3d sphere_shape3d;
        [FieldOffset(0)] public LubNative.LubBoxShape3d box_shape3d;
        [FieldOffset(0)] public CapsuleShape3d capsule_shape3d;
        [FieldOffset(0)] public LubNative.LubCylinderShape3d cylinder_shape3d;
        [FieldOffset(0)] public LubNative.LubConeShape3d cone_shape3d;
        [FieldOffset(0)] public LubNative.LubHullShape3d hull_shape3d;
        [FieldOffset(0)] public LubNative.LubMeshShape3d mesh_shape3d;
        [FieldOffset(0)] public LubNative.LubHeightFieldShape3d height_field_shape3d;
        [FieldOffset(0)] public LubNative.LubCompoundShape3d compound_shape3d;
    }
}

internal struct LubDistanceJoint3d {
    public float length;
    public bool has_spring; public JointSpring spring;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
}

internal struct LubMotorJoint3d {
    public Vec3 velocity;
    public Vec3 angular_velocity;
    public float max_force;
    public float max_torque;
    public JointSpring linear_spring;
    public JointSpring angular_spring;
    public float max_spring_force;
    public float max_spring_torque;
}

internal struct LubParallelJoint3d {
    public Vec3 axis;
    public JointSpring spring;
    public float max_torque;
}

internal struct LubPrismaticJoint3d {
    public Vec3 axis;
    public bool has_spring; public JointSpring spring;
    public float target;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
}

internal struct LubRevoluteJoint3d {
    public Vec3 axis;
    public bool has_spring; public JointSpring spring;
    public float target_angle;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
}

internal struct LubSphericalJoint3d {
    public Vec3 axis;
    public bool has_spring; public JointSpring spring;
    public Quat target_rotation;
    public bool has_cone_limit; public float cone_limit;
    public bool has_twist_limit; public JointLimit twist_limit;
    public Vec3 motor_velocity;
    public float motor_max_torque;
}

internal struct LubWeldJoint3d {
    public bool has_linear_spring; public JointSpring linear_spring;
    public bool has_angular_spring; public JointSpring angular_spring;
}

internal struct LubWheelJoint3d {
    public Vec3 axis;
    public Vec3 spin_axis;
    public bool has_spring; public JointSpring spring;
    public bool has_limit; public JointLimit limit;
    public bool has_motor; public JointMotor motor;
    public bool has_steering; public WheelSteering steering;
    public bool has_steering_limit; public JointLimit steering_limit;
}

internal struct LubMotionLockJoint3d {
    public Quat rotation;
    public bool linear_x;
    public bool linear_y;
    public bool linear_z;
    public bool angular_xy;
}

internal struct LubJointKind3d {
    public int which;
    public Of of;
    [StructLayout(LayoutKind.Explicit)]
    internal struct Of {
        [FieldOffset(0)] public LubNative.LubDistanceJoint3d distance_joint3d;
        [FieldOffset(0)] public FilterJoint3d filter_joint3d;
        [FieldOffset(0)] public LubNative.LubMotorJoint3d motor_joint3d;
        [FieldOffset(0)] public LubNative.LubParallelJoint3d parallel_joint3d;
        [FieldOffset(0)] public LubNative.LubPrismaticJoint3d prismatic_joint3d;
        [FieldOffset(0)] public LubNative.LubRevoluteJoint3d revolute_joint3d;
        [FieldOffset(0)] public LubNative.LubSphericalJoint3d spherical_joint3d;
        [FieldOffset(0)] public LubNative.LubWeldJoint3d weld_joint3d;
        [FieldOffset(0)] public LubNative.LubWheelJoint3d wheel_joint3d;
        [FieldOffset(0)] public LubNative.LubMotionLockJoint3d motion_lock_joint3d;
    }
}

internal struct LubJointOptions3d {
    public int version;
    public BodyRef3d body_a;
    public BodyRef3d body_b;
    public Vec3 anchor_a;
    public Vec3 anchor_b;
    public Quat rest_rotation;
    public bool collide_connected;
    public JointSpring constraint;
    public float force_threshold;
    public float torque_threshold;
    public LubNative.LubJointKind3d kind;
}

internal struct LubShapeView3d {
    public LubNative.LubStr body;
    public LubNative.LubStr shape;
    public LubNative.LubStr tag;
    public LubNative.LubStr material_name;
    public int material_id;
    public bool valid;
}

internal struct LubContact3d {
    public LubNative.LubShapeView3d a;
    public LubNative.LubShapeView3d b;
    public Vec3 normal;
    public int point_count;
    public Vec3 point;
    public float separation;
}

internal struct LubJointView3d {
    public LubNative.LubStr joint;
    public Phys3dJointType type;
    public LubNative.LubStr a;
    public LubNative.LubStr b;
}

internal struct LubJointInfo3d {
    public LubNative.LubJointView3d view;
    public Vec3 force;
    public Vec3 torque;
    public float linear_separation;
    public float angular_separation;
    public bool has_angle; public float angle;
    public bool has_translation; public float translation;
    public bool has_speed; public float speed;
    public bool has_length; public float length;
    public bool has_motor_force; public float motor_force;
    public bool has_motor_torque; public float motor_torque;
    public bool has_motor_torque_vector; public Vec3 motor_torque_vector;
}

internal struct LubShapeInfo3d {
    public LubNative.LubShapeView3d view;
    public Phys3dShapeKind kind;
    public float density;
    public float friction;
    public float restitution;
    public CollisionFilter filter;
    public bool sensor;
    public bool contact_events;
    public bool hit_events;
    public bool sensor_events;
    public bool pre_solve;
    public Bounds3d bounds;
}

internal struct LubRayHit3d {
    public LubNative.LubShapeView3d shape;
    public Vec3 point;
    public Vec3 normal;
    public float fraction;
    public int material_id;
    public int triangle;
    public int child;
}

internal struct LubContactEvent3d {
    public LubNative.LubShapeView3d a;
    public LubNative.LubShapeView3d b;
    public Vec3 point;
    public Vec3 normal;
    public float approach_speed;
}

internal struct LubSensorEvent3d {
    public LubNative.LubShapeView3d sensor;
    public LubNative.LubShapeView3d visitor;
}

internal struct LubBodyEvent3d {
    public LubNative.LubStr body;
    public Vec3 position;
    public Quat rotation;
    public bool fell_asleep;
}

internal struct LubMoverPlane3d {
    public LubNative.LubShapeView3d shape;
    public Vec3 point;
    public Vec3 normal;
    public float depth;
}

[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_config(void* ctx, LubNative.LubConfigOptions* a_options);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_quit(void* ctx, int a_code);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_quitting(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_exporting(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_just_loaded(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_take_error(void* ctx, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_args(void* ctx, LubNative.LubStr** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_restart(void* ctx, AppRef a_app);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_use(void* ctx, LubNative.LubStr a_key, LubNative.LubStr a_module, LubNative.LubStr a_entry, AppRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_edit(void* ctx, AppRef a_app, LubNative.LubStr a_path, LubNative.LubStr* a_text);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_step(void* ctx, AppRef a_app, TextureRef a_target, float a_dt, LubNative.LubStepInput* a_input, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_status(void* ctx, AppRef a_app, LubNative.LubAppStatus* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_save(void* ctx, AppRef a_app, int a_slot, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_load(void* ctx, AppRef a_app, int a_slot, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_drop(void* ctx, int a_slot);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_app_saved_bytes(void* ctx, int* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_xr_active(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_xr_focused(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_xr_view(void* ctx, XrEye a_eye, float a_near, float a_far, XrView* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_xr_input(void* ctx, XrHand a_hand, LubNative.LubXrInput* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_begin_pass(void* ctx, LubNative.LubPassOptions* a_options);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_end_pass(void* ctx);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_shader(void* ctx, LubNative.LubStr a_key, LubNative.LubStr a_vertex, LubNative.LubStr a_fragment, ShaderRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_shader_made(void* ctx, LubNative.LubStr a_key, LubNative.LubStr a_vertex, LubNative.LubStr a_fragment, int a_version, ShaderRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_compute_shader(void* ctx, LubNative.LubStr a_key, LubNative.LubStr a_source, ShaderRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_compute_shader_made(void* ctx, LubNative.LubStr a_key, LubNative.LubStr a_source, int a_version, ShaderRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_buffer(void* ctx, LubNative.LubStr a_key, void* a_data, int a_data_count, int a_data_size, int a_version, BufferRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_indices(void* ctx, LubNative.LubStr a_key, int* a_indices, int a_indices_count, int a_version, BufferRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_buffer_empty(void* ctx, LubNative.LubStr a_key, int a_bytes, BufferRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_buffer_made(void* ctx, LubNative.LubStr a_key, int a_bytes, int a_version, BufferRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_keep_buffer(void* ctx, LubNative.LubStr a_key, int a_version, BufferRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_frame_data(void* ctx, void* a_data, int a_data_count, int a_data_size, FrameRange* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_frame_indices(void* ctx, int* a_indices, int a_indices_count, FrameRange* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_texture(void* ctx, LubNative.LubStr a_key, int a_width, int a_height, GfxPixelFormat a_format, LubNative.LubByteSource* a_pixels, int a_version, LubNative.LubTextureOptions* a_options, TextureRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_use_texture_empty(void* ctx, LubNative.LubStr a_key, int a_width, int a_height, GfxPixelFormat a_format, LubNative.LubTextureOptions* a_options, TextureRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_keep_texture(void* ctx, LubNative.LubStr a_key, int a_version, TextureRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_draw(void* ctx, ShaderRef a_shader, int a_count, LubNative.LubBinding* a_bindings, int a_bindings_count, LubNative.LubDrawOptions* a_options, int a_instances);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_draw_made(void* ctx, LubNative.LubGpuCode* a_corner, LubNative.LubGpuCode* a_pixel, int a_count, LubNative.LubBinding* a_more, int a_more_count, LubNative.LubDrawOptions* a_options, int a_instances);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_dispatch(void* ctx, ShaderRef a_shader, int a_x, int a_y, int a_z, LubNative.LubBinding* a_bindings, int a_bindings_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_size(void* ctx, int* r_width, int* r_height);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_request_read(void* ctx, LubNative.LubStr a_key, TextureRef a_texture, int a_id);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_take_read(void* ctx, LubNative.LubStr a_key, TextureRead* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_pick(void* ctx, AppRef a_app, TextureRef a_target, int a_x, int a_y);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_gfx_pick_result(void* ctx, AppRef a_app, LubNative.LubPickHit* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_key_down(void* ctx, Key a_key, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_key_pressed(void* ctx, Key a_key, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_key_released(void* ctx, Key a_key, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_mouse_down(void* ctx, MouseButton a_button, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_mouse_pressed(void* ctx, MouseButton a_button, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_mouse_released(void* ctx, MouseButton a_button, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_mouse_pos(void* ctx, Vec2* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_mouse_delta(void* ctx, Vec2* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_events(void* ctx, LubNative.LubInputEvent** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_focused(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_capture_mouse(void* ctx, byte a_captured);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_mouse_captured(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_gamepad_connected(void* ctx, int a_slot, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_gamepad_axis(void* ctx, int a_slot, InputPadAxis a_axis, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_gamepad_down(void* ctx, int a_slot, InputPadButton a_button, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_gamepad_pressed(void* ctx, int a_slot, InputPadButton a_button, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_input_gamepad_released(void* ctx, int a_slot, InputPadButton a_button, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_bytes_at(void* ctx, Bytes self, int a_index, byte* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_bytes_to_list(void* ctx, Bytes self, byte** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_load_text(void* ctx, LubNative.LubStr a_path, LubNative.LubLoadedText* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_load_bytes(void* ctx, LubNative.LubStr a_path, LubNative.LubLoadedBytes* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_load_gltf(void* ctx, LubNative.LubStr a_path, LubNative.LubLoadedGltf* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_save_text(void* ctx, LubNative.LubStr a_path, LubNative.LubStr a_text, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_stat(void* ctx, LubNative.LubStr a_path, FileStat* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_list_directory(void* ctx, LubNative.LubStr a_path, LubNative.LubIoEntry** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_remove(void* ctx, LubNative.LubStr a_path, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_io_real_path(void* ctx, LubNative.LubStr a_path, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_png_load(void* ctx, LubNative.LubStr a_path, LubNative.LubLoadedImage* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_png_save(void* ctx, LubNative.LubStr a_path, LubNative.LubByteSource* a_pixels, int a_width, int a_height, int a_stride, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_mesh_surface_nets(void* ctx, float* a_grid, int a_grid_count, int a_nx, int a_ny, int a_nz, float a_cell, Vec3 a_origin, LubNative.LubMeshData* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_mesh_sdf_mesh(void* ctx, LubNative.LubSdfNode* a_nodes, int a_nodes_count, int a_root, int a_n, float a_skin_k, LubNative.LubMeshData* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_mesh_parts_mesh(void* ctx, MeshPart* a_parts, int a_parts_count, LubNative.LubMeshData* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_mesh_interleave(void* ctx, LubNative.LubMeshData* a_mesh, MeshLayout a_layout, float** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_font_metrics(void* ctx, LubNative.LubByteSource* a_font, FontMetrics* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_font_glyph(void* ctx, LubNative.LubByteSource* a_font, int a_codepoint, float a_px, LubNative.LubGlyphBitmap* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_font_glyph_mesh(void* ctx, LubNative.LubByteSource* a_font, int a_codepoint, float a_tolerance, LubNative.LubGlyphMesh* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_font_kern(void* ctx, LubNative.LubByteSource* a_font, int a_left, int a_right, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_size(void* ctx, float* r_width, float* r_height);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_render(void* ctx);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_begin_window(void* ctx, LubNative.LubStr a_title, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_end_window(void* ctx);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_text(void* ctx, LubNative.LubStr a_text);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_button(void* ctx, LubNative.LubStr a_label, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_checkbox(void* ctx, LubNative.LubStr a_label, byte a_value, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_slider_float(void* ctx, LubNative.LubStr a_label, float a_value, float a_min, float a_max, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_slider_int(void* ctx, LubNative.LubStr a_label, int a_value, int a_min, int a_max, int* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_drag_float(void* ctx, LubNative.LubStr a_label, float a_value, float a_speed, float a_min, float a_max, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_color_edit(void* ctx, LubNative.LubStr a_label, Color a_value, Color* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_separator(void* ctx);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_same_line(void* ctx);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_tree_node(void* ctx, LubNative.LubStr a_label, byte a_default_open, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_tree_pop(void* ctx);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_set_next_window(void* ctx, float a_x, float a_y, float a_width, float a_height);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_ui_want_capture_mouse(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_host_available(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_host_send(void* ctx, LubNative.LubStr a_topic, LubNative.LubStr a_payload);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_host_poll(void* ctx, LubNative.LubHostMessage* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_use_sound(void* ctx, LubNative.LubStr a_key, LubNative.LubSampleSource* a_samples, int a_channels, int a_rate, int a_version, SoundRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_keep_sound(void* ctx, LubNative.LubStr a_key, int a_version, SoundRef* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_decode(void* ctx, LubNative.LubByteSource* a_file, DecodedAudio* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_play(void* ctx, SoundRef a_sound, float a_volume, float a_pitch, float a_pan);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_voice(void* ctx, LubNative.LubStr a_key, SoundRef a_sound, float a_volume, float a_pitch, float a_pan, byte a_loop);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_voice_playing(void* ctx, LubNative.LubStr a_key, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_master_volume(void* ctx, float a_volume);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_audio_info(void* ctx, AudioInfo* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_is_web(void* ctx, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_actual_fps(void* ctx, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_seconds(void* ctx, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_take_trace(void* ctx, AppRef a_app, LubNative.LubStr** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_take_trace_for(void* ctx, AppRef a_app, LubNative.LubStr a_key, LubNative.LubStr** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_take_values(void* ctx, AppRef a_app, LubNative.LubTraceValue** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_inspect(void* ctx, AppRef a_app, LubNative.LubStr a_path, int a_offset, int a_count, LubNative.LubInspectNode** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_inspect_instances(void* ctx, AppRef a_app, int a_max_depth, int a_max_children, LubNative.LubInspectInstance** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_inspect_pin(void* ctx, AppRef a_app, LubNative.LubStr a_key, LubNative.LubStr a_path);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_inspect_pinned(void* ctx, AppRef a_app, LubNative.LubStr a_key, LubNative.LubStr a_id, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_inspect_set(void* ctx, AppRef a_app, LubNative.LubStr a_path, LubNative.LubStr a_text, LubNative.LubStr* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_profile_lines(void* ctx, AppRef a_app, byte a_on);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_take_profile(void* ctx, AppRef a_app, LubNative.LubProfileLine** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_take_gc_pauses(void* ctx, AppRef a_app, GcPause** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_take_kept(void* ctx, AppRef a_app, LubNative.LubKeptObject** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_sys_take_gpu_passes(void* ctx, AppRef a_app, LubNative.LubGpuPass** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_profiler_begin_scope(void* ctx, LubNative.LubStr a_name);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_profiler_end_scope(void* ctx, LubNative.LubStr a_name);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_world(void* ctx, LubNative.LubStr a_key, LubNative.LubWorldOptions2d* a_options, WorldRef2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_begin(void* ctx, WorldRef2d a_world, byte a_prune);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_body(void* ctx, WorldRef2d a_world, LubNative.LubStr a_key, LubNative.LubBodyOptions2d* a_options, BodyRef2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_shape(void* ctx, BodyRef2d a_body, LubNative.LubStr a_key, LubNative.LubShape2d* a_form, LubNative.LubShapeOptions* a_options);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_chain(void* ctx, BodyRef2d a_body, LubNative.LubStr a_key, Vec2* a_points, int a_points_count, LubNative.LubChainOptions2d* a_options);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_joint(void* ctx, WorldRef2d a_world, LubNative.LubStr a_key, LubNative.LubJointOptions2d* a_options);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_step(void* ctx, WorldRef2d a_world, float a_dt, delegate* unmanaged[Cdecl]<void*, LubNative.LubShapeView2d*, LubNative.LubShapeView2d*, byte> a_filter, void* a_filter_user, delegate* unmanaged[Cdecl]<void*, LubNative.LubContact2d*, byte> a_pre_solve, void* a_pre_solve_user, delegate* unmanaged[Cdecl]<void*, MaterialValue, MaterialValue, float> a_friction, void* a_friction_user, delegate* unmanaged[Cdecl]<void*, MaterialValue, MaterialValue, float> a_restitution, void* a_restitution_user);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_find_body(void* ctx, WorldRef2d a_world, LubNative.LubStr a_key, BodyRef2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_find_shape(void* ctx, BodyRef2d a_body, LubNative.LubStr a_key, ShapeRef2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_find_chain(void* ctx, BodyRef2d a_body, LubNative.LubStr a_key, ChainRef2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_find_joint(void* ctx, WorldRef2d a_world, LubNative.LubStr a_key, JointRef2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_body_state(void* ctx, BodyRef2d a_body, BodyState2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_mass(void* ctx, BodyRef2d a_body, MassData2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_world_point(void* ctx, BodyRef2d a_body, Vec2 a_point, Vec2* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_local_point(void* ctx, BodyRef2d a_body, Vec2 a_point, Vec2* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_velocity_at(void* ctx, BodyRef2d a_body, Vec2 a_point, Vec2* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_body_shapes(void* ctx, BodyRef2d a_body, LubNative.LubShapeView2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_body_joints(void* ctx, BodyRef2d a_body, LubNative.LubJointView2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_body_contacts(void* ctx, BodyRef2d a_body, LubNative.LubContact2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_chain_segments(void* ctx, ChainRef2d a_chain, LubNative.LubShapeView2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_joint_info(void* ctx, JointRef2d a_joint, LubNative.LubJointInfo2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_shape_info(void* ctx, ShapeRef2d a_shape, LubNative.LubShapeInfo2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_shape_test_point(void* ctx, ShapeRef2d a_shape, Vec2 a_point, bool* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_shape_closest_point(void* ctx, ShapeRef2d a_shape, Vec2 a_point, Vec2* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_shape_raycast(void* ctx, ShapeRef2d a_shape, Vec2 a_from, Vec2 a_translation, LubNative.LubRayHit2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_world_info(void* ctx, WorldRef2d a_world, WorldInfo2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_step_info(void* ctx, WorldRef2d a_world, StepInfo* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_contacts(void* ctx, WorldRef2d a_world, Phys2dEventKind a_kind, LubNative.LubContactEvent2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_sensors(void* ctx, WorldRef2d a_world, Phys2dEventKind a_kind, LubNative.LubSensorEvent2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_body_events(void* ctx, WorldRef2d a_world, LubNative.LubBodyEvent2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_raycast(void* ctx, WorldRef2d a_world, Vec2 a_from, Vec2 a_translation, CollisionFilter a_filter, LubNative.LubRayHit2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_raycast_all(void* ctx, WorldRef2d a_world, Vec2 a_from, Vec2 a_translation, CollisionFilter a_filter, LubNative.LubRayHit2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_shape_cast(void* ctx, WorldRef2d a_world, LubNative.LubShape2d* a_form, Vec2 a_translation, CollisionFilter a_filter, LubNative.LubRayHit2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_shape_cast_all(void* ctx, WorldRef2d a_world, LubNative.LubShape2d* a_form, Vec2 a_translation, CollisionFilter a_filter, LubNative.LubRayHit2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_overlap_bounds(void* ctx, WorldRef2d a_world, Bounds2d a_bounds, CollisionFilter a_filter, LubNative.LubShapeView2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_cast_mover(void* ctx, WorldRef2d a_world, CapsuleShape2d a_mover, Vec2 a_translation, CollisionFilter a_filter, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_collide_mover(void* ctx, WorldRef2d a_world, CapsuleShape2d a_mover, CollisionFilter a_filter, LubNative.LubMoverPlane2d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_explode(void* ctx, WorldRef2d a_world, Vec2 a_position, float a_radius, float a_falloff, float a_impulse_per_length, long a_mask);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_debug(void* ctx, WorldRef2d a_world, LubNative.LubDebugOptions2d* a_options, LubNative.LubDebugShapes2d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_profile(void* ctx, WorldRef2d a_world, PhysicsProfile* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_counters(void* ctx, WorldRef2d a_world, PhysicsCounters* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_add_force(void* ctx, BodyRef2d a_body, Vec2 a_force, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_add_force_at(void* ctx, BodyRef2d a_body, Vec2 a_force, Vec2 a_point, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_add_impulse(void* ctx, BodyRef2d a_body, Vec2 a_impulse, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_add_impulse_at(void* ctx, BodyRef2d a_body, Vec2 a_impulse, Vec2 a_point, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_add_torque(void* ctx, BodyRef2d a_body, float a_torque, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_add_angular_impulse(void* ctx, BodyRef2d a_body, float a_impulse, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_set_velocity(void* ctx, BodyRef2d a_body, Vec2 a_velocity, float a_angular_velocity, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_teleport(void* ctx, BodyRef2d a_body, Vec2 a_position, float a_angle, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_set_target(void* ctx, BodyRef2d a_body, Vec2 a_position, float a_angle, float a_seconds, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys2d_set_mass(void* ctx, BodyRef2d a_body, float a_mass, float a_inertia, Vec2 a_center, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_world(void* ctx, LubNative.LubStr a_key, LubNative.LubWorldOptions3d* a_options, WorldRef3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_begin(void* ctx, WorldRef3d a_world, byte a_prune);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_body(void* ctx, WorldRef3d a_world, LubNative.LubStr a_key, LubNative.LubBodyOptions3d* a_options, BodyRef3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_shape(void* ctx, BodyRef3d a_body, LubNative.LubStr a_key, LubNative.LubShape3d* a_form, LubNative.LubShapeOptions* a_options);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_joint(void* ctx, WorldRef3d a_world, LubNative.LubStr a_key, LubNative.LubJointOptions3d* a_options);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_step(void* ctx, WorldRef3d a_world, float a_dt, delegate* unmanaged[Cdecl]<void*, LubNative.LubShapeView3d*, LubNative.LubShapeView3d*, byte> a_filter, void* a_filter_user, delegate* unmanaged[Cdecl]<void*, LubNative.LubContact3d*, byte> a_pre_solve, void* a_pre_solve_user, delegate* unmanaged[Cdecl]<void*, MaterialValue, MaterialValue, float> a_friction, void* a_friction_user, delegate* unmanaged[Cdecl]<void*, MaterialValue, MaterialValue, float> a_restitution, void* a_restitution_user);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_find_body(void* ctx, WorldRef3d a_world, LubNative.LubStr a_key, BodyRef3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_find_shape(void* ctx, BodyRef3d a_body, LubNative.LubStr a_key, ShapeRef3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_find_joint(void* ctx, WorldRef3d a_world, LubNative.LubStr a_key, JointRef3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_body_state(void* ctx, BodyRef3d a_body, BodyState3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_mass(void* ctx, BodyRef3d a_body, MassData3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_world_point(void* ctx, BodyRef3d a_body, Vec3 a_point, Vec3* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_local_point(void* ctx, BodyRef3d a_body, Vec3 a_point, Vec3* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_velocity_at(void* ctx, BodyRef3d a_body, Vec3 a_point, Vec3* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_body_shapes(void* ctx, BodyRef3d a_body, LubNative.LubShapeView3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_body_joints(void* ctx, BodyRef3d a_body, LubNative.LubJointView3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_body_contacts(void* ctx, BodyRef3d a_body, LubNative.LubContact3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_joint_info(void* ctx, JointRef3d a_joint, LubNative.LubJointInfo3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_shape_info(void* ctx, ShapeRef3d a_shape, LubNative.LubShapeInfo3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_shape_closest_point(void* ctx, ShapeRef3d a_shape, Vec3 a_point, Vec3* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_shape_raycast(void* ctx, ShapeRef3d a_shape, Vec3 a_from, Vec3 a_translation, LubNative.LubRayHit3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_world_info(void* ctx, WorldRef3d a_world, WorldInfo3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_step_info(void* ctx, WorldRef3d a_world, StepInfo* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_contacts(void* ctx, WorldRef3d a_world, Phys3dEventKind a_kind, LubNative.LubContactEvent3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_sensors(void* ctx, WorldRef3d a_world, Phys3dEventKind a_kind, LubNative.LubSensorEvent3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_body_events(void* ctx, WorldRef3d a_world, LubNative.LubBodyEvent3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_joint_events(void* ctx, WorldRef3d a_world, LubNative.LubJointView3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_raycast(void* ctx, WorldRef3d a_world, Vec3 a_from, Vec3 a_translation, CollisionFilter a_filter, LubNative.LubRayHit3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_raycast_all(void* ctx, WorldRef3d a_world, Vec3 a_from, Vec3 a_translation, CollisionFilter a_filter, LubNative.LubRayHit3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_shape_cast(void* ctx, WorldRef3d a_world, LubNative.LubSolidShape3d* a_form, Vec3 a_translation, CollisionFilter a_filter, LubNative.LubRayHit3d* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_shape_cast_all(void* ctx, WorldRef3d a_world, LubNative.LubSolidShape3d* a_form, Vec3 a_translation, CollisionFilter a_filter, LubNative.LubRayHit3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_overlap_bounds(void* ctx, WorldRef3d a_world, Bounds3d a_bounds, CollisionFilter a_filter, LubNative.LubShapeView3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_overlap_shape(void* ctx, WorldRef3d a_world, LubNative.LubSolidShape3d* a_form, CollisionFilter a_filter, LubNative.LubShapeView3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_cast_mover(void* ctx, WorldRef3d a_world, CapsuleShape3d a_mover, Vec3 a_translation, CollisionFilter a_filter, float* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_collide_mover(void* ctx, WorldRef3d a_world, CapsuleShape3d a_mover, CollisionFilter a_filter, LubNative.LubMoverPlane3d** r_out, int* r_out_count);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_profile(void* ctx, WorldRef3d a_world, PhysicsProfile* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_counters(void* ctx, WorldRef3d a_world, PhysicsCounters* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_add_force(void* ctx, BodyRef3d a_body, Vec3 a_force, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_add_force_at(void* ctx, BodyRef3d a_body, Vec3 a_force, Vec3 a_point, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_add_impulse(void* ctx, BodyRef3d a_body, Vec3 a_impulse, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_add_impulse_at(void* ctx, BodyRef3d a_body, Vec3 a_impulse, Vec3 a_point, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_add_torque(void* ctx, BodyRef3d a_body, Vec3 a_torque, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_add_angular_impulse(void* ctx, BodyRef3d a_body, Vec3 a_impulse, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_set_velocity(void* ctx, BodyRef3d a_body, Vec3 a_velocity, Vec3 a_angular_velocity, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_teleport(void* ctx, BodyRef3d a_body, Vec3 a_position, Quat a_rotation, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lub_phys3d_set_target(void* ctx, BodyRef3d a_body, Vec3 a_position, Quat a_rotation, float a_seconds, byte a_wake);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lubx_vorbis_decode(void* ctx, LubNative.LubByteSource* a_file, DecodedAudio* r_out);
[DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)] internal static extern int lubx_vorbis_use_sound(void* ctx, LubNative.LubStr a_key, LubNative.LubByteSource* a_file, int a_version, SoundRef* r_out);
    }
    static unsafe class LubConvert
    {
    internal static void In_ConfigOptions(LubCall call, ConfigOptions from, out LubNative.LubConfigOptions to) {
    to = default;
    to.backend = call.Text(from.Backend);
    to.width = from.Width;
    to.height = from.Height;
    if (from.MaxPixelDensity is { } some1) {
        to.has_max_pixel_density = true;
        to.max_pixel_density = some1;
    }
    to.resource_sweep_after_frames = from.ResourceSweepAfterFrames;
    to.readback_depth = from.ReadbackDepth;
    to.readback_fixed_latency = from.ReadbackFixedLatency;
}

internal static void In_InputEvent(LubCall call, InputEvent from, out LubNative.LubInputEvent to) {
    to = default;
    switch (from) {
        case KeyDownEvent x: {
            to.which = 0;
            to.of.key_down_event = x;
            break;
        }
        case KeyUpEvent x: {
            to.which = 1;
            to.of.key_up_event = x;
            break;
        }
        case MouseDownEvent x: {
            to.which = 2;
            to.of.mouse_down_event = x;
            break;
        }
        case MouseUpEvent x: {
            to.which = 3;
            to.of.mouse_up_event = x;
            break;
        }
        case MouseMoveEvent x: {
            to.which = 4;
            to.of.mouse_move_event = x;
            break;
        }
        case MouseWheelEvent x: {
            to.which = 5;
            to.of.mouse_wheel_event = x;
            break;
        }
        case WindowResizeEvent x: {
            to.which = 6;
            to.of.window_resize_event = x;
            break;
        }
    }
}

internal static void In_StepInput(LubCall call, StepInput from, out LubNative.LubStepInput to) {
    to = default;
    to.keyboard = from.Keyboard;
    to.mouse = from.Mouse;
    to.gamepad = from.Gamepad;
    if (from.MouseAt is { } some3) {
        to.has_mouse_at = true;
        to.mouse_at = some3;
    }
    var all4 = call.Room<LubNative.LubInputEvent>(from.Events.Count);
    for (var i4 = 0; i4 < from.Events.Count; i4++) {
        LubConvert.In_InputEvent(call, from.Events[i4], out all4[i4]);
    }
    to.events = all4;
    to.events_count = from.Events.Count;
    to.xr = from.Xr;
    to.eyes = call.Pin(from.Eyes);
    to.eyes_count = from.Eyes.Count;
    if (from.Keep is { } some5) {
        to.has_keep = true;
        to.keep = some5;
    }
    if (from.Replay is { } some6) {
        to.has_replay = true;
        to.replay = some6;
    }
}

internal static BuildError Out_BuildError(LubNative.LubBuildError from) => new(LubCall.String(from.path), from.line, from.column, LubCall.String(from.text));

internal static ReloadNote Out_ReloadNote(LubNative.LubReloadNote from) => new(LubCall.String(from.path), from.more, LubCall.String(from.declared), LubCall.String(from.text));

internal static AppStatus Out_AppStatus(LubNative.LubAppStatus from) => new(from.running, from.reloads, from.restarts, LubCall.List(from.build_errors, from.build_errors_count, &LubConvert.Out_BuildError), LubCall.List(from.reload_notes, from.reload_notes_count, &LubConvert.Out_ReloadNote), from.has_exit_code ? from.exit_code : null);

internal static XrInput Out_XrInput(LubNative.LubXrInput from) => new(from.active, from.stick, from.trigger, from.grip, from.primary, from.secondary, from.menu, from.stick_click, from.has_aim_pose ? from.aim_pose : null, from.has_grip_pose ? from.grip_pose : null);

internal static void In_PassOptions(LubCall call, PassOptions from, out LubNative.LubPassOptions to) {
    to = default;
    if (from.Target is { } some7) {
        to.has_target = true;
        to.target = some7;
    }
    to.clear_color = from.ClearColor;
    to.extra_targets = call.Pin(from.ExtraTargets);
    to.extra_targets_count = from.ExtraTargets.Count;
    if (from.DepthTarget is { } some8) {
        to.has_depth_target = true;
        to.depth_target = some8;
    }
    to.clear_depth = from.ClearDepth;
    to.load = from.Load;
}

internal static void In_ByteSource(LubCall call, ByteSource from, out LubNative.LubByteSource to) {
    to = default;
    switch (from) {
        case List<byte> x: {
            to.which = 0;
            to.of.byte_list.items = call.Pin(x);
            to.of.byte_list.count = x.Count;
            break;
        }
        case Bytes x: {
            to.which = 1;
            to.of.bytes = x;
            break;
        }
    }
}

internal static void In_TextureOptions(LubCall call, TextureOptions from, out LubNative.LubTextureOptions to) {
    to = default;
    to.filter = from.Filter;
    to.wrap = from.Wrap;
    to.target = from.Target;
    to.storage = from.Storage;
}

internal static void In_BindingValue(LubCall call, BindingValue from, out LubNative.LubBindingValue to) {
    to = default;
    switch (from) {
        case float x: {
            to.which = 0;
            to.of.@float = x;
            break;
        }
        case Vec2 x: {
            to.which = 1;
            to.of.vec2 = x;
            break;
        }
        case Vec3 x: {
            to.which = 2;
            to.of.vec3 = x;
            break;
        }
        case Vec4 x: {
            to.which = 3;
            to.of.vec4 = x;
            break;
        }
        case Color x: {
            to.which = 4;
            to.of.color = x;
            break;
        }
        case Mat4 x: {
            to.which = 5;
            to.of.mat4 = x;
            break;
        }
        case List<float> x: {
            to.which = 6;
            to.of.float_list.items = call.Pin(x);
            to.of.float_list.count = x.Count;
            break;
        }
        case TextureRef x: {
            to.which = 7;
            to.of.texture_ref = x;
            break;
        }
        case BufferRef x: {
            to.which = 8;
            to.of.buffer_ref = x;
            break;
        }
        case FrameRange x: {
            to.which = 9;
            to.of.frame_range = x;
            break;
        }
    }
}

internal static void In_Binding(LubCall call, Binding from, out LubNative.LubBinding to) {
    to = default;
    to.name = call.Text(from.Name);
    LubConvert.In_BindingValue(call, from.Value, out to.value);
}

internal static void In_DrawOptions(LubCall call, DrawOptions from, out LubNative.LubDrawOptions to) {
    to = default;
    if (from.Blend is { } some10) {
        to.has_blend = true;
        to.blend = some10;
    }
    to.cull = from.Cull;
    to.primitive = from.Primitive;
    to.depth = from.Depth;
    to.depth_write = from.DepthWrite;
}

internal static void In_GpuCode(LubCall call, GpuCode from, out LubNative.LubGpuCode to) {
    to = default;
    to.key = call.Text(from.Key);
    to.text = call.Text(from.Text);
    to.version = from.Version;
    to.words = call.Pin(from.Words);
    to.words_count = from.Words.Count;
    var all11 = call.Room<LubNative.LubBinding>(from.Bindings.Count);
    for (var i11 = 0; i11 < from.Bindings.Count; i11++) {
        LubConvert.In_Binding(call, from.Bindings[i11], out all11[i11]);
    }
    to.bindings = all11;
    to.bindings_count = from.Bindings.Count;
}

internal static PickCaller Out_PickCaller(LubNative.LubPickCaller from) => new(LubCall.String(from.site), LubCall.String(from.self));

internal static PickHit Out_PickHit(LubNative.LubPickHit from) => new(from.draw, LubCall.List(from.callers, from.callers_count, &LubConvert.Out_PickCaller));

internal static InputEvent Out_InputEvent(LubNative.LubInputEvent from) => from.which switch {
    0 => from.of.key_down_event,
    1 => from.of.key_up_event,
    2 => from.of.mouse_down_event,
    3 => from.of.mouse_up_event,
    4 => from.of.mouse_move_event,
    5 => from.of.mouse_wheel_event,
    6 => from.of.window_resize_event,
    _ => throw new Exception($"InputEvent: no case {from.which}"),
};

internal static LoadedText Out_LoadedText(LubNative.LubLoadedText from) => new(from.has_text ? LubCall.String(from.text) : null, from.version, from.status, from.has_error ? LubCall.String(from.error) : null);

internal static LoadedBytes Out_LoadedBytes(LubNative.LubLoadedBytes from) => new(from.has_data ? from.data : null, from.version, from.status, from.has_error ? LubCall.String(from.error) : null);

internal static SdfBone Out_SdfBone(LubNative.LubSdfBone from) => new(LubCall.String(from.name), from.pivot);

internal static MeshData Out_MeshData(LubNative.LubMeshData from) => new() {
    Positions = LubCall.List(from.positions, from.positions_count),
    Normals = LubCall.List(from.normals, from.normals_count),
    Indices = LubCall.List(from.indices, from.indices_count),
    Uvs = LubCall.List(from.uvs, from.uvs_count),
    Tangents = LubCall.List(from.tangents, from.tangents_count),
    Colors = LubCall.List(from.colors, from.colors_count),
    MetalRough = LubCall.List(from.metal_rough, from.metal_rough_count),
    Joints = LubCall.List(from.joints, from.joints_count),
    Weights = LubCall.List(from.weights, from.weights_count),
    Bones = LubCall.List(from.bones, from.bones_count, &LubConvert.Out_SdfBone),
    BoundsMin = from.bounds_min,
    BoundsMax = from.bounds_max,
    Cell = from.cell,
};

internal static GltfMaterial Out_GltfMaterial(LubNative.LubGltfMaterial from) => new(from.has_name ? LubCall.String(from.name) : null, from.base_color, from.metallic, from.roughness, from.normal_scale, from.alpha_mode, from.alpha_cutoff, from.double_sided, from.has_base_color_path ? LubCall.String(from.base_color_path) : null, from.has_metallic_roughness_path ? LubCall.String(from.metallic_roughness_path) : null, from.has_normal_path ? LubCall.String(from.normal_path) : null);

internal static GltfPrimitive Out_GltfPrimitive(LubNative.LubGltfPrimitive from) => new(LubConvert.Out_MeshData(from.mesh), from.material_index, from.has_material ? LubConvert.Out_GltfMaterial(from.material) : null);

internal static LoadedGltf Out_LoadedGltf(LubNative.LubLoadedGltf from) => new(LubCall.List(from.primitives, from.primitives_count, &LubConvert.Out_GltfPrimitive), from.version, from.status, from.has_error ? LubCall.String(from.error) : null);

internal static IoEntry Out_IoEntry(LubNative.LubIoEntry from) => new(LubCall.String(from.name), from.kind);

internal static LoadedImage Out_LoadedImage(LubNative.LubLoadedImage from) => new(from.has_pixels ? from.pixels : null, from.width, from.height, from.format, from.stride, from.version, from.status, from.has_error ? LubCall.String(from.error) : null);

internal static void In_SdfNode(LubCall call, SdfNode from, out LubNative.LubSdfNode to) {
    to = default;
    to.op = from.Op;
    to.a = from.A;
    to.b = from.B;
    to.@params = call.Pin(from.Params);
    to.@params_count = from.Params.Count;
    to.name = call.Text(from.Name);
}

internal static void In_SdfBone(LubCall call, SdfBone from, out LubNative.LubSdfBone to) {
    to = default;
    to.name = call.Text(from.Name);
    to.pivot = from.Pivot;
}

internal static void In_MeshData(LubCall call, MeshData from, out LubNative.LubMeshData to) {
    to = default;
    to.positions = call.Pin(from.Positions);
    to.positions_count = from.Positions.Count;
    to.normals = call.Pin(from.Normals);
    to.normals_count = from.Normals.Count;
    to.indices = call.Pin(from.Indices);
    to.indices_count = from.Indices.Count;
    to.uvs = call.Pin(from.Uvs);
    to.uvs_count = from.Uvs.Count;
    to.tangents = call.Pin(from.Tangents);
    to.tangents_count = from.Tangents.Count;
    to.colors = call.Pin(from.Colors);
    to.colors_count = from.Colors.Count;
    to.metal_rough = call.Pin(from.MetalRough);
    to.metal_rough_count = from.MetalRough.Count;
    to.joints = call.Pin(from.Joints);
    to.joints_count = from.Joints.Count;
    to.weights = call.Pin(from.Weights);
    to.weights_count = from.Weights.Count;
    var all15 = call.Room<LubNative.LubSdfBone>(from.Bones.Count);
    for (var i15 = 0; i15 < from.Bones.Count; i15++) {
        LubConvert.In_SdfBone(call, from.Bones[i15], out all15[i15]);
    }
    to.bones = all15;
    to.bones_count = from.Bones.Count;
    to.bounds_min = from.BoundsMin;
    to.bounds_max = from.BoundsMax;
    to.cell = from.Cell;
}

internal static GlyphBitmap Out_GlyphBitmap(LubNative.LubGlyphBitmap from) => new(from.width, from.height, from.offset_x, from.offset_y, from.advance, LubCall.List(from.coverage, from.coverage_count));

internal static GlyphMesh Out_GlyphMesh(LubNative.LubGlyphMesh from) => new(LubConvert.Out_MeshData(from.mesh), from.advance);

internal static HostMessage Out_HostMessage(LubNative.LubHostMessage from) => new(LubCall.String(from.topic), LubCall.String(from.payload));

internal static void In_SampleSource(LubCall call, SampleSource from, out LubNative.LubSampleSource to) {
    to = default;
    switch (from) {
        case List<float> x: {
            to.which = 0;
            to.of.float_list.items = call.Pin(x);
            to.of.float_list.count = x.Count;
            break;
        }
        case Bytes x: {
            to.which = 1;
            to.of.bytes = x;
            break;
        }
    }
}

internal static TraceValue Out_TraceValue(LubNative.LubTraceValue from) => new(LubCall.String(from.site), LubCall.String(from.text));

internal static InspectNode Out_InspectNode(LubNative.LubInspectNode from) => new(LubCall.String(from.path), LubCall.String(from.name), LubCall.String(from.text), LubCall.String(from.type), LubCall.String(from.id), from.count, from.cycle);

internal static InspectInstance Out_InspectInstance(LubNative.LubInspectInstance from) => new(LubCall.String(from.type), LubCall.String(from.path), LubCall.String(from.id));

internal static ProfileLine Out_ProfileLine(LubNative.LubProfileLine from) => new(LubCall.String(from.site), from.seconds, from.bytes, from.allocs);

internal static KeptObject Out_KeptObject(LubNative.LubKeptObject from) => new(LubCall.String(from.site), LubCall.String(from.holder), from.count, from.bytes);

internal static GpuPass Out_GpuPass(LubNative.LubGpuPass from) => new(LubCall.String(from.site), LubCall.String(from.target), from.has_seconds ? from.seconds : null, from.draws);

internal static void In_WorldOptions2d(LubCall call, WorldOptions2d from, out LubNative.LubWorldOptions2d to) {
    to = default;
    to.version = from.Version;
    to.gravity = from.Gravity;
    to.fixed_dt = from.FixedDt;
    to.substeps = from.Substeps;
    to.max_steps = from.MaxSteps;
    to.sleep = from.Sleep;
    to.continuous = from.Continuous;
    to.hit_event_threshold = from.HitEventThreshold;
}

internal static void In_BodyOptions2d(LubCall call, BodyOptions2d from, out LubNative.LubBodyOptions2d to) {
    to = default;
    to.version = from.Version;
    to.type = from.Type;
    to.position = from.Position;
    to.angle = from.Angle;
    to.velocity = from.Velocity;
    to.angular_velocity = from.AngularVelocity;
    to.awake = from.Awake;
    to.fixed_rotation = from.FixedRotation;
    to.bullet = from.Bullet;
    to.enabled = from.Enabled;
    to.sleep = from.Sleep;
    to.sleep_threshold = from.SleepThreshold;
    to.gravity_scale = from.GravityScale;
    to.linear_damping = from.LinearDamping;
    to.angular_damping = from.AngularDamping;
}

internal static void In_BoxShape2d(LubCall call, BoxShape2d from, out LubNative.LubBoxShape2d to) {
    to = default;
    to.half_size = from.HalfSize;
    to.center = from.Center;
    to.angle = from.Angle;
}

internal static void In_CircleShape2d(LubCall call, CircleShape2d from, out LubNative.LubCircleShape2d to) {
    to = default;
    to.radius = from.Radius;
    to.center = from.Center;
}

internal static void In_PolygonShape2d(LubCall call, PolygonShape2d from, out LubNative.LubPolygonShape2d to) {
    to = default;
    to.points = call.Pin(from.Points);
    to.points_count = from.Points.Count;
    to.radius = from.Radius;
}

internal static void In_Shape2d(LubCall call, Shape2d from, out LubNative.LubShape2d to) {
    to = default;
    switch (from) {
        case BoxShape2d x: {
            to.which = 0;
            LubConvert.In_BoxShape2d(call, x, out to.of.box_shape2d);
            break;
        }
        case CircleShape2d x: {
            to.which = 1;
            LubConvert.In_CircleShape2d(call, x, out to.of.circle_shape2d);
            break;
        }
        case CapsuleShape2d x: {
            to.which = 2;
            to.of.capsule_shape2d = x;
            break;
        }
        case SegmentShape2d x: {
            to.which = 3;
            to.of.segment_shape2d = x;
            break;
        }
        case PolygonShape2d x: {
            to.which = 4;
            LubConvert.In_PolygonShape2d(call, x, out to.of.polygon_shape2d);
            break;
        }
    }
}

internal static void In_ShapeOptions(LubCall call, ShapeOptions from, out LubNative.LubShapeOptions to) {
    to = default;
    to.version = from.Version;
    to.density = from.Density;
    to.friction = from.Friction;
    to.restitution = from.Restitution;
    to.tag = call.Text(from.Tag);
    to.material_name = call.Text(from.MaterialName);
    to.material_id = from.MaterialId;
    to.filter = from.Filter;
    to.sensor = from.Sensor;
    to.contact_events = from.ContactEvents;
    to.hit_events = from.HitEvents;
    to.sensor_events = from.SensorEvents;
    to.pre_solve = from.PreSolve;
}

internal static void In_ChainOptions2d(LubCall call, ChainOptions2d from, out LubNative.LubChainOptions2d to) {
    to = default;
    to.version = from.Version;
    to.loop = from.Loop;
    to.friction = from.Friction;
    to.restitution = from.Restitution;
    to.material_id = from.MaterialId;
    to.materials = call.Pin(from.Materials);
    to.materials_count = from.Materials.Count;
    to.tag = call.Text(from.Tag);
    to.material_name = call.Text(from.MaterialName);
    to.filter = from.Filter;
    to.sensor_events = from.SensorEvents;
}

internal static void In_DistanceJoint2d(LubCall call, DistanceJoint2d from, out LubNative.LubDistanceJoint2d to) {
    to = default;
    to.length = from.Length;
    if (from.Spring is { } some16) {
        to.has_spring = true;
        to.spring = some16;
    }
    if (from.Limit is { } some17) {
        to.has_limit = true;
        to.limit = some17;
    }
    if (from.Motor is { } some18) {
        to.has_motor = true;
        to.motor = some18;
    }
}

internal static void In_MotorJoint2d(LubCall call, MotorJoint2d from, out LubNative.LubMotorJoint2d to) {
    to = default;
    to.velocity = from.Velocity;
    to.angular_velocity = from.AngularVelocity;
    to.max_force = from.MaxForce;
    to.max_torque = from.MaxTorque;
    to.linear_spring = from.LinearSpring;
    to.angular_spring = from.AngularSpring;
    to.max_spring_force = from.MaxSpringForce;
    to.max_spring_torque = from.MaxSpringTorque;
}

internal static void In_PrismaticJoint2d(LubCall call, PrismaticJoint2d from, out LubNative.LubPrismaticJoint2d to) {
    to = default;
    to.axis = from.Axis;
    if (from.Spring is { } some19) {
        to.has_spring = true;
        to.spring = some19;
    }
    to.target = from.Target;
    if (from.Limit is { } some20) {
        to.has_limit = true;
        to.limit = some20;
    }
    if (from.Motor is { } some21) {
        to.has_motor = true;
        to.motor = some21;
    }
}

internal static void In_RevoluteJoint2d(LubCall call, RevoluteJoint2d from, out LubNative.LubRevoluteJoint2d to) {
    to = default;
    if (from.Spring is { } some22) {
        to.has_spring = true;
        to.spring = some22;
    }
    to.target_angle = from.TargetAngle;
    if (from.Limit is { } some23) {
        to.has_limit = true;
        to.limit = some23;
    }
    if (from.Motor is { } some24) {
        to.has_motor = true;
        to.motor = some24;
    }
}

internal static void In_WeldJoint2d(LubCall call, WeldJoint2d from, out LubNative.LubWeldJoint2d to) {
    to = default;
    if (from.LinearSpring is { } some25) {
        to.has_linear_spring = true;
        to.linear_spring = some25;
    }
    if (from.AngularSpring is { } some26) {
        to.has_angular_spring = true;
        to.angular_spring = some26;
    }
}

internal static void In_WheelJoint2d(LubCall call, WheelJoint2d from, out LubNative.LubWheelJoint2d to) {
    to = default;
    to.axis = from.Axis;
    if (from.Spring is { } some27) {
        to.has_spring = true;
        to.spring = some27;
    }
    if (from.Limit is { } some28) {
        to.has_limit = true;
        to.limit = some28;
    }
    if (from.Motor is { } some29) {
        to.has_motor = true;
        to.motor = some29;
    }
}

internal static void In_JointKind2d(LubCall call, JointKind2d from, out LubNative.LubJointKind2d to) {
    to = default;
    switch (from) {
        case DistanceJoint2d x: {
            to.which = 0;
            LubConvert.In_DistanceJoint2d(call, x, out to.of.distance_joint2d);
            break;
        }
        case FilterJoint2d x: {
            to.which = 1;
            to.of.filter_joint2d = x;
            break;
        }
        case MotorJoint2d x: {
            to.which = 2;
            LubConvert.In_MotorJoint2d(call, x, out to.of.motor_joint2d);
            break;
        }
        case PrismaticJoint2d x: {
            to.which = 3;
            LubConvert.In_PrismaticJoint2d(call, x, out to.of.prismatic_joint2d);
            break;
        }
        case RevoluteJoint2d x: {
            to.which = 4;
            LubConvert.In_RevoluteJoint2d(call, x, out to.of.revolute_joint2d);
            break;
        }
        case WeldJoint2d x: {
            to.which = 5;
            LubConvert.In_WeldJoint2d(call, x, out to.of.weld_joint2d);
            break;
        }
        case WheelJoint2d x: {
            to.which = 6;
            LubConvert.In_WheelJoint2d(call, x, out to.of.wheel_joint2d);
            break;
        }
    }
}

internal static void In_JointOptions2d(LubCall call, JointOptions2d from, out LubNative.LubJointOptions2d to) {
    to = default;
    to.version = from.Version;
    to.body_a = from.BodyA;
    to.body_b = from.BodyB;
    to.anchor_a = from.AnchorA;
    to.anchor_b = from.AnchorB;
    to.rest_angle = from.RestAngle;
    to.collide_connected = from.CollideConnected;
    LubConvert.In_JointKind2d(call, from.Kind, out to.kind);
}

internal static ShapeView2d Out_ShapeView2d(LubNative.LubShapeView2d from) => new(LubCall.String(from.body), LubCall.String(from.shape), LubCall.String(from.chain), LubCall.String(from.tag), LubCall.String(from.material_name), from.material_id, from.valid);

internal static Contact2d Out_Contact2d(LubNative.LubContact2d from) => new(LubConvert.Out_ShapeView2d(from.a), LubConvert.Out_ShapeView2d(from.b), from.normal, from.point_count, from.point, from.separation);

internal static JointView2d Out_JointView2d(LubNative.LubJointView2d from) => new(LubCall.String(from.joint), from.type, LubCall.String(from.a), LubCall.String(from.b));

internal static JointInfo2d Out_JointInfo2d(LubNative.LubJointInfo2d from) => new(LubConvert.Out_JointView2d(from.view), from.force, from.torque, from.linear_separation, from.angular_separation, from.has_angle ? from.angle : null, from.has_translation ? from.translation : null, from.has_speed ? from.speed : null, from.has_length ? from.length : null, from.has_motor_force ? from.motor_force : null, from.has_motor_torque ? from.motor_torque : null);

internal static ShapeInfo2d Out_ShapeInfo2d(LubNative.LubShapeInfo2d from) => new(LubConvert.Out_ShapeView2d(from.view), from.kind, from.density, from.friction, from.restitution, from.filter, from.sensor, from.contact_events, from.hit_events, from.sensor_events, from.pre_solve, from.bounds);

internal static RayHit2d Out_RayHit2d(LubNative.LubRayHit2d from) => new(LubConvert.Out_ShapeView2d(from.shape), from.point, from.normal, from.fraction);

internal static ContactEvent2d Out_ContactEvent2d(LubNative.LubContactEvent2d from) => new(LubConvert.Out_ShapeView2d(from.a), LubConvert.Out_ShapeView2d(from.b), from.point, from.normal, from.approach_speed);

internal static SensorEvent2d Out_SensorEvent2d(LubNative.LubSensorEvent2d from) => new(LubConvert.Out_ShapeView2d(from.sensor), LubConvert.Out_ShapeView2d(from.visitor));

internal static BodyEvent2d Out_BodyEvent2d(LubNative.LubBodyEvent2d from) => new(LubCall.String(from.body), from.position, from.angle, from.fell_asleep);

internal static MoverPlane2d Out_MoverPlane2d(LubNative.LubMoverPlane2d from) => new(LubConvert.Out_ShapeView2d(from.shape), from.point, from.normal, from.depth);

internal static void In_DebugOptions2d(LubCall call, DebugOptions2d from, out LubNative.LubDebugOptions2d to) {
    to = default;
    to.shapes = from.Shapes;
    to.joints = from.Joints;
    to.joint_extras = from.JointExtras;
    to.bounds = from.Bounds;
    to.mass = from.Mass;
    to.contacts = from.Contacts;
    to.graph_colors = from.GraphColors;
    to.contact_normals = from.ContactNormals;
    to.contact_forces = from.ContactForces;
    to.friction_forces = from.FrictionForces;
    to.islands = from.Islands;
    if (from.Area is { } some30) {
        to.has_area = true;
        to.area = some30;
    }
}

internal static DebugPolygon2d Out_DebugPolygon2d(LubNative.LubDebugPolygon2d from) => new(LubCall.List(from.points, from.points_count), from.solid, from.color);

internal static DebugShapes2d Out_DebugShapes2d(LubNative.LubDebugShapes2d from) => new(LubCall.List(from.segments, from.segments_count), LubCall.List(from.circles, from.circles_count), LubCall.List(from.capsules, from.capsules_count), LubCall.List(from.polygons, from.polygons_count, &LubConvert.Out_DebugPolygon2d), LubCall.List(from.points, from.points_count));

internal static void In_WorldOptions3d(LubCall call, WorldOptions3d from, out LubNative.LubWorldOptions3d to) {
    to = default;
    to.version = from.Version;
    to.gravity = from.Gravity;
    to.fixed_dt = from.FixedDt;
    to.substeps = from.Substeps;
    to.max_steps = from.MaxSteps;
    to.sleep = from.Sleep;
    to.continuous = from.Continuous;
    to.hit_event_threshold = from.HitEventThreshold;
}

internal static void In_BodyOptions3d(LubCall call, BodyOptions3d from, out LubNative.LubBodyOptions3d to) {
    to = default;
    to.version = from.Version;
    to.type = from.Type;
    to.position = from.Position;
    to.rotation = from.Rotation;
    to.velocity = from.Velocity;
    to.angular_velocity = from.AngularVelocity;
    to.awake = from.Awake;
    to.fixed_rotation = from.FixedRotation;
    to.bullet = from.Bullet;
    to.enabled = from.Enabled;
    to.sleep = from.Sleep;
    to.sleep_threshold = from.SleepThreshold;
    to.gravity_scale = from.GravityScale;
    to.linear_damping = from.LinearDamping;
    to.angular_damping = from.AngularDamping;
}

internal static void In_SphereShape3d(LubCall call, SphereShape3d from, out LubNative.LubSphereShape3d to) {
    to = default;
    to.radius = from.Radius;
    to.center = from.Center;
}

internal static void In_BoxShape3d(LubCall call, BoxShape3d from, out LubNative.LubBoxShape3d to) {
    to = default;
    to.half_size = from.HalfSize;
    to.center = from.Center;
    to.rotation = from.Rotation;
}

internal static void In_CylinderShape3d(LubCall call, CylinderShape3d from, out LubNative.LubCylinderShape3d to) {
    to = default;
    to.height = from.Height;
    to.radius = from.Radius;
    to.center_y = from.CenterY;
    to.sides = from.Sides;
}

internal static void In_ConeShape3d(LubCall call, ConeShape3d from, out LubNative.LubConeShape3d to) {
    to = default;
    to.height = from.Height;
    to.bottom_radius = from.BottomRadius;
    to.top_radius = from.TopRadius;
    to.sides = from.Sides;
}

internal static void In_HullShape3d(LubCall call, HullShape3d from, out LubNative.LubHullShape3d to) {
    to = default;
    to.points = call.Pin(from.Points);
    to.points_count = from.Points.Count;
    to.max_vertices = from.MaxVertices;
}

internal static void In_MeshShape3d(LubCall call, MeshShape3d from, out LubNative.LubMeshShape3d to) {
    to = default;
    to.positions = call.Pin(from.Positions);
    to.positions_count = from.Positions.Count;
    to.indices = call.Pin(from.Indices);
    to.indices_count = from.Indices.Count;
    to.scale = from.Scale;
    to.weld_vertices = from.WeldVertices;
    to.weld_tolerance = from.WeldTolerance;
    to.median_split = from.MedianSplit;
    to.identify_edges = from.IdentifyEdges;
    to.materials = call.Pin(from.Materials);
    to.materials_count = from.Materials.Count;
    to.material_indices = call.Pin(from.MaterialIndices);
    to.material_indices_count = from.MaterialIndices.Count;
}

internal static void In_HeightFieldShape3d(LubCall call, HeightFieldShape3d from, out LubNative.LubHeightFieldShape3d to) {
    to = default;
    to.heights = call.Pin(from.Heights);
    to.heights_count = from.Heights.Count;
    to.x_count = from.XCount;
    to.z_count = from.ZCount;
    to.scale = from.Scale;
    to.clockwise_winding = from.ClockwiseWinding;
}

internal static void In_SolidShape3d(LubCall call, SolidShape3d from, out LubNative.LubSolidShape3d to) {
    to = default;
    switch (from) {
        case SphereShape3d x: {
            to.which = 0;
            LubConvert.In_SphereShape3d(call, x, out to.of.sphere_shape3d);
            break;
        }
        case BoxShape3d x: {
            to.which = 1;
            LubConvert.In_BoxShape3d(call, x, out to.of.box_shape3d);
            break;
        }
        case CapsuleShape3d x: {
            to.which = 2;
            to.of.capsule_shape3d = x;
            break;
        }
    }
}

internal static void In_CompoundPart3d(LubCall call, CompoundPart3d from, out LubNative.LubCompoundPart3d to) {
    to = default;
    LubConvert.In_SolidShape3d(call, from.Form, out to.form);
    to.material = from.Material;
}

internal static void In_CompoundShape3d(LubCall call, CompoundShape3d from, out LubNative.LubCompoundShape3d to) {
    to = default;
    var all31 = call.Room<LubNative.LubCompoundPart3d>(from.Parts.Count);
    for (var i31 = 0; i31 < from.Parts.Count; i31++) {
        LubConvert.In_CompoundPart3d(call, from.Parts[i31], out all31[i31]);
    }
    to.parts = all31;
    to.parts_count = from.Parts.Count;
}

internal static void In_Shape3d(LubCall call, Shape3d from, out LubNative.LubShape3d to) {
    to = default;
    switch (from) {
        case SphereShape3d x: {
            to.which = 0;
            LubConvert.In_SphereShape3d(call, x, out to.of.sphere_shape3d);
            break;
        }
        case BoxShape3d x: {
            to.which = 1;
            LubConvert.In_BoxShape3d(call, x, out to.of.box_shape3d);
            break;
        }
        case CapsuleShape3d x: {
            to.which = 2;
            to.of.capsule_shape3d = x;
            break;
        }
        case CylinderShape3d x: {
            to.which = 3;
            LubConvert.In_CylinderShape3d(call, x, out to.of.cylinder_shape3d);
            break;
        }
        case ConeShape3d x: {
            to.which = 4;
            LubConvert.In_ConeShape3d(call, x, out to.of.cone_shape3d);
            break;
        }
        case HullShape3d x: {
            to.which = 5;
            LubConvert.In_HullShape3d(call, x, out to.of.hull_shape3d);
            break;
        }
        case MeshShape3d x: {
            to.which = 6;
            LubConvert.In_MeshShape3d(call, x, out to.of.mesh_shape3d);
            break;
        }
        case HeightFieldShape3d x: {
            to.which = 7;
            LubConvert.In_HeightFieldShape3d(call, x, out to.of.height_field_shape3d);
            break;
        }
        case CompoundShape3d x: {
            to.which = 8;
            LubConvert.In_CompoundShape3d(call, x, out to.of.compound_shape3d);
            break;
        }
    }
}

internal static void In_DistanceJoint3d(LubCall call, DistanceJoint3d from, out LubNative.LubDistanceJoint3d to) {
    to = default;
    to.length = from.Length;
    if (from.Spring is { } some32) {
        to.has_spring = true;
        to.spring = some32;
    }
    if (from.Limit is { } some33) {
        to.has_limit = true;
        to.limit = some33;
    }
    if (from.Motor is { } some34) {
        to.has_motor = true;
        to.motor = some34;
    }
}

internal static void In_MotorJoint3d(LubCall call, MotorJoint3d from, out LubNative.LubMotorJoint3d to) {
    to = default;
    to.velocity = from.Velocity;
    to.angular_velocity = from.AngularVelocity;
    to.max_force = from.MaxForce;
    to.max_torque = from.MaxTorque;
    to.linear_spring = from.LinearSpring;
    to.angular_spring = from.AngularSpring;
    to.max_spring_force = from.MaxSpringForce;
    to.max_spring_torque = from.MaxSpringTorque;
}

internal static void In_ParallelJoint3d(LubCall call, ParallelJoint3d from, out LubNative.LubParallelJoint3d to) {
    to = default;
    to.axis = from.Axis;
    to.spring = from.Spring;
    to.max_torque = from.MaxTorque;
}

internal static void In_PrismaticJoint3d(LubCall call, PrismaticJoint3d from, out LubNative.LubPrismaticJoint3d to) {
    to = default;
    to.axis = from.Axis;
    if (from.Spring is { } some35) {
        to.has_spring = true;
        to.spring = some35;
    }
    to.target = from.Target;
    if (from.Limit is { } some36) {
        to.has_limit = true;
        to.limit = some36;
    }
    if (from.Motor is { } some37) {
        to.has_motor = true;
        to.motor = some37;
    }
}

internal static void In_RevoluteJoint3d(LubCall call, RevoluteJoint3d from, out LubNative.LubRevoluteJoint3d to) {
    to = default;
    to.axis = from.Axis;
    if (from.Spring is { } some38) {
        to.has_spring = true;
        to.spring = some38;
    }
    to.target_angle = from.TargetAngle;
    if (from.Limit is { } some39) {
        to.has_limit = true;
        to.limit = some39;
    }
    if (from.Motor is { } some40) {
        to.has_motor = true;
        to.motor = some40;
    }
}

internal static void In_SphericalJoint3d(LubCall call, SphericalJoint3d from, out LubNative.LubSphericalJoint3d to) {
    to = default;
    to.axis = from.Axis;
    if (from.Spring is { } some41) {
        to.has_spring = true;
        to.spring = some41;
    }
    to.target_rotation = from.TargetRotation;
    if (from.ConeLimit is { } some42) {
        to.has_cone_limit = true;
        to.cone_limit = some42;
    }
    if (from.TwistLimit is { } some43) {
        to.has_twist_limit = true;
        to.twist_limit = some43;
    }
    to.motor_velocity = from.MotorVelocity;
    to.motor_max_torque = from.MotorMaxTorque;
}

internal static void In_WeldJoint3d(LubCall call, WeldJoint3d from, out LubNative.LubWeldJoint3d to) {
    to = default;
    if (from.LinearSpring is { } some44) {
        to.has_linear_spring = true;
        to.linear_spring = some44;
    }
    if (from.AngularSpring is { } some45) {
        to.has_angular_spring = true;
        to.angular_spring = some45;
    }
}

internal static void In_WheelJoint3d(LubCall call, WheelJoint3d from, out LubNative.LubWheelJoint3d to) {
    to = default;
    to.axis = from.Axis;
    to.spin_axis = from.SpinAxis;
    if (from.Spring is { } some46) {
        to.has_spring = true;
        to.spring = some46;
    }
    if (from.Limit is { } some47) {
        to.has_limit = true;
        to.limit = some47;
    }
    if (from.Motor is { } some48) {
        to.has_motor = true;
        to.motor = some48;
    }
    if (from.Steering is { } some49) {
        to.has_steering = true;
        to.steering = some49;
    }
    if (from.SteeringLimit is { } some50) {
        to.has_steering_limit = true;
        to.steering_limit = some50;
    }
}

internal static void In_MotionLockJoint3d(LubCall call, MotionLockJoint3d from, out LubNative.LubMotionLockJoint3d to) {
    to = default;
    to.rotation = from.Rotation;
    to.linear_x = from.LinearX;
    to.linear_y = from.LinearY;
    to.linear_z = from.LinearZ;
    to.angular_xy = from.AngularXY;
}

internal static void In_JointKind3d(LubCall call, JointKind3d from, out LubNative.LubJointKind3d to) {
    to = default;
    switch (from) {
        case DistanceJoint3d x: {
            to.which = 0;
            LubConvert.In_DistanceJoint3d(call, x, out to.of.distance_joint3d);
            break;
        }
        case FilterJoint3d x: {
            to.which = 1;
            to.of.filter_joint3d = x;
            break;
        }
        case MotorJoint3d x: {
            to.which = 2;
            LubConvert.In_MotorJoint3d(call, x, out to.of.motor_joint3d);
            break;
        }
        case ParallelJoint3d x: {
            to.which = 3;
            LubConvert.In_ParallelJoint3d(call, x, out to.of.parallel_joint3d);
            break;
        }
        case PrismaticJoint3d x: {
            to.which = 4;
            LubConvert.In_PrismaticJoint3d(call, x, out to.of.prismatic_joint3d);
            break;
        }
        case RevoluteJoint3d x: {
            to.which = 5;
            LubConvert.In_RevoluteJoint3d(call, x, out to.of.revolute_joint3d);
            break;
        }
        case SphericalJoint3d x: {
            to.which = 6;
            LubConvert.In_SphericalJoint3d(call, x, out to.of.spherical_joint3d);
            break;
        }
        case WeldJoint3d x: {
            to.which = 7;
            LubConvert.In_WeldJoint3d(call, x, out to.of.weld_joint3d);
            break;
        }
        case WheelJoint3d x: {
            to.which = 8;
            LubConvert.In_WheelJoint3d(call, x, out to.of.wheel_joint3d);
            break;
        }
        case MotionLockJoint3d x: {
            to.which = 9;
            LubConvert.In_MotionLockJoint3d(call, x, out to.of.motion_lock_joint3d);
            break;
        }
    }
}

internal static void In_JointOptions3d(LubCall call, JointOptions3d from, out LubNative.LubJointOptions3d to) {
    to = default;
    to.version = from.Version;
    to.body_a = from.BodyA;
    to.body_b = from.BodyB;
    to.anchor_a = from.AnchorA;
    to.anchor_b = from.AnchorB;
    to.rest_rotation = from.RestRotation;
    to.collide_connected = from.CollideConnected;
    to.constraint = from.Constraint;
    to.force_threshold = from.ForceThreshold;
    to.torque_threshold = from.TorqueThreshold;
    LubConvert.In_JointKind3d(call, from.Kind, out to.kind);
}

internal static ShapeView3d Out_ShapeView3d(LubNative.LubShapeView3d from) => new(LubCall.String(from.body), LubCall.String(from.shape), LubCall.String(from.tag), LubCall.String(from.material_name), from.material_id, from.valid);

internal static Contact3d Out_Contact3d(LubNative.LubContact3d from) => new(LubConvert.Out_ShapeView3d(from.a), LubConvert.Out_ShapeView3d(from.b), from.normal, from.point_count, from.point, from.separation);

internal static JointView3d Out_JointView3d(LubNative.LubJointView3d from) => new(LubCall.String(from.joint), from.type, LubCall.String(from.a), LubCall.String(from.b));

internal static JointInfo3d Out_JointInfo3d(LubNative.LubJointInfo3d from) => new(LubConvert.Out_JointView3d(from.view), from.force, from.torque, from.linear_separation, from.angular_separation, from.has_angle ? from.angle : null, from.has_translation ? from.translation : null, from.has_speed ? from.speed : null, from.has_length ? from.length : null, from.has_motor_force ? from.motor_force : null, from.has_motor_torque ? from.motor_torque : null, from.has_motor_torque_vector ? from.motor_torque_vector : null);

internal static ShapeInfo3d Out_ShapeInfo3d(LubNative.LubShapeInfo3d from) => new(LubConvert.Out_ShapeView3d(from.view), from.kind, from.density, from.friction, from.restitution, from.filter, from.sensor, from.contact_events, from.hit_events, from.sensor_events, from.pre_solve, from.bounds);

internal static RayHit3d Out_RayHit3d(LubNative.LubRayHit3d from) => new(LubConvert.Out_ShapeView3d(from.shape), from.point, from.normal, from.fraction, from.material_id, from.triangle, from.child);

internal static ContactEvent3d Out_ContactEvent3d(LubNative.LubContactEvent3d from) => new(LubConvert.Out_ShapeView3d(from.a), LubConvert.Out_ShapeView3d(from.b), from.point, from.normal, from.approach_speed);

internal static SensorEvent3d Out_SensorEvent3d(LubNative.LubSensorEvent3d from) => new(LubConvert.Out_ShapeView3d(from.sensor), LubConvert.Out_ShapeView3d(from.visitor));

internal static BodyEvent3d Out_BodyEvent3d(LubNative.LubBodyEvent3d from) => new(LubCall.String(from.body), from.position, from.rotation, from.fell_asleep);

internal static MoverPlane3d Out_MoverPlane3d(LubNative.LubMoverPlane3d from) => new(LubConvert.Out_ShapeView3d(from.shape), from.point, from.normal, from.depth);

[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static byte Call_Phys2d_Step_filter(void* user, LubNative.LubShapeView2d* a0, LubNative.LubShapeView2d* a1) {
    var callback = LubCallback.Of(user);
    try { return ((Func<ShapeView2d, ShapeView2d, bool>)callback.Func)(LubConvert.Out_ShapeView2d(*a0), LubConvert.Out_ShapeView2d(*a1)) ? (byte)1 : (byte)0; }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static byte Call_Phys2d_Step_preSolve(void* user, LubNative.LubContact2d* a0) {
    var callback = LubCallback.Of(user);
    try { return ((Func<Contact2d, bool>)callback.Func)(LubConvert.Out_Contact2d(*a0)) ? (byte)1 : (byte)0; }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static float Call_Phys2d_Step_friction(void* user, MaterialValue a0, MaterialValue a1) {
    var callback = LubCallback.Of(user);
    try { return ((Func<MaterialValue, MaterialValue, float>)callback.Func)(a0, a1); }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static float Call_Phys2d_Step_restitution(void* user, MaterialValue a0, MaterialValue a1) {
    var callback = LubCallback.Of(user);
    try { return ((Func<MaterialValue, MaterialValue, float>)callback.Func)(a0, a1); }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static byte Call_Phys3d_Step_filter(void* user, LubNative.LubShapeView3d* a0, LubNative.LubShapeView3d* a1) {
    var callback = LubCallback.Of(user);
    try { return ((Func<ShapeView3d, ShapeView3d, bool>)callback.Func)(LubConvert.Out_ShapeView3d(*a0), LubConvert.Out_ShapeView3d(*a1)) ? (byte)1 : (byte)0; }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static byte Call_Phys3d_Step_preSolve(void* user, LubNative.LubContact3d* a0) {
    var callback = LubCallback.Of(user);
    try { return ((Func<Contact3d, bool>)callback.Func)(LubConvert.Out_Contact3d(*a0)) ? (byte)1 : (byte)0; }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static float Call_Phys3d_Step_friction(void* user, MaterialValue a0, MaterialValue a1) {
    var callback = LubCallback.Of(user);
    try { return ((Func<MaterialValue, MaterialValue, float>)callback.Func)(a0, a1); }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
internal static float Call_Phys3d_Step_restitution(void* user, MaterialValue a0, MaterialValue a1) {
    var callback = LubCallback.Of(user);
    try { return ((Func<MaterialValue, MaterialValue, float>)callback.Func)(a0, a1); }
    catch (System.Exception stop) { callback.Stop ??= stop; return default; }
}
    }
}
