// The typed program to TinyC# text. F# is made of expressions and C# of statements, so an expression is written as the statements that must run first
// and the C# expression of its value. Where the value goes (a variable, a return, nowhere) is passed down, so branches write it themselves.
module Emit

open TinySystem.Text
open Ast
open Typ
open Api
open Infer

// Vars: the C# name of each F# local. Self: `Module.name` of the function being written, when a call of itself in tail position can loop.
// Gen: the type variables that are type parameters of that function
type Cx =
    { Env: Env
      Sub: Map<int, Ty>
      Tys: Map<int, Ty>
      Refs: Map<int, Ref>
      Vars: Map<string, string>
      Self: string
      SelfParams: string list
      Gen: int list }

// N: the next temporary. Used: how many C# locals of each name the function has, so that no two share a name
type ES = { N: int; Used: Map<string, int>; Errs: string list }

type Dest =
    | DVal
    | DDiscard
    | DRet
    | DTo of string

let isReserved (n: string) : bool =
    match n with
    | "self" | "this" | "base" | "params" | "ref" | "out" | "in" | "is" | "as" | "string" | "int" | "float" | "bool" | "char" | "object" | "default"
    | "class" | "struct" | "event" | "new" | "null" | "void" | "lock" | "do" | "for" | "while" | "switch" | "case" | "break" | "continue" | "return"
    | "static" | "public" | "private" | "namespace" | "using" | "var" | "const" | "operator" | "byte" | "long" | "short" | "double" | "decimal"
    | "checked" | "fixed" | "goto" | "try" | "catch" | "finally" | "throw" | "typeof" | "sizeof" | "abstract" | "virtual" | "override" | "readonly"
    | "sealed" | "interface" | "enum" | "delegate" | "implicit" | "explicit" | "extern" | "unsafe" | "volatile" | "foreach" | "uint" | "ulong"
    | "ushort" | "sbyte" | "stackalloc" | "unchecked" | "internal" | "protected" | "record" | "with" -> true
    | _ -> false

let csId (n: string) : string =
    let m = n.Replace("'", "Q")
    if isReserved m then m + "_" else m

let declare (es: ES) (name: string) : string * ES =
    let b = csId name
    match Map.tryFind b es.Used with
    | Some n -> (b + "_" + string n, { es with Used = Map.add b (n + 1) es.Used })
    | None -> (b, { es with Used = Map.add b 1 es.Used })

let temp (es: ES) : string * ES = ("_t" + string es.N, { es with N = es.N + 1 })

let fail (es: ES) (pos: Pos) (msg: string) : ES =
    { es with Errs = (string pos.Line + ":" + string (pos.Col + 1) + ": " + msg) :: es.Errs }

let dropLast (s: string) : string =
    let b = Utf8Bytes(s)
    b.Slice(0, b.Length - 1).ToString()

let rec allIdBytes (b: Utf8Bytes) (i: int) : bool =
    if i >= b.Length then true
    elif Lex.isIdChar (b.[i]) then allIdBytes b (i + 1)
    else false

// A name or a number: reading it later gives what reading it now gives
let isSimple (expr: string) : bool = allIdBytes (Utf8Bytes(expr)) 0

let mapTy (k: Ty) : string =
    match k with
    | TCon("int", []) -> "FsIntMap"
    | _ -> "FsStrMap"

let rec csTy (cx: Cx) (t: Ty) : string =
    match t with
    | TCon("int", []) -> "int"
    | TCon("float32", []) -> "float"
    | TCon("bool", []) -> "bool"
    | TCon("string", []) -> "string"
    | TCon("char", []) -> "char"
    | TCon("byte", []) -> "byte"
    | TCon("unit", []) -> "int"
    | TCon("obj", []) -> "object"
    | TCon("list", [ a ]) -> "FsList<" + csTy cx a + ">"
    | TCon("option", [ a ]) -> "FsOption<" + csTy cx a + ">"
    | TCon("array", [ a ]) -> csTy cx a + "[]"
    | TCon("Map", [ k; v ]) -> mapTy k + "<" + csTy cx v + ">"
    | TCon(n, args) ->
        let name =
            match Map.tryFind n cx.Env.Api with
            | Some c -> if Map.containsKey n cx.Env.Types then n else c.CsFull
            | None -> n
        if List.isEmpty args then name else name + "<" + showList ", " (List.map (csTy cx) args) + ">"
    | TTuple items -> "(" + showList ", " (List.map (csTy cx) items) + ")"
    | TFun(a, b) ->
        if isUnit a && isUnit b then "System.Action"
        elif isUnit a then "System.Func<" + csTy cx b + ">"
        elif isUnit b then "System.Action<" + csTy cx a + ">"
        else "System.Func<" + csTy cx a + ", " + csTy cx b + ">"
    | TVar v -> if List.exists (fun (w: int) -> w = v) cx.Gen then "T" + string v else "int"

let tyOf (cx: Cx) (id: int) : Ty =
    match Map.tryFind id cx.Tys with
    | Some t -> zonk cx.Sub t
    | None -> tUnit

let litText (l: Lit) : string =
    match l with
    | LInt s -> s
    | LFloat s -> if s.EndsWith("f") then s else s + "f"
    | LStr s -> s
    | LChar s -> if s.EndsWith("B") then "((byte)" + dropLast s + ")" else s
    | LBool b -> if b then "true" else "false"
    | LUnit -> ""

let csModule (m: string) : string =
    match m with
    | "List" -> "FsListModule"
    | "String" -> "FsStringModule"
    | "Core" -> "FsCore"
    | _ -> m

let andAll (conds: string list) : string =
    match conds with
    | [] -> "true"
    | _ -> showList " && " conds

let isControl (e: Expr) : bool =
    match e.K with
    | EIf(_, _, _) -> true
    | EMatch(_, _) -> true
    | ELet(_, _) -> true
    | ESeq(_, _) -> true
    | _ -> false

