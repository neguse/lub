// The effectful shell around Logic: the draw calls.
module View

open System.Collections.Generic
open Lub
open Lubx
open Logic

// Unit cube as 36 vertices of pos(3) + pad(1) + color(4), built by pure functions and copied into the List the engine takes.
let face (n: int) (sign: float32) : float32 list =
    let c = 0.2f + 0.4f * float32 n
    let g = if sign > 0.0f then 1.0f else 0.3f
    let corner (u: float32) (v: float32) : float32 list =
        if n = 0 then [ sign * 0.5f; u; v ]
        elif n = 1 then [ u; sign * 0.5f; v ]
        else [ u; v; sign * 0.5f ]
    [ (-0.5f, -0.5f); (0.5f, -0.5f); (0.5f, 0.5f); (-0.5f, -0.5f); (0.5f, 0.5f); (-0.5f, 0.5f) ]
    |> List.collect (fun (u, v) -> corner u v @ [ 0.0f; c; g; 1.0f - c; 1.0f ])

let cubeVerts : List<float32> =
    let r = List<float32>()
    [ 0; 1; 2 ]
    |> List.collect (fun n -> face n 1.0f @ face n -1.0f)
    |> List.iter (fun x -> r.Add x)
    r

let drawCube (verts: BufferRef) (mvp: Mat4) (opts: DrawOpts) =
    let b = Bindings()
    b.Set("verts", verts)
    b.Set("mvp", mvp)
    Gfx.Draw(36, b, opts)

let view (m: Model) (s: ShaderRef) (b: BufferRef) =
    let vp = Camera3d.Vp(Camera3dOpts(Eye = Vec3(0.0f, 0.0f, -8.0f), Target = Vec3(0.0f, 0.0f, 0.0f)))
    Gfx.BeginPass(PassOpts(Target = Gfx.MainTex, ClearColor = [| 0.05f; 0.05f; 0.15f; 1.0f |]))
    let opts = DrawOpts(Shader = s, Depth = true, Cull = Gfx.Cull.None)
    drawCube b (vp * Mat4.Translate(Vec3(-2.0f, m.Y, 0.0f)) * Mat4.RotateY(-m.T * 3.0f) * Mat4.Scale(Vec3(0.4f, 0.4f, 0.4f))) opts
    let pipeScale = Mat4.Scale(Vec3(0.8f, 5.0f, 0.8f))
    [ 3.5f; -3.5f ]
    |> List.iter (fun dy -> drawCube b (vp * Mat4.Translate(Vec3(m.Pipe.X, m.Pipe.GapY + dy, 0.0f)) * pipeScale) opts)
    Gfx.EndPass()
