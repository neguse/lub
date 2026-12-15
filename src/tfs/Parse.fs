// Tokens to the syntax tree. The parser is a function of its state: a failed attempt is dropped by going on from the state before it.
// Layout: a block is the items that start at the column of its first token; an expression ends at a token that starts a line at or left of the block's column.
module Parse

open Ast
open Lex

type PS = { Toks: Tok list; N: int; Errs: string list }

let eofTok : Tok = { K = KEof; Text = ""; Line = 0; Col = 0; First = true; Adj = false }

let peek (ps: PS) : Tok =
    match ps.Toks with
    | t :: _ -> t
    | [] -> eofTok

let peek2 (ps: PS) : Tok =
    match ps.Toks with
    | _ :: t :: _ -> t
    | _ -> eofTok

let adv (ps: PS) : PS =
    match ps.Toks with
    | _ :: rest -> { ps with Toks = rest }
    | [] -> ps

let posOf (t: Tok) : Pos = { Line = t.Line; Col = t.Col }

let errAt (t: Tok) (ps: PS) (msg: string) : PS =
    { ps with Errs = (string t.Line + ":" + string (t.Col + 1) + ": " + msg) :: ps.Errs }

let isOp (ps: PS) (text: string) : bool = isOpTok (peek ps) text

let isKw (ps: PS) (text: string) : bool = isKwTok (peek ps) text

let expectOp (ps: PS) (text: string) : PS =
    if isOp ps text then adv ps else errAt (peek ps) ps ("expected '" + text + "'")

let expectKw (ps: PS) (text: string) : PS =
    if isKw ps text then adv ps else errAt (peek ps) ps ("expected '" + text + "'")

let mk (ps: PS) (t: Tok) (k: ExprKind) : Expr * PS =
    ({ Id = ps.N; Pos = posOf t; K = k }, { ps with N = ps.N + 1 })

let off (ps: PS) (lim: int) : bool =
    let t = peek ps
    t.First && t.Col <= lim

let rec parseDotted (ps: PS) (acc: string) : string * PS =
    if isOp ps "." && isIdTok (peek2 ps) then parseDotted (adv (adv ps)) (acc + "." + (peek2 ps).Text)
    else (acc, ps)

// ---- types ----

let rec parseTy (ps: PS) : TyExpr * PS =
    let t, ps1 = parseTyTuple ps
    if isOp ps1 "->" then
        let r, ps2 = parseTy (adv ps1)
        (TEFun(t, r), ps2)
    else (t, ps1)

and parseTyTuple (ps: PS) : TyExpr * PS =
    let t, ps1 = parseTyPost ps
    if isOp ps1 "*" then
        let rest, ps2 = parseTyStar ps1 []
        (TETuple(t :: rest), ps2)
    else (t, ps1)

and parseTyStar (ps: PS) (acc: TyExpr list) : TyExpr list * PS =
    if isOp ps "*" then
        let t, ps1 = parseTyPost (adv ps)
        parseTyStar ps1 (t :: acc)
    else (List.rev acc, ps)

and parseTyPost (ps: PS) : TyExpr * PS =
    let t, ps1 = parseTyAtom ps
    parseTySuffix t ps1

// `int list`, `Model option`: a type name written after its argument, on the same line
and parseTySuffix (t: TyExpr) (ps: PS) : TyExpr * PS =
    let n = peek ps
    if isIdTok n && not n.First then parseTySuffix (TEName(n.Text, [ t ])) (adv ps)
    else (t, ps)

and parseTyAtom (ps: PS) : TyExpr * PS =
    let t = peek ps
    if isTyVarTok t then (TEVar t.Text, adv ps)
    elif isOp ps "(" then
        let inner, ps1 = parseTy (adv ps)
        (inner, expectOp ps1 ")")
    elif isIdTok t then
        let name, ps1 = parseDotted (adv ps) t.Text
        if isOp ps1 "<" && (peek ps1).Adj then
            let args, ps2 = parseTyArgs (adv ps1) []
            (TEName(name, args), ps2)
        else (TEName(name, []), ps1)
    else (TEName("?", []), errAt t (adv ps) "expected a type")

and parseTyArgs (ps: PS) (acc: TyExpr list) : TyExpr list * PS =
    let t, ps1 = parseTy ps
    if isOp ps1 "," then parseTyArgs (adv ps1) (t :: acc)
    else (List.rev (t :: acc), expectOp ps1 ">")