let isVal (k: Dest) : bool =
    match k with
    | DVal -> true
    | _ -> false

let isRet (k: Dest) : bool =
    match k with
    | DRet -> true
    | _ -> false

let elemTy (t: Ty) : Ty =
    match t with
    | TCon(_, [ a ]) -> a
    | _ -> tUnit

// Whether a value of the type is compared by `==` in C# the way `=` compares it in F#
let eqOk (cx: Cx) (t: Ty) : bool =
    match t with
    | TCon("list", _) -> false
    | TCon("option", _) -> false
    | TCon("Map", _) -> false
    | TCon(n, _) ->
        match Map.tryFind n cx.Env.Types with
        | Some(TIUnion _) -> false
        | _ -> true
    | _ -> false

// The value where it goes
let finish (cx: Cx) (es: ES) (k: Dest) (t: Ty) (stmts: string list) (expr: string) : string list * string * ES =
    match k with
    | DVal -> (stmts, expr, es)
    | DDiscard ->
        if expr = "" then (stmts, "", es)
        elif isUnit t then (stmts @ [ expr + ";" ], "", es)
        else
            let tmp, es1 = temp es
            (stmts @ [ csTy cx t + " " + tmp + " = " + expr + ";" ], "", es1)
    | DRet ->
        if not (isUnit t) then (stmts @ [ "return " + expr + ";" ], "", es)
        elif expr = "" then (stmts @ [ "return;" ], "", es)
        else (stmts @ [ expr + ";"; "return;" ], "", es)
    | DTo d ->
        if not (isUnit t) then (stmts @ [ d + " = " + expr + ";" ], "", es)
        elif expr = "" then (stmts, "", es)
        else (stmts @ [ expr + ";" ], "", es)

// Expressions already written are put in variables when statements come after them, so they are still evaluated first
let rec spill (es: ES) (exprs: string list) (stmts: string list) (acc: string list) : string list * string list * ES =
    match exprs with
    | [] -> (stmts, List.rev acc, es)
    | x :: rest ->
        if isSimple x || x.Contains("=>") then spill es rest stmts (x :: acc)
        else
            let tmp, es1 = temp es
            spill es1 rest (stmts @ [ "var " + tmp + " = " + x + ";" ]) (tmp :: acc)

let rec listText (ty: string) (items: string list) : string =
    match items with
    | [] -> "((" + ty + ")null)"
    | x :: rest -> "new " + ty + "(" + x + ", " + listText ty rest + ")"

let rec findText (m: (string * string) list) (name: string) : string =
    match m with
    | [] -> "default"
    | (n, v) :: rest -> if n = name then v else findText rest name

let rec zip (xs: string list) (ys: string list) : (string * string) list =
    match xs, ys with
    | x :: xr, y :: yr -> (x, y) :: zip xr yr
    | _ -> []

let rec hasFun (e: Expr) : bool =
    match e.K with
    | EFun(_, _) -> true
    | ELet(b, body) -> not (List.isEmpty b.BParams) || hasFun b.BBody || hasFun body
    | EDot(a, _) -> hasFun a
    | ETyApp(a, _) -> hasFun a
    | EApp(f, args) -> hasFun f || List.exists hasFun args
    | ETuple items -> List.exists hasFun items
    | EList items -> List.exists hasFun items
    | EArray items -> List.exists hasFun items
    | ERecord fields -> List.exists (fun (f: Field) -> hasFun f.FValue) fields
    | EWith(src, fields) -> hasFun src || List.exists (fun (f: Field) -> hasFun f.FValue) fields
    | EIf(c, a, None) -> hasFun c || hasFun a
    | EIf(c, a, Some b) -> hasFun c || hasFun a || hasFun b
    | EMatch(s, arms) -> hasFun s || List.exists (fun (a: Arm) -> hasFun a.ABody) arms
    | ESeq(a, b) -> hasFun a || hasFun b
    | EBin(_, a, b) -> hasFun a || hasFun b
    | ENeg a -> hasFun a
    | EAssign(a, b) -> hasFun a || hasFun b
    | EAnnot(a, _) -> hasFun a
    | EIndex(a, b) -> hasFun a || hasFun b
    | _ -> false

// The type arguments of a call of the top-level function m.n. A call inside the function's own definition has none recorded: its own parameters are the arguments
let typeArgs (cx: Cx) (m: string) (n: string) (targs: Ty list) : string =
    let own =
        match Map.tryFind (m + "." + n) cx.Env.Vals with
        | Some(VTop(_, _, s, _, _)) -> List.map (fun (v: int) -> TVar v) s.Vars
        | _ -> []
    let given = if List.isEmpty targs then own else List.map (zonk cx.Sub) targs
    let shown = if m = "Map" then List.tail given else given
    if List.isEmpty shown then "" else "<" + showList ", " (List.map (csTy cx) shown) + ">"

let callTop (cx: Cx) (m: string) (n: string) (targs: Ty list) (args: string list) : string =
    let cls =
        if m = "Map" then
            match List.map (zonk cx.Sub) targs with
            | k :: _ -> mapTy k + "Module"
            | [] -> "FsStrMapModule"
        else csModule m
    cls + "." + csId n + typeArgs cx m n targs + "(" + showList ", " args + ")"

let rec emit (cx: Cx) (es: ES) (e: Expr) (k: Dest) : string list * string * ES =
    let t = tyOf cx e.Id
    if isControl e && isVal k then
        if isUnit t then emit cx es e DDiscard
        else
            let tmp, es1 = temp es
            let s, _, es2 = emit cx es1 e (DTo tmp)
            ((csTy cx t + " " + tmp + " = default;") :: s, tmp, es2)
    else
        match e.K with
        | EIf(c, a, b) -> emitIf cx es c a b k
        | EMatch(s, arms) -> emitMatch cx es e s arms k
        | ELet(b, body) -> emitLet cx es b body k
        | ESeq(a, b) ->
            let s1, _, es1 = emit cx es a DDiscard
            let s2, v, es2 = emit cx es1 b k
            (s1 @ s2, v, es2)
        | EApp(f, args) ->
            if isRet k && isSelfCall cx f (List.length args) then emitTailCall cx es args
            else
                let s, v, es1 = emitApp cx es e f args
                finish cx es1 k t s v
        | _ ->
            let s, v, es1 = emitLeaf cx es e
            finish cx es1 k t s v

