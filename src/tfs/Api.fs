// The C# an F# program can name: the types and members the tcs compiler declares for the C# sources given as references, and a few built-in types.
// Everything here is read once into immutable values; inference never touches the C# compiler's own objects.
module Api

open Tcs
open Ast
open Typ

type MemberKind =
    | MField
    | MProp
    | MMethod
    | MCtor
    | MEnum

// MRecv: the type of the object the member is on. MRequired: how many parameters have no default. MExt: for an extension method, the class that declares it. MVars: the variables of MRecv, MParams and MRet that each use replaces with new ones
type Member =
    { MName: string
      MKind: MemberKind
      MStatic: bool
      MVars: int list
      MRecv: Ty
      MParams: Ty list
      MRet: Ty
      MSettable: bool
      MOp: string
      MRequired: int
      MExt: string }

// CsName: how F# names the type (`Outer.Inner` for a nested type). CsFull: how the C# written for it names the type
type CsType =
    { CsName: string
      CsFull: string
      CsEnum: bool
      CsMembers: Member list }

let rec ints (lo: int) (hi: int) : int list = if lo >= hi then [] else lo :: ints (lo + 1) hi

// ---- built-in types, written as signatures ----

let bclFull : (string * string) list =
    [ ("string", "string")
      ("array", "array")
      ("Utf8Bytes", "TinySystem.Text.Utf8Bytes")
      ("List", "System.Collections.Generic.List")
      ("Console", "System.Console")
      ("Math", "TinySystem.Math") ]

let bcl : (string * string * string * string) list =
    [ ("string", "inst", "Contains", "string -> bool")
      ("string", "inst", "StartsWith", "string -> bool")
      ("string", "inst", "EndsWith", "string -> bool")
      ("string", "inst", "Replace", "string * string -> string")
      ("string", "inst", "Trim", "unit -> string")
      ("Utf8Bytes", "ctor", "", "string -> Utf8Bytes")
      ("Utf8Bytes", "prop", "Length", "int")
      ("Utf8Bytes", "inst", "Item", "int -> byte")
      ("Utf8Bytes", "inst", "Slice", "int * int -> Utf8Bytes")
      ("Utf8Bytes", "inst", "ToString", "unit -> string")
      ("List<'t>", "ctor", "", "unit -> List<'t>")
      ("List<'t>", "inst", "Add", "'t -> unit")
      ("List<'t>", "prop", "Count", "int")
      ("List<'t>", "inst", "Item", "int -> 't")
      ("array<'t>", "prop", "Length", "int")
      ("array<'t>", "inst", "Item", "int -> 't")
      ("Console", "static", "WriteLine", "obj -> unit")
      ("Math", "static", "Sin", "float32 -> float32")
      ("Math", "static", "Cos", "float32 -> float32")
      ("Math", "static", "Sqrt", "float32 -> float32") ]

let rec findName (m: (string * int) list) (name: string) : int =
    match m with
    | [] -> -1
    | (n, v) :: rest -> if n = name then v else findName rest name

let rec addNames (te: TyExpr) (acc: (string * int) list) (next: int) : (string * int) list * int =
    match te with
    | TEVar name -> if findName acc name >= 0 then (acc, next) else ((name, next) :: acc, next + 1)
    | TEName(_, args) -> addNamesAll args acc next
    | TEFun(a, b) ->
        let acc1, next1 = addNames a acc next
        addNames b acc1 next1
    | TETuple items -> addNamesAll items acc next

and addNamesAll (items: TyExpr list) (acc: (string * int) list) (next: int) : (string * int) list * int =
    match items with
    | [] -> (acc, next)
    | x :: rest ->
        let acc1, next1 = addNames x acc next
        addNamesAll rest acc1 next1

let rec lastSegment (b: TinySystem.Text.Utf8Bytes) (i: int) (start: int) : string =
    if i >= b.Length then b.Slice(start, b.Length - start).ToString()
    elif b.[i] = '.'B then lastSegment b (i + 1) (i + 1)
    else lastSegment b (i + 1) start

// How a type name written in F# names a type here: the last part of a dotted name, and the F# names of the C# built-in types
let normName (name: string) : string =
    let n = lastSegment (TinySystem.Text.Utf8Bytes(name)) 0 0
    match n with
    | "single" -> "float32"
    | "String" -> "string"
    | "Boolean" -> "bool"
    | "Int32" -> "int"
    | _ -> n

