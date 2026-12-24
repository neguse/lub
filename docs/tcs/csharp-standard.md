# C# 規格との対応

C# 規格 (`third_party/csharpstandard`) の見出し全部に、TinyC# に入るか入らないかと、[言語仕様](language.md) のどこに書いてあるかを付けたもの。抜けがないこと、リンクの先があること、印が例と合っていることは `scripts/tcs-spec.sh` が調べる。例は `tests/tcs/standard` にあり、題の始めに節の番号が付いている。

下に節を持つ節の印は、下の印と、その節の番号が付いた例をまとめたものである。全部「入る」なら「入る」、全部「入らない」なら「入らない」、混ざっていれば「一部」になる。「対象外」は数えない。

| 印 | 意味 |
| --- | --- |
| 入る | そのまま書ける。右の数は、それを書いてある言語仕様の章。受け入れる例がある |
| 一部 | 右に書いた分だけが書ける。受け入れる例と error にする例の両方がある |
| 入らない | 書けない。右は、代わりに書くもの、またはない理由。error にする例がある |
| 対象外 | 案内、記法、例のように、プログラムに書けることを何も決めていない |

## 前書き

| 節 | 印 | TinyC# |
| --- | --- | --- |
| Foreword | 対象外 | 規格の成り立ち |
| Introduction | 対象外 | 規格の紹介 |
| COPYRIGHT NOTICE | 対象外 | 著作権の表示 |
| 1 Scope | 対象外 | 規格の対象の説明 |
| 2 Normative references | 対象外 | ほかの規格への参照 |
| 3 Terms and definitions | 対象外 | 規格の用語 |
| 4 General description | 対象外 | 規格の読み方 |
| 5 Conformance | 対象外 | C# のコンパイラが守ること。TinyC# のどの形にも影響しない |

