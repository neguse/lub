// Type inference. The syntax tree is never changed: what inference learns of a node (its type, what its name means) goes into maps keyed by the node's Id,
// and every step gives a new state. Trying an overload is unifying against a state and keeping the result only if it worked.
module Infer

open Ast
open Typ
open Api

// What a name is bound to. The cases of the unions are in Env.Cases and every module sees them. VTop: module, name, scheme, how many parameters its definition has (0 for a value), mutable
type Val =
    | VLocal of Ty * bool
    | VTop of string * string * Scheme * int * bool
    | VCase of string * string * (string * Ty) list
    | VPrim of string * Scheme

type TypeInfo =
    | TIRecord of (string * Ty) list
    | TIUnion of (string * (string * Ty) list) list

// What a node means, for the pass that writes C#. RTop: module, name, type arguments, parameter count. RCall: type, member, how many arguments are positional
type Ref =
    | RLocal of string
    | RTop of string * string * Ty list * int
    | RCase of string * string * int
    | RPrim of string
    | RField of string
    | RStatic of string * Member
    | RProp of Member
    | RCall of string * Member * int
    | ROp of Member

type Env =
    { Vals: Map<string, Val>
      Cases: Map<string, Val>
      Types: Map<string, TypeInfo>
      FieldOwner: Map<string, string>
      Records: (string * string list) list
      Modules: Map<string, string list>
      Api: Map<string, CsType>
      Module: string }

type St =
    { Next: int
      Sub: Map<int, Ty>
      Errs: string list
      Tys: Map<int, Ty>
      Refs: Map<int, Ref>
      Defaults: Ty list
      TyVars: Map<string, Ty>
      File: string }

let fresh (st: St) : Ty * St = (TVar st.Next, { st with Next = st.Next + 1 })

let rec freshList (st: St) (n: int) (acc: Ty list) : Ty list * St =
    if n = 0 then (List.rev acc, st)
    else
        let t, st1 = fresh st
        freshList st1 (n - 1) (t :: acc)

let errorAt (st: St) (pos: Pos) (msg: string) : St =
    { st with Errs = (st.File + ":" + string pos.Line + ":" + string (pos.Col + 1) + ": " + msg) :: st.Errs }

// found is the type of what is written at pos, expected what its place asks for
let unifyAt (st: St) (pos: Pos) (found: Ty) (expected: Ty) : St =
    match unify st.Sub found expected with
    | Some s -> { st with Sub = s }
    | None -> errorAt st pos ("expected " + show (zonk st.Sub expected) + " but found " + show (zonk st.Sub found))

let setTy (st: St) (id: int) (t: Ty) : St = { st with Tys = Map.add id t st.Tys }

let setRef (st: St) (id: int) (r: Ref) : St = { st with Refs = Map.add id r st.Refs }

let rec freshVars (st: St) (vars: int list) (acc: (int * Ty) list) : (int * Ty) list * St =
    match vars with
    | [] -> (List.rev acc, st)
    | v :: rest ->
        let t, st1 = fresh st
        freshVars st1 rest ((v, t) :: acc)

let instantiate (st: St) (s: Scheme) : Ty * Ty list * St =
    let m, st1 = freshVars st s.Vars []
    (subst m s.Body, List.map (fun (p: int * Ty) -> snd p) m, st1)

let rec funTy (ps: Ty list) (r: Ty) : Ty =
    match ps with
    | [] -> r
    | p :: rest -> TFun(p, funTy rest r)

let rec tyOfExpr (st: St) (te: TyExpr) : Ty * St =
    match te with
    | TEVar name ->
        match Map.tryFind name st.TyVars with
        | Some t -> (t, st)
        | None ->
            let t, st1 = fresh st
            (t, { st1 with TyVars = Map.add name t st1.TyVars })
    | TEFun(a, b) ->
        let ta, st1 = tyOfExpr st a
        let tb, st2 = tyOfExpr st1 b
        (TFun(ta, tb), st2)
    | TETuple items ->
        let ts, st1 = tysOfExprs st items []
        (TTuple ts, st1)
    | TEName(name, args) ->
        let ts, st1 = tysOfExprs st args []
        (TCon(normName name, ts), st1)

and tysOfExprs (st: St) (items: TyExpr list) (acc: Ty list) : Ty list * St =
    match items with
    | [] -> (List.rev acc, st)
    | x :: rest ->
        let t, st1 = tyOfExpr st x
        tysOfExprs st1 rest (t :: acc)

let litTy (l: Lit) : Ty =
    match l with
    | LInt _ -> tInt
    | LFloat _ -> tFloat
    | LStr _ -> tString
    | LChar text -> if text.EndsWith("B") then tByte else tChar
    | LBool _ -> tBool
    | LUnit -> tUnit

// A union case as a function: no field is the value itself, several fields are one tuple
let caseTy (union: string) (fields: (string * Ty) list) : Ty =
    let u = TCon(union, [])
    match fields with
    | [] -> u
    | [ (_, t) ] -> TFun(t, u)
    | _ -> TFun(TTuple(List.map (fun (f: string * Ty) -> snd f) fields), u)