and isSelfCall (cx: Cx) (f: Expr) (n: int) : bool =
    match Map.tryFind f.Id cx.Refs with
    | Some(RTop(m, name, _, arity)) -> cx.Self <> "" && m + "." + name = cx.Self && n = arity
    | _ -> false

// A call of the function itself in tail position: the parameters take the new values and the body runs again
and emitTailCall (cx: Cx) (es: ES) (args: Expr list) : string list * string * ES =
    let s, vs, es1 = emitArgs cx es args [] []
    let pairs = List.filter (fun (p: string * string) -> fst p <> "" && fst p <> snd p) (zip cx.SelfParams vs)
    let s2, tmps, es2 = spill es1 (List.map (fun (p: string * string) -> snd p) pairs) [] []
    let assigns = List.map (fun (p: string * string) -> fst p + " = " + snd p + ";") (zip (List.map (fun (p: string * string) -> fst p) pairs) tmps)
    (s @ s2 @ assigns @ [ "continue;" ], "", es2)

and emitArgs (cx: Cx) (es: ES) (items: Expr list) (stmts: string list) (acc: string list) : string list * string list * ES =
    match items with
    | [] -> (stmts, List.rev acc, es)
    | x :: rest ->
        let s, v, es1 = emit cx es x DVal
        if List.isEmpty s then emitArgs cx es1 rest stmts (v :: acc)
        else
            let s0, earlier, es2 = spill es1 (List.rev acc) [] []
            emitArgs cx es2 rest (stmts @ s0 @ s) (v :: List.rev earlier)

and emitIf (cx: Cx) (es: ES) (c: Expr) (a: Expr) (b: Expr option) (k: Dest) : string list * string * ES =
    let sc, vc, es1 = emit cx es c DVal
    let sa, _, es2 = emit cx es1 a k
    match b with
    | Some eb ->
        let sb, _, es3 = emit cx es2 eb k
        (sc @ [ "if (" + vc + ")"; "{" ] @ sa @ [ "}"; "else"; "{" ] @ sb @ [ "}" ], "", es3)
    | None ->
        let tail = if isRet k then [ "return;" ] else []
        (sc @ [ "if (" + vc + ")"; "{" ] @ sa @ [ "}" ] @ tail, "", es2)

and emitLet (cx: Cx) (es: ES) (b: Bind) (body: Expr) (k: Dest) : string list * string * ES =
    let tb = tyOf cx b.BId
    if not (List.isEmpty b.BParams) then
        let name, es1 = declare es b.BName
        let cx1 = { cx with Vars = Map.add b.BName name cx.Vars }
        let lam, es2 = emitLambda (if b.BRec then cx1 else cx) es1 b.BParams b.BBody tb
        let decl =
            if b.BRec then [ csTy cx tb + " " + name + " = null;"; name + " = " + lam + ";" ]
            else [ csTy cx tb + " " + name + " = " + lam + ";" ]
        let s, v, es3 = emit cx1 es2 body k
        (decl @ s, v, es3)
    else
        match b.BPat with
        | PVar x ->
            if isUnit tb then
                let s1, _, es1 = emit cx es b.BBody DDiscard
                let s2, v, es2 = emit cx es1 body k
                (s1 @ s2, v, es2)
            elif isControl b.BBody then
                let name, es1 = declare es x
                let s1, _, es2 = emit cx es1 b.BBody (DTo name)
                let s2, v, es3 = emit { cx with Vars = Map.add x name cx.Vars } es2 body k
                (((csTy cx tb + " " + name + " = default;") :: s1) @ s2, v, es3)
            else
                let s1, v1, es1 = emit cx es b.BBody DVal
                let name, es2 = declare es1 x
                let s2, v, es3 = emit { cx with Vars = Map.add x name cx.Vars } es2 body k
                (s1 @ [ csTy cx tb + " " + name + " = " + v1 + ";" ] @ s2, v, es3)
        | pat ->
            let s1, v1, es1 = emit cx es b.BBody DVal
            let tmp, es2 = temp es1
            let _, binds, cx1, es3 = compilePat cx es2 pat tmp tb
            let s2, v, es4 = emit cx1 es3 body k
            let first = if isUnit tb then (if v1 = "" then [] else [ v1 + ";" ]) else [ csTy cx tb + " " + tmp + " = " + v1 + ";" ]
            (s1 @ first @ binds @ s2, v, es4)

