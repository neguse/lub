// The entry lub calls: the one place where the model changes.
module Game

open Lub
open Lubx
open Logic
open View

let mutable model = init
let mutable frames = 0

let OnInit () = App.Config(ConfigOpts(Width = 640, Height = 360))

let OnFrame (dt: float32) =
    let s = Assets.Shader("cube_shader", "data/cube.vs.slang", "data/cube.fs.slang")
    let b = Gfx.UseBuffer("cube_verts", Gfx.BufferType.Storage, cubeVerts)
    if not (isNull s) && not (isNull b) then
        model <- update model (msgAt frames)
        view model s b
        frames <- frames + 1
        if frames % 60 = 0 then
            System.Console.WriteLine("frame")
            System.Console.WriteLine(frames)
            System.Console.WriteLine(model.Y)
        if frames = 600 then App.Quit(0)