let inferName (env: Env) (st: St) (e: Expr) (key: string) : Ty * St =
    if key = "None" then
        let a, st1 = fresh st
        (tOption a, setRef st1 e.Id (RCase("option", "None", 0)))
    elif key = "Some" then
        let a, st1 = fresh st
        (TFun(a, tOption a), setRef st1 e.Id (RCase("option", "Some", 1)))
    else
        match Map.tryFind key env.Vals with
        | Some(VLocal(t, _)) -> (t, setRef st e.Id (RLocal key))
        | Some(VTop(m, n, s, arity, _)) ->
            let t, targs, st1 = instantiate st s
            (t, setRef st1 e.Id (RTop(m, n, targs, arity)))
        | Some(VCase(u, c, fields)) -> (caseTy u fields, setRef st e.Id (RCase(u, c, List.length fields)))
        | Some(VPrim(p, s)) ->
            let t, _, st1 = instantiate st s
            (t, setRef st1 e.Id (RPrim p))
        | None ->
            match Map.tryFind key env.Cases with
            | Some(VCase(u, c, fields)) -> (caseTy u fields, setRef st e.Id (RCase(u, c, List.length fields)))
            | _ ->
                let t, st1 = fresh st
                (t, errorAt st1 e.Pos ("unknown name '" + key + "'"))

// `Module.name` when that is what e says
let qualKey (env: Env) (e: Expr) : string =
    match e.K with
    | EDot(inner, n) ->
        match inner.K with
        | EVar m -> if Map.containsKey (m + "." + n) env.Vals && not (Map.containsKey m env.Vals) then m + "." + n else ""
        | _ -> ""
    | _ -> ""

// The C# type e names: "" when e is a value, "." when e is (so far) a namespace, else the name of the type
let rec typePath (env: Env) (e: Expr) : string =
    match e.K with
    | EVar n ->
        if Map.containsKey n env.Vals || Map.containsKey n env.Cases then ""
        elif Map.containsKey n env.Api then n
        else "."
    | EDot(inner, n) ->
        let p = typePath env inner
        if p = "" then ""
        elif p = "." then (if Map.containsKey n env.Api then n else ".")
        elif Map.containsKey (p + "." + n) env.Api then p + "." + n
        else ""
    | ETyApp(inner, _) -> typePath env inner
    | _ -> ""

let isType (p: string) : bool = p <> "" && p <> "."

let isMethod (m: Member) : bool =
    match m.MKind with
    | MMethod -> true
    | MCtor -> true
    | _ -> false

let membersNamed (env: Env) (key: string) (name: string) (isStatic: bool) : Member list =
    match Map.tryFind key env.Api with
    | Some t -> List.filter (fun (m: Member) -> m.MName = name && m.MStatic = isStatic) t.CsMembers
    | None -> []

let methodsNamed (env: Env) (key: string) (name: string) (isStatic: bool) : Member list =
    List.filter isMethod (membersNamed env key name isStatic)

let opsOf (env: Env) (key: string) (op: string) (arity: int) : Member list =
    match Map.tryFind key env.Api with
    | Some t -> List.filter (fun (m: Member) -> m.MOp = op && List.length m.MParams = arity) t.CsMembers
    | None -> []

let apiKey (t: Ty) : string =
    match t with
    | TCon(n, _) -> n
    | _ -> ""

// The arguments of a C# call as written: `f()` has none, `f(a, b)` has two
let callArgs (args: Expr list) : Expr list =
    match args with
    | [ a ] ->
        match a.K with
        | ELit LUnit -> []
        | ETuple items -> items
        | _ -> [ a ]
    | _ -> args

// `Name = value` among the arguments of a constructor sets a member of the new object
let setterName (env: Env) (key: string) (a: Expr) : string =
    match a.K with
    | EBin("=", l, _) ->
        match l.K with
        | EVar n -> if List.exists (fun (m: Member) -> m.MSettable && not (isMethod m)) (membersNamed env key n false) then n else ""
        | _ -> ""
    | _ -> ""

let rec tryParams (sub: Map<int, Ty>) (ps: Ty list) (args: Ty list) : Map<int, Ty> option =
    match ps, args with
    | _, [] -> Some sub
    | p :: pr, a :: ar ->
        match repr sub p with
        | TCon("obj", []) -> tryParams sub pr ar
        | _ ->
            match unify sub p a with
            | Some s -> tryParams s pr ar
            | None -> None
    | [], _ -> None

// The first member whose parameters take the arguments, with its result type and the state after choosing it
let rec pickOverload (st: St) (cands: Member list) (recv: Ty option) (args: Ty list) : (Member * Ty * St) option =
    match cands with
    | [] -> None
    | m :: rest ->
        let n = List.length args
        if n < m.MRequired || n > List.length m.MParams then pickOverload st rest recv args
        else
            let inst, st1 = freshVars st m.MVars []
            let sub0 =
                match recv with
                | Some r -> unify st1.Sub (subst inst m.MRecv) r
                | None -> Some st1.Sub
            let sub1 =
                match sub0 with
                | Some s -> tryParams s (List.map (subst inst) m.MParams) args
                | None -> None
            match sub1 with
            | Some s -> Some(m, subst inst m.MRet, { st1 with Sub = s })
            | None -> pickOverload st rest recv args