// ---- patterns ----

let startsPatAtom (t: Tok) : bool =
    match t.K with
    | KId | KInt | KFloat | KStr | KChar -> true
    | KKw -> t.Text = "_" || t.Text = "true" || t.Text = "false"
    | KOp -> t.Text = "(" || t.Text = "[" || t.Text = "~-"
    | _ -> false

let rec parsePat (ps: PS) : Pat * PS =
    let p, ps1 = parsePatTuple ps
    if isOp ps1 "|" then
        let q, ps2 = parsePat (adv ps1)
        (POr(p, q), ps2)
    else (p, ps1)

and parsePatTuple (ps: PS) : Pat * PS =
    let p, ps1 = parsePatCons ps
    if isOp ps1 "," then
        let rest, ps2 = parsePatComma ps1 []
        (PTuple(p :: rest), ps2)
    else (p, ps1)

and parsePatComma (ps: PS) (acc: Pat list) : Pat list * PS =
    if isOp ps "," then
        let p, ps1 = parsePatCons (adv ps)
        parsePatComma ps1 (p :: acc)
    else (List.rev acc, ps)

and parsePatCons (ps: PS) : Pat * PS =
    let p, ps1 = parsePatApp ps
    if isOp ps1 "::" then
        let q, ps2 = parsePatCons (adv ps1)
        (PCons(p, q), ps2)
    else (p, ps1)

// A capitalized name is a union case; a pattern after it is its fields
and parsePatApp (ps: PS) : Pat * PS =
    let t = peek ps
    if isIdTok t && startsUpper t.Text then
        let ps1 = adv ps
        if startsPatAtom (peek ps1) then
            let arg, ps2 = parsePatAtom ps1
            match arg with
            | PTuple items -> (PCase(t.Text, items), ps2)
            | _ -> (PCase(t.Text, [ arg ]), ps2)
        else (PCase(t.Text, []), ps1)
    else parsePatAtom ps

and parsePatAtom (ps: PS) : Pat * PS =
    let t = peek ps
    let ps1 = adv ps
    match t.K with
    | KId -> if startsUpper t.Text then (PCase(t.Text, []), ps1) else (PVar t.Text, ps1)
    | KInt -> (PLit(LInt t.Text), ps1)
    | KFloat -> (PLit(LFloat t.Text), ps1)
    | KStr -> (PLit(LStr t.Text), ps1)
    | KChar -> (PLit(LChar t.Text), ps1)
    | KKw ->
        if t.Text = "_" then (PWild, ps1)
        elif t.Text = "true" then (PLit(LBool true), ps1)
        elif t.Text = "false" then (PLit(LBool false), ps1)
        else (PWild, errAt t ps1 "expected a pattern")
    | KOp ->
        if t.Text = "(" then
            if isOp ps1 ")" then (PLit LUnit, adv ps1)
            else
                let p, ps2 = parsePat ps1
                if isOp ps2 ":" then
                    let ty, ps3 = parseTy (adv ps2)
                    (PAnnot(p, ty), expectOp ps3 ")")
                else (p, expectOp ps2 ")")
        elif t.Text = "[" then
            if isOp ps1 "]" then (PNil, adv ps1) else parsePatList ps1
        elif t.Text = "~-" then
            let n = peek ps1
            (PLit(LInt("-" + n.Text)), adv ps1)
        else (PWild, errAt t ps1 "expected a pattern")
    | _ -> (PWild, errAt t ps "expected a pattern")

and parsePatList (ps: PS) : Pat * PS =
    let p, ps1 = parsePat ps
    if isOp ps1 ";" then
        let rest, ps2 = parsePatList (adv ps1)
        (PCons(p, rest), ps2)
    else (PCons(p, PNil), expectOp ps1 "]")

let rec parseParams (ps: PS) (acc: Pat list) : Pat list * PS =
    if startsPatAtom (peek ps) then
        let p, ps1 = parsePatAtom ps
        parseParams ps1 (p :: acc)
    else (List.rev acc, ps)

let parseRetAnnot (ps: PS) : TyExpr option * PS =
    if isOp ps ":" then
        let ty, ps1 = parseTy (adv ps)
        (Some ty, ps1)
    else (None, ps)

// ---- expressions ----

