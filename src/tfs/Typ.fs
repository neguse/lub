// Types and unification. A substitution is a map from a type variable to what it stands for; unifying gives a new map and changes nothing.
module Typ

type Ty =
    | TCon of string * Ty list
    | TFun of Ty * Ty
    | TTuple of Ty list
    | TVar of int

// Vars: the variables of Body that each use replaces with new ones
type Scheme = { Vars: int list; Body: Ty }

let tInt : Ty = TCon("int", [])
let tFloat : Ty = TCon("float32", [])
let tBool : Ty = TCon("bool", [])
let tString : Ty = TCon("string", [])
let tChar : Ty = TCon("char", [])
let tByte : Ty = TCon("byte", [])
let tUnit : Ty = TCon("unit", [])
let tObj : Ty = TCon("obj", [])

let tList (t: Ty) : Ty = TCon("list", [ t ])

let tOption (t: Ty) : Ty = TCon("option", [ t ])

let mono (t: Ty) : Scheme = { Vars = []; Body = t }

let rec repr (sub: Map<int, Ty>) (t: Ty) : Ty =
    match t with
    | TVar v ->
        match Map.tryFind v sub with
        | Some u -> repr sub u
        | None -> t
    | _ -> t

let rec zonk (sub: Map<int, Ty>) (t: Ty) : Ty =
    match repr sub t with
    | TCon(n, args) -> TCon(n, List.map (zonk sub) args)
    | TFun(a, b) -> TFun(zonk sub a, zonk sub b)
    | TTuple items -> TTuple(List.map (zonk sub) items)
    | TVar v -> TVar v

let rec occurs (sub: Map<int, Ty>) (v: int) (t: Ty) : bool =
    match repr sub t with
    | TVar w -> v = w
    | TCon(_, args) -> List.exists (occurs sub v) args
    | TFun(a, b) -> occurs sub v a || occurs sub v b
    | TTuple items -> List.exists (occurs sub v) items

// The substitution under which a and b are the same type; None when there is none
let rec unify (sub: Map<int, Ty>) (a: Ty) (b: Ty) : Map<int, Ty> option =
    let ra = repr sub a
    let rb = repr sub b
    match ra, rb with
    | TVar v, TVar w -> if v = w then Some sub else Some(Map.add v rb sub)
    | TVar v, _ -> if occurs sub v rb then None else Some(Map.add v rb sub)
    | _, TVar w -> if occurs sub w ra then None else Some(Map.add w ra sub)
    | TCon(n, xs), TCon(m, ys) -> if n = m then unifyAll sub xs ys else None
    | TFun(a1, b1), TFun(a2, b2) ->
        match unify sub a1 a2 with
        | Some s -> unify s b1 b2
        | None -> None
    | TTuple xs, TTuple ys -> unifyAll sub xs ys
    | _ -> None

and unifyAll (sub: Map<int, Ty>) (xs: Ty list) (ys: Ty list) : Map<int, Ty> option =
    match xs, ys with
    | [], [] -> Some sub
    | x :: xr, y :: yr ->
        match unify sub x y with
        | Some s -> unifyAll s xr yr
        | None -> None
    | _ -> None

let rec lookupVar (m: (int * Ty) list) (v: int) (other: Ty) : Ty =
    match m with
    | [] -> other
    | (w, t) :: rest -> if v = w then t else lookupVar rest v other

let rec subst (m: (int * Ty) list) (t: Ty) : Ty =
    match t with
    | TVar v -> lookupVar m v t
    | TCon(n, args) -> TCon(n, List.map (subst m) args)
    | TFun(a, b) -> TFun(subst m a, subst m b)
    | TTuple items -> TTuple(List.map (subst m) items)

let rec addFree (acc: int list) (t: Ty) : int list =
    match t with
    | TVar v -> if List.exists (fun w -> w = v) acc then acc else v :: acc
    | TCon(_, args) -> List.fold addFree acc args
    | TFun(a, b) -> addFree (addFree acc a) b
    | TTuple items -> List.fold addFree acc items

// The variables of a type, in the order they first appear
let freeVars (t: Ty) : int list = List.rev (addFree [] t)

let rec showList (sep: string) (items: string list) : string =
    match items with
    | [] -> ""
    | [ x ] -> x
    | x :: rest -> x + sep + showList sep rest

let rec show (t: Ty) : string =
    match t with
    | TCon(n, []) -> n
    | TCon("list", [ a ]) -> show a + " list"
    | TCon("option", [ a ]) -> show a + " option"
    | TCon(n, args) -> n + "<" + showList ", " (List.map show args) + ">"
    | TFun(a, b) -> "(" + show a + " -> " + show b + ")"
    | TTuple items -> "(" + showList " * " (List.map show items) + ")"
    | TVar v -> "'t" + string v

// A function type taken apart: the types of n parameters, then what is left
let rec unfold (n: int) (t: Ty) (acc: Ty list) : Ty list * Ty =
    if n = 0 then (List.rev acc, t)
    else
        match t with
        | TFun(a, b) -> unfold (n - 1) b (a :: acc)
        | _ -> (List.rev acc, t)

let isUnit (t: Ty) : bool =
    match t with
    | TCon("unit", []) -> true
    | _ -> false