let defaultCtor (key: string) : Member =
    { MName = ".ctor"
      MKind = MCtor
      MStatic = false
      MVars = []
      MRecv = TCon(key, [])
      MParams = []
      MRet = TCon(key, [])
      MSettable = false
      MOp = ""
      MRequired = 0
      MExt = "" }

let rec findField (fields: (string * Ty) list) (name: string) : Ty option =
    match fields with
    | [] -> None
    | (n, t) :: rest -> if n = name then Some t else findField rest name

// The record type that has exactly these fields
let rec findRecord (records: (string * string list) list) (names: string list) : string option =
    match records with
    | [] -> None
    | (r, fs) :: rest ->
        if List.length fs = List.length names && List.forall (fun (n: string) -> List.exists (fun (f: string) -> f = n) fs) names then Some r
        else findRecord rest names

let bindLocal (env: Env) (name: string) (t: Ty) : Env = { env with Vals = Map.add name (VLocal(t, false)) env.Vals }

let rec inferPat (env: Env) (st: St) (p: Pat) (t: Ty) (pos: Pos) : Env * St =
    match p with
    | PWild -> (env, st)
    | PVar x -> (bindLocal env x t, st)
    | PLit l -> (env, unifyAt st pos (litTy l) t)
    | PTuple items ->
        let ts, st1 = freshList st (List.length items) []
        inferPats env (unifyAt st1 pos (TTuple ts) t) items ts pos
    | PCons(h, tl) ->
        let a, st1 = fresh st
        let env1, st2 = inferPat env (unifyAt st1 pos (tList a) t) h a pos
        inferPat env1 st2 tl (tList a) pos
    | PNil ->
        let a, st1 = fresh st
        (env, unifyAt st1 pos (tList a) t)
    | PAnnot(inner, te) ->
        let ta, st1 = tyOfExpr st te
        inferPat env (unifyAt st1 pos ta t) inner t pos
    | POr(a, b) ->
        let env1, st1 = inferPat env st a t pos
        inferPat env1 st1 b t pos
    | PCase(name, args) -> inferCasePat env st name args t pos

and inferPats (env: Env) (st: St) (ps: Pat list) (ts: Ty list) (pos: Pos) : Env * St =
    match ps, ts with
    | p :: pr, t :: tr ->
        let env1, st1 = inferPat env st p t pos
        inferPats env1 st1 pr tr pos
    | _ -> (env, st)

and inferCasePat (env: Env) (st: St) (name: string) (args: Pat list) (t: Ty) (pos: Pos) : Env * St =
    if name = "None" then
        let a, st1 = fresh st
        (env, unifyAt st1 pos (tOption a) t)
    elif name = "Some" then
        let a, st1 = fresh st
        let st2 = unifyAt st1 pos (tOption a) t
        match args with
        | [ one ] -> inferPat env st2 one a pos
        | _ -> inferPat env st2 (PTuple args) a pos
    else
        match Map.tryFind name env.Cases with
        | Some(VCase(u, _, fields)) ->
            let st1 = unifyAt st pos (TCon(u, [])) t
            let fts = List.map (fun (f: string * Ty) -> snd f) fields
            if List.length args = List.length fts then inferPats env st1 args fts pos
            elif List.length fts = 1 then inferPat env st1 (PTuple args) (List.head fts) pos
            else
                match args with
                | [ PWild ] -> (env, st1)
                | _ -> (env, errorAt st1 pos ("case '" + name + "' has " + string (List.length fts) + " fields"))
        | _ -> (env, errorAt st pos ("unknown case '" + name + "'"))

let rec infer (env: Env) (st: St) (e: Expr) : Ty * St =
    let t, st1 = inferK env st e
    (t, setTy st1 e.Id t)