## 6 章 字句

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 6 Lexical structure | 一部 | 字句と文法は [2](language.md#2-文法) と [3](language.md#3-字句)。`#` で始まる行はない |
| 6.1 Programs | 入る | 渡されたファイル全部で 1 つのプログラム [4.1](language.md#41-名前空間と型) |
| 6.2 Grammars | 入る | 文法は [2](language.md#2-文法) |
| 6.2.1 General | 対象外 | 文法の章の案内 |
| 6.2.2 Grammar notation | 対象外 | 文法の記法 |
| 6.2.3 Lexical grammar | 対象外 | 字句の文法の読み方 |
| 6.2.4 Syntactic grammar | 対象外 | トークンの並びの文法の読み方 |
| 6.2.5 Grammar ambiguities | 入る | `<` が 2 通りに読める所を C# と同じ決まりで読む [2.5](language.md#25-式) |
| 6.3 Lexical analysis | 一部 | 注釈と、スペース、タブ、LF、CR LF [3](language.md#3-字句) |
| 6.3.1 General | 入る | 字句は、読める最も長いものを取る。間には、空白、行の終わり、注釈をいくつ書いてもよい [3](language.md#3-字句) |
| 6.3.2 Line terminators | 一部 | LF と CR LF だけ。CR だけ、U+0085、U+2028、U+2029 は書けない [3](language.md#3-字句) |
| 6.3.3 Comments | 一部 | `//` と `/* */`。`///` もただの注釈。タブのほかの制御文字は、注釈の中にも書けない [3](language.md#3-字句) |
| 6.3.4 White space | 一部 | スペースとタブだけ [3](language.md#3-字句) |
| 6.4 Tokens | 一部 | 名前、keyword、リテラル、記号のうち、[3](language.md#3-字句) にあるもの |
| 6.4.1 General | 対象外 | トークンの種類の一覧 |
| 6.4.2 Unicode character escape sequences | 一部 | 文字と文字列の中の `\uXXXX` と `\UXXXXXXXX`。名前の中には書けない [3](language.md#3-字句) |
| 6.4.3 Identifiers | 一部 | 英字、数字、`_` の名前だけで、255 文字まで。`_` だけの名前、`@` の付いた名前、`__` を含む名前、英字でない文字はない [3](language.md#3-字句) |
| 6.4.4 Keywords | 一部 | 使う keyword は [3](language.md#3-字句) の表にあるもの。ほかの keyword は書けず、名前にもできない。`get` `value` `from` `file` などは名前に使える |
| 6.4.5 Literals | 一部 | 数、文字、文字列、`true` `false` `null` [3](language.md#3-字句) |
| 6.4.5.1 General | 対象外 | リテラルの種類の一覧 |
| 6.4.5.2 Boolean literals | 入る | `true` と `false` [2.5](language.md#25-式) |
| 6.4.5.3 Integer literals | 一部 | 10 進と `0x`、後ろの `L`。`L` がなく `int` に入らない数は error。最も小さい数は、`-` のすぐ後ろに 10 進で書く。`0b`、`0X`、`U`、`UL`、小文字の `l` はない [3](language.md#3-字句) |
| 6.4.5.4 Real literals | 一部 | `double` と、`f` を付けた `float`。`d`、`m`、`.5`、大文字の `F` と `E`、`e+5` はない [3](language.md#3-字句) |
| 6.4.5.5 Character literals | 一部 | `'a'` は文字の番号を表す定数 [5.7](language.md#57-a)。`\a` `\b` `\f` `\v` `\x41` はなく、`\u0041` と書く [3](language.md#3-字句) |
| 6.4.5.6 String literals | 一部 | `"…"` と `"""…"""`。`@"…"` は `"""…"""` で、`"…"u8` は `"…".Utf8()` で書く。`\a` `\b` `\f` `\v` `\x41` と、`"` を 4 つ以上並べた囲みはない [3](language.md#3-字句) |
| 6.4.5.7 The null literal | 入る | `null` [5.3](language.md#53-t) |
| 6.4.6 Operators and punctuators | 一部 | 使う記号は [3](language.md#3-字句) の表にあるもの |
| 6.5 Pre-processing directives | 入らない | 3 つの動かし方で同じ code を動かすので、分ける仕組みがない |
| 6.5.1 General | 入らない | `#` で始まる行はない |
| 6.5.2 Conditional compilation symbols | 入らない | `const bool` を使う |
| 6.5.3 Pre-processing expressions | 入らない | `const bool` と `if` で書く |
| 6.5.4 Definition directives | 入らない | `#define` と `#undef` はない。`const bool` を使う |
| 6.5.5 Conditional compilation directives | 入らない | `#if` はない。`if` で書く |
| 6.5.6 Diagnostic directives | 入らない | `#error` と `#warning` はない |
| 6.5.7 Region directives | 入らない | `#region` はない。型かファイルを分ける |
| 6.5.8 Line directives | 入らない | `#line` はない。code を作る道具は、作ったファイルの場所を出す |
| 6.5.9 Nullable directive | 入らない | `#nullable` はない。いつも調べる |
| 6.5.10 Pragma directives | 入らない | `#pragma` はない。warning がない |

## 7 章 基本の考え

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 7 Basic concepts | 一部 | 名前と範囲は [4](language.md#4-ファイルと名前)、プログラムの始まりは [17](language.md#17-プログラムの入口) |
| 7.1 Application startup | 一部 | `IGame` を実装したクラスか `static void Main()` から始まる [17](language.md#17-プログラムの入口) |
| 7.1.1 General | 一部 | 入口は、エンジンの `IGame` を実装したクラスか `Main` [17](language.md#17-プログラムの入口) |
| 7.1.2 Using a named entry point | 一部 | `static void Main()` だけ。引数と戻り値はない [17](language.md#17-プログラムの入口) |
| 7.1.3 Using top-level statements | 入らない | 文は `static void Main()` の中に書く |
| 7.2 Application termination | 一部 | `Main` が終わるとプログラムが終わる。終わるときに呼ばれるメソッドはない [17](language.md#17-プログラムの入口) |
| 7.3 Declarations | 一部 | 同じ範囲で同じ名前は 1 つ。引数の違う同じ名前のメソッドも、型引数の数の違う同じ名前の型もない [4](language.md#4-ファイルと名前) |
| 7.4 Members | 一部 | 型に書いたメンバーだけ [7](language.md#7-メンバー) |
| 7.4.1 General | 一部 | メンバーは型に書いたものだけ。継いだメンバーはない [7](language.md#7-メンバー) |
| 7.4.2 Namespace members | 一部 | 名前空間に置けるのは型だけ [4.1](language.md#41-名前空間と型) |
| 7.4.3 Struct members | 一部 | 書いたメンバーと部品だけ。`ToString()` や `Equals` は呼べない [6.3](language.md#63-record-struct) |
| 7.4.4 Enumeration members | 一部 | 名前だけ。`HasFlag` や `ToString()` は呼べない [6.5](language.md#65-enum) |
| 7.4.5 Class members | 一部 | 書いたメンバーだけ。`object` から継いだメンバーは呼べない [6.1](language.md#61-class) |
| 7.4.6 Interface members | 一部 | 書いたメソッドだけ [6.6](language.md#66-interface) |
| 7.4.7 Array members | 入らない | 配列はない。`List<T>` のメソッドを使う |
| 7.4.8 Delegate members | 入らない | `Func` にできるのは呼ぶことだけで、メンバーはない |
| 7.5 Member access | 一部 | メンバーに `public` を付けるか、何も付けないか [4.1](language.md#41-名前空間と型) |
| 7.5.1 General | 対象外 | 見せる範囲の章の案内 |
| 7.5.2 Declared accessibility | 一部 | メンバーの `public` と、何も付けないもの (同じ型の中だけ) の 2 つ [4.1](language.md#41-名前空間と型)。ライブラリには `internal` もある [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 7.5.3 Accessibility domains | 一部 | 付けないメンバーは同じ型の中だけ、ほかはプログラムのどこからでも [4.1](language.md#41-名前空間と型) |
| 7.5.4 Protected access | 入らない | 継承がないので `protected` もない |
| 7.5.5 Accessibility constraints | 入る | 型に `public` を付けないので、見える範囲が食い違うことはない [4.1](language.md#41-名前空間と型)。ライブラリの `internal` の型は `public` のメンバーにも書ける [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 7.6 Signatures and overloading | 一部 | 同じ名前のメソッドは 1 つ [7.2](language.md#72-メソッド)。いくつも書けるのは演算子 [7.4](language.md#74-演算子) と、ライブラリの、数の種類だけが違うメソッド [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 7.7 Scopes | 一部 | 名前の範囲と、隠すことのできる名前 [4.2](language.md#42-メソッドの中の名前) |
| 7.7.1 General | 入る | 局所変数の範囲は宣言のある block の全体 [4.2](language.md#42-メソッドの中の名前) |
| 7.7.2 Name hiding | 一部 | 隠せるのは、メンバー、ラムダ式の外の変数、`using` した型の名前 [4.2](language.md#42-メソッドの中の名前) |
| 7.7.2.1 General | 対象外 | 名前を隠すことの説明 |
| 7.7.2.2 Hiding through nesting | 一部 | 局所変数と引数がメンバーを、ラムダ式の引数と中のパターンの変数が外の変数を隠せる [4.2](language.md#42-メソッドの中の名前)。型の中に型を書いて隠すことはない |
| 7.7.2.3 Hiding through inheritance | 入らない | 継承がない |
| 7.8 Namespace and type names | 一部 | 型の名前は 1 語 [4.1](language.md#41-名前空間と型) |
| 7.8.1 General | 一部 | `Cave.World` のように付けた名前と `global::` はない [4.1](language.md#41-名前空間と型) |
| 7.8.2 Unqualified names | 入る | 自分の名前空間、名前空間の外、`using` した名前空間の順 [4.1](language.md#41-名前空間と型)。`namespace` の後ろの `using` は、名前空間の外より先 [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 7.8.3 Fully qualified names | 入らない | 名前を付けて呼ばないので、全部を付けた名前は使わない |
| 7.9 Automatic memory management | 一部 | 使わなくなったメモリは自動で片付く。終わるときに呼ばれるメソッドはない [15](language.md#15-動き) |
| 7.10 Execution order | 入る | 書いた順に動く [9](language.md#9-式)。別の thread はない |

## 8 章 型

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 8 Types | 一部 | 使える型の一覧 [5](language.md#5-型) |
| 8.1 General | 一部 | 値の型とオブジェクトの型だけ。ポインターはない [5.1](language.md#51-一覧) |
| 8.2 Reference types | 一部 | クラス、`interface`、`string` と、引数の `Func`。`object` と配列はない [5.1](language.md#51-一覧) |
| 8.2.1 General | 一部 | クラス、`interface`、`string` と、引数の `Func`。クラスの変数にはオブジェクトへの参照が入る [6.1](language.md#61-class) |
| 8.2.2 Class types | 一部 | 継承のないクラス [6.1](language.md#61-class) |
| 8.2.3 The object type | 入らない | 何でも入る型はない。種類が決まっていれば `union`、決まっていなければ `interface` か型引数 |
| 8.2.4 The dynamic type | 入らない | 型は動かす前に全部決まる |
| 8.2.5 The string type | 一部 | `+`、`s[i]`、`s.Length` はない [5.4](language.md#54-string) |
| 8.2.6 Interface types | 一部 | 実装するのはクラスだけで、`interface` は別の `interface` を継げない [6.6](language.md#66-interface) |
| 8.2.7 Array types | 入らない | `List<T>` か `Grid<T>` |
| 8.2.8 Delegate types | 一部 | 引数の型の `Func<…>` だけ [5.6](language.md#56-func) |
| 8.3 Value types | 一部 | 数、`bool`、`enum`、`record struct`、`union`、タプル [5.1](language.md#51-一覧) |
| 8.3.1 General | 一部 | 数、`bool`、`enum`、`record struct`、`union`、タプル、その `T?` [5.1](language.md#51-一覧) |
| 8.3.2 The System.ValueType type | 入らない | 値をまとめて受ける型はない。型引数で受ける |
| 8.3.3 Default constructors | 入らない | `new V()` で 0 の値は作れない。部品を書く |
| 8.3.4 Struct types | 一部 | `record struct` だけ [6.3](language.md#63-record-struct) |
| 8.3.5 Simple types | 一部 | `bool` `byte` `int` `long` `float` `double` [5.1](language.md#51-一覧) |
| 8.3.6 Integral types | 一部 | `byte` `int` `long` [5.2](language.md#52-数) |
| 8.3.7 Floating-point types | 入る | [5.2](language.md#52-数) |
| 8.3.8 The Decimal type | 入らない | `double` か、小さい単位の整数を使う |
| 8.3.9 The Bool type | 入る | [5.1](language.md#51-一覧) |
| 8.3.10 Enumeration types | 一部 | 番号は見えない [6.5](language.md#65-enum) |
| 8.3.11 Tuple types | 一部 | [5.5](language.md#55-タプル) |
| 8.3.11.1 General | 一部 | 戻り値と局所変数の型。部品の名前を必ず書く [5.5](language.md#55-タプル) |
| 8.3.11.2 Eliding intermediate tuple creation | 一部 | どちらの値も先に計算してから `var (a, b)` に入れる。ある変数に入れる `(a, b) = (b, a)` はない [5.5](language.md#55-タプル) |
| 8.3.11.3 Runtime representation | 入らない | `ValueTuple` と `Item1` は書けない。名前を付ける |
| 8.3.12 Nullable value types | 一部 | `HasValue` と `Value` はなく、`is { } x` と `??` で取り出す [5.3](language.md#53-t) |
| 8.3.13 Boxing and unboxing | 入らない | 値を `object` や `interface` に入れることはない。種類が決まっていれば `union` に入れ、決まっていなければ型引数で受ける |
| 8.4 Constructed types | 一部 | `List<int>` のように、型引数を全部書いた型 [6.7](language.md#67-型引数) |
| 8.4.1 General | 入る | `List<int>` のように書く [2.3](language.md#23-型) |
| 8.4.2 Type arguments | 一部 | `Func` とタプルは、書ける所が限られる [5.5](language.md#55-タプル) [5.6](language.md#56-func) |
| 8.4.3 Open and closed types | 入る | 型引数を当てはめた型ごとに別の型になる [6.7](language.md#67-型引数) |
| 8.4.4 Bound and unbound types | 入らない | `List<>` のような、型引数のない型は書けない。`typeof` がない |
| 8.4.5 Satisfying constraints | 一部 | ライブラリのメソッドの `where T : struct` と `where T : class` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 8.5 Type parameters | 一部 | しまう、渡す、返す、ケースが `T` の `union` に入れること、キーと並べ替えに使うことだけ [6.7](language.md#67-型引数) |
| 8.6 Expression tree types | 入らない | 式を値として持つ仕組みはない |
| 8.7 The dynamic type | 入らない | 型は動かす前に全部決まる |
| 8.8 Unmanaged types | 入らない | `unmanaged` の型を問う所がない |
| 8.9 Reference Types and nullability | 一部 | `T?` は値でもオブジェクトでも同じに働く。いつも調べ、合わなければ error [5.3](language.md#53-t) |
| 8.9.1 General | 入る | いつも調べる [5.3](language.md#53-t) |
| 8.9.2 Non-nullable reference types | 入る | `T` に `null` は入らない [5.3](language.md#53-t) |
| 8.9.3 Nullable reference types | 一部 | 調べた後でも、`T?` のままでは使えない [5.3](language.md#53-t) |
| 8.9.4 Nullable context | 一部 | 切り替えはない。いつも `enable` [5.3](language.md#53-t) |
| 8.9.4.1 General | 入らない | 切り替えはない。いつも調べる |
| 8.9.4.2 Nullable disable | 入らない | 止められない |
| 8.9.4.3 Nullable annotations | 入らない | 書く所だけの切り替えはない |
| 8.9.4.4 Nullable warnings | 入らない | warning だけの切り替えはない |
| 8.9.4.5 Nullable enable | 一部 | いつも `enable` で、合わなければ error。`!` で止めることはできない [5.3](language.md#53-t) |
| 8.9.5 Nullabilities and null states | 一部 | [5.3](language.md#53-t) |
| 8.9.5.1 General | 一部 | `T` か `T?` かは型だけで決まる [5.3](language.md#53-t) |
| 8.9.5.2 Flow analysis | 一部 | C# は warning のために流れを追う。TinyC# は型だけで決め、合わなければ error [5.3](language.md#53-t) |
| 8.9.5.3 Type conversions | 一部 | `T` は `T?` になり、`T?` は `is { }` か `??` を通さないと `T` にならない。`List<T>` は `List<T?>` にもならない [10](language.md#10-変換) |

## 9 章 変数

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 9 Variables | 一部 | フィールド、引数、局所変数。変数への参照はない [4.2](language.md#42-メソッドの中の名前) |
| 9.1 General | 入る | 変数は、読む前に必ず値が入っている [8](language.md#8-文) |
| 9.2 Variable categories | 一部 | フィールド [7.1](language.md#71-フィールド)、値の引数 [7.2](language.md#72-メソッド)、局所変数 [8](language.md#8-文) |
| 9.2.1 General | 対象外 | 変数の種類の一覧 |
| 9.2.2 Static variables | 一部 | `static` フィールド [7.1](language.md#71-フィールド)。初めから 0 や `null` が入っていることはなく、初期値を書く |
| 9.2.3 Instance variables | 一部 | クラスのフィールドと、`record struct` の部品 [7.1](language.md#71-フィールド) |
| 9.2.3.1 General | 対象外 | フィールドの説明 |
| 9.2.3.2 Instance variables in classes | 一部 | `new` で作ったときに値が入る [6.1](language.md#61-class)。初めから 0 や `null` が入っていることはなく、初期値か `required` を書く |
| 9.2.3.3 Instance variables in structs | 一部 | `record struct` の部品。値と一緒に写る [6.3](language.md#63-record-struct) |
| 9.2.4 Array elements | 入らない | 配列はない。`List` の要素は標準ライブラリのもの |
| 9.2.5 Value parameters | 入る | [7.2](language.md#72-メソッド) |
| 9.2.6 Reference parameters | 入らない | `ref` の引数はない。結果を返す |
| 9.2.7 Output parameters | 入らない | `out` の引数はない。`T?` かタプルを返す |
| 9.2.8 Input parameters | 入らない | `in` の引数はない。値で渡す |
| 9.2.9 Local variables | 一部 | 必ず値を入れて宣言する [8](language.md#8-文) |
| 9.2.9.1 General | 一部 | 宣言、`var (a, b)`、`foreach`、パターンの変数。値のない宣言はない [8](language.md#8-文) |
| 9.2.9.2 Discards | 一部 | `_ = F();`、`var (a, _)`、パターンの `_` [8](language.md#8-文)。`var _`、`foreach (var _ in xs)`、ラムダ式の引数の `_` はなく、名前を書く |
| 9.3 Default values | 入らない | 書いていない 0 や `null` はない。初期値か `required` を書く |
| 9.4 Definite assignment | 一部 | [12](language.md#12-定数と流れ) |
| 9.4.1 General | 一部 | 局所変数は宣言で値が入るので、追うのはパターンの変数だけ [12](language.md#12-定数と流れ) |
| 9.4.2 Initially assigned variables | 一部 | 局所変数、引数、`foreach` の変数、フィールド [8](language.md#8-文)。`ref` と `in` の引数、配列の要素、`catch` の変数はない |
| 9.4.3 Initially unassigned variables | 一部 | 合わなかったパターンの変数だけ [12](language.md#12-定数と流れ) |
| 9.4.4 Precise rules for determining definite assignment | 一部 | [12](language.md#12-定数と流れ) |
| 9.4.4.1 General | 対象外 | 記法の説明 |
| 9.4.4.2 General rules for statements | 一部 | 前の文の後ろが、次の文の始まり。来ることのない文も、来るものとして調べる [12](language.md#12-定数と流れ) |
| 9.4.4.3 Block statements, checked, and unchecked statements | 一部 | block だけ。`checked` と `unchecked` の文はない [12](language.md#12-定数と流れ) |
| 9.4.4.4 Expression statements | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.5 Declaration statements | 一部 | 値のない宣言はない [12](language.md#12-定数と流れ) |
| 9.4.4.6 If statements | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.7 Switch statements | 一部 | どの値にも合う節のない `switch` には、どの節も通らずに後ろへ抜ける道もあるものとする [12](language.md#12-定数と流れ) |
| 9.4.4.8 While statements | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.9 Do statements | 入らない | `do` はない。`while (true)` と `break` |
| 9.4.4.10 For statements | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.11 Break, continue, and goto statements | 一部 | `goto` はない [12](language.md#12-定数と流れ) |
| 9.4.4.12 Throw statements | 入る | 抜けた道は数えない [12](language.md#12-定数と流れ) |
| 9.4.4.13 Return statements | 入る | 抜けた道は数えない [12](language.md#12-定数と流れ) |
| 9.4.4.14 Try-catch statements | 入らない | `try` はない |
| 9.4.4.15 Try-finally statements | 入らない | `try` はない |
| 9.4.4.16 Try-catch-finally statements | 入らない | `try` はない |
| 9.4.4.17 Foreach statements | 入る | 回さないこともあるので、中で合った変数は後ろで読めない [12](language.md#12-定数と流れ) |
| 9.4.4.18 Using statements | 入らない | `using` 文はない |
| 9.4.4.19 Lock statements | 入らない | `lock` はない |
| 9.4.4.20 Yield statements | 入らない | `yield` はない |
| 9.4.4.21 General rules for constant expressions | 一部 | 追うのは `while (true)` だけ。`if (true)` でも両方の道があるものとし、`&&` や `? :` の中の `true` と `false` も追わない [12](language.md#12-定数と流れ) |
| 9.4.4.22 General rules for simple expressions | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.23 General rules for expressions with embedded expressions | 入る | 左から順に見る [12](language.md#12-定数と流れ) |
| 9.4.4.24 Invocation expressions and object creation expressions | 入る | 左から順に見る [12](language.md#12-定数と流れ) |
| 9.4.4.25 Simple and deconstructing assignment expressions | 一部 | パターンの変数への代入。値のない局所変数はない [12](language.md#12-定数と流れ) |
| 9.4.4.26 && expressions | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.27 \|\| expressions | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.28 ! expressions | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.29 ?? expressions | 入る | `??` の右の中の変数は、後ろでは読めない [12](language.md#12-定数と流れ) |
| 9.4.4.30 ?: expressions | 一部 | 条件で合った変数は、合った側で読める。`c ? x is { } v : false` が `true` でも `v` は読めないので、`c && x is { } v` と書く [12](language.md#12-定数と流れ) |
| 9.4.4.31 Anonymous functions | 一部 | ラムダ式の中のパターンの変数は、その中だけ [4.2](language.md#42-メソッドの中の名前) |
| 9.4.4.32 Throw expressions | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.33 Rules for variables in local functions | 入らない | メソッドの中のメソッドはない |
| 9.4.4.34 is-pattern expressions | 入る | [12](language.md#12-定数と流れ) |
| 9.4.4.35 ?. expressions | 入らない | `?.` はない。`is { } x` で取り出す |
| 9.4.4.36 Boolean constant expressions | 一部 | `while (true)` のほかは、`true` や `false` と書いた条件も追わない。抜ける `break` のない `while (true)` の後ろは、ループの前と同じに読む [12](language.md#12-定数と流れ) |
| 9.4.4.37 ==/!= expressions | 入らない | `(x is A a) == true` の `a` は読めない。`== true` を書かない |
| 9.4.4.38 is operator and is pattern expressions | 一部 | `is` で問えるのはケースと有無だけなので、`(x is { } v) is true` とは書けない [12](language.md#12-定数と流れ) |
| 9.5 Variable references | 一部 | 代入できる所 [8](language.md#8-文)。`ref` で渡すことはない |
| 9.6 Atomicity of variable references | 入らない | 別の thread がない |
| 9.7 Reference variables and returns | 入らない | 変数への参照はない。結果を返す |
| 9.7.1 General | 入らない | 変数への参照はない |
| 9.7.2 Ref safe contexts | 入らない | 変数への参照はない |
| 9.7.2.1 General | 入らない | 変数への参照はない |
| 9.7.2.2 Local variable ref safe context | 入らない | 変数への参照はない |
| 9.7.2.3 Parameter ref safe context | 入らない | 変数への参照はない |
| 9.7.2.4 Field ref safe context | 入らない | 変数への参照はない |
| 9.7.2.5 Operators | 入らない | 変数への参照はない |
| 9.7.2.6 Function invocation | 入らない | 変数への参照はない |
| 9.7.2.7 Values | 入らない | 変数への参照はない |
| 9.7.2.8 Constructor invocations | 入らない | 変数への参照はない |
| 9.7.2.9 Limitations on reference variables | 入らない | 変数への参照はない |
| 9.7.3 The scoped modifier | 入らない | `scoped` はない |
| 9.7.4 Parameter scope variance | 入らない | 変数への参照はない |

## 10 章 変換

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 10 Conversions | 一部 | [10](language.md#10-変換) |
| 10.1 General | 一部 | 自動で変わるものと、数の `(int)x` だけ [10](language.md#10-変換) |
| 10.2 Implicit conversions | 一部 | [10](language.md#10-変換) |
| 10.2.1 General | 対象外 | 自動の変換の一覧 |
| 10.2.2 Identity conversion | 一部 | 型引数まで同じ型。タプルは部品の名前が違ってもよいが、`List` の中では名前も同じでなければならない。`List<Bat>` は `List<Bat?>` にならない [10](language.md#10-変換) |
| 10.2.3 Implicit numeric conversions | 一部 | `byte` `int` `long` `float` `double` の間 [10](language.md#10-変換)。`'a'` は `int` `long` `float` `double` になる [5.7](language.md#57-a) |
| 10.2.4 Implicit enumeration conversions | 入らない | `0` は `enum` にならない。名前を書く |
| 10.2.5 Implicit interpolated string conversions | 入らない | `$"…"` は `string` だけになる |
| 10.2.6 Implicit nullable conversions | 一部 | `T?` でないものから。`int` は `int?` にも `long?` にもなるが、`int?` は `long?` にならない [10](language.md#10-変換) |
| 10.2.7 Null literal conversions | 入る | [10](language.md#10-変換) |
| 10.2.8 Implicit reference conversions | 一部 | クラスから、実装した `interface` だけ [10](language.md#10-変換) |
| 10.2.9 Boxing conversions | 入らない | 値を `object` や `interface` には入れられない。`union` に入れる |
| 10.2.10 Implicit dynamic conversions | 入らない | `dynamic` はない |
| 10.2.11 Implicit constant expression conversions | 一部 | `int` の定数が、入るなら `byte` に [10](language.md#10-変換) |
| 10.2.12 Implicit conversions involving type parameters | 入らない | `T` の値は、ケースが `T` の `union` とライブラリの `T?` のほかには変わらない |
| 10.2.13 Implicit tuple conversions | 一部 | 部品がどれも変わるタプル [10](language.md#10-変換)。`(Low: 1, High: 2)` のように式の部品に名前は付けない [5.5](language.md#55-タプル) |
| 10.2.14 User-defined implicit conversions | 入らない | 書いた変換はない。`static` のメソッドを書く |
| 10.2.15 Anonymous function conversions and method group conversions | 一部 | ラムダ式を `Func` の引数に渡すことだけ [5.6](language.md#56-func) |
| 10.2.16 Default literal conversions | 入らない | `default` はない。値を書く |
| 10.2.17 Implicit throw conversions | 一部 | `??` の右、`? :` の片側、`switch` 式の行、メソッドの `=>` の後ろ [9](language.md#9-式)。ラムダ式の `=>` の後ろには書けない |
| 10.2.18 Switch expression conversion | 入る | [11](language.md#11-型の推論) |
| 10.2.19 Implicit object-creation conversions | 入らない | `new()` はない。型を書く |
| 10.2.20 Implicit conditional expression conversions | 入る | [11](language.md#11-型の推論) |
| 10.2.21 Anonymous function type conversion | 入らない | ラムダ式は変数に入れられない |
| 10.3 Explicit conversions | 一部 | [10](language.md#10-変換) |
| 10.3.1 General | 一部 | 数どうしの `(int)x` だけ [10](language.md#10-変換) |
| 10.3.2 Explicit numeric conversions | 一部 | `byte` `int` `long` `float` `double` の間 [10](language.md#10-変換) |
| 10.3.3 Explicit enumeration conversions | 入らない | `enum` と整数の間の変換はない。`switch` で書く |
| 10.3.4 Explicit nullable conversions | 入らない | `(int)x` は `int?` に書けない。`is { } v` で取り出す |
| 10.3.5 Explicit reference conversions | 入らない | `interface` からクラスへは戻せない。`union` にする |
| 10.3.6 Explicit tuple conversions | 入らない | タプルに `(…)` の変換は書けない。部品ごとに変える |
| 10.3.7 Unboxing conversions | 入らない | `object` に入れた値はない |
| 10.3.8 Explicit conversions involving type parameters | 入らない | `T` の値は変えられない。ラムダ式で受け取る |
| 10.3.9 User-defined explicit conversions | 入らない | 書いた変換はない。`static` のメソッドを書く |
| 10.4 Standard conversions | 入らない | 書いた変換がないので使わない |
| 10.4.1 General | 入らない | 書いた変換がないので使わない |
| 10.4.2 Standard implicit conversions | 入らない | 書いた変換がないので使わない |
| 10.4.3 Standard explicit conversions | 入らない | 書いた変換がないので使わない |
| 10.5 User-defined conversions | 入らない | `Cell.FromPoint(p)` のような `static` のメソッドを書く |
| 10.5.1 General | 入らない | 書いた変換はない |
| 10.5.2 Permitted user-defined conversions | 入らない | 書いた変換はない |
| 10.5.3 Evaluation of user-defined conversions | 入らない | 書いた変換はない |
| 10.5.4 User-defined implicit conversions | 入らない | 書いた変換はない |
| 10.5.5 User-defined explicit conversions | 入らない | 書いた変換はない |
| 10.6 Conversions involving nullable types | 一部 | [10](language.md#10-変換) |
| 10.6.1 Nullable Conversions | 一部 | `T?` でないものから `T?` へだけ。`int` は `long?` にもなる [10](language.md#10-変換) |
| 10.6.2 Lifted conversions | 入らない | 書いた変換がないので使わない |
| 10.7 Anonymous function conversions | 一部 | [5.6](language.md#56-func) |
| 10.7.1 General | 一部 | 引数の型が決まっている `Func` の引数だけ [5.6](language.md#56-func) |
| 10.7.2 Evaluation of anonymous function conversions to delegate types | 一部 | 外の変数を読むだけなので、いつ作っても同じ [9](language.md#9-式) |
| 10.7.3 Evaluation of lambda expression conversions to expression tree types | 入らない | 式を値として持つ仕組みはない |
| 10.8 Method group conversions | 入らない | メソッドの名前は渡せない。`x => IsNear(x)` と書く |

## 11 章 パターン

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 11 Patterns and pattern matching | 一部 | [13](language.md#13-パターンと-switch) |
| 11.1 General | 一部 | `is` に書けるのは型と有るか無いかだけ。値は `==` で比べる [13](language.md#13-パターンと-switch) |
| 11.2 Pattern forms | 一部 | [2.6](language.md#26-パターン) |
| 11.2.1 General | 一部 | 合うことのないパターンは error [13](language.md#13-パターンと-switch)。パターンを囲む `( )` はない [2.6](language.md#26-パターン) |
| 11.2.2 Declaration pattern | 一部 | `union` のケースだけ `Hit h` [13](language.md#13-パターンと-switch) |
| 11.2.3 Constant pattern | 一部 | `switch` の中だけ。リテラル、`const`、`enum` の名前で、計算は書けない [13](language.md#13-パターンと-switch) |
| 11.2.4 Var pattern | 一部 | `switch` の中の `var n` だけ [2.6](language.md#26-パターン) |
| 11.2.5 Positional pattern | 一部 | `switch` の中で、タプルだけ。`record struct` は部品を `(v.X, v.Y)` と並べてかける [13](language.md#13-パターンと-switch) |
| 11.2.6 Property pattern | 一部 | `{ } x` だけ。中の部品は取り出してから見る [2.6](language.md#26-パターン) |
| 11.2.7 Discard pattern | 入る | [2.6](language.md#26-パターン) |
| 11.2.8 Type pattern | 一部 | `union` のケースだけ [13](language.md#13-パターンと-switch) |
| 11.2.9 Relational pattern | 入らない | `if (x < 3)` と書く |
| 11.2.10 Logical pattern | 一部 | `or` と、`is` のすぐ後ろの `not` [2.6](language.md#26-パターン)。`and` は `&&` で書く |
| 11.2.11 List pattern | 入らない | `Count` と `xs[0]` を見る |
| 11.2.12 Slice pattern | 入らない | `Skip` と `Take` を使う |
| 11.3 Pattern subsumption | 一部 | 届かない行は error [13](language.md#13-パターンと-switch)。`enum` の名前を全部書いた後ろの `_` も届かない行に数える |
| 11.4 Pattern exhaustiveness | 一部 | 全部の場合を書かなければ error [13](language.md#13-パターンと-switch)。式でない `switch` も同じで、`enum` は名前を全部書けばよい |

## 12 章 式

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 12 Expressions | 一部 | [9](language.md#9-式) |
| 12.1 General | 対象外 | 式の章の案内 |
| 12.2 Expression classifications | 一部 | [9](language.md#9-式) |
| 12.2.1 General | 一部 | 値、変数、型の名前、呼ぶ所のメソッドの名前だけ [2.5](language.md#25-式) |
| 12.2.2 Values of expressions | 入る | [9](language.md#9-式) |
| 12.3 Static and Dynamic Binding | 一部 | どの式も、動かす前に決まる [11](language.md#11-型の推論) |
| 12.3.1 General | 対象外 | 2 つの決め方の説明 |
| 12.3.2 Binding-time | 入る | 動かす前 [11](language.md#11-型の推論) |
| 12.3.3 Dynamic binding | 入らない | `dynamic` はない |
| 12.3.4 Types of subexpressions | 入る | 中の式の型から決める [11](language.md#11-型の推論) |
| 12.4 Operators | 一部 | [9.1](language.md#91-演算子の表) |
| 12.4.1 General | 入る | 左から計算する [9](language.md#9-式) |
| 12.4.2 Operator precedence and associativity | 入る | [2.5](language.md#25-式) |
| 12.4.3 Operator overloading | 一部 | `+` `-` `*` `/` `%` と前の `-` だけ [7.4](language.md#74-演算子) |
| 12.4.4 Unary operator overload resolution | 一部 | 前の `-` だけ。合うものはちょうど 1 つ [7.4](language.md#74-演算子) |
| 12.4.5 Binary operator overload resolution | 一部 | 合うものがちょうど 1 つでなければ error [7.4](language.md#74-演算子) |
| 12.4.6 Candidate user-defined operators | 一部 | 左の型と右の型に書いてあるもの [7.4](language.md#74-演算子) |
| 12.4.7 Numeric promotions | 一部 | [9.1](language.md#91-演算子の表) |
| 12.4.7.1 General | 一部 | [9.1](language.md#91-演算子の表) |
| 12.4.7.2 Unary numeric promotions | 一部 | `byte` は `int` になる [9.1](language.md#91-演算子の表) |
| 12.4.7.3 Binary numeric promotions | 一部 | `double`、`float`、`long`、`int` の順 [9.1](language.md#91-演算子の表) |
| 12.4.8 Lifted operators | 一部 | `==` と `!=` だけ [9.1](language.md#91-演算子の表)。ほかは `is { } x` で取り出してから計算する |
| 12.5 Member lookup | 一部 | [4.2](language.md#42-メソッドの中の名前) |
| 12.5.1 General | 一部 | 1 つの型に、1 つの名前は 1 つ [7.2](language.md#72-メソッド) |
| 12.5.2 Base types | 入らない | 継承がない |
| 12.6 Function members | 一部 | [7](language.md#7-メンバー) |
| 12.6.1 General | 一部 | メソッド、演算子、`record struct` の `new` [7](language.md#7-メンバー) |
| 12.6.2 Argument lists | 一部 | [9](language.md#9-式) |
| 12.6.2.1 General | 一部 | 値だけを渡す [9](language.md#9-式) |
| 12.6.2.2 Corresponding parameters | 一部 | 順番か名前で対応する。名前を付けたものは後ろに書く [9](language.md#9-式) |
| 12.6.2.3 Run-time evaluation of argument lists | 入る | 書いた順に計算する [9](language.md#9-式) |
| 12.6.3 Type inference | 一部 | [11](language.md#11-型の推論) |
| 12.6.3.1 General | 入る | 型引数は、全部書くか、1 つも書かない [11](language.md#11-型の推論) |
| 12.6.3.2 The first phase | 入る | 引数の型から集める。ラムダ式は後 [11](language.md#11-型の推論) |
| 12.6.3.3 The second phase | 入る | 引数の型が決まったラムダ式から読む [11](language.md#11-型の推論) |
| 12.6.3.4 Input types | 一部 | ラムダ式の引数の型。メソッドの名前は渡せない [11](language.md#11-型の推論) |
| 12.6.3.5 Output types | 一部 | ラムダ式の中身の型。メソッドの名前は渡せない [11](language.md#11-型の推論) |
| 12.6.3.6 Dependence | 入る | 引数の型が決まってから中身を読む [11](language.md#11-型の推論) |
| 12.6.3.7 Input type inferences | 一部 | 引数の型と、`[ ]` の要素、タプルの部品から集める。引数の型を書いたラムダ式はない [11](language.md#11-型の推論) |
| 12.6.3.8 Output type inferences | 一部 | ラムダ式の中身の型だけ [11](language.md#11-型の推論) |
| 12.6.3.9 Explicit parameter type inferences | 入らない | ラムダ式の引数に型は書かない |
| 12.6.3.10 Exact inferences | 入る | `List<T>` などの中 [11](language.md#11-型の推論) |
| 12.6.3.11 Lower-bound inferences | 一部 | クラスが 1 度だけ実装した `interface` の型引数も集める。`Func<Bat>` の結果を `IActor` としては集めない [11](language.md#11-型の推論) |
| 12.6.3.12 Upper-bound inferences | 入らない | `Func` の引数の型は、ちょうどその型として集める。`Func<IActor, int>` は `Func<Bat, int>` にならない [11](language.md#11-型の推論) |
| 12.6.3.13 Fixing | 一部 | ほかの全部から変換できる型に決まる。変数から来た `Bat?` に決まるときは、`Same<Bat?>(bat)` と型引数を書く [11](language.md#11-型の推論) |
| 12.6.3.14 Inferred return type | 一部 | 中身の式の型。`{ }` の中身はない [11](language.md#11-型の推論) |
| 12.6.3.15 Explicit return type inference | 入らない | ラムダ式に戻り値の型は書かない |
| 12.6.3.16 Type inference for conversion of method groups | 入らない | メソッドの名前は渡せない |
| 12.6.3.17 Finding the best common type of a set of expressions | 一部 | `? :` と `switch` 式 [11](language.md#11-型の推論) |
| 12.6.4 Overload resolution | 一部 | [7.2](language.md#72-メソッド) |
| 12.6.4.1 General | 一部 | 選ぶのは、演算子 [7.4](language.md#74-演算子) と、拡張メソッド [7.3](language.md#73-拡張メソッド) と、ライブラリの数のメソッド [18](language.md#18-ライブラリのファイルだけに書けるもの) だけ |
| 12.6.4.2 Applicable function member | 一部 | 引数が自動で変わるもの [7.4](language.md#74-演算子) |
| 12.6.4.3 Better function member | 一部 | ライブラリの数のメソッドだけ。渡した数が全部入る、最も狭い種類 [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 12.6.4.4 Better parameter-passing mode | 入らない | `in` と `ref` はない |
| 12.6.4.5 Better conversion from expression | 一部 | ライブラリの数のメソッドだけ。`1` は `byte` に入っても `int` に決まるので、`byte` のものは並べて書けない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 12.6.4.6 Exactly matching expression | 入らない | よりよい変換を選ぶ所はない。型を書く |
| 12.6.4.7 Better conversion target | 一部 | 数の種類の狭い順だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 12.6.4.8 Overloading in generic classes | 入らない | 同じ名前のメソッドはない |
| 12.6.5 Compile-time checking of dynamic member invocation | 入らない | `dynamic` はない |
| 12.6.6 Function member invocation | 一部 | [9](language.md#9-式) |
| 12.6.6.1 General | 入る | `a.F(b)` は `a`、`b` の順に計算して呼ぶ [9](language.md#9-式) |
| 12.6.6.2 Invocations on boxed instances | 入らない | `object` や `interface` に入れた値はない |
| 12.7 Deconstruction | 一部 | ばらせるのはタプルだけ。入れ子は 1 つずつばらす [5.5](language.md#55-タプル) |
| 12.8 Primary expressions | 一部 | [2.5](language.md#25-式) |
| 12.8.1 General | 対象外 | 式の種類の一覧 |
| 12.8.2 Literals | 一部 | `'a'` は、整数の要る所だけ [3](language.md#3-字句)、[5.7](language.md#57-a) |
| 12.8.3 Interpolated string expressions | 一部 | 1 行の `$"…"`。形式は `F2` `D3` `X2` のように数まで書く。幅の `{x,5}` はない [14](language.md#14-等しさキー順序表示) |
| 12.8.4 Simple names | 入る | [4.2](language.md#42-メソッドの中の名前) |
| 12.8.5 Parenthesized expressions | 入る | [2.5](language.md#25-式) |
| 12.8.6 Tuple literals | 一部 | 部品に名前は書かない [5.5](language.md#55-タプル) |
| 12.8.7 Member access | 一部 | [4.2](language.md#42-メソッドの中の名前) |
| 12.8.7.1 General | 一部 | フィールド、部品、メソッド、`enum` の名前 [4.2](language.md#42-メソッドの中の名前) |
| 12.8.7.2 Identical simple names and type names | 入る | [4.2](language.md#42-メソッドの中の名前) |
| 12.8.8 Null Conditional Member Access | 入らない | `if (x is { } v) v.F();` |
| 12.8.9 Null-forgiving expressions | 入らない | `is { } v` か `??` で取り出す |
| 12.8.9.1 General | 入らない | `x!` はない |
| 12.8.9.2 Overriding a “maybe null” determination | 入らない | `x!` はない |
| 12.8.9.3 Overriding other null analysis warnings | 入らない | `x!` はない。warning がない |
| 12.8.10 Invocation expressions | 一部 | [9](language.md#9-式) |
| 12.8.10.1 General | 一部 | メソッドと `Func` の引数 [9](language.md#9-式) |
| 12.8.10.2 Method invocations | 一部 | 名前で 1 つに決まる [7.2](language.md#72-メソッド)。値のメソッドの途中で変わりうるフィールドに対しては呼べない [9](language.md#9-式) |
| 12.8.10.3 Extension method invocations | 一部 | 近い所に、合うものがちょうど 1 つ [7.3](language.md#73-拡張メソッド) |
| 12.8.10.4 Delegate invocations | 一部 | `Func` の引数だけ [5.6](language.md#56-func) |
| 12.8.11 Null Conditional Invocation Expression | 入らない | `if (x is { } v) v.F();` |
| 12.8.12 Element access | 一部 | [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 12.8.12.1 General | 一部 | `List`、`Dictionary`、`Grid` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 12.8.12.2 Array access | 入らない | 配列はない |
| 12.8.12.3 String access | 入らない | `Chars()` か `Utf8()` を使う |
| 12.8.12.4 Indexer access | 一部 | 標準ライブラリの 3 つの型だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 12.8.13 Null Conditional Element Access | 入らない | `if (x is { } v)` で取り出してから読む |
| 12.8.14 This access | 一部 | クラスと値のメソッドの中。代入はできない [4.2](language.md#42-メソッドの中の名前)。値の `this` は、メソッドの途中で変わらない [9](language.md#9-式) |
| 12.8.15 Base access | 入らない | 継承がない |
| 12.8.16 Postfix increment and decrement operators | 一部 | 文としてだけ、数だけ [8](language.md#8-文) |
| 12.8.17 The new operator | 一部 | [9](language.md#9-式) |
| 12.8.17.1 General | 一部 | クラスと `record struct` だけ [9](language.md#9-式) |
| 12.8.17.2 Object creation expressions | 一部 | クラスは `new C { … }`、`record struct` は `new V(…)` [9](language.md#9-式) |
| 12.8.17.2.1 General | 一部 | クラスは `new C { … }`、`record struct` は `new V(…)` [9](language.md#9-式) |
| 12.8.17.3 Object initializers | 一部 | クラスのフィールドだけ [9](language.md#9-式) |
| 12.8.17.3.1 Collection initializers | 入らない | `[a, b]` と書く |
| 12.8.17.4 Anonymous object creation expressions | 入らない | `record struct` を作るか、タプルを返す |
| 12.8.17.5 Array creation expressions | 入らない | `[a, b]` か `Lists.Repeat(0, n)` |
| 12.8.17.6 Delegate creation expressions | 入らない | ラムダ式を引数に渡す |
| 12.8.18 The typeof operator | 入らない | 型を値として持たない |
| 12.8.19 The sizeof operator | 入らない | 型の大きさを使う仕事がない |
| 12.8.20 The checked and unchecked operators | 入らない | いつも折り返す。定数の計算だけは error になる |
| 12.8.21 Default value expressions | 入らない | 値を書く |
| 12.8.22 Stack allocation | 入らない | `List<T>` を使う |
| 12.8.23 The nameof operator | 入らない | 文字列を書く |
| 12.8.24 Anonymous method expressions | 入らない | `x => x + 1` |
| 12.9 Unary operators | 一部 | [9.1](language.md#91-演算子の表) |
| 12.9.1 General | 対象外 | 前に付く演算子の一覧 |
| 12.9.2 Unary plus operator | 入らない | `+x` は `x` と書く |
| 12.9.3 Unary minus operator | 一部 | `decimal` はない [9.1](language.md#91-演算子の表) |
| 12.9.4 Logical negation operator | 入る | [9.1](language.md#91-演算子の表) |
| 12.9.5 Bitwise complement operator | 一部 | 整数だけ。`enum` にはない [9.1](language.md#91-演算子の表) |
| 12.9.6 Index from-end operator | 入らない | `xs[xs.Count - 1]` と書く |
| 12.9.7 Prefix increment and decrement operators | 入らない | `x++;` と書く |
| 12.9.8 Cast expressions | 一部 | 数どうしだけ [10](language.md#10-変換) |
| 12.9.9 Await expressions | 入らない | どこまで進んだかをフィールドに持つ |
| 12.9.9.1 General | 入らない | `await` はない |
| 12.9.9.2 Awaitable expressions | 入らない | `await` はない |
| 12.9.9.3 Classification of await expressions | 入らない | `await` はない |
| 12.9.9.4 Run-time evaluation of await expressions | 入らない | `await` はない |
| 12.10 With expressions | 一部 | `record struct` だけ [9](language.md#9-式) |
| 12.11 Range operator | 入らない | `Skip` と `Take` を使う |
| 12.12 Switch expression | 一部 | `when` はない。行が足りなければ error [13](language.md#13-パターンと-switch) |
| 12.13 Arithmetic operators | 一部 | [9.1](language.md#91-演算子の表) |
| 12.13.1 General | 一部 | 整数はあふれたら折り返す。`checked` はない [15](language.md#15-動き) |
| 12.13.2 Multiplication operator | 一部 | `decimal` はない [9.1](language.md#91-演算子の表) |
| 12.13.3 Division operator | 一部 | 0 で割ると、整数は bug、小数は無限大か NaN [15](language.md#15-動き) |
| 12.13.4 Remainder operator | 一部 | 符号は左と同じ。`decimal` はない [15](language.md#15-動き) |
| 12.13.5 Addition operator | 一部 | 文字列、`enum`、`Func` の `+` はない [9.1](language.md#91-演算子の表) |
| 12.13.6 Subtraction operator | 一部 | `enum` と `Func` の `-` はない [9.1](language.md#91-演算子の表) |
| 12.14 Shift operators | 一部 | 左は `int` `long` `byte`、右は `int` か `byte` [15](language.md#15-動き) |
| 12.15 Relational and type-testing operators | 一部 | [9.1](language.md#91-演算子の表) |
| 12.15.1 General | 一部 | [9.1](language.md#91-演算子の表) |
| 12.15.2 Integer comparison operators | 一部 | `byte` `int` `long` [9.1](language.md#91-演算子の表) |
| 12.15.3 Floating-point comparison operators | 入る | NaN は何とも等しくない [14](language.md#14-等しさキー順序表示) |
| 12.15.4 Decimal comparison operators | 入らない | `decimal` はない |
| 12.15.5 Boolean equality operators | 入る | [9.1](language.md#91-演算子の表) |
| 12.15.6 Enumeration comparison operators | 入る | 書いた順に比べる [6.5](language.md#65-enum) |
| 12.15.7 Reference type equality operators | 一部 | 同じクラスか `interface`、クラスとその `interface`。同じオブジェクトか [14](language.md#14-等しさキー順序表示) |
| 12.15.8 String equality operators | 入る | 中身が同じか [14](language.md#14-等しさキー順序表示) |
| 12.15.9 Delegate equality operators | 入らない | `Func` に `==` はない |
| 12.15.10 Equality operators between nullable value types and the null literal | 一部 | `T?` と `null` [5.3](language.md#53-t)。`null == null` はない |
| 12.15.11 Tuple equality operators | 入らない | `record struct` にして比べる |
| 12.15.12 The is operator | 一部 | [13](language.md#13-パターンと-switch) |
| 12.15.12.1 The is-type operator | 一部 | `union` のケースだけ [13](language.md#13-パターンと-switch) |
| 12.15.12.2 The is-pattern operator | 一部 | `union` のケースと `{ } x` だけ。その前に `not` を書ける。`Miss or Late` とも並べられる [13](language.md#13-パターンと-switch) |
| 12.15.13 The as operator | 入らない | `is Hit h` で取り出す |
| 12.16 Logical operators | 一部 | [9.1](language.md#91-演算子の表) |
| 12.16.1 General | 一部 | [9.1](language.md#91-演算子の表) |
| 12.16.2 Integer logical operators | 一部 | `byte` `int` `long` [9.1](language.md#91-演算子の表) |
| 12.16.3 Enumeration logical operators | 入らない | 旗を並べるなら `int` の定数か、`bool` のフィールド |
| 12.16.4 Boolean logical operators | 入る | [9.1](language.md#91-演算子の表) |
| 12.16.5 Nullable Boolean & and \| operators | 入らない | `bool?` は `is { } x` で取り出す |
| 12.17 Conditional logical operators | 一部 | [9.1](language.md#91-演算子の表) |
| 12.17.1 General | 入る | 要る側だけを計算する [9](language.md#9-式) |
| 12.17.2 Boolean conditional logical operators | 入る | [9.1](language.md#91-演算子の表) |
| 12.17.3 User-defined conditional logical operators | 入らない | `bool` を返すメソッドを書く |
| 12.18 The null coalescing operator | 一部 | 左は `T?` だけ。`x ?? null` はない [5.3](language.md#53-t) |
| 12.19 The throw expression operator | 一部 | `??` の右、`? :` の両側、`switch` 式の行、`=>` のメソッドだけ [9](language.md#9-式) |
| 12.20 Declaration expressions | 一部 | `var (a, b) = …;` [5.5](language.md#55-タプル) と `_ = F();` [8](language.md#8-文) だけ。`out var` はない |
| 12.21 Conditional operator | 一部 | 値を選ぶだけ。`ref` はない [11](language.md#11-型の推論) |
| 12.22 Anonymous function expressions | 一部 | [9](language.md#9-式) |
| 12.22.1 General | 一部 | 引数に渡す、中身が式 1 つのものだけ [9](language.md#9-式) |
| 12.22.2 Anonymous function signatures | 一部 | 型は書かない。既定値もない。使わない引数にも名前を付け、`_` とは書けない [9](language.md#9-式) |
| 12.22.3 Anonymous function bodies | 一部 | 式 1 つだけ [9](language.md#9-式) |
| 12.22.4 Overload resolution | 一部 | 型は引数から決まる [11](language.md#11-型の推論) |
| 12.22.5 Anonymous functions and dynamic binding | 入らない | `dynamic` はない |
| 12.22.6 Outer variables | 一部 | [9](language.md#9-式) |
| 12.22.6.1 General | 一部 | 読めるが、変えられない [9](language.md#9-式) |
| 12.22.6.2 Captured outer variables | 一部 | 呼び出しの間だけ使うので、変数の残り方は見えない [9](language.md#9-式) |
| 12.22.6.3 Instantiation of local variables | 入らない | 変数を持って残るラムダ式がないので、見えない |
| 12.22.7 Evaluation of anonymous function expressions | 入る | 呼んだときに中身を計算する [5.6](language.md#56-func) |
| 12.22.8 Anonymous function type | 入らない | ラムダ式を `var` に入れられない |
| 12.22.9 Implementation Example | 対象外 | 作り方の例 |
| 12.23 Query expressions | 一部 | `xs.Where(x => …).Select(x => …)` と書く。query 式はなく、`from` や `select` は名前に使える [3](language.md#3-字句) |
| 12.23.1 General | 入らない | `Where` と `Select` を呼ぶ |
| 12.23.2 Ambiguities in query expressions | 一部 | `from` や `select` は名前に使える。`from` のすぐ後ろに `with` は書けない。別の名前にする [3](language.md#3-字句) |
| 12.23.3 Query expression translation | 入らない | query 式はない |
| 12.23.3.1 General | 入らない | query 式はない |
| 12.23.3.2 Query expressions with continuations | 入らない | query 式はない |
| 12.23.3.3 Explicit range variable types | 入らない | query 式はない |
| 12.23.3.4 Degenerate query expressions | 入らない | query 式はない |
| 12.23.3.5 From, let, where, join and orderby clauses | 入らない | `Where`、`Select`、`OrderBy` を呼ぶ |
| 12.23.3.6 Select clauses | 入らない | `Select` を呼ぶ |
| 12.23.3.7 Group clauses | 入らない | `Dictionary` に集める |
| 12.23.3.8 Transparent identifiers | 入らない | query 式はない |
| 12.23.4 The query-expression pattern | 入らない | query 式はない |
| 12.24 Assignment operators | 一部 | [8](language.md#8-文) |
| 12.24.1 General | 一部 | 代入は文だけで、値を持たない [8](language.md#8-文) |
| 12.24.2 Simple assignment | 一部 | 局所変数、引数、フィールド、要素 [8](language.md#8-文) |
| 12.24.3 Deconstructing assignment | 一部 | [5.5](language.md#55-タプル) |
| 12.24.3.1 General | 一部 | 新しい名前に受ける `var (a, b) = …;` だけ。`(a, b) = (b, a);` はない [5.5](language.md#55-タプル) |
| 12.24.3.2 Abridged deconstructors | 一部 | `var (a, b) = …;`。入れ子の `var (a, (b, c))` はない [5.5](language.md#55-タプル) |
| 12.24.4 Ref assignment | 入らない | 変数への参照はない |
| 12.24.5 Compound assignment | 一部 | `??=` はない。`if (x == null) x = y;` と書く [8](language.md#8-文) |
| 12.24.6 Event assignment | 入らない | イベントはない。起きたことを返す |
| 12.25 Expression | 対象外 | 文法のまとめ |
| 12.26 Constant expressions | 一部 | `nameof`、`sizeof`、`default` と、`enum` から数への変換はない [12](language.md#12-定数と流れ) |
| 12.27 Boolean expressions | 一部 | `bool` だけ [8](language.md#8-文) |

## 13 章 文

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 13 Statements | 一部 | [8](language.md#8-文) |
| 13.1 General | 対象外 | 文の種類の一覧 |
| 13.2 End points and reachability | 一部 | 定数の条件は `while (true)` だけを見る [12](language.md#12-定数と流れ) |
| 13.3 Blocks | 入る | [8](language.md#8-文) |
| 13.3.1 General | 入る | [2.4](language.md#24-文) |
| 13.3.2 Statement lists | 入る | 来ることのない文も書ける [8](language.md#8-文) |
| 13.4 The empty statement | 入らない | `;` だけの文はない。`{ }` と書く |
| 13.5 Labeled statements | 一部 | ループの名前だけ [8](language.md#8-文) |
| 13.6 Declaration statements | 一部 | [8](language.md#8-文) |
| 13.6.1 General | 一部 | 局所変数だけ [8](language.md#8-文) |
| 13.6.2 Local variable declarations | 一部 | [8](language.md#8-文) |
| 13.6.2.1 General | 一部 | 1 行に 1 つ、必ず値を入れる [8](language.md#8-文) |
| 13.6.2.2 Implicitly typed local variable declarations | 一部 | `var`。右の型に `?` がなければ、後から `null` は入れられない。`Bat? bat = …` と書く [8](language.md#8-文) |
| 13.6.2.3 Explicitly typed local variable declarations | 一部 | 1 行に 1 つ [8](language.md#8-文) |
| 13.6.2.4 Explicitly typed ref local variable declarations | 入らない | 変数への参照はない |
| 13.6.3 Local constant declarations | 入らない | 型の `const` にする |
| 13.6.4 Local function declarations | 入らない | 型の中のメソッドにする |
| 13.7 Expression statements | 一部 | 代入、`++`、`--`、戻り値のない呼び出し、`_ = F();` [8](language.md#8-文) |
| 13.8 Selection statements | 一部 | [8](language.md#8-文) |
| 13.8.1 General | 対象外 | 分かれる文の一覧 |
| 13.8.2 The if statement | 入る | [2.4](language.md#24-文) |
| 13.8.3 The switch statement | 一部 | 全部の場合を書く。`case 1: case 2:` は `case 1 or 2:` と書く。`goto case` と `when` はない [13](language.md#13-パターンと-switch) |
| 13.9 Iteration statements | 一部 | [8](language.md#8-文) |
| 13.9.1 General | 対象外 | 回す文の一覧 |
| 13.9.2 The while statement | 入る | [2.4](language.md#24-文) |
| 13.9.3 The do statement | 入らない | `while (true)` と `break` |
| 13.9.4 The for statement | 一部 | 回す変数は 1 つ、進める所も 1 つ。どこも省けない [2.4](language.md#24-文) |
| 13.9.5 The foreach statement | 一部 | [8](language.md#8-文) |
| 13.9.5.1 General | 一部 | `List` だけ [8](language.md#8-文) |
| 13.9.5.2 Synchronous foreach | 一部 | `List` だけ [8](language.md#8-文) |
| 13.9.5.3 Asynchronous foreach | 入らない | `await` はない |
| 13.9.5.4 Deconstructing foreach | 一部 | `foreach (var (key, value) in map.Pairs())`。ばらせるのはタプルだけで、`(var key, var value)` とは書けない [8](language.md#8-文) |
| 13.10 Jump statements | 一部 | [8](language.md#8-文) |
| 13.10.1 General | 一部 | `goto` はない [8](language.md#8-文) |
| 13.10.2 The break statement | 入る | [8](language.md#8-文) |
| 13.10.3 The continue statement | 入る | [8](language.md#8-文) |
| 13.10.4 The goto statement | 入らない | 名前の付いた `break` か、メソッドに分ける |
| 13.10.5 The return statement | 一部 | `ref` はない [8](language.md#8-文) |
| 13.10.6 The throw statement | 一部 | `throw new Exception(文字列);` だけ [8](language.md#8-文) |
| 13.11 The try statement | 入らない | 失敗は `T?` か `union` で返す |
| 13.12 The checked and unchecked statements | 入らない | いつも折り返す |
| 13.13 The lock statement | 入らない | thread がない |
| 13.14 The using statement | 入らない | 片付けのメソッドを呼ぶ |
| 13.14.1 General | 入らない | 片付けのメソッドを呼ぶ |
| 13.14.2 Using declaration | 入らない | 片付けのメソッドを呼ぶ |
| 13.15 The yield statement | 入らない | `List` を作って返す |

## 14 章 名前空間

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 14 Namespaces | 一部 | [4.1](language.md#41-名前空間と型) |
| 14.1 General | 一部 | [4.1](language.md#41-名前空間と型) |
| 14.2 Compilation units | 一部 | `using`、`namespace`、型の順 [2.1](language.md#21-ファイル)。ライブラリのファイルでは `namespace` が先 [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 14.3 Namespace declarations | 一部 | 1 ファイルに 1 つ、1 語の `namespace Cave;` だけ [4.1](language.md#41-名前空間と型) |
| 14.4 Extern alias directives | 入らない | 同じ名前の別のライブラリを使い分けることはない |
| 14.5 Global using directives | 入らない | `TinySystem` はいつも見える。ほかはファイルごとに `using` を書く |
| 14.5.1 General | 入らない | ファイルごとに `using` を書く |
| 14.5.2 Global using alias directives | 入らない | `record struct` を作る |
| 14.5.3 Global using namespace directives | 入らない | ファイルごとに `using` を書く |
| 14.5.4 Global using static directives | 入らない | 型の名前を書く |
| 14.6 Using directives | 一部 | [4.1](language.md#41-名前空間と型) |
| 14.6.1 General | 一部 | 名前空間の `using` だけ [4.1](language.md#41-名前空間と型) |
| 14.6.2 Using alias directives | 入らない | 別名はない。`record struct` を作る |
| 14.6.3 Using namespace directives | 一部 | プログラムとライブラリの 1 語の名前だけ。同じものは 1 度だけ。`using System;` のような .NET の名前は書かない [4.1](language.md#41-名前空間と型) |
| 14.6.4 Using static directives | 入らない | 型の名前を書く |
| 14.7 Namespace member declarations | 一部 | 型だけ [2.1](language.md#21-ファイル) |
| 14.8 Type declarations | 一部 | `class`、`static class`、`record struct`、`union`、`enum`、`interface` [6](language.md#6-型の宣言) |
| 14.9 Qualified alias member | 入らない | `global::` はない |
| 14.9.1 General | 入らない | `global::` はない |
| 14.9.2 Uniqueness of aliases | 入らない | 別名はない |

## 15 章 クラス

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 15 Classes | 一部 | [6.1](language.md#61-class) |
| 15.1 General | 対象外 | クラスの章の案内 |
| 15.2 Class declarations | 一部 | [6.1](language.md#61-class) |
| 15.2.1 General | 一部 | `class 名前<T> : interface の一覧 { … }` [2.2](language.md#22-型の宣言) |
| 15.2.2 Class modifiers | 一部 | `static` だけ [6.2](language.md#62-static-class) |
| 15.2.2.1 General | 一部 | `static` だけ [6.2](language.md#62-static-class)。`public` は付けない。ライブラリでは `internal` も付く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 15.2.2.2 Abstract classes | 入らない | `interface` か `union` を使う |
| 15.2.2.3 Sealed classes | 入らない | 継承がないので、いつも継げない |
| 15.2.2.4 Static classes | 一部 | 型引数は持てない [6.2](language.md#62-static-class) |
| 15.2.2.4.1 General | 一部 | 型引数は持てない。メソッドに付ける [6.7](language.md#67-型引数) |
| 15.2.2.4.2 Referencing static class types | 一部 | `S.X` と書くときだけ。変数や `List` の型にはできず、`typeof` もない [6.2](language.md#62-static-class) |
| 15.2.3 Type parameters | 一部 | 属性は付けられない [6.7](language.md#67-型引数) |
| 15.2.4 Class base specification | 一部 | [6.1](language.md#61-class) |
| 15.2.4.1 General | 一部 | `interface` だけを並べる [6.1](language.md#61-class) |
| 15.2.4.2 Base classes | 入らない | 継承はない。`interface` か `union` を使う |
| 15.2.4.3 Interface implementations | 入る | [6.1](language.md#61-class) |
| 15.2.5 Type parameter constraints | 一部 | ライブラリのメソッドの `where T : struct` と `where T : class` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの)。型の宣言には書けない。ほかはラムダ式か `interface` で受け取る |
| 15.2.6 Class body | 入る | [2.2](language.md#22-型の宣言) |
| 15.2.7 Partial type declarations | 一部 | ライブラリだけ。分けて書けるのは `static partial class` だけで、ほかの `partial` の型は 1 か所にだけ書く。もう片方は .NET 用の別のファイルに書く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 15.3 Class members | 一部 | フィールドとメソッド [7](language.md#7-メンバー) |
| 15.3.1 General | 一部 | コンストラクタ、プロパティ、イベント、型の中の型はない [6.1](language.md#61-class) |
| 15.3.2 The instance type | 入る | [6.7](language.md#67-型引数) |
| 15.3.3 Members of constructed types | 入る | 型引数を当てはめたメンバーになる [6.7](language.md#67-型引数) |
| 15.3.4 Inheritance | 入らない | 継承がない |
| 15.3.5 The new modifier | 入らない | 継承がない |
| 15.3.6 Access modifiers | 一部 | `public` か、何も付けないか [4.1](language.md#41-名前空間と型)。ライブラリでは `internal` も付く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 15.3.7 Constituent types | 入る | 型に `public` がないので、どの型もメンバーの型に書ける [4.1](language.md#41-名前空間と型) |
| 15.3.8 Static and instance members | 入る | [4.2](language.md#42-メソッドの中の名前) |
| 15.3.9 Nested types | 入らない | 型は名前空間に置く |
| 15.3.9.1 General | 入らない | 型は名前空間に置く |
| 15.3.9.2 Fully qualified name | 入らない | 型の中の型はない |
| 15.3.9.3 Declared accessibility | 入らない | 型の中の型はない |
| 15.3.9.4 Hiding | 入らない | 型の中の型はない |
| 15.3.9.5 this access | 入らない | 型の中の型はない |
| 15.3.9.6 Access to private and protected members of the containing type | 入らない | 型の中の型はない |
| 15.3.9.7 Nested types in generic classes | 入らない | 型の中の型はない |
| 15.3.10 Reserved member names | 一部 | [7.2](language.md#72-メソッド) |
| 15.3.10.1 General | 一部 | C# が付ける名前は使えない [7.2](language.md#72-メソッド) |
| 15.3.10.2 Member names reserved for properties | 入らない | プロパティがなくても、`get_` と `set_` で始まる名前は使えない [7.2](language.md#72-メソッド) |
| 15.3.10.3 Member names reserved for events | 入る | イベントがないので、`add_` と `remove_` で始まる名前は使える [7.2](language.md#72-メソッド) |
| 15.3.10.4 Member names reserved for indexers | 一部 | インデクサーがないので、`Item` は使える。`get_Item` は使えない [7.2](language.md#72-メソッド) |
| 15.3.10.5 Member names reserved for finalizers | 入らない | `Finalize` は使えない [7.2](language.md#72-メソッド) |
| 15.3.10.6 Method names reserved for operators | 入らない | `op_` で始まる名前は使えない [7.2](language.md#72-メソッド) |
| 15.4 Constants | 一部 | 1 行に 1 つ [7.1](language.md#71-フィールド)。型引数のある型には書けない [6.7](language.md#67-型引数) |
| 15.5 Fields | 一部 | [7.1](language.md#71-フィールド) |
| 15.5.1 General | 一部 | 1 行に 1 つ、必ず初期値か `required` [7.1](language.md#71-フィールド) |
| 15.5.2 Static and instance fields | 一部 | 型引数のある型に `static` のフィールドは書けない [6.7](language.md#67-型引数) |
| 15.5.3 Readonly fields | 一部 | `static readonly` だけ [7.1](language.md#71-フィールド) |
| 15.5.3.1 General | 一部 | オブジェクトごとの `readonly` はない。`record struct` にする [7.1](language.md#71-フィールド) |
| 15.5.3.2 Using static readonly fields for constants | 入る | `const` にできない型の定数 [7.1](language.md#71-フィールド) |
| 15.5.3.3 Versioning of constants and static readonly fields | 対象外 | 別々に作ったプログラムの版がずれたときの説明。TinyC# はプログラム全部を一度に読む |
| 15.5.4 Volatile fields | 入らない | thread がない |
| 15.5.5 Field initialization | 入らない | 書いていない 0 はない。初期値か `required` を書く |
| 15.5.6 Variable initializers | 一部 | [7.1](language.md#71-フィールド) |
| 15.5.6.1 General | 一部 | 初期値はデータだけ [7.1](language.md#71-フィールド) |
| 15.5.6.2 Static field initialization | 一部 | いつ入っても同じ値になる。同じ型の中では、上に書いた `static readonly` だけを読める [7.1](language.md#71-フィールド) |
| 15.5.6.3 Instance field initialization | 入る | `new` のたびに入る [9](language.md#9-式) |
| 15.6 Methods | 一部 | [7.2](language.md#72-メソッド) |
| 15.6.1 General | 一部 | `static`、`public` だけ [2.2](language.md#22-型の宣言) |
| 15.6.2 Method parameters | 一部 | [7.2](language.md#72-メソッド) |
| 15.6.2.1 General | 一部 | 既定値は定数か `null`。`default` と `new V()` は書けない [7.2](language.md#72-メソッド) |
| 15.6.2.2 Value parameters | 入る | [7.2](language.md#72-メソッド) |
| 15.6.2.3 By-reference parameters | 入らない | 結果を返す |
| 15.6.2.3.1 General | 入らない | 結果を返す |
| 15.6.2.3.2 Input parameters | 入らない | 値で渡す |
| 15.6.2.3.3 Reference parameters | 入らない | 新しい値を返す |
| 15.6.2.3.4 Output parameters | 入らない | `T?` かタプルを返す |
| 15.6.2.4 Parameter arrays | 入らない | `List` を渡す |
| 15.6.3 Static and instance methods | 入る | [4.2](language.md#42-メソッドの中の名前) |
| 15.6.4 Virtual methods | 入らない | `interface` か `union` を使う |
| 15.6.5 Override methods | 入らない | 継承がない |
| 15.6.6 Sealed methods | 入らない | 継承がない |
| 15.6.7 Abstract methods | 入らない | `interface` のメソッドにする |
| 15.6.8 External methods | 一部 | C で書いた関数は、ライブラリの中身のない `partial` のメソッド [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 15.6.9 Partial methods | 一部 | [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 15.6.9.1 General | 一部 | ライブラリだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 15.6.9.2 Optional partial methods | 入らない | `public` か `internal` を付けなければ error になる。消えるメソッドはない |
| 15.6.9.3 Required partial methods | 一部 | ライブラリの、中身のないメソッド [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 15.6.10 Extension methods | 一部 | 最初の引数に `ref` と `in` は付かず、`this T x` とタプルにもできない。.NET のメソッドの名前は使えない [7.3](language.md#73-拡張メソッド) |
| 15.6.11 Method body | 一部 | 戻り値のないメソッドの `=>` の右は、値を返さない呼び出しか `throw` だけ [7.2](language.md#72-メソッド) |
| 15.7 Properties | 入らない | フィールドかメソッドを書く |
| 15.7.1 General | 入らない | フィールドかメソッドを書く |
| 15.7.2 Static and instance properties | 入らない | フィールドかメソッドを書く |
| 15.7.3 Accessors | 入らない | フィールドかメソッドを書く |
| 15.7.3.1 General | 入らない | フィールドかメソッドを書く |
| 15.7.3.2 Set and get accessors | 入らない | フィールドかメソッドを書く |
| 15.7.3.3 Init accessors | 入らない | `required` のフィールドを書く |
| 15.7.4 Automatically implemented properties | 入らない | `public` のフィールドを書く |
| 15.7.5 Accessibility | 入らない | `public` の付かないフィールドと、読むメソッドを書く |
| 15.7.6 Virtual, sealed, override, and abstract accessors | 入らない | 継承がない |
| 15.8 Events | 入らない | 起きたことを `List` に入れて返す |
| 15.8.1 General | 入らない | 起きたことを返す |
| 15.8.2 Field-like events | 入らない | 起きたことを返す |
| 15.8.3 Event accessors | 入らない | 起きたことを返す |
| 15.8.4 Static and instance events | 入らない | 起きたことを返す |
| 15.8.5 Virtual, sealed, override, and abstract accessors | 入らない | 継承がない |
| 15.9 Indexers | 入らない | `Get(x, y)` のようなメソッドを書く |
| 15.9.1 General | 入らない | メソッドを書く |
| 15.9.2 Indexer and Property Differences | 入らない | どちらもない |
| 15.10 Operators | 一部 | `record struct` の中だけ [7.4](language.md#74-演算子) |
| 15.10.1 General | 一部 | `public static` で、引数の 1 つはその型 [7.4](language.md#74-演算子) |
| 15.10.2 Unary operators | 一部 | 前の `-` だけ [7.4](language.md#74-演算子) |
| 15.10.3 Binary operators | 一部 | `+` `-` `*` `/` `%` だけ。`==` は部品から決まる [7.4](language.md#74-演算子) |
| 15.10.4 Conversion operators | 入らない | `static` のメソッドを書く |
| 15.11 Instance constructors | 一部 | コンストラクタはない。`new C { … }` と `required`、手順が要れば `static` のメソッド [9](language.md#9-式) |
| 15.11.1 General | 入らない | コンストラクタはない |
| 15.11.2 Constructor initializers | 入らない | コンストラクタはない |
| 15.11.3 Instance variable initializers | 入る | 初期値は、オブジェクトを作るたびに入る [9](language.md#9-式) |
| 15.11.4 Constructor execution | 一部 | 初期値、`{ }` の中の順 [9](language.md#9-式) |
| 15.11.5 Default constructors | 一部 | `new C { }` と書く。`new C()` はない [9](language.md#9-式) |
| 15.11.6 Copy constructors | 入らない | 写しを作る `static` のメソッドを書く |
| 15.12 Static constructors | 入らない | `static` フィールドの初期値を書く |
| 15.13 Finalizers | 入らない | 片付けのメソッドを呼ぶ |
| 15.14 Async Functions | 入らない | どこまで進んだかをフィールドに持つ |
| 15.14.1 General | 入らない | `async` はない |
| 15.14.2 Task-type builder pattern | 入らない | `async` はない |
| 15.14.3 Evaluation of a task-returning async function | 入らない | `async` はない |
| 15.14.4 Evaluation of a void-returning async function | 入らない | `async` はない |
| 15.15 Synchronous and asynchronous iterators | 入らない | `List` を作って返す |
| 15.15.1 General | 入らない | `List` を作って返す |
| 15.15.2 Enumerator interfaces | 入らない | `IEnumerator` はない |
| 15.15.3 Enumerable interfaces | 入らない | `IEnumerable` はない |
| 15.15.4 Yield type | 入らない | `yield` はない |
| 15.15.5 Enumerator objects | 入らない | `yield` はない |
| 15.15.5.1 General | 入らない | `yield` はない |
| 15.15.5.2 Advance the enumerator | 入らない | `yield` はない |
| 15.15.5.3 Retrieve the current value | 入らない | `yield` はない |
| 15.15.5.4 Dispose of resources | 入らない | `yield` はない |
| 15.15.6 Enumerable objects | 入らない | `yield` はない |
| 15.15.6.1 General | 入らない | `yield` はない |
| 15.15.6.2 The GetEnumerator or GetAsyncEnumerator method | 入らない | `yield` はない |
| 15.16 Synthesized record class members | 入らない | `record class` はない。`record struct` を使う |
| 15.16.1 General | 入らない | `record class` はない |
| 15.16.2 Equality members | 入らない | クラスの `==` は同じオブジェクトか |
| 15.16.3 Copy and clone members | 入らない | 写しを作る `static` のメソッドを書く |
| 15.16.4 Printing members | 入らない | クラスは表示できない。表示する文字列を返すメソッドを書く |
| 15.16.5 Positional record class members | 入らない | `record struct` を使う |
| 15.16.5.1 General | 入らない | `record struct` を使う |
| 15.16.5.2 Primary constructor | 入らない | クラスに `( )` の部品はない。`required` のフィールドを書く |
| 15.16.5.3 Properties | 入らない | `record class` はない |
| 15.16.5.4 Deconstruct | 入らない | `record class` はない |

## 16 章 値の型

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 16 Structs | 一部 | [6.3](language.md#63-record-struct) |
| 16.1 General | 対象外 | 値の型の章の案内 |
| 16.2 Struct declarations | 一部 | [6.3](language.md#63-record-struct) |
| 16.2.1 General | 一部 | `record struct` だけ。部品がなくても `( )` を書く [2.2](language.md#22-型の宣言) |
| 16.2.2 Struct modifiers | 一部 | 何も付けない [6.3](language.md#63-record-struct)。ライブラリでは `internal` も付く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 16.2.3 Ref modifier | 入らない | `ref struct` はない |
| 16.2.4 Partial modifier | 一部 | ライブラリだけ。`partial` の型も 1 か所にだけ書く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 16.2.5 Struct interfaces | 入らない | 値は `interface` を実装しない。`union` かラムダ式を使う |
| 16.2.6 Struct body | 入る | [2.2](language.md#22-型の宣言) |
| 16.3 Struct members | 一部 | 定数、メソッド、演算子 [6.3](language.md#63-record-struct) |
| 16.3.1 General | 一部 | [6.3](language.md#63-record-struct) |
| 16.3.2 Readonly members | 入らない | 書かなくても、値はどれも変わらない |
| 16.4 Synthesized record struct members | 一部 | [6.3](language.md#63-record-struct) |
| 16.4.1 General | 一部 | `==`、表示、`with` [6.3](language.md#63-record-struct) |
| 16.4.2 Equality members | 一部 | `==` と `!=` とキー。`Equals` は呼べない [14](language.md#14-等しさキー順序表示) |
| 16.4.3 Printing members | 一部 | `$"{v}"` だけ [14](language.md#14-等しさキー順序表示) |
| 16.4.4 Positional record struct members | 一部 | `new V(…)` と、読むだけの部品。`Deconstruct` はない [6.3](language.md#63-record-struct) |
| 16.4.4.1 General | 対象外 | 部品から作られるメンバーの案内 |
| 16.4.4.2 Primary constructor | 一部 | `new V(…)`。部品があるのに `new V()` とは書けない [9](language.md#9-式) |
| 16.4.4.3 Properties | 一部 | 読めるだけ。変えるのは `with` [6.3](language.md#63-record-struct) |
| 16.4.4.4 Deconstruct | 入らない | 部品を読む |
| 16.5 Class and struct differences | 一部 | 値は変わらず、`interface` も実装しない [6.3](language.md#63-record-struct) |
| 16.5.1 General | 対象外 | クラスと値の違いの案内 |
| 16.5.2 Value semantics | 一部 | 値は変わらないので、写しと元の違いは見えない。自分を含む値のほかに、.NET が読み込めない、部品の `< >` に自分を含む型を書いた値も error [6.3](language.md#63-record-struct) |
| 16.5.3 Inheritance | 入らない | 継ぐことも継がれることもない。`interface` も実装せず、`Equals` や `ToString` も呼べない |
| 16.5.4 Assignment | 入る | 変数ごとに別の値になる [6.3](language.md#63-record-struct) |
| 16.5.5 Default values | 入らない | 書いていない 0 はない |
| 16.5.6 Boxing and unboxing | 入らない | 値を `object` や `interface` には入れられない |
| 16.5.7 Meaning of this | 一部 | 読むだけ [4.2](language.md#42-メソッドの中の名前)。メソッドの途中で変わらない [9](language.md#9-式) |
| 16.5.8 Fields | 一部 | オブジェクトごとのものは部品だけ。`const` と `static readonly` は書ける [6.3](language.md#63-record-struct) |
| 16.5.8.1 Field initializers | 一部 | 部品の既定値と、`const` と `static readonly` の初期値 [6.3](language.md#63-record-struct) |
| 16.5.8.2 Ref fields | 入らない | `ref` のフィールドはない |
| 16.5.9 Constructors | 一部 | 部品を並べたものだけ [9](language.md#9-式) |
| 16.5.10 Static constructors | 入らない | `static readonly` の初期値を書く |
| 16.5.11 Properties | 入らない | `()` の付いたメソッドを書く |
| 16.5.12 Methods | 一部 | `readonly` は付けない。書かなくても、値は変わらない [6.3](language.md#63-record-struct) |
| 16.5.13 Indexers | 入らない | メソッドを書く |
| 16.5.14 Events | 入らない | イベントはない |
| 16.5.15 Safe context constraint | 入らない | `ref struct` はない |
| 16.5.15.1 General | 入らない | `ref struct` はない |
| 16.5.15.2 Parameter safe context | 入らない | `ref struct` はない |
| 16.5.15.3 Local variable safe context | 入らない | `ref struct` はない |
| 16.5.15.4 Field safe context | 入らない | `ref struct` はない |
| 16.5.15.5 Operators | 入らない | `ref struct` はない |
| 16.5.15.6 Method and property invocation | 入らない | `ref struct` はない |
| 16.5.15.7 Method arguments must match | 入らない | `ref struct` はない |
| 16.5.15.8 Infer safe-context of declaration expressions | 入らない | `ref struct` はない |
| 16.5.15.9 Object initializer safe context | 入らない | `ref struct` はない |
| 16.5.15.10 stackalloc | 入らない | `ref struct` はない |
| 16.5.15.11 Constructor invocations | 入らない | `ref struct` はない |

## 17 章 配列

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 17 Arrays | 入らない | `List<T>`、縦横に並べるなら `Grid<T>` |
| 17.1 General | 入らない | `List<T>` を使う |
| 17.2 Array types | 入らない | `List<T>` を使う |
| 17.2.1 General | 入らない | `List<T>` を使う |
| 17.2.2 The System.Array type | 入らない | `List<T>` を使う |
| 17.2.3 Arrays and the generic collection interfaces | 入らない | `List<T>` を使う |
| 17.3 Array creation | 入らない | `[1, 2]` か `Lists.Repeat(0, n)` |
| 17.4 Array element access | 入らない | `xs[i]` は `List` の要素 |
| 17.5 Array members | 入らない | `List<T>` のメソッドを使う |
| 17.6 Array covariance | 入らない | `List<Bat>` は `List<IActor>` にならない |
| 17.7 Array initializers | 入らない | `[1, 2]` と書く |

## 18 章 添字の範囲

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 18 Extended indexing and slicing | 入らない | `Skip` と `Take` を使う |
| 18.1 General | 入らない | 添字は `int` |
| 18.2 The Index type | 入らない | `xs[xs.Count - 1]` と書く |
| 18.3 The Range type | 入らない | `xs.Skip(1).Take(2)` と書く |
| 18.4 Pattern-based implicit support for Index and Range | 入らない | `Skip` と `Take` を使う |
| 18.4.1 General | 入らない | 添字は `int` |
| 18.4.2 Implicit Index support | 入らない | `xs[xs.Count - 1]` と書く |
| 18.4.3 Implicit Range support | 入らない | `xs.Skip(1).Take(2)` と書く |

## 19 章 interface

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 19 Interfaces | 一部 | [6.6](language.md#66-interface) |
| 19.1 General | 対象外 | `interface` の章の案内 |
| 19.2 Interface declarations | 一部 | [6.6](language.md#66-interface) |
| 19.2.1 General | 一部 | [2.2](language.md#22-型の宣言) |
| 19.2.2 Interface modifiers | 一部 | 何も付けない [4.1](language.md#41-名前空間と型)。ライブラリでは `internal` も付く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 19.2.3 Variant type parameter lists | 一部 | `in` と `out` はない [6.7](language.md#67-型引数) |
| 19.2.3.1 General | 一部 | 型引数の名前だけ [2.2](language.md#22-型の宣言) |
| 19.2.3.2 Variance safety | 入らない | `in` と `out` はない |
| 19.2.3.3 Variance conversion | 入らない | 型引数の違う `interface` は別の型 |
| 19.2.4 Base interfaces | 入らない | 要るメソッドを全部並べるか、2 つとも実装する |
| 19.3 Interface body | 一部 | メソッドだけ [6.6](language.md#66-interface) |
| 19.4 Interface members | 一部 | メソッドだけ [6.6](language.md#66-interface) |
| 19.4.1 General | 一部 | メソッドだけ [6.6](language.md#66-interface) |
| 19.4.2 Interface fields | 入らない | メソッドにする |
| 19.4.3 Interface methods | 一部 | 中身、型引数、既定値はない [6.6](language.md#66-interface) |
| 19.4.4 Interface properties | 入らない | メソッドにする |
| 19.4.5 Interface events | 入らない | メソッドにする |
| 19.4.6 Interface indexers | 入らない | メソッドにする |
| 19.4.7 Interface operators | 入らない | メソッドにする |
| 19.4.8 Interface static constructors | 入らない | `static` のものはない |
| 19.4.9 Interface nested types | 入らない | 型は名前空間に置く |
| 19.4.10 Most specific implementation | 入らない | 中身のあるメソッドはない |
| 19.4.11 Interface member access | 一部 | `actor.Step()` とメソッドを呼ぶことだけ [6.6](language.md#66-interface)。`((IActor)bat).Step()` とは書けず、`IActor` の変数に入れてから呼ぶ |
| 19.5 Qualified interface member names | 入らない | 付けた名前はない |
| 19.6 Interface implementations | 一部 | クラスだけ [6.1](language.md#61-class) |
| 19.6.1 General | 一部 | クラスだけ [6.1](language.md#61-class) |
| 19.6.2 Explicit interface member implementations | 入らない | 同じ名前の `public` のメソッドを書く |
| 19.6.3 Uniqueness of implemented interfaces | 一部 | `I<int>` と `I<string>` は並べられる。型引数の付いた `I<T>` の隣には、別の `I` を書けない [6.1](language.md#61-class) |
| 19.6.4 Implementation of generic methods | 入らない | `interface` のメソッドに型引数はない |
| 19.6.5 Interface mapping | 一部 | `?` まで同じ型の引数と戻り値を持つ、同じ名前の `public` のメソッドを書く [6.1](language.md#61-class) |
| 19.6.6 Interface implementation inheritance | 入らない | 継承がない |
| 19.6.7 Interface re-implementation | 入らない | 継承がない |
| 19.6.8 Abstract classes and interfaces | 入らない | 継承がない |

## 20 章 enum

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 20 Enums | 一部 | [6.5](language.md#65-enum) |
| 20.1 General | 入る | 名前の一覧 [6.5](language.md#65-enum) |
| 20.2 Enum declarations | 一部 | もとの型は書けない [6.5](language.md#65-enum) |
| 20.3 Enum modifiers | 一部 | 何も付けない [4.1](language.md#41-名前空間と型)。ライブラリでは `internal` も付く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 20.4 Enum members | 一部 | 名前を 1 つ以上並べる [6.5](language.md#65-enum)。番号はライブラリだけで、整数のリテラルに限る [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 20.5 The System.Enum type | 一部 | `Enum.GetValues<E>()` だけ [19](language.md#19-標準ライブラリ) |
| 20.6 Enum values and operations | 一部 | `==` と大小だけ。計算と変換はない [6.5](language.md#65-enum) |

## 21 章 delegate

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 21 Delegates | 一部 | [5.6](language.md#56-func) |
| 21.1 General | 一部 | 引数の型の `Func` だけで、受け取る値は 4 つまで。`Action` はない [5.6](language.md#56-func) |
| 21.2 Delegate declarations | 入らない | `Func<…>` を使う |
| 21.3 Delegate members | 入らない | 呼ぶだけ |
| 21.4 Delegate compatibility | 一部 | ラムダ式と、型引数まで同じ `Func` をそのまま渡すこと。型が違えば `() => f()` と書く。メソッドの名前は渡せない [5.6](language.md#56-func) |
| 21.5 Delegate instantiation | 一部 | ラムダ式を引数に渡す [5.6](language.md#56-func) |
| 21.6 Delegate invocation | 一部 | `f(x)`。1 つを呼ぶだけで、つなげたものはない [5.6](language.md#56-func) |

## 22 章 例外

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 22 Exceptions | 一部 | [15](language.md#15-動き) |
| 22.1 General | 一部 | bug を止めるためだけ [8](language.md#8-文) |
| 22.2 Causes of exceptions | 一部 | 書いた `throw`、整数を 0 で割ることと最も小さい数を -1 で割ること、範囲の外、無いキー、`foreach` の途中で `List` の長さが変わること、ライブラリのメソッドが受けない値、深すぎる呼び出し [15](language.md#15-動き) |
| 22.3 The System.Exception class | 一部 | `new Exception(文字列)` を `throw` するだけ [8](language.md#8-文) |
| 22.4 How exceptions are handled | 入らない | 捕まえられない。いまのフレームのメソッドを打ち切る |
| 22.5 Common exception classes | 入らない | `Exception` だけ |

## 23 章 属性

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 23 Attributes | 一部 | ライブラリの `[Initial]` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 23.1 General | 一部 | ライブラリの `[Initial]` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 23.2 Attribute classes | 入らない | 属性の型は作れない |
| 23.2.1 General | 入らない | 属性の型は作れない |
| 23.2.2 Attribute usage | 入らない | 属性の型は作れない |
| 23.2.3 Positional and named parameters | 入らない | 属性の型は作れない |
| 23.2.4 Attribute parameter types | 入らない | 属性の型は作れない |
| 23.3 Attribute specification | 一部 | ライブラリの、メソッド、演算子、`class`、`record struct` の前の `[Initial]` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| 23.4 Attribute instances | 入らない | プログラムからは読めない |
| 23.4.1 General | 入らない | プログラムからは読めない |
| 23.4.2 Compilation of an attribute | 入らない | 属性の型は作れない |
| 23.4.3 Run-time retrieval of an attribute instance | 入らない | プログラムからは読めない |
| 23.5 Reserved attributes | 入らない | C# のコンパイラが知っている属性はない |
| 23.5.1 General | 入らない | どれもない |
| 23.5.2 The AttributeUsage attribute | 入らない | 属性の型は作れない |
| 23.5.3 The Conditional attribute | 入らない | `const bool` と `if` で書く |
| 23.5.3.1 General | 入らない | `const bool` と `if` で書く |
| 23.5.3.2 Conditional methods | 入らない | `const bool` と `if` で書く |
| 23.5.3.3 Conditional local functions | 入らない | メソッドの中のメソッドはない |
| 23.5.3.4 Conditional attribute classes | 入らない | 属性の型は作れない |
| 23.5.4 The Obsolete attribute | 入らない | 古いものは消す |
| 23.5.5 The AsyncMethodBuilder attribute | 入らない | `async` はない |
| 23.5.6 Caller-info attributes | 入らない | bug の場所は、止まったときに出る |
| 23.5.6.1 General | 入らない | bug の場所は、止まったときに出る |
| 23.5.6.2 The CallerLineNumber attribute | 入らない | 文字列を渡す |
| 23.5.6.3 The CallerFilePath attribute | 入らない | 文字列を渡す |
| 23.5.6.4 The CallerMemberName attribute | 入らない | 文字列を渡す |
| 23.5.6.5 The CallerArgumentExpression attribute | 入らない | 文字列を渡す |
| 23.5.7 Code analysis attributes | 入らない | `T` か `T?` を書けば足りる |
| 23.5.7.1 General | 入らない | `T` か `T?` を書けば足りる |
| 23.5.7.2 The AllowNull attribute | 入らない | プロパティがない |
| 23.5.7.3 The DisallowNull attribute | 入らない | プロパティがない |
| 23.5.7.4 The DoesNotReturn attribute | 入らない | `throw` を呼ぶ側に書く |
| 23.5.7.5 The DoesNotReturnIf attribute | 入らない | `throw` を呼ぶ側に書く |
| 23.5.7.6 The MaybeNull attribute | 入らない | 戻り値を `T?` にする |
| 23.5.7.7 The MaybeNullWhen attribute | 入らない | `out` がない。戻り値を `T?` にする |
| 23.5.7.8 The MemberNotNull attribute | 入らない | フィールドは作るときに必ず値が入る |
| 23.5.7.9 The MemberNotNullWhen attribute | 入らない | フィールドは作るときに必ず値が入る |
| 23.5.7.10 The NotNull attribute | 入らない | 戻り値を `T` にする |
| 23.5.7.11 The NotNullIfNotNull attribute | 入らない | `is { } x` で取り出してから渡す |
| 23.5.7.12 The NotNullWhen attribute | 入らない | `out` がない。戻り値を `T?` にする |
| 23.5.8 The UnscopedRef attribute | 入らない | 変数への参照はない |
| 23.5.9 The EnumeratorCancellation attribute | 入らない | `async` はない |
| 23.5.10 The ModuleInitializer attribute | 入らない | `static` フィールドの初期値を書く |
| 23.5.10.1 Custom interpolated string expression handlers | 入らない | `$"…"` は `string` を作るだけ |
| 23.5.10.1.1 Declaring a custom handler | 入らない | `$"…"` は `string` を作るだけ |
| 23.5.10.1.2 Inhibiting a custom handler | 入らない | `$"…"` は `string` を作るだけ |
| 23.5.10.1.3 Passing information to/from a custom handler | 入らない | `$"…"` は `string` を作るだけ |
| 23.5.11 Required member attributes | 入らない | コンストラクタがないので要らない |
| 23.5.11.1 The SetsRequiredMembers attribute | 入らない | コンストラクタがないので要らない |
| 23.5.11.2 The RequiredMember attribute | 入らない | `required` と書く |
| 23.6 Attributes for interoperation | 入らない | C とのつなぎは、ライブラリの宣言から道具が作る |

## 24 章 unsafe

| 節 | 印 | TinyC# |
| --- | --- | --- |
| 24 Unsafe code | 入らない | メモリの場所は扱えない。C で書いてライブラリにする |
| 24.1 General | 入らない | C で書いてライブラリにする |
| 24.2 Unsafe contexts | 入らない | `unsafe` はない |
| 24.3 Pointer types | 入らない | ポインターはない |
| 24.3.1 General | 入らない | ポインターはない |
| 24.3.2 Data pointers | 入らない | ポインターはない |
| 24.3.3 Function pointers | 入らない | ポインターはない |
| 24.3.4 Void pointers | 入らない | ポインターはない |
| 24.4 Fixed and moveable variables | 入らない | ポインターはない |
| 24.5 Pointer conversions | 入らない | ポインターはない |
| 24.5.1 General | 入らない | ポインターはない |
| 24.5.2 Pointer arrays | 入らない | ポインターはない |
| 24.6 Pointers in expressions | 入らない | ポインターはない |
| 24.6.1 General | 入らない | ポインターはない |
| 24.6.2 Pointer indirection | 入らない | ポインターはない |
| 24.6.3 Pointer member access | 入らない | ポインターはない |
| 24.6.4 Pointer element access | 入らない | ポインターはない |
| 24.6.5 The address-of operator | 入らない | ポインターはない |
| 24.6.6 Pointer increment and decrement | 入らない | ポインターはない |
| 24.6.7 Pointer arithmetic | 入らない | ポインターはない |
| 24.6.8 Pointer comparison | 入らない | ポインターはない |
| 24.6.9 The sizeof operator | 入らない | 型の大きさを使う仕事がない |
| 24.7 The fixed statement | 入らない | ポインターはない |
| 24.8 Fixed-size buffers | 入らない | `List<T>` を使う |
| 24.8.1 General | 入らない | `List<T>` を使う |
| 24.8.2 Fixed-size buffer declarations | 入らない | `List<T>` を使う |
| 24.8.3 Fixed-size buffers in expressions | 入らない | `List<T>` を使う |
| 24.8.4 Definite assignment checking | 入らない | `List<T>` を使う |
| 24.9 Stack allocation | 入らない | `List<T>` を使う |

## 付録と目次

| 節 | 印 | TinyC# |
| --- | --- | --- |
| Annex A Grammar | 対象外 | 文法のまとめ。TinyC# の文法は [2](language.md#2-文法) |
| A.1 General | 対象外 | 文法のまとめ |
| A.2 Lexical grammar | 対象外 | 文法のまとめ |
| A.3 Syntactic grammar | 対象外 | 文法のまとめ |
| A.4 Grammar extensions for unsafe code | 対象外 | 文法のまとめ |
| Annex B Portability issues | 対象外 | コンパイラごとに違うことの一覧 |
| B.1 General | 対象外 | コンパイラごとに違うことの一覧 |
| B.2 Undefined behavior | 対象外 | ポインター、`async`、`dynamic` のことなどで、TinyC# では書けない |
| B.3 Implementation-defined behavior | 対象外 | TinyC# では結果を決めてある [15](language.md#15-動き)。深すぎる呼び出しがどこで止まるかだけは、動かし方によって違う |
| B.4 Unspecified behavior | 対象外 | TinyC# では結果を決めてある [15](language.md#15-動き)。`static` の初期値を作る途中で止まるときだけは、動かし方によって違う [17](language.md#17-プログラムの入口) |
| B.5 Other issues | 対象外 | TinyC# では結果を全部決めてある [15](language.md#15-動き) |
| Annex C Standard library | 一部 | [19](language.md#19-標準ライブラリ) |
| C.1 General | 対象外 | 規格の章の案内 |
| C.2 Standard Library Types defined in ISO/IEC 23271 | 一部 | 使えるのは [19](language.md#19-標準ライブラリ) にあるものだけ |
| C.3 Standard Library Types not defined in ISO/IEC 23271 | 一部 | 使えるのは [19](language.md#19-標準ライブラリ) にあるものだけ |
| C.4 Format Specifications | 一部 | `F2` のように、`F` `D` `X` と 1 桁か 2 桁の数だけ [14](language.md#14-等しさキー順序表示) |
| C.5 Library Type Abbreviations | 対象外 | 規格の中の略し方 |
| Annex D Documentation comments | 一部 | `///` はただの注釈 [3](language.md#3-字句) |
| D.1 General | 一部 | ライブラリの宣言の `///` から文書を作る [3](language.md#3-字句) |
| D.2 Introduction | 対象外 | 注釈の書き方の説明 |
| D.3 Recommended tags | 対象外 | 注釈の中の書き方で、プログラムの意味に関わらない |
| D.3.1 General | 対象外 | 注釈の中の書き方 |
| D.3.2 \<c\> | 対象外 | 注釈の中の書き方 |
| D.3.3 \<code\> | 対象外 | 注釈の中の書き方 |
| D.3.4 \<example\> | 対象外 | 注釈の中の書き方 |
| D.3.5 \<exception\> | 対象外 | 注釈の中の書き方 |
| D.3.6 \<include\> | 対象外 | 注釈の中の書き方 |
| D.3.7 \<list\> | 対象外 | 注釈の中の書き方 |
| D.3.8 \<para\> | 対象外 | 注釈の中の書き方 |
| D.3.9 \<param\> | 対象外 | 注釈の中の書き方 |
| D.3.10 \<paramref\> | 対象外 | 注釈の中の書き方 |
| D.3.11 \<permission\> | 対象外 | 注釈の中の書き方 |
| D.3.12 \<remarks\> | 対象外 | 注釈の中の書き方 |
| D.3.13 \<returns\> | 対象外 | 注釈の中の書き方 |
| D.3.14 \<see\> | 対象外 | 注釈の中の書き方 |
| D.3.15 \<seealso\> | 対象外 | 注釈の中の書き方 |
| D.3.16 \<summary\> | 対象外 | 注釈の中の書き方 |
| D.3.17 \<typeparam\> | 対象外 | 注釈の中の書き方 |
| D.3.18 \<typeparamref\> | 対象外 | 注釈の中の書き方 |
| D.3.19 \<value\> | 対象外 | 注釈の中の書き方 |
| D.4 Processing the documentation file | 対象外 | C# のコンパイラが出すファイルの説明 |
| D.4.1 General | 対象外 | C# のコンパイラが出すファイルの説明 |
| D.4.2 ID string format | 対象外 | C# のコンパイラが出すファイルの説明 |
| D.4.3 ID string examples | 対象外 | C# のコンパイラが出すファイルの説明 |
| D.5 An example | 対象外 | 例 |
| D.5.1 C\# source code | 対象外 | 例 |
| D.5.2 Resulting XML | 対象外 | 例 |
| Annex E Bibliography | 対象外 | 参考にした文書 |
| Detailed table of contents | 対象外 | 目次 |