let startsAtom (t: Tok) : bool =
    match t.K with
    | KId | KInt | KFloat | KStr | KChar -> true
    | KKw -> t.Text = "true" || t.Text = "false"
    | KOp -> t.Text = "(" || t.Text = "[" || t.Text = "[|" || t.Text = "{"
    | _ -> false

let opLevelOf (text: string) : int =
    match text with
    | "||" -> 1
    | "&&" -> 2
    | "=" | "<>" | "<" | ">" | "<=" | ">=" | "|>" -> 3
    | "@" -> 4
    | "::" -> 5
    | "+" | "-" -> 6
    | "*" | "/" | "%" -> 7
    | _ -> 0

let opLevel (t: Tok) : int =
    match t.K with
    | KOp -> opLevelOf t.Text
    | _ -> 0

// Tokens that close or divide a construct never start an item of a block
let isCloser (t: Tok) : bool =
    match t.K with
    | KOp -> t.Text = "|" || t.Text = ")" || t.Text = "]" || t.Text = "}" || t.Text = "|]" || t.Text = "->"
    | KKw -> t.Text = "then" || t.Text = "else" || t.Text = "elif" || t.Text = "with" || t.Text = "and"
    | KEof -> true
    | _ -> false

let rec isTypeHead (e: Expr) : bool =
    match e.K with
    | EVar name -> startsUpper name
    | EDot(inner, _) -> isTypeHead inner
    | _ -> false

let rec parseExpr (lim: int) (ps: PS) : Expr * PS =
    let t = peek ps
    let lhs, ps1 = parseTuple lim ps
    if isOp ps1 "<-" then
        let rhs, ps2 = parseExpr lim (adv ps1)
        mk ps2 t (EAssign(lhs, rhs))
    else (lhs, ps1)

and parseTuple (lim: int) (ps: PS) : Expr * PS =
    let t = peek ps
    let first, ps1 = parseBin 1 lim ps
    if isOp ps1 "," then
        let rest, ps2 = parseComma lim ps1 []
        mk ps2 t (ETuple(first :: rest))
    else (first, ps1)

and parseComma (lim: int) (ps: PS) (acc: Expr list) : Expr list * PS =
    if isOp ps "," then
        let e, ps1 = parseBin 1 lim (adv ps)
        parseComma lim ps1 (e :: acc)
    else (List.rev acc, ps)

and parseBin (level: int) (lim: int) (ps: PS) : Expr * PS =
    if level > 7 then parseApp lim ps
    else
        let lhs, ps1 = parseBin (level + 1) lim ps
        parseBinRest level lim lhs ps1

// An infix operator may start a line at the block's own column and still continue the expression
and parseBinRest (level: int) (lim: int) (lhs: Expr) (ps: PS) : Expr * PS =
    let t = peek ps
    if opLevel t = level && not (t.First && t.Col < lim) then
        if level = 4 || level = 5 then
            let rhs, ps1 = parseBin level lim (adv ps)
            mk ps1 t (EBin(t.Text, lhs, rhs))
        else
            let rhs, ps1 = parseBin (level + 1) lim (adv ps)
            let e, ps2 = mk ps1 t (EBin(t.Text, lhs, rhs))
            parseBinRest level lim e ps2
    else (lhs, ps)

and parseApp (lim: int) (ps: PS) : Expr * PS =
    let t = peek ps
    if isKw ps "if" then parseIf lim ps
    elif isKw ps "match" then parseMatch lim ps
    elif isKw ps "fun" then parseFun ps
    elif isOp ps "~-" || isOp ps "-" then
        let e, ps1 = parseApp lim (adv ps)
        mk ps1 t (ENeg e)
    else
        let head, ps1 = parsePostfix lim ps
        let args, ps2 = parseArgs lim ps1 []
        if List.isEmpty args then (head, ps2) else mk ps2 t (EApp(head, args))

and parseArgs (lim: int) (ps: PS) (acc: Expr list) : Expr list * PS =
    let t = peek ps
    if off ps lim then (List.rev acc, ps)
    elif startsAtom t then
        let a, ps1 = parsePostfix lim ps
        parseArgs lim ps1 (a :: acc)
    elif isOp ps "~-" then
        let a, ps1 = parsePostfix lim (adv ps)
        let n, ps2 = mk ps1 t (ENeg a)
        parseArgs lim ps2 (n :: acc)
    else (List.rev acc, ps)

and parsePostfix (lim: int) (ps: PS) : Expr * PS =
    let e, ps1 = parseAtom lim ps
    parsePostfixRest lim e ps1

