// The .NET entry of tfs (the C build enters at Tool.Arg and Tool.Step)
module Program

[<EntryPoint>]
let main argv =
    let code = Tool.run (List.ofArray argv)
    CliProcess.Flush()
    code
