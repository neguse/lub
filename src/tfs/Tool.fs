// tfs: reads TinyF# files and writes the same program as TinyC#.
//   tfs [--ref FILE.cs]... [-o OUT.cs] FILE.fs...
// --ref: C# the program calls (it is read for its declarations, not written to the output). The .fs files are given in the order F# takes them.
module Tool

open Ast
open Typ
open Infer

type Opts = { Refs: string list; Out: string; Srcs: string list; Bad: string }

let rec parseArgs (args: string list) (o: Opts) : Opts =
    match args with
    | [] -> { o with Refs = List.rev o.Refs; Srcs = List.rev o.Srcs }
    | "--ref" :: path :: rest -> parseArgs rest { o with Refs = path :: o.Refs }
    | "-o" :: path :: rest -> parseArgs rest { o with Out = path }
    | a :: rest -> if a.StartsWith("-") then { o with Bad = a } else parseArgs rest { o with Srcs = a :: o.Srcs }

// The path and the text of each file, and the paths that could not be read
let rec readAll (paths: string list) (acc: (string * string) list) (missing: string list) : (string * string) list * string list =
    match paths with
    | [] -> (List.rev acc, List.rev missing)
    | p :: rest ->
        let text = TcsFiles.Read(p)
        if isNull text then readAll rest acc (p :: missing) else readAll rest ((p, text) :: acc) missing

let rec parseAll (srcs: (string * string) list) (n: int) (files: File list) (errs: string list) : File list * string list =
    match srcs with
    | [] -> (List.rev files, errs)
    | (path, text) :: rest ->
        let file, ps = Parse.parseFile path text n
        parseAll rest ps.N (file :: files) (errs @ List.map (fun (e: string) -> path + ":" + e) (List.rev ps.Errs))

let rec inferFiles (env: Env) (st: St) (files: File list) : Env * St =
    match files with
    | [] -> (env, st)
    | f :: rest ->
        let env1, st1 = inferFile env st f
        inferFiles env1 st1 rest

let printAll (lines: string list) : unit = List.iter (fun (l: string) -> CliProcess.Err(l + "\n")) lines

let compile (o: Opts) (refs: (string * string) list) (srcs: (string * string) list) : int =
    let api, refErrs, next = Api.load refs 0
    let files, parseErrs = parseAll srcs 1 [] []
    let env0, st0 = start api next
    let env, st = inferFiles env0 st0 files
    let errs = refErrs @ parseErrs @ List.rev st.Errs
    if not (List.isEmpty errs) then
        printAll errs
        1
    else
        let text, emitErrs = Emit.program env st files
        if not (List.isEmpty emitErrs) then
            printAll emitErrs
            1
        elif o.Out = "" then
            CliProcess.Out(text)
            0
        else
            let failure = TcsFiles.WriteText(o.Out, text)
            if failure = "" then 0
            else
                CliProcess.Err(o.Out + ": " + failure + "\n")
                1

let run (args: string list) : int =
    let o = parseArgs args { Refs = []; Out = ""; Srcs = []; Bad = "" }
    if o.Bad <> "" || List.isEmpty o.Srcs then
        CliProcess.Err("usage: tfs [--ref FILE.cs]... [-o OUT.cs] FILE.fs...\n")
        2
    else
        let refs, missingRefs = readAll o.Refs [] []
        let srcs, missingSrcs = readAll o.Srcs [] []
        let missing = missingRefs @ missingSrcs
        if not (List.isEmpty missing) then
            printAll (List.map (fun (p: string) -> "not found: " + p) missing)
            2
        else compile o refs srcs

// The entry of the program built as C: the arguments arrive one by one, then everything is done in one step
let mutable pending : string list = []

let Arg (text: string) : unit = pending <- text :: pending

let Step () : int =
    let args = List.rev pending
    pending <- []
    let code = run args
    CliProcess.Flush()
    code