// A pattern against the value the C# expression v reads: the tests that it matches, and the declarations of what it binds
and compilePat (cx: Cx) (es: ES) (p: Pat) (v: string) (t: Ty) : string list * string list * Cx * ES =
    match p with
    | PWild -> ([], [], cx, es)
    | PVar x ->
        if isUnit t then ([], [], cx, es)
        else
            let name, es1 = declare es x
            ([], [ csTy cx t + " " + name + " = " + v + ";" ], { cx with Vars = Map.add x name cx.Vars }, es1)
    | PLit l ->
        match l with
        | LBool true -> ([ v ], [], cx, es)
        | LBool false -> ([ "!" + v ], [], cx, es)
        | LUnit -> ([], [], cx, es)
        | _ -> ([ v + " == " + litText l ], [], cx, es)
    | PAnnot(inner, _) -> compilePat cx es inner v t
    | PTuple items ->
        match t with
        | TTuple ts -> compileItems cx es items ts v 1
        | _ -> ([], [], cx, es)
    | PCons(h, tl) ->
        let c1, b1, cx1, es1 = compilePat cx es h (v + ".Head") (elemTy t)
        let c2, b2, cx2, es2 = compilePat cx1 es1 tl (v + ".Tail") t
        ((v + " != null") :: (c1 @ c2), b1 @ b2, cx2, es2)
    | PNil -> ([ v + " == null" ], [], cx, es)
    | POr(a, b) ->
        let c1, _, _, _ = compilePat cx es a v t
        let c2, _, _, _ = compilePat cx es b v t
        ([ "(" + andAll c1 + " || " + andAll c2 + ")" ], [], cx, es)
    | PCase(name, args) ->
        if name = "None" then ([ v + " == null" ], [], cx, es)
        elif name = "Some" then
            let inner =
                match args with
                | [ one ] -> one
                | _ -> PTuple args
            let c, b, cx1, es1 = compilePat cx es inner (v + ".Value") (elemTy t)
            ((v + " != null") :: c, b, cx1, es1)
        else
            match Map.tryFind name cx.Env.Cases with
            | Some(VCase(u, c, fields)) ->
                let cls = u + c
                let cast = "((" + cls + ")" + v + ")"
                let test = v + " is " + cls
                if List.length args = List.length fields then
                    let cs, bs, cx1, es1 = compileFields cx es args fields cast
                    (test :: cs, bs, cx1, es1)
                else
                    match fields with
                    | [ (fname, ft) ] ->
                        let cs, bs, cx1, es1 = compilePat cx es (PTuple args) (cast + "." + csId fname) ft
                        (test :: cs, bs, cx1, es1)
                    | _ -> ([ test ], [], cx, es)
            | _ -> ([ "false" ], [], cx, es)

and compileItems (cx: Cx) (es: ES) (items: Pat list) (ts: Ty list) (v: string) (i: int) : string list * string list * Cx * ES =
    match items, ts with
    | p :: pr, t :: tr ->
        let c1, b1, cx1, es1 = compilePat cx es p (v + ".Item" + string i) t
        let c2, b2, cx2, es2 = compileItems cx1 es1 pr tr v (i + 1)
        (c1 @ c2, b1 @ b2, cx2, es2)
    | _ -> ([], [], cx, es)

and compileFields (cx: Cx) (es: ES) (args: Pat list) (fields: (string * Ty) list) (v: string) : string list * string list * Cx * ES =
    match args, fields with
    | p :: pr, (fname, ft) :: fr ->
        let c1, b1, cx1, es1 = compilePat cx es p (v + "." + csId fname) ft
        let c2, b2, cx2, es2 = compileFields cx1 es1 pr fr v
        (c1 @ c2, b1 @ b2, cx2, es2)
    | _ -> ([], [], cx, es)

and emitMatch (cx: Cx) (es: ES) (e: Expr) (s: Expr) (arms: Arm list) (k: Dest) : string list * string * ES =
    let t = tyOf cx e.Id
    let ts = tyOf cx s.Id
    let guarded = List.exists (fun (a: Arm) -> isGuarded a) arms
    if guarded && isRet k then
        // Arms with `when` fall through to the next arm, so the value goes through a variable and is returned after the match
        if isUnit t then
            let s1, _, es1 = emitMatch cx es e s arms DDiscard
            (s1 @ [ "return;" ], "", es1)
        else
            let tmp, es1 = temp es
            let s1, _, es2 = emitMatch cx es1 e s arms (DTo tmp)
            (((csTy cx t + " " + tmp + " = default;") :: s1) @ [ "return " + tmp + ";" ], "", es2)
    else
        let ss, vs, es1 = emit cx es s DVal
        let sv, es2 = if isSimple vs then (vs, es1) else temp es1
        let pre = if isSimple vs then [] else [ csTy cx ts + " " + sv + " = " + vs + ";" ]
        if guarded then
            let flag, es3 = temp es2
            let body, es4 = emitGuardedArms cx es3 arms sv ts t k flag
            (ss @ pre @ [ "bool " + flag + " = false;" ] @ body, "", es4)
        else
            let body, es3 = emitArms cx es2 arms sv ts t k
            (ss @ pre @ body, "", es3)

and isGuarded (a: Arm) : bool =
    match a.AGuard with
    | Some _ -> true
    | None -> false

and matchFailure (cx: Cx) (t: Ty) (k: Dest) : string list =
    match k with
    | DRet -> if isUnit t then [ "FsCore.fail<int>(\"match\");"; "return;" ] else [ "return FsCore.fail<" + csTy cx t + ">(\"match\");" ]
    | _ -> [ "FsCore.fail<int>(\"match\");" ]

// Without `when`: a chain of if and else. An arm that matches everything ends the chain
and emitArms (cx: Cx) (es: ES) (arms: Arm list) (sv: string) (ts: Ty) (t: Ty) (k: Dest) : string list * ES =
    match arms with
    | [] -> (matchFailure cx t k, es)
    | arm :: rest ->
        let conds, binds, cx1, es1 = compilePat cx es arm.APat sv ts
        let sb, _, es2 = emit cx1 es1 arm.ABody k
        if List.isEmpty conds then (binds @ sb, es2)
        else
            let srest, es3 = emitArms cx es2 rest sv ts t k
            ([ "if (" + andAll conds + ")"; "{" ] @ binds @ sb @ [ "}"; "else"; "{" ] @ srest @ [ "}" ], es3)

// With `when`: each arm runs if no arm before it did
and emitGuardedArms (cx: Cx) (es: ES) (arms: Arm list) (sv: string) (ts: Ty) (t: Ty) (k: Dest) (flag: string) : string list * ES =
    match arms with
    | [] -> ([ "if (!" + flag + ")"; "{" ] @ matchFailure cx t k @ [ "}" ], es)
    | arm :: rest ->
        let conds, binds, cx1, es1 = compilePat cx es arm.APat sv ts
        let sb, _, es2 = emit cx1 es1 arm.ABody k
        let inner, es3 =
            match arm.AGuard with
            | Some g ->
                let sg, vg, es21 = emit cx1 es2 g DVal
                (sg @ [ "if (" + vg + ")"; "{"; flag + " = true;" ] @ sb @ [ "}" ], es21)
            | None -> ((flag + " = true;") :: sb, es2)
        let srest, es4 = emitGuardedArms cx es3 rest sv ts t k flag
        ([ "if (!" + flag + " && " + andAll conds + ")"; "{" ] @ binds @ inner @ [ "}" ] @ srest, es4)