and inferK (env: Env) (st: St) (e: Expr) : Ty * St =
    match e.K with
    | ELit l -> (litTy l, st)
    | EVar name -> inferName env st e name
    | EDot(inner, name) -> inferDot env st e inner name
    | ETyApp(_, _) ->
        let t, st1 = fresh st
        (t, errorAt st1 e.Pos "type arguments are only written on a constructor")
    | EApp(f, args) -> inferApp env st e f args
    | ETuple items ->
        let ts, st1 = inferAll env st items []
        (TTuple ts, st1)
    | EList items ->
        let a, st1 = fresh st
        (tList a, inferElems env st1 items a)
    | EArray items ->
        let a, st1 = fresh st
        (TCon("array", [ a ]), inferElems env st1 items a)
    | ERecord fields -> inferRecord env st e fields
    | EWith(src, fields) -> inferWith env st e src fields
    | EIf(c, a, None) ->
        let tc, st1 = infer env st c
        let ta, st2 = infer env (unifyAt st1 c.Pos tc tBool) a
        (tUnit, unifyAt st2 a.Pos ta tUnit)
    | EIf(c, a, Some b) ->
        let tc, st1 = infer env st c
        let ta, st2 = infer env (unifyAt st1 c.Pos tc tBool) a
        let tb, st3 = infer env st2 b
        (ta, unifyAt st3 b.Pos tb ta)
    | EMatch(s, arms) ->
        let ts, st1 = infer env st s
        let r, st2 = fresh st1
        (r, inferArms env st2 arms ts r s.Pos)
    | ELet(b, body) ->
        let env1, st1 = inferBind env st b
        infer env1 st1 body
    | EFun(pats, body) -> inferFun env st pats body None None
    | ESeq(a, b) ->
        let _, st1 = infer env st a
        infer env st1 b
    | EBin(op, a, b) -> inferBin env st e op a b
    | ENeg a ->
        let ta, st1 = infer env st a
        let ops = opsOf env (apiKey (repr st1.Sub ta)) "-" 1
        if List.isEmpty ops then (ta, { st1 with Defaults = ta :: st1.Defaults })
        else
            match pickOverload st1 ops None [ ta ] with
            | Some(m, ret, st2) -> (ret, setRef st2 e.Id (ROp m))
            | None -> (ta, errorAt st1 e.Pos "no such operator")
    | EAssign(target, v) ->
        let tt, st1 = infer env st target
        let tv, st2 = infer env st1 v
        (tUnit, unifyAt st2 v.Pos tv tt)
    | EAnnot(inner, te) ->
        let ti, st1 = infer env st inner
        let ta, st2 = tyOfExpr st1 te
        (ta, unifyAt st2 inner.Pos ti ta)
    | EIndex(a, i) ->
        let ta, st1 = infer env st a
        let ti, st2 = infer env st1 i
        let key = apiKey (repr st2.Sub ta)
        match pickOverload st2 (methodsNamed env key "Item" false) (Some ta) [ ti ] with
        | Some(m, ret, st3) -> (ret, setRef st3 e.Id (RCall(key, m, 1)))
        | None ->
            let t, st3 = fresh st2
            (t, errorAt st3 e.Pos ("'" + show (zonk st2.Sub ta) + "' has no index"))
    | EError -> fresh st

and inferAll (env: Env) (st: St) (items: Expr list) (acc: Ty list) : Ty list * St =
    match items with
    | [] -> (List.rev acc, st)
    | x :: rest ->
        let t, st1 = infer env st x
        inferAll env st1 rest (t :: acc)

and inferElems (env: Env) (st: St) (items: Expr list) (a: Ty) : St =
    match items with
    | [] -> st
    | x :: rest ->
        let t, st1 = infer env st x
        inferElems env (unifyAt st1 x.Pos t a) rest a

and inferDot (env: Env) (st: St) (e: Expr) (inner: Expr) (name: string) : Ty * St =
    let q = qualKey env e
    if q <> "" then inferName env st e q
    else
        let ip = typePath env inner
        if ip = "." then
            let t, st1 = fresh st
            (t, errorAt st1 e.Pos ("unknown name '" + name + "'"))
        elif ip <> "" then
            match List.filter (fun (m: Member) -> not (isMethod m)) (membersNamed env ip name true) with
            | m :: _ -> (m.MRet, setRef st e.Id (RStatic(ip, m)))
            | [] ->
                let t, st1 = fresh st
                (t, errorAt st1 e.Pos ("'" + ip + "' has no static member '" + name + "'"))
        else
            let t, st1 = infer env st inner
            inferMember env st1 e t name

// The member `name` read on a value of type t
and inferMember (env: Env) (st: St) (e: Expr) (t: Ty) (name: string) : Ty * St =
    match repr st.Sub t with
    | TCon(n, _) ->
        match Map.tryFind n env.Types with
        | Some(TIRecord fields) ->
            match findField fields name with
            | Some ft -> (ft, setRef st e.Id (RField n))
            | None ->
                let r, st1 = fresh st
                (r, errorAt st1 e.Pos ("record '" + n + "' has no field '" + name + "'"))
        | _ ->
            match List.filter (fun (m: Member) -> not (isMethod m)) (membersNamed env n name false) with
            | m :: _ ->
                let inst, st1 = freshVars st m.MVars []
                let st2 = unifyAt st1 e.Pos t (subst inst m.MRecv)
                (subst inst m.MRet, setRef st2 e.Id (RProp m))
            | [] ->
                let r, st1 = fresh st
                (r, errorAt st1 e.Pos ("'" + n + "' has no member '" + name + "'"))
    | TVar _ ->
        match Map.tryFind name env.FieldOwner with
        | Some owner -> inferMember env (unifyAt st e.Pos t (TCon(owner, []))) e t name
        | None ->
            let r, st1 = fresh st
            (r, errorAt st1 e.Pos ("the type of the object is not known here; write its type where it is bound"))
    | other ->
        let r, st1 = fresh st
        (r, errorAt st1 e.Pos ("'" + show other + "' has no member '" + name + "'"))