// `.name`, `.[index]`, `f(x)` and `Name<T>` bind to the expression right before them
and parsePostfixRest (lim: int) (e: Expr) (ps: PS) : Expr * PS =
    let t = peek ps
    let n = peek2 ps
    if isOp ps "." && isIdTok n then
        let d, ps1 = mk (adv (adv ps)) n (EDot(e, n.Text))
        parsePostfixRest lim d ps1
    elif isOp ps "." && isOpTok n "[" then
        let idx, ps1 = parseExpr lim (adv (adv ps))
        let d, ps2 = mk (expectOp ps1 "]") t (EIndex(e, idx))
        parsePostfixRest lim d ps2
    elif isOp ps "(" && t.Adj then
        let arg, ps1 = parseAtom lim ps
        let a, ps2 = mk ps1 t (EApp(e, [ arg ]))
        parsePostfixRest lim a ps2
    elif isOp ps "<" && t.Adj && isTypeHead e then
        let args, ps1 = parseTyArgs (adv ps) []
        if List.length ps1.Errs = List.length ps.Errs then
            let a, ps2 = mk ps1 t (ETyApp(e, args))
            parsePostfixRest lim a ps2
        else (e, ps)
    else (e, ps)

and parseAtom (lim: int) (ps: PS) : Expr * PS =
    let t = peek ps
    let ps1 = adv ps
    match t.K with
    | KInt -> mk ps1 t (ELit(LInt t.Text))
    | KFloat -> mk ps1 t (ELit(LFloat t.Text))
    | KStr -> mk ps1 t (ELit(LStr t.Text))
    | KChar -> mk ps1 t (ELit(LChar t.Text))
    | KId -> mk ps1 t (EVar t.Text)
    | KKw ->
        if t.Text = "true" then mk ps1 t (ELit(LBool true))
        elif t.Text = "false" then mk ps1 t (ELit(LBool false))
        else mk (errAt t ps1 "expected an expression") t EError
    | KOp ->
        if t.Text = "(" then parseParen t ps1
        elif t.Text = "[" then
            let items, ps2 = parseElems "]" ps1 []
            mk ps2 t (EList items)
        elif t.Text = "[|" then
            let items, ps2 = parseElems "|]" ps1 []
            mk ps2 t (EArray items)
        elif t.Text = "{" then parseRecord t ps1
        else mk (errAt t ps1 "expected an expression") t EError
    | _ -> mk (errAt t ps "expected an expression") t EError

and parseParen (t: Tok) (ps: PS) : Expr * PS =
    if isOp ps ")" then mk (adv ps) t (ELit LUnit)
    else
        let e, ps1 = parseBlock ps
        if isOp ps1 ":" then
            let ty, ps2 = parseTy (adv ps1)
            mk (expectOp ps2 ")") t (EAnnot(e, ty))
        else (e, expectOp ps1 ")")

and parseElems (close: string) (ps: PS) (acc: Expr list) : Expr list * PS =
    let t = peek ps
    if isOp ps close then (List.rev acc, adv ps)
    elif isEofTok t then (List.rev acc, errAt t ps ("expected '" + close + "'"))
    else
        let e, ps1 = parseExpr t.Col ps
        let ps2 = if isOp ps1 ";" then adv ps1 else ps1
        parseElems close ps2 (e :: acc)

and parseRecord (t: Tok) (ps: PS) : Expr * PS =
    if isIdTok (peek ps) && isOpTok (peek2 ps) "=" then
        let fields, ps1 = parseFields ps []
        mk ps1 t (ERecord fields)
    else
        let src, ps1 = parsePostfix (-1) ps
        let fields, ps2 = parseFields (expectKw ps1 "with") []
        mk ps2 t (EWith(src, fields))

and parseFields (ps: PS) (acc: Field list) : Field list * PS =
    let t = peek ps
    if isOp ps "}" then (List.rev acc, adv ps)
    elif isIdTok t && isOpTok (peek2 ps) "=" then
        let v, ps1 = parseExpr t.Col (adv (adv ps))
        let ps2 = if isOp ps1 ";" then adv ps1 else ps1
        parseFields ps2 ({ FName = t.Text; FValue = v } :: acc)
    else (List.rev acc, errAt t (adv ps) "expected a field")