and emitLeaf (cx: Cx) (es: ES) (e: Expr) : string list * string * ES =
    let t = tyOf cx e.Id
    match e.K with
    | ELit l -> ([], litText l, es)
    | EVar name -> emitRef cx es e
    | EDot(inner, name) ->
        match Map.tryFind e.Id cx.Refs with
        | Some(RField _) ->
            let s, v, es1 = emit cx es inner DVal
            (s, v + "." + csId name, es1)
        | Some(RProp m) ->
            let s, v, es1 = emit cx es inner DVal
            (s, v + "." + name, es1)
        | Some(RStatic(key, m)) -> ([], csTy cx (TCon(key, [])) + "." + name, es)
        | _ -> emitRef cx es e
    | ETuple items ->
        let s, vs, es1 = emitArgs cx es items [] []
        (s, "(" + showList ", " vs + ")", es1)
    | EList items ->
        let s, vs, es1 = emitArgs cx es items [] []
        (s, listText (csTy cx t) vs, es1)
    | EArray items ->
        let s, vs, es1 = emitArgs cx es items [] []
        (s, "new " + csTy cx t + " { " + showList ", " vs + " }", es1)
    | ERecord fields ->
        let s, vs, es1 = emitArgs cx es (List.map (fun (f: Field) -> f.FValue) fields) [] []
        let given = zip (List.map (fun (f: Field) -> f.FName) fields) vs
        let decl =
            match t with
            | TCon(n, _) ->
                match Map.tryFind n cx.Env.Types with
                | Some(TIRecord fs) -> List.map (fun (f: string * Ty) -> fst f) fs
                | _ -> []
            | _ -> []
        (s, "new " + csTy cx t + "(" + showList ", " (List.map (findText given) decl) + ")", es1)
    | EWith(src, fields) ->
        let s, vs, es1 = emitArgs cx es (src :: List.map (fun (f: Field) -> f.FValue) fields) [] []
        let sets = List.map (fun (p: string * string) -> csId (fst p) + " = " + snd p) (zip (List.map (fun (f: Field) -> f.FName) fields) (List.tail vs))
        (s, "(" + List.head vs + " with { " + showList ", " sets + " })", es1)
    | EFun(pats, body) ->
        let lam, es1 = emitLambda cx es pats body t
        let tmp, es2 = temp es1
        ([ csTy cx t + " " + tmp + " = " + lam + ";" ], tmp, es2)
    | EBin(op, a, b) -> emitBin cx es e op a b
    | ENeg a ->
        let s, v, es1 = emit cx es a DVal
        (s, "(-" + v + ")", es1)
    | EAssign(target, v) ->
        let s, vs, es1 = emitArgs cx es [ target; v ] [] []
        (s @ [ List.head vs + " = " + List.head (List.tail vs) + ";" ], "", es1)
    | EAnnot(inner, _) -> emit cx es inner DVal
    | EIndex(a, i) ->
        let s, vs, es1 = emitArgs cx es [ a; i ] [] []
        (s, List.head vs + "[" + List.head (List.tail vs) + "]", es1)
    | EApp(f, args) -> emitApp cx es e f args
    | _ -> ([], "default", fail es e.Pos "this expression has no C# form")

// A name as a value
and emitRef (cx: Cx) (es: ES) (e: Expr) : string list * string * ES =
    let t = tyOf cx e.Id
    match Map.tryFind e.Id cx.Refs with
    | Some(RLocal name) ->
        match Map.tryFind name cx.Vars with
        | Some v -> ([], v, es)
        | None -> ([], "", es)
    | Some(RTop(m, n, targs, arity)) ->
        if m = "Map" && n = "empty" then ([], "((" + csTy cx t + ")null)", es)
        elif arity = 0 then ([], csModule m + "." + csId n, es)
        else etaTop cx es m n targs [] t
    | Some(RCase(u, c, n)) ->
        if n = 0 then (if u = "option" then ([], "((" + csTy cx t + ")null)", es) else ([], "((" + u + ")new " + u + c + "())", es))
        else ([], "default", fail es e.Pos "a union case with fields is written with its fields")
    | _ -> ([], "default", fail es e.Pos "this name is not a value")

// The function m.n with the arguments given so far, as a function of the rest. t: the type of that function
and etaTop (cx: Cx) (es: ES) (m: string) (n: string) (targs: Ty list) (given: string list) (t: Ty) : string list * string * ES =
    let lam, es1 = etaLambda cx es m n targs given t
    let tmp, es2 = temp es1
    ([ csTy cx t + " " + tmp + " = " + lam + ";" ], tmp, es2)

and etaLambda (cx: Cx) (es: ES) (m: string) (n: string) (targs: Ty list) (given: string list) (t: Ty) : string * ES =
    match t with
    | TFun(a, r) ->
        if isUnit a then
            let inner, es1 = etaLambda cx es m n targs given r
            ("() => " + inner, es1)
        else
            let p, es1 = temp es
            let inner, es2 = etaLambda cx es1 m n targs (given @ [ p ]) r
            ("(" + csTy cx a + " " + p + ") => " + inner, es2)
    | _ -> (callTop cx m n targs given, es)