and inferApp (env: Env) (st: St) (e: Expr) (f: Expr) (args: Expr list) : Ty * St =
    let tp = if qualKey env f <> "" then "" else typePath env f
    if isType tp then inferCtor env st e f tp args
    else
        match f.K with
        | EDot(inner, name) ->
            if qualKey env f <> "" then inferCurried env st f args
            else
                let ip = typePath env inner
                if isType ip then
                    if List.isEmpty (methodsNamed env ip name true) then inferCurried env st f args
                    else inferCall env st e ip name None args
                elif ip = "." then inferCurried env st f args
                else
                    let t, st1 = infer env st inner
                    let key = apiKey (repr st1.Sub t)
                    if List.isEmpty (methodsNamed env key name false) then
                        let tf, st2 = inferMember env st1 f t name
                        inferArgs env (setTy st2 f.Id tf) tf args
                    else inferCall env st1 e key name (Some t) args
        | _ -> inferCurried env st f args

and inferCurried (env: Env) (st: St) (f: Expr) (args: Expr list) : Ty * St =
    let tf, st1 = infer env st f
    inferArgs env st1 tf args

and inferArgs (env: Env) (st: St) (tf: Ty) (args: Expr list) : Ty * St =
    match args with
    | [] -> (tf, st)
    | a :: rest ->
        match repr st.Sub tf with
        | TFun(p, r) ->
            let ta, st1 = inferExpect env st a p
            inferArgs env (unifyAt st1 a.Pos ta p) r rest
        | _ ->
            let ta, st1 = infer env st a
            let r, st2 = fresh st1
            inferArgs env (unifyAt st2 a.Pos tf (TFun(ta, r))) r rest

// A function written where a function type is expected takes its parameter types from that type before its body is read
and inferExpect (env: Env) (st: St) (e: Expr) (expected: Ty) : Ty * St =
    match e.K with
    | EFun(pats, body) ->
        let t, st1 = inferFun env st pats body None (Some expected)
        (t, setTy st1 e.Id t)
    | _ -> infer env st e

and inferFun (env: Env) (st: St) (pats: Pat list) (body: Expr) (ret: TyExpr option) (hint: Ty option) : Ty * St =
    let ps, st1 = freshList st (List.length pats) []
    let r, st2 = fresh st1
    let skeleton = funTy ps r
    let st3 =
        match hint with
        | Some h ->
            match unify st2.Sub skeleton h with
            | Some s -> { st2 with Sub = s }
            | None -> st2
        | None -> st2
    let env1, st4 = inferPats env st3 pats ps body.Pos
    let st5 =
        match ret with
        | Some te ->
            let ta, s = tyOfExpr st4 te
            unifyAt s body.Pos ta r
        | None -> st4
    let tb, st6 = infer env1 st5 body
    (skeleton, unifyAt st6 body.Pos tb r)

and inferCall (env: Env) (st: St) (e: Expr) (key: string) (name: string) (recv: Ty option) (args: Expr list) : Ty * St =
    let items = callArgs args
    let argTs, st1 = inferAll env st items []
    let isStatic =
        match recv with
        | Some _ -> false
        | None -> true
    match pickOverload st1 (methodsNamed env key name isStatic) recv argTs with
    | Some(m, ret, st2) -> (ret, setRef st2 e.Id (RCall(key, m, List.length items)))
    | None ->
        let t, st2 = fresh st1
        let shown = showList ", " (List.map (fun (a: Ty) -> show (zonk st1.Sub a)) argTs)
        (t, errorAt st2 e.Pos ("no overload of '" + key + "." + name + "' takes (" + shown + ")"))

and inferCtor (env: Env) (st: St) (e: Expr) (f: Expr) (key: string) (args: Expr list) : Ty * St =
    let items = callArgs args
    let pos = List.filter (fun (a: Expr) -> setterName env key a = "") items
    let named = List.filter (fun (a: Expr) -> setterName env key a <> "") items
    let argTs, st1 = inferAll env st pos []
    let picked =
        match pickOverload st1 (methodsNamed env key ".ctor" false) None argTs with
        | Some found -> Some found
        | None -> if List.isEmpty pos then Some(defaultCtor key, TCon(key, []), st1) else None
    match picked with
    | Some(m, ret, st2) ->
        let st3 =
            match f.K with
            | ETyApp(_, tes) ->
                let ts, s = tysOfExprs st2 tes []
                unifyAt s e.Pos ret (TCon(key, ts))
            | _ -> st2
        (ret, setRef (inferSetters env st3 key named) e.Id (RCall(key, m, List.length pos)))
    | None ->
        let t, st2 = fresh st1
        (t, errorAt st2 e.Pos ("no constructor of '" + key + "' takes these arguments"))

and inferSetters (env: Env) (st: St) (key: string) (named: Expr list) : St =
    match named with
    | [] -> st
    | a :: rest ->
        match a.K with
        | EBin(_, _, v) ->
            let tv, st1 = infer env st v
            match membersNamed env key (setterName env key a) false with
            | m :: _ -> inferSetters env (unifyAt st1 v.Pos tv m.MRet) key rest
            | [] -> inferSetters env st1 key rest
        | _ -> inferSetters env st key rest