// An `elif` or `else` that starts a line belongs to the nearest `if` at or left of its column
and parseIf (lim: int) (ps: PS) : Expr * PS =
    let t = peek ps
    let cond, ps1 = parseExpr lim (adv ps)
    let thenE, ps2 = parseBlock (expectKw ps1 "then")
    let n = peek ps2
    let mine = not n.First || n.Col >= t.Col
    if isKw ps2 "elif" && mine then
        let elseE, ps3 = parseIf lim ps2
        mk ps3 t (EIf(cond, thenE, Some elseE))
    elif isKw ps2 "else" && mine then
        let elseE, ps3 = parseBlock (adv ps2)
        mk ps3 t (EIf(cond, thenE, Some elseE))
    else mk ps2 t (EIf(cond, thenE, None))

and parseMatch (lim: int) (ps: PS) : Expr * PS =
    let t = peek ps
    let scrut, ps1 = parseExpr lim (adv ps)
    let ps2 = expectKw ps1 "with"
    let n = peek ps2
    let armCol = if n.First then n.Col else t.Col
    let arms, ps3 = parseArms armCol ps2 []
    mk ps3 t (EMatch(scrut, arms))

// The arms of one match start their lines at one column, so a `|` at another column belongs to an outer match
and parseArms (armCol: int) (ps: PS) (acc: Arm list) : Arm list * PS =
    let n = peek ps
    if isOp ps "|" && (not n.First || n.Col = armCol) then
        let pat, ps1 = parsePat (adv ps)
        if isKw ps1 "when" then
            let g, ps2 = parseExpr armCol (adv ps1)
            let body, ps3 = parseBlock (expectOp ps2 "->")
            parseArms armCol ps3 ({ APat = pat; AGuard = Some g; ABody = body } :: acc)
        else
            let body, ps2 = parseBlock (expectOp ps1 "->")
            parseArms armCol ps2 ({ APat = pat; AGuard = None; ABody = body } :: acc)
    else (List.rev acc, ps)

and parseFun (ps: PS) : Expr * PS =
    let t = peek ps
    let pats, ps1 = parseParams (adv ps) []
    let body, ps2 = parseBlock (expectOp ps1 "->")
    mk ps2 t (EFun(pats, body))

and parseBlock (ps: PS) : Expr * PS = parseItems (peek ps).Col ps

and parseItems (c: int) (ps: PS) : Expr * PS =
    let t = peek ps
    if isKw ps "let" then
        let b, ps1 = parseBind ps
        let n = peek ps1
        if n.First && n.Col = c && not (isCloser n) then
            let body, ps2 = parseItems c ps1
            mk ps2 t (ELet(b, body))
        else
            let u, ps2 = mk ps1 t (ELit LUnit)
            mk ps2 t (ELet(b, u))
    else
        let e, ps1 = parseExpr c ps
        let n = peek ps1
        if n.First && n.Col = c && not (isCloser n) then
            let rest, ps2 = parseItems c ps1
            mk ps2 t (ESeq(e, rest))
        else (e, ps1)

and parseBind (ps: PS) : Bind * PS =
    let t = peek ps
    let ps1 = adv ps
    let isRec = isKw ps1 "rec"
    let ps2 = if isRec then adv ps1 else ps1
    let isMut = isKw ps2 "mutable"
    let ps3 = if isMut then adv ps2 else ps2
    parseBindBody t isRec isMut ps3

// `let f x = ...` binds a function; anything else binds a pattern to a value
and parseBindBody (t: Tok) (isRec: bool) (isMut: bool) (ps: PS) : Bind * PS =
    let n = peek ps
    if isIdTok n && startsPatAtom (peek2 ps) then
        let pats, ps1 = parseParams (adv ps) []
        let ret, ps2 = parseRetAnnot ps1
        let body, ps3 = parseBlock (expectOp ps2 "=")
        let b =
            { BId = ps3.N
              BPos = posOf t
              BName = n.Text
              BPat = PVar n.Text
              BParams = pats
              BRet = ret
              BBody = body
              BMutable = isMut
              BRec = isRec }
        (b, { ps3 with N = ps3.N + 1 })
    else
        let pat, ps1 = parsePatTuple ps
        let ret, ps2 = parseRetAnnot ps1
        let body, ps3 = parseBlock (expectOp ps2 "=")
        let name =
            match pat with
            | PVar x -> x
            | _ -> ""
        let b =
            { BId = ps3.N
              BPos = posOf t
              BName = name
              BPat = pat
              BParams = []
              BRet = ret
              BBody = body
              BMutable = isMut
              BRec = isRec }
        (b, { ps3 with N = ps3.N + 1 })