and emitLambda (cx: Cx) (es: ES) (pats: Pat list) (body: Expr) (t: Ty) : string * ES =
    match pats, t with
    | p :: rest, TFun(pt, rt) ->
        let name, binds, cx1, es1 = lambdaParam cx es p pt
        let head = if isUnit pt then "() => " else "(" + csTy cx pt + " " + name + ") => "
        if List.isEmpty rest then
            let cxL = { cx1 with Self = "" }
            if isUnit rt then
                let s, _, es2 = emit cxL es1 body DDiscard
                (head + "\n{\n" + showList "\n" (binds @ s) + "\n}", es2)
            else
                let s, v, es2 = emit cxL es1 body DVal
                if List.isEmpty s && List.isEmpty binds then (head + v, es2)
                else (head + "\n{\n" + showList "\n" (binds @ s @ [ "return " + v + ";" ]) + "\n}", es2)
        else
            let inner, es2 = emitLambda cx1 es1 rest body rt
            if List.isEmpty binds then (head + inner, es2)
            else (head + "\n{\n" + showList "\n" (binds @ [ "return " + inner + ";" ]) + "\n}", es2)
    | _ -> ("null", es)

// The C# parameter for a pattern: a name when the pattern is one, else a variable the pattern is taken apart from
and lambdaParam (cx: Cx) (es: ES) (p: Pat) (t: Ty) : string * string list * Cx * ES =
    match p with
    | PVar x ->
        let name, es1 = declare es x
        (name, [], { cx with Vars = Map.add x name cx.Vars }, es1)
    | PAnnot(inner, _) -> lambdaParam cx es inner t
    | _ ->
        let tmp, es1 = temp es
        let _, binds, cx1, es2 = compilePat cx es1 p tmp t
        (tmp, binds, cx1, es2)

and emitBin (cx: Cx) (es: ES) (e: Expr) (op: string) (a: Expr) (b: Expr) : string list * string * ES =
    let t = tyOf cx e.Id
    if op = "|>" then emitPipe cx es e a b
    elif op = "&&" || op = "||" then
        let sa, va, es1 = emit cx es a DVal
        let sb, vb, es2 = emit cx es1 b DVal
        if List.isEmpty sb then (sa, "(" + va + " " + op + " " + vb + ")", es2)
        else
            let tmp, es3 = temp es2
            let test = if op = "&&" then tmp else "!" + tmp
            (sa @ [ "bool " + tmp + " = " + va + ";"; "if (" + test + ")"; "{" ] @ sb @ [ tmp + " = " + vb + ";"; "}" ], tmp, es3)
    else
        let s, vs, es1 = emitArgs cx es [ a; b ] [] []
        let va = List.head vs
        let vb = List.head (List.tail vs)
        let ta = tyOf cx a.Id
        match op with
        | "::" -> (s, "new " + csTy cx t + "(" + va + ", " + vb + ")", es1)
        | "@" -> (s, "FsListModule.append<" + csTy cx (elemTy t) + ">(" + va + ", " + vb + ")", es1)
        | "=" | "<>" ->
            let text = "(" + va + (if op = "=" then " == " else " != ") + vb + ")"
            if eqOk cx ta then (s, text, es1) else (s, text, fail es1 e.Pos ("'" + op + "' on " + show ta + " is not supported"))
        | "<" | ">" | "<=" | ">=" ->
            match ta with
            | TCon("string", []) -> (s, "(string.CompareOrdinal(" + va + ", " + vb + ") " + op + " 0)", es1)
            | _ -> (s, "(" + va + " " + op + " " + vb + ")", es1)
        | _ -> (s, "(" + va + " " + op + " " + vb + ")", es1)

// `a |> f` evaluates a, then applies f to it
and emitPipe (cx: Cx) (es: ES) (e: Expr) (a: Expr) (b: Expr) : string list * string * ES =
    let sa, va0, es1 = emit cx es a DVal
    let s0, vas, es2 = spill es1 [ va0 ] [] []
    let va = List.head vas
    let ta = tyOf cx a.Id
    let extra = if isUnit ta then [] else [ va ]
    match b.K with
    | EApp(f, args) ->
        match Map.tryFind f.Id cx.Refs with
        | Some(RTop(m, n, targs, arity)) ->
            let s, v, es3 = emitTopCall cx es2 e m n targs arity args extra (1 + List.length args)
            (sa @ s0 @ s, v, es3)
        | _ ->
            let sb, vb, es3 = emit cx es2 b DVal
            (sa @ s0 @ sb, vb + "(" + showList ", " extra + ")", es3)
    | _ ->
        match Map.tryFind b.Id cx.Refs with
        | Some(RTop(m, n, targs, arity)) ->
            let s, v, es3 = emitTopCall cx es2 e m n targs arity [] extra 1
            (sa @ s0 @ s, v, es3)
        | Some(RCase(u, c, n)) ->
            if u = "option" then (sa @ s0, "new " + csTy cx (tyOf cx e.Id) + "(" + va + ")", es2)
            else (sa @ s0, "((" + u + ")new " + u + c + "(" + va + "))", es2)
        | _ ->
            let sb, vb, es3 = emit cx es2 b DVal
            (sa @ s0 @ sb, vb + "(" + showList ", " extra + ")", es3)

and emitApp (cx: Cx) (es: ES) (e: Expr) (f: Expr) (args: Expr list) : string list * string * ES =
    match Map.tryFind e.Id cx.Refs with
    | Some(RCall(key, m, npos)) -> emitCall cx es e f key m args
    | _ ->
        match Map.tryFind f.Id cx.Refs with
        | Some(RCase(u, c, n)) -> emitNewCase cx es e u c n args
        | Some(RPrim p) -> emitPrim cx es e p args
        | Some(RTop(m, n, targs, arity)) -> emitTopCall cx es e m n targs arity args [] (List.length args)
        | _ ->
            let s, vs, es1 = emitArgs cx es (f :: args) [] []
            (s, List.head vs + invokeText cx args (List.tail vs), es1)

// Applying a function value: one C# call for each argument
and invokeText (cx: Cx) (args: Expr list) (vs: string list) : string =
    match args, vs with
    | a :: ar, v :: vr -> (if isUnit (tyOf cx a.Id) then "()" else "(" + v + ")") + invokeText cx ar vr
    | _ -> ""