and inferBin (env: Env) (st: St) (e: Expr) (op: string) (a: Expr) (b: Expr) : Ty * St =
    if op = "|>" then
        let ta, st1 = infer env st a
        let r, st2 = fresh st1
        let tb, st3 = inferExpect env st2 b (TFun(ta, r))
        (r, unifyAt st3 b.Pos tb (TFun(ta, r)))
    else
        let ta, st1 = infer env st a
        let tb, st2 = infer env st1 b
        match op with
        | "&&" | "||" -> (tBool, unifyAt (unifyAt st2 a.Pos ta tBool) b.Pos tb tBool)
        | "::" -> (tb, unifyAt st2 e.Pos tb (tList ta))
        | "@" ->
            let x, st3 = fresh st2
            (ta, unifyAt (unifyAt st3 a.Pos ta (tList x)) b.Pos tb ta)
        | "=" | "<>" | "<" | ">" | "<=" | ">=" -> (tBool, unifyAt st2 b.Pos tb ta)
        | _ ->
            let ops = opsOf env (apiKey (repr st2.Sub ta)) op 2 @ opsOf env (apiKey (repr st2.Sub tb)) op 2
            if List.isEmpty ops then
                let st3 = unifyAt st2 b.Pos tb ta
                (ta, { st3 with Defaults = ta :: st3.Defaults })
            else
                match pickOverload st2 ops None [ ta; tb ] with
                | Some(m, ret, st3) -> (ret, setRef st3 e.Id (ROp m))
                | None ->
                    let t, st3 = fresh st2
                    (t, errorAt st3 e.Pos ("no operator '" + op + "' takes (" + show (zonk st2.Sub ta) + ", " + show (zonk st2.Sub tb) + ")"))

and inferBind (env: Env) (st: St) (b: Bind) : Env * St =
    if List.isEmpty b.BParams then
        let tv, st1 = infer env st b.BBody
        let st2 =
            match b.BRet with
            | Some te ->
                let ta, s = tyOfExpr st1 te
                unifyAt s b.BBody.Pos tv ta
            | None -> st1
        let env1, st3 = inferPat env st2 b.BPat tv b.BPos
        (env1, setTy st3 b.BId tv)
    else
        let self, st1 = fresh st
        let envR = if b.BRec then bindLocal env b.BName self else env
        let tf, st2 = inferFun envR st1 b.BParams b.BBody b.BRet None
        (bindLocal env b.BName tf, setTy (unifyAt st2 b.BPos tf self) b.BId tf)

and inferArms (env: Env) (st: St) (arms: Arm list) (ts: Ty) (r: Ty) (pos: Pos) : St =
    match arms with
    | [] -> st
    | arm :: rest ->
        let env1, st1 = inferPat env st arm.APat ts pos
        let st2 =
            match arm.AGuard with
            | Some g ->
                let tg, s = infer env1 st1 g
                unifyAt s g.Pos tg tBool
            | None -> st1
        let tb, st3 = infer env1 st2 arm.ABody
        inferArms env (unifyAt st3 arm.ABody.Pos tb r) rest ts r pos

and inferFields (env: Env) (st: St) (fields: Field list) (decl: (string * Ty) list) : St =
    match fields with
    | [] -> st
    | f :: rest ->
        let tv, st1 = infer env st f.FValue
        match findField decl f.FName with
        | Some ft -> inferFields env (unifyAt st1 f.FValue.Pos tv ft) rest decl
        | None -> inferFields env (errorAt st1 f.FValue.Pos ("no field '" + f.FName + "'")) rest decl

and inferRecord (env: Env) (st: St) (e: Expr) (fields: Field list) : Ty * St =
    let names = List.map (fun (f: Field) -> f.FName) fields
    match findRecord env.Records names with
    | Some rname ->
        match Map.tryFind rname env.Types with
        | Some(TIRecord decl) -> (TCon(rname, []), inferFields env st fields decl)
        | _ -> (TCon(rname, []), st)
    | None ->
        let t, st1 = fresh st
        (t, errorAt st1 e.Pos "no record type has exactly these fields")

and inferWith (env: Env) (st: St) (e: Expr) (src: Expr) (fields: Field list) : Ty * St =
    let ts, st1 = infer env st src
    let first = List.head fields
    let st2 =
        match repr st1.Sub ts with
        | TVar _ ->
            match Map.tryFind first.FName env.FieldOwner with
            | Some owner -> unifyAt st1 e.Pos ts (TCon(owner, []))
            | None -> st1
        | _ -> st1
    match repr st2.Sub ts with
    | TCon(n, _) ->
        match Map.tryFind n env.Types with
        | Some(TIRecord decl) -> (ts, inferFields env st2 fields decl)
        | _ -> (ts, errorAt st2 e.Pos ("'" + n + "' is not a record"))
    | _ -> (ts, errorAt st2 e.Pos "the type of the record is not known here")