// ---- declarations ----

let rec parseAnds (ps: PS) (acc: Bind list) : Bind list * PS =
    if isKw ps "and" then
        let b, ps1 = parseBindBody (peek ps) true false (adv ps)
        parseAnds ps1 (b :: acc)
    else (List.rev acc, ps)

let rec parseRecordFields (ps: PS) (acc: (string * TyExpr) list) : (string * TyExpr) list * PS =
    let t = peek ps
    if isOp ps "}" then (List.rev acc, adv ps)
    elif isIdTok t then
        let ty, ps1 = parseTy (expectOp (adv ps) ":")
        let ps2 = if isOp ps1 ";" then adv ps1 else ps1
        parseRecordFields ps2 ((t.Text, ty) :: acc)
    else (List.rev acc, errAt t (adv ps) "expected a field")

let rec parseCaseFields (ps: PS) (acc: (string * TyExpr) list) : (string * TyExpr) list * PS =
    let t = peek ps
    let named = isIdTok t && isOpTok (peek2 ps) ":"
    let ps1 = if named then adv (adv ps) else ps
    let ty, ps2 = parseTyPost ps1
    let name = if named then t.Text else "Item" + string (List.length acc + 1)
    let acc2 = (name, ty) :: acc
    if isOp ps2 "*" then parseCaseFields (adv ps2) acc2 else (List.rev acc2, ps2)

let rec parseCases (ps: PS) (acc: UnionCase list) : UnionCase list * PS =
    if isOp ps "|" then
        let n = peek (adv ps)
        let ps1 = adv (adv ps)
        if isKw ps1 "of" then
            let fields, ps2 = parseCaseFields (adv ps1) []
            parseCases ps2 ({ CName = n.Text; CFields = fields } :: acc)
        else parseCases ps1 ({ CName = n.Text; CFields = [] } :: acc)
    else (List.rev acc, ps)

let parseTypeBody (ps: PS) : TypeBody * PS =
    if isOp ps "{" then
        let fields, ps1 = parseRecordFields (adv ps) []
        (TRecord fields, ps1)
    else
        let cases, ps1 = parseCases ps []
        let ps2 = if List.isEmpty cases then errAt (peek ps) (adv ps) "expected a record or a union" else ps1
        (TUnion cases, ps2)

let rec parseTypeDefs (ps: PS) (acc: TypeDef list) : TypeDef list * PS =
    let n = peek ps
    let body, ps1 = parseTypeBody (expectOp (adv ps) "=")
    let def = { TName = n.Text; TPos = posOf n; TBody = body }
    if isKw ps1 "and" then parseTypeDefs (adv ps1) (def :: acc)
    else (List.rev (def :: acc), ps1)

let rec parseDecls (ps: PS) (acc: Decl list) : Decl list * PS =
    let t = peek ps
    if isEofTok t then (List.rev acc, ps)
    elif isKw ps "open" then
        let n = peek (adv ps)
        let name, ps1 = parseDotted (adv (adv ps)) n.Text
        parseDecls ps1 (DOpen name :: acc)
    elif isKw ps "type" then
        let defs, ps1 = parseTypeDefs (adv ps) []
        parseDecls ps1 (DType defs :: acc)
    elif isKw ps "let" then
        let b, ps1 = parseBind ps
        let rest, ps2 = parseAnds ps1 []
        parseDecls ps2 (DLet(b :: rest) :: acc)
    else parseDecls (errAt t (adv ps) "expected a declaration") acc

// n0: the first node id to give, so ids are unique across the files of a program
let parseFile (path: string) (text: string) (n0: int) : File * PS =
    let ps0 = { Toks = lex text; N = n0; Errs = [] }
    if isKw ps0 "module" then
        let n = peek (adv ps0)
        let name, ps1 = parseDotted (adv (adv ps0)) n.Text
        let decls, ps2 = parseDecls ps1 []
        ({ Module = name; Path = path; Decls = decls }, ps2)
    else ({ Module = ""; Path = path; Decls = [] }, errAt (peek ps0) ps0 "expected 'module'")

// A type written as text (the signatures of the library)
let parseTyText (text: string) : TyExpr =
    let t, _ = parseTy { Toks = lex text; N = 0; Errs = [] }
    t