let rec tyOfSig (m: (string * int) list) (te: TyExpr) : Ty =
    match te with
    | TEVar name -> TVar(findName m name)
    | TEName(name, args) -> TCon(normName name, List.map (tyOfSig m) args)
    | TEFun(a, b) -> TFun(tyOfSig m a, tyOfSig m b)
    | TETuple items -> TTuple(List.map (tyOfSig m) items)

let bclMember (row: string * string * string * string) (next: int) : string * Member * int =
    let recvText, kind, name, sigText = row
    let recvE = Parse.parseTyText recvText
    let sigE = Parse.parseTyText sigText
    let names1, next1 = addNames recvE [] next
    let names, next2 = addNames sigE names1 next1
    let recv = tyOfSig names recvE
    let key =
        match recv with
        | TCon(n, _) -> n
        | _ -> ""
    let ps, ret =
        match tyOfSig names sigE with
        | TFun(TCon("unit", []), r) -> ([], r)
        | TFun(TTuple items, r) -> (items, r)
        | TFun(a, r) -> ([ a ], r)
        | r -> ([], r)
    let mk =
        match kind with
        | "ctor" -> MCtor
        | "prop" -> MProp
        | _ -> MMethod
    let m =
        { MName = (if kind = "ctor" then ".ctor" else name)
          MKind = mk
          MStatic = kind = "static"
          MVars = List.map (fun (p: string * int) -> snd p) names
          MRecv = recv
          MParams = ps
          MRet = ret
          MSettable = false
          MOp = ""
          MRequired = List.length ps
          MExt = "" }
    (key, m, next2)

let rec fullOf (m: (string * string) list) (name: string) : string =
    match m with
    | [] -> name
    | (n, full) :: rest -> if n = name then full else fullOf rest name

let addMember (api: Map<string, CsType>) (key: string) (full: string) (isEnum: bool) (m: Member) : Map<string, CsType> =
    match Map.tryFind key api with
    | Some t -> Map.add key { t with CsMembers = t.CsMembers @ [ m ] } api
    | None -> Map.add key { CsName = key; CsFull = full; CsEnum = isEnum; CsMembers = [ m ] } api

let rec addBcl (rows: (string * string * string * string) list) (api: Map<string, CsType>) (next: int) : Map<string, CsType> * int =
    match rows with
    | [] -> (api, next)
    | row :: rest ->
        let key, m, next1 = bclMember row next
        addBcl rest (addMember api key (fullOf bclFull key) false m) next1

// ---- the declarations of the C# references ----

let rec keyOf (d: TypeDeclSym) : string = if isNull d.Outer then d.Name else keyOf d.Outer + "." + d.Name

let rec tyOfSym (cv: int list) (mv: int list) (t: TypeSym) : Ty =
    let k = t.Kind
    if k = TypeKind.Int then tInt
    elif k = TypeKind.Float then tFloat
    elif k = TypeKind.Bool then tBool
    elif k = TypeKind.String then tString
    elif k = TypeKind.Char then tChar
    elif k = TypeKind.Byte then tByte
    elif k = TypeKind.Void then tUnit
    elif k = TypeKind.Object then tObj
    elif k = TypeKind.TypeParam then TVar(List.item t.Index (if t.IsMethodParam then mv else cv))
    elif k = TypeKind.Nullable then tyOfSym cv mv (t.Args.[0])
    elif k = TypeKind.Array then TCon("array", [ tyOfSym cv mv (t.Args.[0]) ])
    elif k = TypeKind.List then TCon("List", [ tyOfSym cv mv (t.Args.[0]) ])
    elif k = TypeKind.Tuple then TTuple(List.map (tyOfSym cv mv) (List.ofSeq t.Args))
    elif isNull t.Decl then TCon(t.Name, [])
    elif isNull t.Args then TCon(keyOf t.Decl, [])
    else TCon(keyOf t.Decl, List.map (tyOfSym cv mv) (List.ofSeq t.Args))