// ---- declarations ----

let rec fieldTys (st: St) (fields: (string * TyExpr) list) (acc: (string * Ty) list) : (string * Ty) list * St =
    match fields with
    | [] -> (List.rev acc, st)
    | (n, te) :: rest ->
        let t, st1 = tyOfExpr st te
        fieldTys st1 rest ((n, t) :: acc)

let rec addOwners (owner: string) (fields: (string * Ty) list) (m: Map<string, string>) : Map<string, string> =
    match fields with
    | [] -> m
    | (n, _) :: rest -> addOwners owner rest (Map.add n owner m)

let rec declareCases (union: string) (cases: UnionCase list) (env: Env) (st: St) (acc: (string * (string * Ty) list) list) : Env * St =
    match cases with
    | [] -> ({ env with Types = Map.add union (TIUnion(List.rev acc)) env.Types }, st)
    | c :: rest ->
        let fs, st1 = fieldTys st c.CFields []
        let env1 = { env with Cases = Map.add c.CName (VCase(union, c.CName, fs)) env.Cases }
        declareCases union rest env1 st1 ((c.CName, fs) :: acc)

let rec declareTypes (env: Env) (st: St) (defs: TypeDef list) : Env * St =
    match defs with
    | [] -> (env, st)
    | d :: rest ->
        let st0 = { st with TyVars = Map.empty }
        match d.TBody with
        | TRecord fields ->
            let fs, st1 = fieldTys st0 fields []
            let names = List.map (fun (f: string * Ty) -> fst f) fs
            let env1 =
                { env with
                    Types = Map.add d.TName (TIRecord fs) env.Types
                    FieldOwner = addOwners d.TName fs env.FieldOwner
                    Records = (d.TName, names) :: env.Records }
            declareTypes env1 st1 rest
        | TUnion cases ->
            let env1, st1 = declareCases d.TName cases env st0 []
            declareTypes env1 st1 rest

let addTop (env: Env) (name: string) (v: Val) : Env =
    let known =
        match Map.tryFind env.Module env.Modules with
        | Some names -> names
        | None -> []
    { env with
        Vals = Map.add name v (Map.add (env.Module + "." + name) v env.Vals)
        Modules = Map.add env.Module (name :: known) env.Modules }

let rec preBind (env: Env) (st: St) (binds: Bind list) : Env * St =
    match binds with
    | [] -> (env, st)
    | b :: rest ->
        let t, st1 = fresh st
        preBind (addTop env b.BName (VTop(env.Module, b.BName, mono t, List.length b.BParams, false))) (setTy st1 b.BId t) rest

let rec inferTopFns (env: Env) (st: St) (binds: Bind list) : St =
    match binds with
    | [] -> st
    | b :: rest ->
        let tf, st1 = inferFun env st b.BParams b.BBody b.BRet None
        match Map.tryFind b.BId st1.Tys with
        | Some self -> inferTopFns env (unifyAt st1 b.BPos tf self) rest
        | None -> inferTopFns env st1 rest

// An operand that nothing gave a type is an int
let rec applyDefaults (st: St) (pending: Ty list) : St =
    match pending with
    | [] -> { st with Defaults = [] }
    | t :: rest ->
        match repr st.Sub t with
        | TVar v -> applyDefaults { st with Sub = Map.add v tInt st.Sub } rest
        | _ -> applyDefaults st rest

let rec generalize (env: Env) (st: St) (binds: Bind list) : Env * St =
    match binds with
    | [] -> (env, st)
    | b :: rest ->
        match Map.tryFind b.BId st.Tys with
        | Some t ->
            let tz = zonk st.Sub t
            let v = VTop(env.Module, b.BName, { Vars = freeVars tz; Body = tz }, List.length b.BParams, b.BMutable)
            generalize (addTop env b.BName v) (setTy st b.BId tz) rest
        | None -> generalize env st rest

let inferTop (env: Env) (st: St) (binds: Bind list) : Env * St =
    let st0 = { st with TyVars = Map.empty; Defaults = [] }
    let first = List.head binds
    if List.isEmpty first.BParams then
        let tv, st1 = infer env st0 first.BBody
        let st2 =
            match first.BRet with
            | Some te ->
                let ta, s = tyOfExpr st1 te
                unifyAt s first.BBody.Pos tv ta
            | None -> st1
        let st3 = applyDefaults st2 st2.Defaults
        let st4 = if first.BName = "" then errorAt st3 first.BPos "a value of a module is bound to a name" else st3
        generalize env (setTy st4 first.BId tv) binds
    else
        let env1, st1 = preBind env st0 binds
        let st2 = inferTopFns env1 st1 binds
        generalize env (applyDefaults st2 st2.Defaults) binds

let openModule (env: Env) (m: string) : Env =
    match Map.tryFind m env.Modules with
    | Some names ->
        let add (vals: Map<string, Val>) (n: string) : Map<string, Val> =
            match Map.tryFind (m + "." + n) vals with
            | Some v -> Map.add n v vals
            | None -> vals
        { env with Vals = List.fold add env.Vals names }
    | None -> env

