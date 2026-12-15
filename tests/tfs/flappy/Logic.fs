// Pure game logic, no engine calls.
module Logic

type Pipe = { X: float32; GapY: float32 }

type Model =
    { T: float32
      Y: float32
      Vy: float32
      Pipe: Pipe
      Score: int
      Dead: bool }

type Msg =
    | Tick of dt: float32 * flap: bool
    | Reset
    | Nudge of float32

let init =
    { T = 0.0f; Y = 0.0f; Vy = 0.0f; Pipe = { X = 5.0f; GapY = 0.0f }; Score = 0; Dead = false }

let hits (m: Model) =
    m.Y < -3.0f || m.Y > 3.0f
    || (m.Pipe.X > -1.0f && m.Pipe.X < 1.0f && (m.Y > m.Pipe.GapY + 1.0f || m.Y < m.Pipe.GapY - 1.0f))

let update (m: Model) (msg: Msg) : Model =
    match msg, m.Dead with
    | Reset, _ -> init
    | Nudge d, _ -> { m with Y = m.Y + d }
    | Tick(dt, true), true -> { init with T = m.T + dt }
    | Tick(dt, _), true -> { m with T = m.T + dt }
    | Tick(dt, flap), false ->
        let t = m.T + dt
        let vy = (if flap then 3.0f else m.Vy) - 8.0f * dt
        let y = m.Y + vy * dt
        let x = m.Pipe.X - 2.0f * dt
        let pipe, score =
            if x < -3.0f then { X = 5.0f; GapY = TinySystem.Math.Sin(t * 1.7f) * 1.5f }, m.Score + 1
            else { m.Pipe with X = x }, m.Score
        let next = { m with T = t; Y = y; Vy = vy; Pipe = pipe; Score = score }
        { next with Dead = hits next }

// Generic, higher-order, curried, recursive: the parts of F# that C# has no direct form for.
let rec fold (f: 's -> 'a -> 's) (acc: 's) (xs: 'a list) : 's =
    match xs with
    | [] -> acc
    | x :: rest -> fold f (f acc x) rest

let rec range (lo: int) (hi: int) : int list = if lo >= hi then [] else lo :: range (lo + 1) hi

let msgAt (frame: int) : Msg =
    if frame = 400 then Reset
    elif frame % 97 = 0 then Nudge 0.25f
    else Tick(1.0f / 60.0f, frame % 20 = 0)

let scale (k: float32) (x: float32) = k * x

let simulate (frames: int) : Model =
    range 0 frames |> List.map msgAt |> fold update init

let best (ms: Model list) : Model option =
    match ms with
    | [] -> None
    | m :: rest -> Some(fold (fun (a: Model) (b: Model) -> if b.Score > a.Score then b else a) m rest)
