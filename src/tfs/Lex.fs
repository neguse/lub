// Text to tokens. A token knows where it is and how it sits on its line, which is what the parser reads the layout from.
module Lex

open TinySystem.Text

type TokKind =
    | KId
    | KInt
    | KFloat
    | KStr
    | KChar
    | KKw
    | KOp
    | KTyVar
    | KEof

// First: nothing but spaces comes before it on its line. Adj: nothing at all comes between it and the token before it.
type Tok =
    { K: TokKind
      Text: string
      Line: int
      Col: int
      First: bool
      Adj: bool }

let isDigit (c: byte) : bool = c >= '0'B && c <= '9'B

let isIdStart (c: byte) : bool = (c >= 'a'B && c <= 'z'B) || (c >= 'A'B && c <= 'Z'B) || c = '_'B

let isIdChar (c: byte) : bool = isIdStart c || isDigit c || c = '\''B

let isUpper (c: byte) : bool = c >= 'A'B && c <= 'Z'B

let rec scanWhile (s: Utf8Bytes) (i: int) (p: byte -> bool) : int =
    if i < s.Length && p (s.[i]) then scanWhile s (i + 1) p else i

let rec scanLine (s: Utf8Bytes) (i: int) : int =
    if i < s.Length && s.[i] <> '\n'B then scanLine s (i + 1) else i

// The index after the closing quote of the string that starts at i
let rec scanString (s: Utf8Bytes) (i: int) : int =
    if i >= s.Length then i
    elif s.[i] = '\\'B then scanString s (i + 2)
    elif s.[i] = '"'B then i + 1
    else scanString s (i + 1)

let rec scanAttribute (s: Utf8Bytes) (i: int) : int =
    if i + 1 >= s.Length then s.Length
    elif s.[i] = '>'B && s.[i + 1] = ']'B then i + 2
    else scanAttribute s (i + 1)

let isKeyword (t: string) : bool =
    match t with
    | "let" | "rec" | "and" | "type" | "module" | "open" | "if" | "then" | "elif" | "else" | "match" | "with" | "fun"
    | "when" | "mutable" | "true" | "false" | "of" | "_" -> true
    | _ -> false

let isOp2 (t: string) : bool =
    match t with
    | "->" | "<-" | "::" | "|>" | "||" | "&&" | "<>" | "<=" | ">=" | "[|" | "|]" -> true
    | _ -> false

let charAt (s: Utf8Bytes) (i: int) : byte = if i < s.Length then s.[i] else ' 'B

// The end and the kind of the token that starts at i
let scanTok (s: Utf8Bytes) (i: int) : int * TokKind =
    let c = s.[i]
    if isIdStart c then
        let e = scanWhile s i isIdChar
        (e, (if isKeyword (s.Slice(i, e - i).ToString()) then KKw else KId))
    elif isDigit c then
        let e = scanWhile s i isDigit
        if charAt s e = '.'B && isDigit (charAt s (e + 1)) then
            let e2 = scanWhile s (e + 1) isDigit
            if charAt s e2 = 'f'B then (e2 + 1, KFloat) else (e2, KFloat)
        elif charAt s e = 'f'B then (e + 1, KFloat)
        else (e, KInt)
    elif c = '"'B then (scanString s (i + 1), KStr)
    elif c = '\''B then
        let e = if charAt s (i + 1) = '\\'B then i + 4 else i + 3
        if charAt s (e - 1) = '\''B then (if charAt s e = 'B'B then (e + 1, KChar) else (e, KChar))
        else (scanWhile s (i + 1) isIdChar, KTyVar)
    elif i + 1 < s.Length && isOp2 (s.Slice(i, 2).ToString()) then (i + 2, KOp)
    else (i + 1, KOp)

// ls: where the line starts. pe: where the token before ended.
let rec lexFrom (s: Utf8Bytes) (i: int) (line: int) (ls: int) (first: bool) (pe: int) (acc: Tok list) : Tok list =
    if i >= s.Length then
        List.rev ({ K = KEof; Text = ""; Line = line; Col = 0; First = true; Adj = false } :: acc)
    else
        let c = s.[i]
        if c = '\n'B then lexFrom s (i + 1) (line + 1) (i + 1) true pe acc
        elif c = ' 'B || c = '\r'B || c = '\t'B then lexFrom s (i + 1) line ls first pe acc
        elif c = '/'B && charAt s (i + 1) = '/'B then lexFrom s (scanLine s i) line ls first pe acc
        elif c = '['B && charAt s (i + 1) = '<'B then lexFrom s (scanAttribute s i) line ls first pe acc
        else
            let e, k = scanTok s i
            let text = s.Slice(i, e - i).ToString()
            // `a -b` applies a to -b, `a - b` and `a-b` subtract
            let prefix = text = "-" && i <> pe && charAt s e <> ' 'B
            let tok =
                { K = k
                  Text = (if prefix then "~-" else text)
                  Line = line
                  Col = i - ls
                  First = first
                  Adj = i = pe }
            lexFrom s e line ls false e (tok :: acc)

let lex (s: string) : Tok list = lexFrom (Utf8Bytes(s)) 0 1 0 true -1 []

let startsUpper (name: string) : bool = isUpper (Utf8Bytes(name).[0])

let isIdTok (t: Tok) : bool =
    match t.K with
    | KId -> true
    | _ -> false

let isTyVarTok (t: Tok) : bool =
    match t.K with
    | KTyVar -> true
    | _ -> false

let isEofTok (t: Tok) : bool =
    match t.K with
    | KEof -> true
    | _ -> false

let isOpTok (t: Tok) (text: string) : bool =
    match t.K with
    | KOp -> t.Text = text
    | _ -> false

let isKwTok (t: Tok) (text: string) : bool =
    match t.K with
    | KKw -> t.Text = text
    | _ -> false
