module Sim

open Logic

let report (label: string) (m: Model) =
    System.Console.WriteLine(label)
    System.Console.WriteLine(m.T)
    System.Console.WriteLine(m.Y)
    System.Console.WriteLine(m.Vy)
    System.Console.WriteLine(m.Pipe.X)
    System.Console.WriteLine(m.Pipe.GapY)
    System.Console.WriteLine(m.Score)
    System.Console.WriteLine(m.Dead)

[<EntryPoint>]
let main _ =
    report "sim 120" (simulate 120)
    report "sim 1000" (simulate 1000)
    let half = scale 0.5f
    System.Console.WriteLine(half 3.0f)
    let runs = [ 100; 500; 900 ] |> List.map simulate
    match best runs with
    | Some m -> report "best" m
    | None -> System.Console.WriteLine("none")
    System.Console.WriteLine(simulate 300 = simulate 300)
    0