let memberOf (cv: int list) (recv: Ty) (s: Symbol) (next: int) : Member * int =
    let nmv = if isNull s.TypeParams then 0 else s.TypeParams.Count
    let mv = ints next (next + nmv)
    let ps = if isNull s.Params then [] else List.map (fun (p: ParamSym) -> tyOfSym cv mv p.Type) (List.ofSeq s.Params)
    let isCtor = s.Kind = SymKind.Ctor
    let kind =
        if s.Kind = SymKind.Method then MMethod
        elif s.Kind = SymKind.Property then MProp
        elif s.Kind = SymKind.EnumMember then MEnum
        elif isCtor then MCtor
        else MField
    let settable = (s.Kind = SymKind.Field && not s.IsReadonly && not s.IsConst) || (s.Kind = SymKind.Property && s.HasSetter)
    let m =
        { MName = s.Name
          MKind = kind
          MStatic = s.IsStatic
          MVars = cv @ mv
          MRecv = recv
          MParams = ps
          MRet = (if isCtor then recv else tyOfSym cv mv s.Type)
          MSettable = settable
          MOp = s.Operator
          MRequired = (if isNull s.Params then 0 else List.length (List.filter (fun (p: ParamSym) -> not p.HasDefault) (List.ofSeq s.Params)))
          MExt = "" }
    (m, next + nmv)

let rec membersOf (cv: int list) (recv: Ty) (syms: Symbol list) (next: int) (acc: Member list) : Member list * int =
    match syms with
    | [] -> (acc, next)
    | s :: rest ->
        let m, next1 = memberOf cv recv s next
        membersOf cv recv rest next1 (m :: acc)

// An extension method is also a member of the type of its first parameter
let extOf (owner: string) (m: Member) : Member =
    { m with
        MStatic = false
        MRecv = List.head m.MParams
        MParams = List.tail m.MParams
        MRequired = m.MRequired - 1
        MExt = owner }

let typeOf (d: TypeDeclSym) (next: int) : CsType * Member list * int =
    let n = d.TypeParams.Count
    let cv = ints next (next + n)
    let recv = TCon(keyOf d, List.map (fun (v: int) -> TVar v) cv)
    let ms, next1 = membersOf cv recv (List.ofSeq d.Members) (next + n) []
    let all, next2 = membersOf cv recv (List.ofSeq d.Ctors) next1 ms
    let exts, next3 = membersOf cv recv (List.filter (fun (s: Symbol) -> s.IsExtension) (List.ofSeq d.Members)) next2 []
    ({ CsName = keyOf d; CsFull = d.FullName; CsEnum = d.IsEnum; CsMembers = List.rev all }, List.map (extOf d.FullName) exts, next3)

let rec addTypes (decls: TypeDeclSym list) (api: Map<string, CsType>) (exts: Member list) (next: int) : Map<string, CsType> * Member list * int =
    match decls with
    | [] -> (api, exts, next)
    | d :: rest ->
        let t, more, next1 = typeOf d next
        addTypes rest (Map.add t.CsName t api) (more @ exts) next1

let rec addExts (exts: Member list) (api: Map<string, CsType>) : Map<string, CsType> =
    match exts with
    | [] -> api
    | m :: rest ->
        match m.MRecv with
        | TCon(key, _) -> addExts rest (addMember api key key false m)
        | _ -> addExts rest api

let rec addRefs (session: Session) (refs: (string * string) list) : unit =
    match refs with
    | [] -> ()
    | (path, text) :: rest ->
        session.Add(path, text, 1)
        addRefs session rest

// refs: the path and the text of each C# reference. Gives the types by name, what the C# compiler reports of the references, and the next free type variable
let load (refs: (string * string) list) (next: int) : Map<string, CsType> * string list * int =
    let api0, next0 = addBcl bcl Map.empty next
    let session = Session("")
    session.KeepDeclarations <- true
    addRefs session refs
    let result = session.Compile()
    let errs = List.map (fun (d: Diagnostic) -> d.ToString()) (List.filter (fun (d: Diagnostic) -> d.IsError) (List.ofSeq result.Diagnostics))
    let c = session.Declarations
    if isNull c then (api0, errs, next0)
    else
        let api, exts, next1 = addTypes (List.ofSeq c.Types) api0 [] next0
        (addExts exts api, errs, next1)
