// The syntax tree of TinyF#. Every node is immutable; what a later pass learns about a node goes into a table keyed by the node's Id.
module Ast

type Pos = { Line: int; Col: int }

type TyExpr =
    | TEName of string * TyExpr list
    | TEVar of string
    | TEFun of TyExpr * TyExpr
    | TETuple of TyExpr list

type Lit =
    | LInt of string
    | LFloat of string
    | LStr of string
    | LChar of string
    | LBool of bool
    | LUnit

type Pat =
    | PWild
    | PVar of string
    | PLit of Lit
    | PTuple of Pat list
    | PCons of Pat * Pat
    | PNil
    | PCase of string * Pat list
    | POr of Pat * Pat
    | PAnnot of Pat * TyExpr

type Expr = { Id: int; Pos: Pos; K: ExprKind }

and ExprKind =
    | ELit of Lit
    | EVar of string
    | EDot of Expr * string
    | ETyApp of Expr * TyExpr list
    | EApp of Expr * Expr list
    | ETuple of Expr list
    | EList of Expr list
    | EArray of Expr list
    | ERecord of Field list
    | EWith of Expr * Field list
    | EIf of Expr * Expr * Expr option
    | EMatch of Expr * Arm list
    | ELet of Bind * Expr
    | EFun of Pat list * Expr
    | ESeq of Expr * Expr
    | EBin of string * Expr * Expr
    | ENeg of Expr
    | EAssign of Expr * Expr
    | EAnnot of Expr * TyExpr
    | EIndex of Expr * Expr
    | EError

and Field = { FName: string; FValue: Expr }

and Arm = { APat: Pat; AGuard: Expr option; ABody: Expr }

// A binding: a function (Params is not empty), or a value bound to a pattern
and Bind =
    { BId: int
      BPos: Pos
      BName: string
      BPat: Pat
      BParams: Pat list
      BRet: TyExpr option
      BBody: Expr
      BMutable: bool
      BRec: bool }

type UnionCase = { CName: string; CFields: (string * TyExpr) list }

type TypeBody =
    | TRecord of (string * TyExpr) list
    | TUnion of UnionCase list

type TypeDef = { TName: string; TPos: Pos; TBody: TypeBody }

type Decl =
    | DOpen of string
    | DType of TypeDef list
    | DLet of Bind list

type File = { Module: string; Path: string; Decls: Decl list }