// A call of a top-level function. extra: arguments already evaluated that come after args. total: how many arguments there are in all
and emitTopCall (cx: Cx) (es: ES) (e: Expr) (m: string) (n: string) (targs: Ty list) (arity: int) (args: Expr list) (extra: string list) (total: int) : string list * string * ES =
    let s, vs0, es1 = emitArgs cx es args [] []
    let kept = List.filter (fun (p: Expr * string) -> not (isUnit (tyOf cx (fst p).Id))) (zipArgs args vs0)
    let vs = List.map (fun (p: Expr * string) -> snd p) kept @ extra
    if total = arity then (s, callTop cx m n targs vs, es1)
    elif total < arity then
        let s2, given, es2 = spill es1 vs [] []
        let s3, v, es3 = etaTop cx es2 m n targs given (tyOf cx e.Id)
        (s @ s2 @ s3, v, es3)
    else (s, "default", fail es1 e.Pos "a call with more arguments than the function has parameters is not supported")

and zipArgs (args: Expr list) (vs: string list) : (Expr * string) list =
    match args, vs with
    | a :: ar, v :: vr -> (a, v) :: zipArgs ar vr
    | _ -> []

and emitNewCase (cx: Cx) (es: ES) (e: Expr) (u: string) (c: string) (n: int) (args: Expr list) : string list * string * ES =
    let t = tyOf cx e.Id
    let items = if n >= 2 then callArgs args else args
    let s, vs, es1 = emitArgs cx es items [] []
    if u = "option" then (s, "new " + csTy cx t + "(" + showList ", " vs + ")", es1)
    else (s, "((" + u + ")new " + u + c + "(" + showList ", " vs + "))", es1)

and emitPrim (cx: Cx) (es: ES) (e: Expr) (p: string) (args: Expr list) : string list * string * ES =
    let a = List.head args
    let ta = tyOf cx a.Id
    if p = "ignore" then
        let s, _, es1 = emit cx es a DDiscard
        (s, "", es1)
    else
        let s, v, es1 = emit cx es a DVal
        match p with
        | "not" -> (s, "(!" + v + ")", es1)
        | "isNull" -> (s, "(" + v + " == null)", es1)
        | "string" ->
            match ta with
            | TCon("string", []) -> (s, v, es1)
            | _ -> (s, "(\"\" + " + v + ")", es1)
        | "float32" -> (s, "((float)" + v + ")", es1)
        | "int" ->
            match ta with
            | TCon("string", []) -> (s, "int.Parse(" + v + ")", es1)
            | _ -> (s, "((int)" + v + ")", es1)
        | _ -> (s, "default", fail es1 e.Pos ("'" + p + "' has no C# form"))

// A C# constructor, method or indexer
and emitCall (cx: Cx) (es: ES) (e: Expr) (f: Expr) (key: string) (m: Member) (args: Expr list) : string list * string * ES =
    let t = tyOf cx e.Id
    let items = callArgs args
    let owner = csTy cx (TCon(key, []))
    if m.MName = ".ctor" then
        let pos = List.filter (fun (a: Expr) -> setterName cx.Env key a = "") items
        let named = List.filter (fun (a: Expr) -> setterName cx.Env key a <> "") items
        let s, vs, es1 = emitArgs cx es (pos @ List.map setterValue named) [] []
        let npos = List.length pos
        let sets = List.map (fun (p: string * string) -> fst p + " = " + snd p) (zip (List.map (setterName cx.Env key) named) (dropN npos vs))
        let init = if List.isEmpty sets then "" else " { " + showList ", " sets + " }"
        (s, "new " + csTy cx t + "(" + showList ", " (takeN npos vs) + ")" + init, es1)
    elif m.MStatic then
        let s, vs, es1 = emitArgs cx es items [] []
        (s, owner + "." + m.MName + "(" + showList ", " vs + ")", es1)
    else
        let recv =
            match f.K with
            | EDot(inner, _) -> inner
            | _ -> f
        let s, vs, es1 = emitArgs cx es (recv :: items) [] []
        if m.MExt <> "" then (s, m.MExt + "." + m.MName + "(" + showList ", " vs + ")", es1)
        else (s, List.head vs + "." + m.MName + "(" + showList ", " (List.tail vs) + ")", es1)

and setterValue (a: Expr) : Expr =
    match a.K with
    | EBin(_, _, v) -> v
    | _ -> a

and takeN (n: int) (xs: string list) : string list =
    match xs with
    | x :: rest -> if n = 0 then [] else x :: takeN (n - 1) rest
    | [] -> []

and dropN (n: int) (xs: string list) : string list =
    match xs with
    | _ :: rest -> if n = 0 then xs else dropN (n - 1) rest
    | [] -> []

// ---- declarations ----

let newES : ES = { N = 1; Used = Map.empty; Errs = [] }

let rec emitParams (cx: Cx) (es: ES) (pats: Pat list) (ts: Ty list) (names: string list) (decls: string list) (binds: string list) : string list * string list * string list * Cx * ES =
    match pats, ts with
    | p :: pr, t :: tr ->
        if isUnit t then emitParams cx es pr tr ("" :: names) decls binds
        else
            let name, b, cx1, es1 = lambdaParam cx es p t
            emitParams cx1 es1 pr tr (name :: names) ((csTy cx t + " " + name) :: decls) (binds @ b)
    | _ -> (List.rev names, List.rev decls, binds, cx, es)

let genericText (gen: int list) : string =
    if List.isEmpty gen then "" else "<" + showList ", " (List.map (fun (v: int) -> "T" + string v) gen) + ">"