let rec inferDecls (env: Env) (st: St) (decls: Decl list) : Env * St =
    match decls with
    | [] -> (env, st)
    | d :: rest ->
        match d with
        | DOpen m -> inferDecls (openModule env m) st rest
        | DType defs ->
            let env1, st1 = declareTypes env st defs
            inferDecls env1 st1 rest
        | DLet binds ->
            let env1, st1 = inferTop env st binds
            inferDecls env1 st1 rest

// The names a module binds are visible without the module's name only inside it and where it is opened
let closeModule (env: Env) (vals: Map<string, Val>) : Env =
    match Map.tryFind env.Module env.Modules with
    | Some names ->
        let keep (acc: Map<string, Val>) (n: string) : Map<string, Val> =
            match Map.tryFind (env.Module + "." + n) env.Vals with
            | Some v -> Map.add (env.Module + "." + n) v acc
            | None -> acc
        { env with Vals = List.fold keep vals names }
    | None -> { env with Vals = vals }

let inferFile (env: Env) (st: St) (file: File) : Env * St =
    let env1, st1 = inferDecls { env with Module = file.Module } { st with File = file.Path } file.Decls
    (closeModule env1 env.Vals, st1)

// ---- the library an F# program names without declaring it ----

let prelude : (string * int * string) list =
    [ ("List.rev", 1, "'a list -> 'a list")
      ("List.map", 2, "('a -> 'b) -> 'a list -> 'b list")
      ("List.iter", 2, "('a -> unit) -> 'a list -> unit")
      ("List.fold", 3, "('s -> 'a -> 's) -> 's -> 'a list -> 's")
      ("List.filter", 2, "('a -> bool) -> 'a list -> 'a list")
      ("List.exists", 2, "('a -> bool) -> 'a list -> bool")
      ("List.forall", 2, "('a -> bool) -> 'a list -> bool")
      ("List.length", 1, "'a list -> int")
      ("List.isEmpty", 1, "'a list -> bool")
      ("List.head", 1, "'a list -> 'a")
      ("List.tail", 1, "'a list -> 'a list")
      ("List.append", 2, "'a list -> 'a list -> 'a list")
      ("List.collect", 2, "('a -> 'b list) -> 'a list -> 'b list")
      ("List.item", 2, "int -> 'a list -> 'a")
      ("List.ofSeq", 1, "List<'a> -> 'a list")
      ("List.tryFind", 2, "('a -> bool) -> 'a list -> 'a option")
      ("Map.empty", 0, "Map<'k, 'v>")
      ("Map.add", 3, "'k -> 'v -> Map<'k, 'v> -> Map<'k, 'v>")
      ("Map.tryFind", 2, "'k -> Map<'k, 'v> -> 'v option")
      ("Map.containsKey", 2, "'k -> Map<'k, 'v> -> bool")
      ("String.concat", 2, "string -> string list -> string")
      ("Core.fst", 1, "'a * 'b -> 'a")
      ("Core.snd", 1, "'a * 'b -> 'b")
      ("ignore", 1, "'a -> unit")
      ("string", 1, "'a -> string")
      ("not", 1, "bool -> bool")
      ("isNull", 1, "'a -> bool")
      ("int", 1, "'a -> int")
      ("float32", 1, "'a -> float32") ]

let rec splitDot (b: TinySystem.Text.Utf8Bytes) (i: int) : int =
    if i >= b.Length then -1
    elif b.[i] = '.'B then i
    else splitDot b (i + 1)

let rec addPrelude (rows: (string * int * string) list) (vals: Map<string, Val>) (next: int) : Map<string, Val> * int =
    match rows with
    | [] -> (vals, next)
    | (key, arity, sigText) :: rest ->
        let te = Parse.parseTyText sigText
        let names, next1 = addNames te [] next
        let t = tyOfSig names te
        let s = { Vars = freeVars t; Body = t }
        let b = TinySystem.Text.Utf8Bytes(key)
        let dot = splitDot b 0
        if dot < 0 then addPrelude rest (Map.add key (VPrim(key, s)) vals) next1
        else
            let m = b.Slice(0, dot).ToString()
            let n = b.Slice(dot + 1, b.Length - dot - 1).ToString()
            let v = VTop(m, n, s, arity, false)
            let vals1 = Map.add key v vals
            addPrelude rest (if m = "Core" then Map.add n v vals1 else vals1) next1

let start (api: Map<string, CsType>) (next: int) : Env * St =
    let vals, next1 = addPrelude prelude Map.empty next
    let env =
        { Vals = vals
          Cases = Map.empty
          Types = Map.empty
          FieldOwner = Map.empty
          Records = []
          Modules = Map.empty
          Api = api
          Module = "" }
    let st =
        { Next = next1
          Sub = Map.empty
          Errs = []
          Tys = Map.empty
          Refs = Map.empty
          Defaults = []
          TyVars = Map.empty
          File = "" }
    (env, st)