let emitFunction (cx0: Cx) (m: string) (b: Bind) : string list * string list =
    let t = tyOf cx0 b.BId
    let gen = freeVars t
    let cxG = { cx0 with Gen = gen; Vars = Map.empty }
    let ps, ret = unfold (List.length b.BParams) t []
    let names, decls, binds, cx1, es1 = emitParams cxG newES b.BParams ps [] [] []
    let loops = not (hasFun b.BBody)
    let cx2 = { cx1 with Self = (if loops then m + "." + b.BName else ""); SelfParams = names }
    let body, _, es2 = emit cx2 es1 b.BBody DRet
    let all = binds @ body
    let looped = if List.exists (fun (s: string) -> s = "continue;") all then [ "while (true)"; "{" ] @ all @ [ "}" ] else all
    let head = "public static " + (if isUnit ret then "void" else csTy cxG ret) + " " + csId b.BName + genericText gen + "(" + showList ", " decls + ")"
    ([ head; "{" ] @ looped @ [ "}" ], es2.Errs)

let emitValue (cx0: Cx) (b: Bind) : string list * string list =
    let t = tyOf cx0 b.BId
    let cx = { cx0 with Gen = []; Vars = Map.empty; Self = "" }
    let s, v, es1 = emit cx newES b.BBody DVal
    let keyword = if b.BMutable then "public static " else "public static readonly "
    let name = csId b.BName
    if List.isEmpty s then ([ keyword + csTy cx t + " " + name + " = " + v + ";" ], es1.Errs)
    else
        let make = "make" + name
        ([ "static " + csTy cx t + " " + make + "()"; "{" ] @ s @ [ "return " + v + ";"; "}"; keyword + csTy cx t + " " + name + " = " + make + "();" ], es1.Errs)

let rec emitBinds (cx: Cx) (m: string) (binds: Bind list) (acc: string list) (errs: string list) : string list * string list =
    match binds with
    | [] -> (acc, errs)
    | b :: rest ->
        let lines, es = if List.isEmpty b.BParams then emitValue cx b else emitFunction cx m b
        emitBinds cx m rest (acc @ lines) (errs @ es)

let fieldDecl (cx: Cx) (f: string * Ty) : string = csTy cx (snd f) + " " + csId (fst f)

let rec emitCases (cx: Cx) (union: string) (cases: (string * (string * Ty) list) list) : string list =
    match cases with
    | [] -> []
    | (c, fields) :: rest ->
        ("public record " + union + c + "(" + showList ", " (List.map (fieldDecl cx) fields) + ") : " + union + ";") :: emitCases cx union rest

let rec emitTypes (cx: Cx) (defs: TypeDef list) : string list =
    match defs with
    | [] -> []
    | d :: rest ->
        let lines =
            match Map.tryFind d.TName cx.Env.Types with
            | Some(TIRecord fields) -> [ "public record " + d.TName + "(" + showList ", " (List.map (fieldDecl cx) fields) + ");" ]
            | Some(TIUnion cases) -> ("public interface " + d.TName + " { }") :: emitCases cx d.TName cases
            | None -> []
        lines @ emitTypes cx rest

// The declarations of one file: its types at the top level, its values and functions in a static class named after the module
let rec emitDecls (cx: Cx) (m: string) (decls: Decl list) (types: string list) (members: string list) (errs: string list) : string list * string list * string list =
    match decls with
    | [] -> (types, members, errs)
    | d :: rest ->
        match d with
        | DOpen _ -> emitDecls cx m rest types members errs
        | DType defs -> emitDecls cx m rest (types @ emitTypes cx defs) members errs
        | DLet binds ->
            let lines, es = emitBinds cx m binds [] []
            emitDecls cx m rest types (members @ lines) (errs @ es)

let rec emitFiles (cx: Cx) (files: File list) (acc: string list) (errs: string list) : string list * string list =
    match files with
    | [] -> (acc, errs)
    | f :: rest ->
        let types, members, es = emitDecls cx f.Module f.Decls [] [] []
        let prefixed = List.map (fun (e: string) -> f.Path + ":" + e) es
        emitFiles cx rest (acc @ types @ [ "public static class " + f.Module; "{" ] @ members @ [ "}" ]) (errs @ prefixed)

// The program's `main`, called the way a C# program starts
let rec entry (cx: Cx) (files: File list) : string list =
    match files with
    | [] -> []
    | f :: rest ->
        match Map.tryFind (f.Module + ".main") cx.Env.Vals with
        | Some(VTop(m, n, s, 1, _)) ->
            let call = if List.isEmpty s.Vars then m + ".main(new string[0]);" else m + ".main<int>(0);"
            [ "public static class Program"; "{"; "public static void Main()"; "{"; call; "}"; "}" ]
        | _ -> entry cx rest

let rec indent (lines: string list) (depth: int) (acc: string list) : string list =
    match lines with
    | [] -> List.rev acc
    | l :: rest ->
        let d = if l.StartsWith("}") then depth - 1 else depth
        let next = if l = "{" then d + 1 else d
        indent rest next ((pad d + l) :: acc)

and pad (d: int) : string = if d <= 0 then "" else "    " + pad (d - 1)

// The lines of a text, last first, in front of acc
let rec cutLines (b: Utf8Bytes) (start: int) (i: int) (acc: string list) : string list =
    if i >= b.Length then b.Slice(start, i - start).ToString() :: acc
    elif b.[i] = '\n'B then cutLines b (i + 1) (i + 1) (b.Slice(start, i - start).ToString() :: acc)
    else cutLines b start (i + 1) acc

let rec splitLines (lines: string list) (acc: string list) : string list =
    match lines with
    | [] -> List.rev acc
    | l :: rest -> splitLines rest (cutLines (Utf8Bytes(l)) 0 0 acc)

// Gives the C# text and what could not be written
let program (env: Env) (st: St) (files: File list) : string * string list =
    let cx =
        { Env = env
          Sub = st.Sub
          Tys = st.Tys
          Refs = st.Refs
          Vars = Map.empty
          Self = ""
          SelfParams = []
          Gen = [] }
    let lines, errs = emitFiles cx files [] []
    let all = splitLines (lines @ entry cx files) []
    (String.concat "\n" (indent all 0 []) + "\n", errs)
