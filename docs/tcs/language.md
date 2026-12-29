# TinyC# の言語仕様

TinyC# は C# 15 の一部だけを受け入れる言語である。TinyC# が受け入れたプログラムは C# のコンパイラでも通り、同じ動きをする。この文書に書いてある形だけが書ける。書いていない形は、どれも error になる。

この文書が決めるのは、どのプログラムを受け入れるかと、受け入れたプログラムの動きである。error の文と、error がどの行に付くかは決めない。

`(12.4.1)` のように番号だけを書いたものは、C# 規格の節である。この文書の章には link を付けてある。

3 つの文書で 1 組になっている。

- この文書: 書けるもの全部と、その意味。標準ライブラリ ([19 章](#19-標準ライブラリ)) も入っている。エンジンの型とメソッドは入っていない。エンジンはライブラリの 1 つで、その宣言と説明は [`cs-lib/Lub.ref.cs`](../../cs-lib/Lub.ref.cs) と、その隣の `lub` と `lubx` のファイルにある。
- [C# 規格との対応](csharp-standard.md): C# 規格 (`third_party/csharpstandard`) の見出し全部に、入るか入らないかと、この文書のどこに書いてあるかを付けたもの。
- [Roslyn との対応](roslyn.md): C# のコンパイラが持つ一覧 (`SyntaxKind`、言語機能、変換、演算の種類) の項目全部に、同じ印を付けたもの。規格にまだ載っていない新しい機能は、こちらで分かる。

対応の 2 つの文書に抜けがないことと、印が本当であることは `scripts/tcs-spec.sh` が調べる。一覧は規格の文書と C# のコンパイラ自身から取り出す。規格の節は、「入る」なら受け入れる例が、「入らない」なら error にする例が、その節の番号を付けて `tests/tcs/standard` にあることを確かめる。C# のコンパイラの一覧の項目は、「入る」なら受け入れる例に、「入らない」なら error にする例だけに、実際に出てくることを確かめる。逆の向きは `scripts/tcs-test.sh` が調べる。tcs の error の文は、どれも、試験のどれかの例に出てこなければならない。

## 1. 規則

何を入れるかは 3 つの規則で決まる。

1. 同じ仕事の書き方は 1 つにする。
2. 書き方の候補が 2 つあれば、そこだけ読んで意味が決まるほうを残す。
3. 迷ったら入れない。

結果として、code を読む人は次のことを、その場所だけを読んで知ることができる。

| 読んで分かること | 書き方 |
| --- | --- |
| 何が変わるか | 変わるのは、変数と引数、`class` のフィールドと `static` のフィールド、`List` や `Dictionary` の中身だけ。`record struct`、`union`、`enum`、文字列の値は変わらない |
| 何が呼ばれるか | 1 つの型の中で 1 つの名前のメソッドは 1 つ。種類の違いは `enum` か `union` を `switch` で全部書く。相手の型を知らない側は `interface` を通して呼ぶ |
| 有るか無いか | 無いことがあるのは `T?` と書いた所だけ。`is { } x` か `??` で取り出す |
| いつ動くか | 書いた順に、その場で動く。フィールドを読むだけの所と、計算をする所 (`()` が付く) が見分けられる |
| 何が残るか | フレームをまたいで残るのはデータだけ。ラムダ式は引数に渡すだけで、どこにもしまえない |
| 失敗したら | 戻り値の `T?` か `union` に書いてある。`throw` は bug で止めるためだけにある |

C# と違う答えを出すことはない。TinyC# の規則が C# の規則より小さい所では、C# と同じ答えを出すか、error にするかのどちらかになる。

## 2. 文法

記法は C# 規格の 6.2.2 と同じである。右の列は、C# 規格の節と、Roslyn の `SyntaxKind` である。文法に合っていても、ほかの章の決まりで error になるものがある。たとえば `case _:` は、[13 章](#13-パターンと-switch)で error である。

文、式、型、パターンの入れ子は深さ 200 まで、`$"…"` の `{ }` は深さ 100 までで、それより深ければ error である。200 までの深さは 1 つの数で数える。文、式、型、パターンの中に入るごとに 1 増え、出れば戻る。演算子 (`is` も)、`(int)`、`??`、`switch`、`with`、`or` と、値の後ろの `.x` `[i]` `( )` も、1 つごとに 1 増える。`a + b + c` のように左へ続くものも同じである。メソッドの中身を囲む `{ }` は数えない。`var n = 1 + 1;` は、文で 1、右の式で 1、`+` で 1 の、深さ 3 である。だから、メソッドの中身にじかに書いた `var n = 1 + 1 + …;` の `+` は 198 個まで書け、199 個なら error になる。

### 2.1 ファイル

```antlr
file             : using* namespace? type_declaration* ;
using            : 'using' name ';' ;
namespace        : 'namespace' name ';' ;
type_declaration : class | static_class | value | union | enum | interface ;
```

| 形 | 規格 | SyntaxKind |
| --- | --- | --- |
| `file` | 14.2 | `CompilationUnit` |
| `using` | 14.6.3 | `UsingDirective` |
| `namespace` | 14.3 | `FileScopedNamespaceDeclaration` |

### 2.2 型の宣言

```antlr
class        : 'class' name type_parameters? (':' named_type (',' named_type)*)? '{' (field | method)* '}' ;
static_class : 'static' 'class' name '{' (field | method | extension)* '}' ;
value        : 'record' 'struct' name type_parameters? '(' parameters? ')' (';' | '{' (constant | method | operator)* '}') ;
union        : 'union' name type_parameters? '(' type (',' type)+ ')' (';' | '{' (constant | method)* '}') ;
enum         : 'enum' name '{' name (',' name)* ','? '}' ;
interface    : 'interface' name type_parameters? '{' signature* '}' ;
type_parameters : '<' name (',' name)* '>' ;

field     : 'public'? 'static'? type name '=' initial_value ';'
          | 'public' 'required' type name ';'
          | constant ;
constant  : 'public'? 'const' type name '=' expression ';'
          | 'public'? 'static' 'readonly' type name '=' initial_value ';' ;
method    : 'public'? 'static'? method_head body ;
extension : 'public'? 'static' extension_head body ;
operator  : 'public' 'static' operator_head body ;
signature : (type | 'void') name '(' (type name (',' type name)*)? ')' ';' ;
method_head    : (type | 'void') name type_parameters? '(' parameters? ')' ;
extension_head : (type | 'void') name type_parameters? '(' 'this' type name (',' parameter)* ')' ;
operator_head  : type 'operator' ('+' | '-' | '*' | '/' | '%') '(' type name ',' type name ')'
               | type 'operator' '-' '(' type name ')' ;
parameters : parameter (',' parameter)* ;
parameter  : type name ('=' expression)? ;
body       : block | '=>' outcome ';' ;
initial_value : expression ;
```

| 形 | 規格 | SyntaxKind |
| --- | --- | --- |
| `class`、`static_class` | 15.2 | `ClassDeclaration`、`BaseList`、`SimpleBaseType` |
| `value` | 16.2、16.4 | `RecordStructDeclaration` |
| `union` | 規格になし (C# 15 の unions) | `UnionDeclaration` |
| `enum` | 20.2、20.4 | `EnumDeclaration`、`EnumMemberDeclaration` |
| `interface` | 19.2、19.4.3 | `InterfaceDeclaration` |
| `type_parameters` | 15.2.3 | `TypeParameterList`、`TypeParameter` |
| `field` | 15.5 | `FieldDeclaration` |
| `constant` | 15.4、15.5.3 | `FieldDeclaration` |
| `method`、`signature` | 15.6 | `MethodDeclaration` |
| `extension` | 15.6.10 | `MethodDeclaration` |
| `operator` | 15.10 | `OperatorDeclaration` |
| `parameters` | 15.6.2 | `ParameterList`、`Parameter`、`EqualsValueClause` |
| `body` | 15.6.11 | `Block`、`ArrowExpressionClause` |

前に付く語は、文法にある順に書く。`static public` と `required public` は error である。C# は通す。

### 2.3 型

```antlr
type       : named_type '?'? | tuple_type '?'? ;
named_type : name type_arguments? | 'bool' | 'byte' | 'int' | 'long' | 'float' | 'double' | 'string' ;
tuple_type : '(' type name (',' type name)+ ')' ;
```

| 形 | 規格 | SyntaxKind |
| --- | --- | --- |
| `named_type` | 7.8、8.4 | `PredefinedType`、`IdentifierName`、`GenericName`、`TypeArgumentList` |
| `T?` | 8.3.12、8.9.3 | `NullableType` |
| `tuple_type` | 8.3.11 | `TupleType`、`TupleElement` |

### 2.4 文

```antlr
block     : '{' statement* '}' ;
statement : declaration | name ':' loop | embedded ;
declaration
          : ('var' | type) name '=' expression ';'
          | 'var' '(' designation (',' designation)+ ')' '=' expression ';' ;
embedded  : block
          | place assignment_operator expression ';'
          | place ('++' | '--') ';'
          | '_' '=' expression ';'
          | call ';'
          | 'if' '(' expression ')' embedded ('else' embedded)?
          | 'switch' '(' expression ')' '{' (section+ rest? | rest) '}'
          | loop
          | 'break' name? ';'
          | 'continue' name? ';'
          | 'return' expression? ';'
          | throw ';' ;
section   : 'case' pattern ':' statement+ ;
rest      : 'default' ':' statement+ ;
loop      : 'while' '(' expression ')' embedded
          | 'for' '(' ('var' | type) name '=' expression ';' expression ';' step ')' embedded
          | 'foreach' '(' 'var' (name | '(' designation (',' designation)+ ')') 'in' expression ')' embedded ;
assignment_operator : '=' | '+=' | '-=' | '*=' | '/=' | '%=' | '&=' | '|=' | '^=' | '<<=' | '>>=' | '>>>=' ;
step      : place assignment_operator expression | place ('++' | '--') | call ;
place     : name | primary '.' name | primary '[' expression (',' expression)? ']' ;
designation : name | '_' ;
throw     : 'throw' 'new' 'Exception' '(' expression ')' ;
```

| 形 | 規格 | SyntaxKind |
| --- | --- | --- |
| `block` | 13.3 | `Block` |
| 局所変数の宣言 | 13.6.2 | `LocalDeclarationStatement`、`VariableDeclaration`、`VariableDeclarator`、`EqualsValueClause` |
| `var (a, b) = …;` | 12.7、12.24.3 | `DeclarationExpression`、`ParenthesizedVariableDesignation`、`SingleVariableDesignation`、`DiscardDesignation` |
| 代入 | 12.24.2 | `ExpressionStatement`、`SimpleAssignmentExpression` |
| 複合代入 | 12.24.5 | `AddAssignmentExpression` `SubtractAssignmentExpression` `MultiplyAssignmentExpression` `DivideAssignmentExpression` `ModuloAssignmentExpression` `AndAssignmentExpression` `OrAssignmentExpression` `ExclusiveOrAssignmentExpression` `LeftShiftAssignmentExpression` `RightShiftAssignmentExpression` `UnsignedRightShiftAssignmentExpression` |
| `x++;` `x--;` | 12.8.16 | `PostIncrementExpression`、`PostDecrementExpression` |
| `_ = …;` | 12.24.2 | `SimpleAssignmentExpression` |
| 呼び出しの文 | 13.7 | `ExpressionStatement`、`InvocationExpression` |
| `if` | 13.8.2 | `IfStatement`、`ElseClause` |
| `switch` 文 | 13.8.3 | `SwitchStatement`、`SwitchSection`、`CasePatternSwitchLabel`、`CaseSwitchLabel`、`DefaultSwitchLabel` |
| `while` | 13.9.2 | `WhileStatement` |
| `for` | 13.9.4 | `ForStatement` |
| `foreach` | 13.9.5 | `ForEachStatement`、`ForEachVariableStatement` |
| ループの名前 | 13.5 | `LabeledStatement` |
| `break` `break 名前` | 13.10.2 (名前の付いたものは C# 15) | `BreakStatement` |
| `continue` `continue 名前` | 13.10.3 (名前の付いたものは C# 15) | `ContinueStatement` |
| `return` | 13.10.5 | `ReturnStatement` |
| `throw` | 13.10.6 | `ThrowStatement` |

`else` は、まだ `else` の付いていない、最も近い `if` に付く (13.8.2)。

### 2.5 式

文法は、弱く結び付くものから順に並べてある。優先順位は C# 規格の 12.4.2 と同じである。同じ行の中は左から結び付く。`? :` と `??` だけは右から結び付く。`relational` の行は続けられず、`a < b < c` と `x is { } n + 1` は error である。`is` の答えをほかの計算に使うときは、`(x is { } n)` のように囲む。

`F(a < b, c > (d))` のように `<` が 2 通りに読める所は、C# と同じ決まりで 1 つに決まる (規格 6.2.5)。`<` から `>` までが型の並びとして読めるとき、`>` の次が `(` か `.` なら型引数で、`[` なら error、ほかなら比較である。この例の `<b, c>` は型引数である。ここでは `A.B` と `Box<int>.Top` も型と読む。型引数を閉じる所の `>>` と `>>>` は、1 つずつの `>` として読む (`List<List<int>>`)。`F(a < b, c >> (d))` では、1 つ目の `>` の次が `>` なので、比較とずらす演算である。

タプルの要素では、`>` の次が名前で、その次が `,` のときも、`<` から `>` までは型引数である。2 つ目からの要素では、名前の次が `)` のときも同じである。C# はそこを変数の宣言と読む。TinyC# にその形はないので、`(a < b, c > d, true)` と `(true, a < b, c > d)` は error で、`((a < b), c > d, true)` と `(true, (a < b), c > d)` と書く。`(a < b, c > d)` は 2 つの比較である。`>` がなくても、型の並びの終わりに `*` と名前があれば、C# は `>` を忘れた宣言と読む。だから `(true, a < b * c)` と `(true, a < b, c * d)` も error で、`(true, (a < b * c))` と `(true, (a < b), c * d)` と書く。

```antlr
expression : conditional ;
conditional: coalesce ('?' outcome ':' outcome)? ;
coalesce   : or_else ('??' (coalesce | throw))? ;
or_else    : and_also ('||' and_also)* ;
and_also   : or ('&&' or)* ;
or         : xor ('|' xor)* ;
xor        : and ('^' and)* ;
and        : equality ('&' equality)* ;
equality   : relational (('==' | '!=') relational)* ;
relational : shift (('<' | '>' | '<=' | '>=') shift | 'is' (cases | single) | 'is' 'not' single)? ;
shift      : additive (('<<' | '>>' | '>>>') additive)* ;
additive   : multiplicative (('+' | '-') multiplicative)* ;
multiplicative : choice (('*' | '/' | '%') choice)* ;
choice     : unary ('switch' '{' arm (',' arm)* ','? '}' | 'with' '{' setting (',' setting)* ','? '}')* ;
unary      : ('-' | '!' | '~') unary | '(' number_type ')' unary | primary ;
number_type: 'byte' | 'int' | 'long' | 'float' | 'double' ;
primary    : literal | interpolated_string | name | 'this' | '(' expression ')' | tuple | list | new
           | owner '.' name
           | primary '[' expression (',' expression)? ']'
           | call ;
owner      : primary | name type_arguments | number_type ;
call       : (owner '.')? name type_arguments? '(' arguments? ')' ;
type_arguments : '<' type (',' type)* '>' ;
arguments  : argument (',' argument)* ;
argument   : (name ':')? (expression | lambda) ;
lambda     : (name | '(' (name (',' name)*)? ')') '=>' expression ;
tuple      : '(' expression (',' expression)+ ')' ;
list       : '[' (item (',' item)* ','?)? ']' ;
item       : expression | '..' expression ;
new        : 'new' named_type '(' arguments? ')'
           | 'new' named_type '{' (setting (',' setting)* ','?)? '}' ;
setting    : name '=' expression ;
arm        : pattern '=>' outcome ;
outcome    : expression | throw ;
literal    : integer | real | character | string | raw_string | 'true' | 'false' | 'null' ;
interpolated_string : '$"' (text | '{' coalesce (':' format)? '}')* '"' ;
format     : ('F' | 'D' | 'X') digit digit? ;
```

| 形 | 規格 | SyntaxKind |
| --- | --- | --- |
| `? :` | 12.21 | `ConditionalExpression` |
| `??` | 12.18 | `CoalesceExpression` |
| `\|\|` `&&` | 12.17 | `LogicalOrExpression`、`LogicalAndExpression` |
| `\|` `^` `&` | 12.16 | `BitwiseOrExpression`、`ExclusiveOrExpression`、`BitwiseAndExpression` |
| `==` `!=` | 12.15 | `EqualsExpression`、`NotEqualsExpression` |
| `<` `>` `<=` `>=` | 12.15 | `LessThanExpression`、`GreaterThanExpression`、`LessThanOrEqualExpression`、`GreaterThanOrEqualExpression` |
| `is` | 12.15.12 | `IsPatternExpression`、`IsExpression`、`NotPattern` |
| `<<` `>>` `>>>` | 12.14 (`>>>` は C# 11) | `LeftShiftExpression`、`RightShiftExpression`、`UnsignedRightShiftExpression` |
| `+` `-` `*` `/` `%` | 12.13 | `AddExpression`、`SubtractExpression`、`MultiplyExpression`、`DivideExpression`、`ModuloExpression` |
| `switch` 式 | 12.12 | `SwitchExpression`、`SwitchExpressionArm` |
| `with` | 12.10 | `WithExpression`、`WithInitializerExpression`、`SimpleAssignmentExpression` |
| `-x` `!x` `~x` | 12.9.3、12.9.4、12.9.5 | `UnaryMinusExpression`、`LogicalNotExpression`、`BitwiseNotExpression` |
| `(int)x` | 12.9.8 | `CastExpression` |
| 名前 | 12.8.4 | `IdentifierName`、`GenericName` |
| `this` | 12.8.14 | `ThisExpression` |
| `(x)` | 12.8.5 | `ParenthesizedExpression` |
| `(a, b)` | 12.8.6 | `TupleExpression`、`Argument` |
| `a.B` | 12.8.7 | `SimpleMemberAccessExpression` |
| `a[i]` | 12.8.12 | `ElementAccessExpression`、`BracketedArgumentList` |
| 呼び出し | 12.8.10 | `InvocationExpression`、`ArgumentList`、`Argument`、`NameColon` |
| ラムダ式 | 12.22 | `SimpleLambdaExpression`、`ParenthesizedLambdaExpression`、`ParameterList`、`Parameter` |
| `[a, .. b]` | 規格になし (C# 12 の collection expressions) | `CollectionExpression`、`ExpressionElement`、`SpreadElement` |
| `new` | 12.8.17 | `ObjectCreationExpression`、`ObjectInitializerExpression`、`SimpleAssignmentExpression` |
| `throw` 式 | 12.19 | `ThrowExpression` |
| `$"…"` | 12.8.3 | `InterpolatedStringExpression`、`InterpolatedStringText`、`Interpolation`、`InterpolationFormatClause` |
| リテラル | 6.4.5、12.8.2 | `NumericLiteralExpression`、`CharacterLiteralExpression`、`StringLiteralExpression`、`TrueLiteralExpression`、`FalseLiteralExpression`、`NullLiteralExpression` |

### 2.6 パターン

```antlr
cases    : named_type ('or' named_type)+ ;
single   : named_type name? | '{' '}' name ;
pattern  : tests | named_type name | '{' '}' name | 'var' name | '(' pattern (',' pattern)+ ')' ;
tests    : test ('or' test)* ;
test     : named_type | value_pattern | '_' | '(' tests (',' tests)+ ')' ;
value_pattern : '-'? integer | character | string | raw_string | 'true' | 'false' | 'null' | name '.' name ;
```

`is` の後ろには `cases` か `single` を、`switch` の中には `pattern` を書く。名前を受けるパターン (`Hit h`、`{ } x`、`var n`) と、どの値にも合うパターン (`_`、`(_, _)`) は、`or` で並べられない。`( )` はタプルのパターンだけで、1 つのパターンを囲むことはできない。

名前、型、`( )` のすぐ後ろには、`or -1` と書けない。C# はそこの `or` を、値を受ける変数の名前と読む。負の数を先に書く (`-1 or Limits.Most`)。`1 or -1` と `null or -1` は書ける。

`is not` の後ろに書くのは 1 つだけである。`x is not A or B` は error で、`x is not A && x is not B` と書く。C# はこれを「`A` でないか、または `B`」と読む。

| 形 | 規格 | SyntaxKind |
| --- | --- | --- |
| `Hit` | 11.2.8 | `TypePattern`、`ConstantPattern` |
| `Hit h` | 11.2.2 | `DeclarationPattern`、`SingleVariableDesignation` |
| `{ } x` | 11.2.6 | `RecursivePattern`、`PropertyPatternClause` |
| `a or b` | 11.2.10 | `OrPattern` |
| 値 | 11.2.3 | `ConstantPattern` |
| `_` | 11.2.7 | `DiscardPattern` |
| `var n` | 11.2.4 | `VarPattern` |
| `(a, b)` | 11.2.5 | `RecursivePattern`、`PositionalPatternClause`、`Subpattern` |

## 3. 字句

```antlr
name       : letter (letter | digit)* ;
letter     : 'a'..'z' | 'A'..'Z' | '_' ;
integer    : digits 'L'? | '0x' hex_digits 'L'? ;
real       : digits '.' digits exponent? 'f'? | digits exponent 'f'? | digits 'f' ;
exponent   : 'e' '-'? digits ;
digits     : digit ('_'* digit)* ;
digit      : '0'..'9' ;
hex_digits : hex_digit ('_'* hex_digit)* ;
hex_digit  : digit | 'a'..'f' | 'A'..'F' ;
character  : '\'' (escape | ~('\'' | '\\' | '\r' | '\n')) '\'' ;
string     : '"' (escape | ~('"' | '\\' | '\r' | '\n'))* '"' ;
text       : (escape | '{{' | '}}' | ~('"' | '\\' | '{' | '}' | '\r' | '\n'))+ ;
escape     : '\\' ('\\' | '"' | '\'' | '0' | 'n' | 'r' | 't') | '\\u' hex_digit{4} | '\\U' hex_digit{8} ;
raw_string : '"""' ~('"' | '\r' | '\n') raw_part* '"""'
           | '"""' blank* line_end (blank* raw_part* ('"' '"'?)? line_end)+ blank* '"""' ;
raw_part   : ('"' '"'?)? ~('"' | '\r' | '\n') ;
line_end   : '\n' | '\r\n' ;
blank      : ' ' | '\t' ;
```

| 字句 | 規格 | SyntaxKind |
| --- | --- | --- |
| `name` | 6.4.3 | `IdentifierToken` |
| `integer`、`real` | 6.4.5.3、6.4.5.4 | `NumericLiteralToken` |
| `character` | 6.4.5.5 | `CharacterLiteralToken` |
| `string` | 6.4.5.6 | `StringLiteralToken` |
| `raw_string` | 6.4.5.6 | `SingleLineRawStringLiteralToken`、`MultiLineRawStringLiteralToken` |
| `$"…"` の始め、`text`、終わり | 12.8.3 | `InterpolatedStringStartToken`、`InterpolatedStringTextToken`、`InterpolatedStringEndToken` |
| 注釈 | 6.3.3 | `SingleLineCommentTrivia`、`MultiLineCommentTrivia` |
| 空白、行の終わり、ファイルの終わり | 6.3.4、6.3.2、6.3.1 | `WhitespaceTrivia`、`EndOfLineTrivia`、`EndOfFileToken` |

- 字句は、読める最も長いものを取る (6.3.1)。`a--b` は `a` `--` `b` と、`--x` は `--` `x` と読むので、どちらも error である。`a - -b` と `- -x` は書ける。
- 字句と字句の間には、空白、行の終わり、注釈をいくつ書いてもよい。1 つの字句の中には書けない。`> =` は `>=` にならない。
- ファイルは UTF-8 である。UTF-8 として正しくないファイルは error である。先頭の BOM は読み飛ばす。行の終わりは LF か CR LF、空白はスペースとタブである (規格 6.3.2、6.3.4)。
- 行の終わりのほかの CR、タブのほかの制御文字 (U+0000 から U+001F)、U+0085、U+2028、U+2029 は、注釈と文字列の中にも書けない。C# はこれらの多くを行の終わりとして読む。ほかの文字は、注釈と文字列の中になら何でも書ける。その外に書けるのは、英字、数字、`_`、下の表の記号、空白と、文字や文字列を始める `'` `"` `$` だけである。
- 注釈は `//` と `/* */` (6.3.3)。`/*` は、その 2 文字より後ろにある最初の `*/` で終わる。`/*/` は、まだ閉じていない。閉じていなければ error である。`///` も注釈である。ライブラリの宣言の `///` からは文書を作る。
- `#` で始まる行はない (6.5)。`#if` と `#endif` の間も、ほかの行と同じに読む。
- 名前は英字、数字、`_` で 255 文字まで書き、数字で始めない (6.4.3)。大文字と小文字は別の文字である。.NET は 1023 byte より長い名前を持てず、C# は書いた名前から、それより長い名前を作る。`__` を含む名前は、C# のコンパイラのために取ってあるので使えない。`@` の付いた名前、英字以外の文字はない。
- 名前に使えないのは、C# の keyword (6.4.4。この章の終わりに全部ある) と、`and` `or` `not` `when` `with` `where` `var` `record` `union` `required` `partial` `yield` `await` `async` `dynamic` `nameof` `extension` `scoped` `global` である。C# はこれらの多くを場所によっては名前として読む。`_` は名前ではない。文法の `name` は、これらを除いた名前である。C# のほかの contextual keyword (`value` `field` `file` `get` `from` など) は、名前に使える。
- 型と型引数の名前は、小文字の英字だけでは書けない。C# はそういう名前を、将来の keyword のために取っておく。言語が名前で知っている `Exception` `Enum` `Func` も使えない。
- 名前 `from` のすぐ後ろに `with` は書けない。C# は query と読む。別の名前にする。
- 整数は `12` `1_000` `0xFF`、後ろに `L` を付けると `long` になる。`L` のない整数は `int` に、`L` のある整数は `long` に入らなければ error である。C# は `uint` や `ulong` として読む。すぐ前に `-` を付けた `-2147483648` は `int`、`-9223372036854775808L` は `long` に入る。`- 2147483648` のように間に空白か注釈のあるもの、`-(2147483648)` のように `( )` で囲んだもの、16 進の `-0x80000000` は error である。C# は通す。`-` がその数だけに付く符号でないとき (`x -2147483648` の引き算、`-2147483648.Same()`) も error である。数字を分ける `_` は、数字と数字の間にだけ書ける (`0x_FF` は error)。`0b101` はない。
- 小数は `1.5` `1e9` `1.5e-3` が `double`、`f` を付けた `1.5f` `2f` が `float` である。表せる範囲より大きければ error、0 に近すぎれば 0 になる。指数は `e9` か `e-9` と書く。`1E9` と `1e+9` はない。
- 数のすぐ後ろに、英字、数字、`_` は書けない。`1or 2` は error で、`1 or 2` と書く。C# は、そこで 2 つの字句に分けて読む。
- 文字は `'a'`。UTF-16 の 1 単位に入る文字だけを書ける (`'👍'` は error)。型は [5.7](#57-a) に書く。
- 文字列は `"…"` と `"""…"""`。`"…"` は 1 行で書く。エスケープは `\\` `\"` `\'` `\0` `\n` `\r` `\t` `\uXXXX` `\UXXXXXXXX` である。`\uD83D` のような、文字ではない番号は error である。`"👍"` か `"\U0001F44D"` と書く。文字の `'…'` の中でも、書けるエスケープと、文字ではない番号の決まりは同じである。C# は `'\uD83D'` を通す。
- `"""` の間は、エスケープなしでそのまま読む。開くのも閉じるのも、ちょうど 3 つの `"` である。間に `"""` を含むものは書けない。
  - 1 行で書くときは、間に 1 文字以上を書く。`"` で始めることも、`"` で終えることもできない。
  - 何行かに分けるときは、開く `"""` の後ろと、閉じる `"""` の前には空白のほかに何も書かず、間に 1 行以上を書く。間の行は、閉じる `"""` の前と同じ空白で始め、その空白は C# と同じく取られる。同じ空白で始まらない行は error である。空白だけの行は、途中で終わってもよい。最後の行の終わりは入らない。ほかの行の終わりは、ファイルにあるまま (LF か CR LF) 入る。
- `$"…"` は 1 行で書く。`{` と `}` の文字は `{{` と `}}` と書く。`\u007B` のように番号で書くことはできない。`{ }` の中には、文字列 (`"…"` も、1 行の `"""…"""` も)、別の `$"…"`、`/* */` を書ける。行の終わりと `//` の注釈は書けない (`{"a//b"}` は書ける)。`{ }` のすぐ中の `? :` は `( )` で囲む (`{(on ? 1 : 2)}`)。`{xs[on ? 0 : 1]}` のように `( )` や `[ ]` の中にあるものと、`{n switch { 1 => on ? "a" : "b", _ => "c" }}` のように中で開いた `{ }` の中にあるものは、そのままでよい。形式は `:` のすぐ後ろに、空白なしで `}` まで書く。
  - `{ }` の中で開いた `{` は、その中で閉じる。だから `$"{v with { X = 1 }}"` の `}}` は、2 つの `}` である。形式の後ろでは、1 つ目の `}` が `{ }` を閉じ、残りの `}}` は `}` の文字になる (`$"{f:F1}}}"` は `1.5}`)。

keyword と記号は次のものだけを使う。

| 種類 | 使うもの |
| --- | --- |
| keyword | `bool` `break` `byte` `case` `class` `const` `continue` `default` `double` `else` `enum` `false` `float` `for` `foreach` `if` `in` `int` `interface` `is` `long` `namespace` `new` `null` `operator` `public` `readonly` `return` `static` `string` `struct` `switch` `this` `throw` `true` `using` `void` `while` |
| contextual keyword | `not` `or` `record` `required` `union` `var` `with` `_` |
| ライブラリのファイル ([18 章](#18-ライブラリのファイルだけに書けるもの)) だけの keyword | `internal` `partial` `where` |
| 記号 | `{` `}` `[` `]` `(` `)` `.` `,` `:` `;` `+` `-` `*` `/` `%` `&` `\|` `^` `!` `~` `=` `<` `>` `?` `??` `=>` `..` `&&` `\|\|` `==` `!=` `<=` `>=` `<<` `>>` `>>>` `++` `--` `+=` `-=` `*=` `/=` `%=` `&=` `\|=` `^=` `<<=` `>>=` `>>>=` |

C# の keyword のうち、ここにない次のものは、TinyC# では使わない。名前にも使えない: `abstract` `as` `base` `catch` `char` `checked` `decimal` `delegate` `do` `event` `explicit` `extern` `finally` `fixed` `goto` `implicit` `lock` `object` `out` `override` `params` `private` `protected` `ref` `sbyte` `sealed` `short` `sizeof` `stackalloc` `try` `typeof` `uint` `ulong` `unchecked` `unsafe` `ushort` `virtual` `volatile`。

## 4. ファイルと名前

### 4.1 名前空間と型

- プログラムは、渡されたファイル全部で 1 つである。ファイルと型の並ぶ順に意味はない。
- 名前空間は 1 語で、1 ファイルに 1 つまで書ける。書かないファイルの型は、名前空間の外に置かれる。名前空間を前に付けて名前を呼ぶ書き方 (`Cave.World`) はない。
- 名前空間に、型と同じ名前は付けられない。別の名前空間の型でも、標準ライブラリの型でも同じである (`namespace Queue;` は error である)。`System` と `Microsoft` は .NET が使っているので、名前空間にも型にも、この名前は付けられない。言語が名前で知っている `Exception` `Enum` `Func` も同じである。ゲームは、ライブラリの名前空間に型を足せない。ライブラリの名前空間は、標準ライブラリの `TinySystem` と `TinyInside`、エンジンの `Lub` と `Lubx`、ゲームが加えたライブラリのものである。エンジンを使わないプログラムでは、`Lub` と `Lubx` もふつうの名前である。
- 同じ名前空間に、同じ名前の型は 1 つである。型引数の数だけが違う同じ名前の型もない。
- `using` には、プログラムかライブラリにある名前空間を書く。標準ライブラリの名前空間 `TinySystem` は、書かなくても `using` してあるのと同じに見える。`using System;` のような .NET の名前空間は書かない。エンジンを使うファイルには `using Lub;` と書く。同じ `using` を 2 度書けば error である。`using TinySystem;` と、自分の名前空間の `using` は、書いてもよいが、何も変わらない。`TinyInside` は標準ライブラリの中だけのもので、`using` に書いてもよいが、ゲームから使えるものは入っていない。
- 型の名前は、C# と同じ順に探す (7.8)。自分の名前空間、名前空間の外、`using` した名前空間の順で、先に見つかったものに決まる。型引数の数が合わなくても次は探さず、error である。C# は次を探す。`using` した名前空間の 2 つに同じ名前があり、その名前を使えば error である。ゲームから見えない `internal` の型 ([18 章](#18-ライブラリのファイルだけに書けるもの)) も、ここでは数える。C# からは見えるからである。標準ライブラリにあるものの名前は、[19 章](#19-標準ライブラリ)の始めに全部ある。自分の名前空間の型は、同じ名前のライブラリの型より先に選ばれる。どこにもない名前は error である。名前空間の名前は型ではない。
- ライブラリのファイルからゲームの型は見えない ([18 章](#18-ライブラリのファイルだけに書けるもの))。ゲームが `Key` や `Random` という型を作っても、ライブラリの中の `Key` と `Random` の意味は変わらない。
- 見せる範囲は 2 つである。`public` を付けたメンバーはどこからでも、付けないメンバーは同じ型の宣言の中からだけ見える (7.5)。型引数は違っていてよく、`Box<T>` の中では `Box<string>` の付けないメンバーも見える。型の宣言に `public` は付けない。型はプログラムのどこからでも見える。`enum` の名前、`record struct` の部品、`interface` のメソッドは、書かなくても見える。

### 4.2 メソッドの中の名前

- メソッドの中の名前は、局所変数と引数、型引数、その型のメンバー、型の順に探す (12.8.4)。先に見つかったものに決まり、使い方が合わなくても次は探さない。どこにもない名前は error である。型の名前を書けるのは `.` の前だけで、値にはならない。`( )` に入れた名前も値としてだけ読むので、`(Kind).Bat` は error である。メソッドの名前を書けるのは `( )` の前だけである。`Enum.GetValues` の `Enum` もこの順に探すので、`Enum` という名前の変数やメンバーがあれば、そちらに決まる。`Box<int>.Make()` の `Box` も、その型に、型引数の数が同じメソッド `Box<T>` があれば、メソッドに決まって error になる。型引数を付けた名前は、変数、引数、フィールドにはならない。引数 `Box` があっても `Box<int>.Make(Box)` と書ける。`Func` の引数 `Pick` があっても、`Pick<int>()` はメソッド `Pick<T>` を呼ぶ。
- 型を書く所 (宣言と引数の型、`new` の後ろ、`< >` の中、`x is Hit`、`Hit h` のように名前を受けるパターン) では、変数とメンバーは見ない。`x is not Hit` と `x is Hit or Miss` は、そうではない ([13 章](#13-パターンと-switch))。型引数を探し、なければ [4.1](#41-名前空間と型) の順に型を探す。だから、`List` というメソッドのある型の中でも `List<int> xs = [];` と書ける。
- 局所変数の範囲は、宣言のある block の全体である (7.7)。`for` と `foreach` の `( )` に書いた変数の範囲は、そのループの中だけである。宣言より前と、宣言の右の式の中では、読めない。`foreach` の変数では、`in` の右の式の中も同じである (`foreach (var xs in xs)`)。
- 範囲の中で宣言より前にあるその名前は、同じ名前のフィールド、メソッド、型があっても、そちらにはならずに error になる。内側の block と、型を `var` と書いた宣言の右の式の中でも同じである (`var Grid = Grid<int>.Make(8, 8, 0);`)。型を書いた宣言の右の式の中では、その型の名前 (`Kind Kind = Kind.Bat;`) と、型引数を付けた名前 (`Grid<int> Grid = Grid<int>.Make(8, 8, 0);`) を、型の名前として使える。型を書く所に使った名前は、宣言より前でもよい (`Box first = new Box { };` の後ろに `var Box = 3;` と書ける)。
- 局所変数と引数の名前は、範囲の重なるほかの局所変数や引数と同じにできない (7.3)。内側の block が先に書いてあっても同じである。並んだ別の block でなら、同じ名前を使える。ラムダ式の引数と、ラムダ式の中のパターンの変数は、外の変数を隠せる。そのラムダ式の中では、パターンより前でも外の変数は読めず、`() => one is { } one` は error である。同じラムダ式の引数とパターンの変数は、同じ名前にできない。
- 局所変数と引数は、フィールド、メソッド、型を隠せる。隠れたフィールドとメソッドは `this.x`、`static` なら `Cave.x` のように型の名前を付けて書く。隠れた型も、型を書く所では使える。
- 1 つの `switch` 文の節は、全部で 1 つの block である。2 つの節で同じ名前の局所変数は宣言できず、ほかの節の局所変数は使えない。`case` の中のパターンの変数の範囲はその節だけで、節ごとに同じ名前を使える。`switch` 式では、範囲は行ごとである。
- 条件や式の中のパターンの変数の範囲は、C# と同じである。`if` の条件、宣言、代入 (`_ = …;` も)、呼び出し、`return`、`throw`、`switch` 文の `( )` に書いた変数は、その文のある block の全体で、文の後ろでも見える。`while`、`for`、`foreach` の `( )` に書いた変数は、そのループの中だけである。`{ }` のない `if` やループの中身に書いた変数は、その 1 文の中だけである。`=>` の右に書いたメソッドの中身とラムダ式の中身に書いた変数は、その中だけである。1 つの式の中でも、範囲は分かれない。`? :` の両側に、同じ名前の変数は書けない。
- ループの名前は、変数とは別に数える。範囲はループのある block で、範囲の重なるほかのループと同じ名前にはできない。内側のループが先に書いてあっても同じである。
- 型引数の名前は、型のものもメソッドのものも、それがある型の名前とメンバー、メソッドの引数、局所変数、ラムダ式の引数と同じにできない。メソッドの型引数は、型の型引数とも同じにできない。ほかの型と同じ名前にはできて、その中では型引数に決まる。
- 変数、引数、フィールド、部品の名前が、その型の名前と同じ (`Kind Kind`) とき、`Kind.Bat` の `Kind` は、変数としても型としても読める (12.8.7.2)。できるのは、型がちょうど `Kind` のときだけである。`Kind?` の変数、引数、フィールド、部品の見える所では、`Kind` はそれに決まり、`Kind.Bat` は error になる。型引数のある型でも同じで、`Box<int> Box` の見える所では、`Box.Make()` は error になり、`Box<int>.Make()` と書く。メソッドの名前も型と同じにできるが (`Kind Kind() => …`)、その型の中では、`Kind.Bat` の `Kind` はメソッドに決まって error になる。
- メソッドの外の式にある名前も、同じ順に探す。フィールドの初期値と `const` では、その型のメンバー、型の順である。引数の既定値では、引数は自分自身も飛ばして、メンバー、型の順に探す。部品の既定値では、部品もその型のメンバーも飛ばして、型だけを探す。だから `static bool Has(Kind? Kind = Kind.Bat)` と `record struct Gate(int Id, Kind? Kind = Kind.Bat);` は書けるが、フィールドの `public Kind? Kind = Kind.Bat;` は、右の `Kind` がフィールドに決まって error になる。
- `static` のメンバーと `const` は型の名前で (`Cave.Make()`)、そうでないメンバーはオブジェクトか値で (`cave.Step()`) 使う。同じ型の中では、どちらも名前だけで使える。`static` のメソッドの中に `this` はなく、`static` でないメンバーは名前だけでは使えない。

## 5. 型

### 5.1 一覧

| 型 | 変わるか | 使える所 | 規格 |
| --- | --- | --- | --- |
| `bool` | 変わらない | どこでも | 8.3.9 |
| `byte` `int` `long` | 変わらない | どこでも | 8.3.6 |
| `float` `double` | 変わらない | どこでも | 8.3.7 |
| `string` | 変わらない | どこでも | 8.2.5 |
| `enum` | 変わらない | どこでも | 8.3.10 |
| `record struct` | 変わらない | どこでも | 8.3.4、16 |
| `union` | 変わらない | どこでも | 規格になし |
| `class` | フィールドが変わる | どこでも | 8.2.2 |
| `interface` | 後ろにあるオブジェクトが変わる | どこでも。`union` のケースにはできない | 8.2.6 |
| `T?` | 中身と同じ | どこでも。`union` のケースにはできない | 8.3.12、8.9.3 |
| タプル `(int Low, int High)` | 変わらない | 戻り値、局所変数、呼び出しの `< >` だけ。そこでは `List<…>` と `…?` の中にも書ける ([5.5](#55-タプル)) | 8.3.11 |
| `Func<A, R>` | なし | 引数の型だけ | 8.2.8 |
| `List<T>` `Dictionary<K, V>` などの標準ライブラリの型 | 中身が変わる | どこでも | 規格になし |
| `void` | なし | メソッドの戻り値だけ | 15.6.11 |

使える型はこれで全部である。`Exception` と `Enum` は、`throw new Exception(…)` と `Enum.GetValues<Kind>()` だけで使い、型の所には書けない。`sbyte` `short` `ushort` `uint` `ulong` `decimal` `char` `nint` `nuint` `object` `dynamic`、配列、ポインター、ほかの `delegate` はない。

この文書でオブジェクトと呼ぶのは、`class`、`interface`、`List<T>` などの標準ライブラリの型の値である。オブジェクトの変数には、参照が入る。代入しても、引数に渡しても、`with` で写しても、指すものは同じ 1 つで、片方から中を変えれば、もう片方からも変わって見える。`List` の写しは `[.. xs]` と書いて作る。

### 5.2 数

| 型 | 使い道 |
| --- | --- |
| `int` | 個数、添字。32 ビット |
| `float` | 位置、色。32 ビットの小数 |
| `long` | `int` に入らない数、ビットの並び。64 ビット |
| `double` | 時刻、桁の要る計算。64 ビットの小数 |
| `byte` | ファイルや画像の中身。0 から 255 |

### 5.3 `T?`

- `T?` は、`T` があるか、何もない (`null`) かのどちらかである。`T` が値でもオブジェクトでも同じに働く。
- `T?` のままでは、中身を使えない。フィールドを読むこと、`T` のメソッドを呼ぶこと、計算、`<` は error である。呼べるのは、`this T? x` と書いた拡張メソッドだけである。`T` に同じ名前のメンバーがあれば、それも呼べない。`x != null` と調べた後でも同じである。C# はオブジェクトのときだけ、調べた後の使用を通す。
- できるのは、`x is { } v`、`x is not { } v`、`x ?? y`、`x == null` と `x != null` (`T` が何でも)、`x == y` (`T` が `==` で比べられるとき。[9.1](#91-演算子の表))、`switch` にかけること (`T` がかけられる型のとき。タプルの `T?` はかけられない。[13 章](#13-パターンと-switch))、渡すこと、しまうことである。`null == x` と書いてもよい。
- `x ?? y` は、`x` が `null` なら `y`、そうでなければ `x` の中身である (12.18)。型は、`y` を中身の型 `T` の所に置ける ([10 章](#10-変換)) なら `T`、`T?` の所に置けるなら `T?`、`T` が `y` の型に自動で変わるなら `y` の型である。この順に決め、どれでもなければ error である。置く所の型は見ない。`n` が `int?` なら、`n ?? 3` は `int`、`n ?? none` (`none` も `int?`) は `int?`、`n ?? 1.5` は `double` である。`b ?? 7` は、`b` が `byte?` なら `byte` になる。`y` は、それだけでは型の決まらない式でもよい (`none ?? (on ? 3 : null)` は `int?`)。`x ?? throw new Exception("…")` の型は `T` である。`x ?? null` は何も変えないので error である。
- `T?` でないものに `== null`、`is { } v`、`??` を書けば error である。
- `T??` はない。型引数 `T` に `?` は付けられず (ライブラリの `where` の付いたものを除く。[18 章](#18-ライブラリのファイルだけに書けるもの))、`T?` を返すライブラリのメソッドに、要素が `T?` の `List` は渡せない (`xs` が `List<int?>` のときの `xs.FirstOrNull(…)`)。
- `T?` が別の `U?` に自動で変わることはない。`int?` を `long?` の所に、`Bat?` を `IActor?` の所に置けば error である。部品の名前の違うタプルの `T?` も、別の型である。

### 5.4 `string`

- 変わらない文字の並びである。中を見るのは、標準ライブラリの `Chars()` (文字ごとの文字列の `List`)、`Utf8()` (バイトの `List`)、UTF-8 のバイト数で数えた位置を使う `ByteAt(i)` や `Slice(i, n)` を通す ([19 章](#19-標準ライブラリ))。`s.Length`、`s[i]`、`foreach` で文字を回すことはない。C# の `Length` は UTF-16 の単位で数え、`"👍".Length` は 2 になる。
- 組み立てるのは `$"…"` だけである。`+` でつなぐことはない。

### 5.5 タプル

- メソッドの結果をいくつか一度に返すためにある。型を書けるのは、戻り値、局所変数、呼び出しの `< >` の 3 か所である。そこでは、`List<…>` と `…?` の中にも、いくつ重ねても書ける (`List<(int Low, int High)>`、`Same<List<(int Low, int High)>>(all)`)。
- フィールド、引数、`record struct` とほかのタプルの部品、`union` のケースの型には、`List<…>` の中にも書けない (`(List<(int A, int B)> Rows, int N)` は error)。`List` のほかの入れ物、`Func`、プログラムに書いた型の `< >` にも書けない。置いておく組には `record struct` で名前を付ける。
- 型引数 `T` はタプルにもなる。`static Box<T> Wrap<T>(T a)` に `Wrap((1, 2))` と渡した結果のように、書けない型の値もできる。
- 型には部品の名前を必ず書く。`r.Low` で読むか、`var (low, high) = Range(xs);` でばらす。ばらせるのはタプルだけで、名前か `_` を部品の数だけ並べる。部品への代入はない。
- 式の `(a, b)` の部品には、別の `(c, d)` も置ける (`((1, 2), 3)`)。ばらすときは、1 つずつばらす。
- `(a, b)` の式から型を決めるとき、部品に名前はない。`var both = (a, b);` と書いてもよいが、`both` の部品を読むには、ばらすか、名前のある型の所に置く。`Item1` という名前はない。C# は変数の名前を部品の名前にする。
- タプルを別のタプルの型の所に置くとき、部品は、名前ではなく順番で対応する。ただし、部品の名前が違えば違う型なので、`List<…>` や `…?` の中では変わらない ([10 章](#10-変換))。
- `==`、キー、表示はない。`(int Low, int High)?` を `null` と比べることはできる。

### 5.6 `Func`

- メソッドの引数の型にだけ書ける。`interface` のメソッドでもよい。演算子の引数には書けない。`Func<R>` から `Func<A, B, C, D, R>` まで、受け取る値は 4 つまでである。`< >` の中に、`Func` とタプルは書けない。
- できるのは、呼ぶこと、ラムダ式の中で呼ぶこと、別のメソッドの `Func` の引数にそのまま渡すこと (`G(f)`、`G((f))`) である。`Func` の拡張メソッドなら `f.Twice()` と呼んでもよい。変数、フィールド、`List` には入れられず、戻り値にもできない。引数に入れ替えること (`f = g;`)、`? :` や `switch` 式で選ぶこと、`null` やほかの `Func` と比べることもできない。型引数 `T` が `Func` になることもない。
- 呼ぶ書き方は `f(x)` だけである。`f.Invoke(x)` や `(f)(x)` はない。渡す値は、`Func` の引数とちょうど同じ数で、その型に自動で変わる ([10 章](#10-変換))。`f(value: 1)` のように名前を付けることはできない。
- 新しく渡すのはラムダ式だけである。メソッドの名前をそのまま渡す書き方はない。`xs.Where(x => IsNear(x))` と書く。

### 5.7 `'a'`

`'a'` は、その文字の番号 (Unicode のコードポイント) を表す定数である。書けるのは次の所だけである。

- 置く所の型が `int` `long` `float` `double` かその `T?` である所。`List<int>` の `[ ]` の中も同じである。`byte` の所には `(byte)'a'` と書く。
- 計算と比較の左右、前に付く `-` と `~` の後ろ、複合代入の右、ずらす量、`(byte)'a'` などの数への変換。`int` の数として数えるので、`byte?` の `b == 'a'` は書け、`byte` の `b += 'a'` は error である。
- 書いた演算子 ([7.4](#74-演算子)) の左右で、その引数が `int` `long` `float` `double` である所。
- `? :` の片側と `switch` 式の行で、ほかの側か行が `int` `long` `float` `double` かその `T?` である所 (`isBat ? 1 : 'a'`)。ほかが `byte` か `null` なら、置く所の型が `int` などのときである (`int x = isBat ? small : 'a';`)。
- `??` の右で、左の中身が `int` `long` `float` `double` である所。`byte?` の `b ?? 'a'` は、置く所が `int` でも error で、`b ?? (byte)'a'` と書く。
- `int` と `long` とその `T?` にかけた `switch` のパターン。タプルの部品のパターンでもよい (`('a', _)`)。

それ以外の、C# で型が `char` のままになる所 (`var c = 'a';`、`_ = 'a';`、`$"{'a'}"`、`Repeat('a', 3)`、`var (a, b) = ('a', 'b');`) では error である。両側が文字の `isBat ? 'a' : 'b'` と、どの行も文字の `switch` 式も、C# では `char` になるので、置く所が `int` でも error である。`throw` の側は数えないので、`isBat ? 'a' : throw …` も同じである。タプルの同じ部品がどの側でも文字のとき (`isBat ? (1, 'a') : (2, 'b')`) も、C# のタプルの型に `char` が入るので error である。

## 6. 型の宣言

### 6.1 `class`

- 変わるものである。フィールドとメソッドだけを持つ。変数にはオブジェクトへの参照が入り、`==` は同じオブジェクトかを見る。
- フィールドには、初期値か `required` のどちらかを書く (15.5)。`required` のフィールドは `new` で必ず値を入れる。1 つの宣言に書く名前は 1 つである (`int a = 1, b = 2;` はない)。
- `class Bat : IActor` と書けば、`interface` を実装する。違うものならいくつ書いてもよい。`IBox<int>` と `IBox<string>` は違うものである。`IBox<string>` と `IBox<string?>` は、C# が区別しないので、同じものに数える。クラスの型引数の付いた `IBox<T>` の隣には、別の `IBox` を書けない (19.6.3)。クラスを継承することはない。
- `interface` のメソッドごとに、名前と、`?` まで含めた引数の型、戻り値の型が同じ `public` のメソッドを書く (19.6.5)。`static` のものと、型引数のあるものではいけない。引数の名前は違ってよい。タプルを返すなら部品の名前も同じにする。2 つの `interface` に同じメソッドがあれば、1 つのメソッドが両方になる。引数の名前と既定値は、呼ぶ所の型のものを使う。`IFly` の値で呼ぶときは `IFly` に書いた名前で、`Bat` の値で呼ぶときは `Bat` に書いた名前と既定値である。
- コンストラクタ、プロパティ、インデクサー、イベント、デストラクタ、型の中の型、演算子はない。作るときに手順が要るなら、`static` のメソッドを書く。

### 6.2 `static class`

- `static` のフィールド、`const`、`static` のメソッドだけを持つ。`static` のないフィールドとメソッドは、文法は許すが、書けば error である。オブジェクトは作れない。変数、フィールド、引数、戻り値、部品、ケースの型にも、`< >` の中にも書けない。
- 拡張メソッドはここに書く。

### 6.3 `record struct`

- 部品でできた値である。`record struct Cell(int X, int Y);` と、部品を並べて宣言する。部品はその型のメンバーで、どこからでも読める。部品への代入はない。部品の違う値が要れば `c with { X = 3 }` と書く。
- `==`、キー、表示は、部品から自動で決まる ([14 章](#14-等しさキー順序表示))。
- 部品には既定値を書ける。決まりはメソッドの引数と同じである ([7.2](#72-メソッド))。ただし、既定値の中では、部品もその型のメンバーも、名前だけでは見えない ([4.2](#42-メソッドの中の名前))。その型の `const` は、`public` がなくても、型の名前を付けて読む (`Cell.Top`)。
- 中には、`const` と `static readonly` のフィールド、メソッド、演算子を書ける。
- 値の中に、自分をそのまま含めることはできない。`T?`、ほかの `record struct`、型引数を通しても同じである。`record struct A(B? Next);` と `record struct B(A Back);` は、どちらも error である。`List`、クラス、`union` を通せば含められる。
- 部品の型が、型引数の付いた `record struct` か `union` なら、`< >` の中に書いた型も、その値が持たなくても部品と同じに数える。`record struct Held<T>(int Id);` は `T` を持たないが、`record struct A(Held<A?> Next);` は書けない。.NET が読み込めないからである。`Held<A>` のように、自分だけを書くのはよい。型引数のある型の自分は、型引数も同じものである。`record struct H<T>(Held<H<T>> Next);` は書けるが、`record struct H<T>(Held<H<int>> Next);` は書けない。
- 1 つの値が持てる値は 4096 個までで、入れ子は深さ 100 までである。それより大きい `record struct` と `union` は、宣言するだけで error である。その値自身を 1 つ目と数え、深さも 1 とする。`record struct`、タプル、値の `T?` は、それ自身と、その中を数える。`union` は、それ自身と、いちばん多く持つケースを数え、深さはいちばん深いケースで決まる。その `union` にまた戻るケースは 1 つと数え、その中は数えない。数、`bool`、`string`、`enum`、オブジェクト (`?` が付いても) も 1 つと数え、その中は数えない。だから、`record struct Cell(int X);` は 2 個で深さ 2 であり、`int` だけなら部品は 4095 個まで書ける。
- オブジェクト 1 つのフィールドが持つ値は、同じ数え方で、合わせて 2097152 個 (4096 個の 512 倍) までである。`static` のフィールドが持つ値も、ライブラリの型のものも入れたプログラム全体で、合わせて 2097152 個までである。どちらも、超えるところのフィールドの宣言が error になる。型引数の入った型のフィールドは、当てはめる型によらず 4096 個と数える。1 個は 8 byte より大きくならないので、どちらも 16 MB に収まる。
- 1 つの値の中に立てる型は、その値自身の型も、`union` のどのケースの中の型も合わせて、4096 種類までである。型引数の違うものは別の種類に数える。だから、型引数を並べ替えて自分を持つ型は、型引数が多いと error になる。`union U<A, B>(int, U<B, A>);` は 3 種類だが、7 個の型引数をどの順にも並べ替えられる形なら 5041 種類になる。
- 部品のない値 `record struct Title();` も書ける。

### 6.4 `union`

- 並べた型 (ケース) のどれか 1 つである。`union Scene(Title, Run, Result);`。
- ケースは 2 つ以上で、互いに違う型でなければならない。C# が区別しないものは、同じ型に数える。オブジェクトの型に付く `?` と、タプルの部品の名前である (`List<Bat>` と `List<Bat?>`)。`T?`、`interface`、タプル、`Func` はケースにできない。別の `union` はケースにできる。型引数 `T` をケースにしたときは、当てはめた型でこの決まりを調べる。
- ケースの値は、そのまま `union` の要る所に置ける。取り出すのは `is` と `switch` である。
- 自分自身を含む `union` (木) も書ける。`union Tree(Tree, int)` のように、自分をケースにしてもよい。`Tree` の所に置いた `Tree` の値は、写るだけで、ケースには包まれない。だから、`Tree` の値がケース `Tree` を持つことはない。
- 中には、`const` と `static readonly` のフィールド、メソッドを書ける。

### 6.5 `enum`

- 名前の一覧である。番号は書けず、整数との変換も比較も、`+` `-` `|` `++` もない。全部の名前は `Enum.GetValues<Kind>()` で、書いた順の `List` になる ([19.12](#1912-enum-と数の型))。
- 名前どうしは `==` のほか、`<` などで比べられる。順は書いた順である。ライブラリの `enum` には番号の書いてあるものがあり ([18 章](#18-ライブラリのファイルだけに書けるもの))、そこでは番号の順である。
- メソッドを足すには、拡張メソッドを書く。

### 6.6 `interface`

- メソッドの名前と型だけの約束である。`class` が実装する。中身のあるメソッド、フィールド、`static` のメンバーはない。別の `interface` を継ぐこともない。
- メソッドは型引数を持てず、引数に既定値を書けない。1 つのメソッドの引数どうしは、違う名前にする。
- 変数、フィールド、`List` に入れられる。値から、後ろのクラスが何かを問う `is` はない。種類を問いたいなら `union` にする。
- 使うのは、呼ぶ側が相手の型を知らないときである。種類の名前を並べて書けるなら `union` にする。

### 6.7 型引数

- `class`、`record struct`、`union`、`interface` と、`static` でもそうでなくても、メソッドは、型引数を持てる (15.2.3)。`static class` と `enum` と `interface` のメソッドは持てない。型引数どうしの名前は違わなければならない。
- 型引数 `T` の値には、中を見ないことなら何でもできる。しまう、渡す、返す、`? :` や `switch` 式の結果にする、`[ ]` やタプルに入れる、`_ =` で捨てる、ケースが `T` の `union` に変える、そこから取り出す、である。`==`、`$"{x}"`、`is`、メソッドの呼び出しはできない。`new T { }` と書いて作ることもできない。要るものは、ラムダ式か `interface` で受け取る。`where` はない。
- 値の `T` かオブジェクトの `T` だけを受け取るライブラリのメソッド (`FirstOrNull` `MinByOrNull` `MaxByOrNull` `GetOrNull`) は、`T` のままでは呼べない。`Enum.GetValues<T>()` も書けない。
- 部品が `T` の `record struct` も、`==` と `$"{x}"` は書けない。
- キーにすること (`HashSet<T>`、`xs.Contains(x)`) と、並べ替えの `key` にすることは、`T` でも、部品が `T` の `record struct` でもできる。それができる型か ([14 章](#14-等しさキー順序表示)) は、当てはめた型で調べる。
  - メソッドの中の使い方なら、そのメソッドの呼び出しが error になる。だれも呼ばないメソッドの中は調べない。`T` をキーにするメソッドがあっても、それを呼ばなければ、`Bag<List<int>>` を作って使える。
  - `Bag<T>` が `interface` を実装していれば、そのためのメソッドは、`Bag<List<int>>` という型を使った所 (`new`、変数やフィールドの型) で、呼んだものと数える。
  - フィールドの型なら、その型を使った文かメソッドが error になる。
- 型引数のある型は、`static` と `const` のフィールドを持てない。
- 使った型ごとに別の code ができる。型引数がどこまでも深くなる再帰 (`F<T>` が `F<List<T>>` を呼ぶ) は error である。型の型引数でも同じで、`Tree<T>` のメソッドの中で `Tree<List<T>>` の同じメソッドを呼べば error になる。フィールド、部品、ケース、`interface` のメソッドの型でも同じである (`class Tree<T>` のフィールド `List<Tree<List<T>>>`)。どちらも、使っていなくても error になる。ほかのメソッドの引数、戻り値、局所変数の型に書くことと、`Tree<T>` の中で `new Tree<List<T>> { … }` と作ることは、それだけならよい。
- 1 つの型の名前に並ぶ型は、その型自身も数えて 4096 個まで、入れ子は深さ 200 までである。`int?` の `?` は数えない。`HashSet<T>` は、中にある `Dictionary<T, bool>` の個数で数える。型引数を 2 回ずつ次へ渡す形 (`class C1<T>` のフィールド `C2<P<T, T>>?`、`class C2<T>` のフィールド `C3<P<T, T>>?`、…) では、1 つ進むごとに名前が 2 倍になり、`C1<int>` から始めれば `C13<…>` で error になる。error は、その型を使った所に出る。宣言しただけなら error にならない。

## 7. メンバー

### 7.1 フィールド

| 書き方 | 意味 |
| --- | --- |
| `public int Hp = 3;` | オブジェクトごとの変数。初期値がいる |
| `public required Vec2 At;` | オブジェクトごとの変数。`new` で必ず入れる |
| `static int score = 0;` | プログラムに 1 つの変数。ゲームの状態 |
| `const int Lives = 3;` | 定数。数、`bool`、`string`、`enum`。`T?` にはできない |
| `static readonly Vec2 Up = new Vec2(0, 1);` | 定数。`const` にできない型 |

- `const` にできる型に `static readonly` と書けば error である。定数にならない数 (`Math.Sqrt(2)`) は、ふつうの `static` フィールドに入れる。`readonly` は `static` にだけ付く。`static readonly` への代入はない。`const string?` はなく、`static readonly string? Nick = null;` と書く。
- `static readonly` がオブジェクトや `List` を持つとき、入れ替わらないだけで、中は変わる。
- 初期値はデータだけである。書けるのは次のものと、それを組み合わせたものである。
  - 定数 ([12 章](#12-定数と流れ)) と `null`。
  - 値だけでできた `static readonly` と、その部品 (`Up.X`)。値だけでできた型とは、数、`bool`、`string`、`enum` と、それだけでできた `record struct`、`union`、`T?` である。
  - `new`、`with`、`[ ]` (`Dictionary` に入れる `(キー, 値)` も)。`new` や `with` で作った値の部品 (`new Cell(1, 2).X`) も書ける。その値は、`List` を持っていてもよい。
  - 数と `bool` の計算と変換、`enum` の大小、`==` と `!=` (文字列、`enum`、`record struct`、`T?` どうしも、`null` とも)、`? :`。
  - ライブラリが `[Initial]` ([18 章](#18-ライブラリのファイルだけに書けるもの)) を付けたメソッドと演算子。計算だけをするもので、`Math`、`Lists.Repeat`、`Grid<T>.Make`、エンジンの `Vec2` `Vec3` `Vec4` `Quat` `Mat4` `Ray` `Color` `MathUtil` で全部である (`new Vec3(1, 2, 3).Normalize()`、`Color.Hex(0xEDC782)`)。
- だから、プログラムのメソッドの呼び出し、プログラムに書いた演算子、`is`、`switch`、`??`、`throw`、文字列の定数でないものを `{ }` に入れた `$"…"` (`$"{3}"` も)、`xs[i]`、`xs.Count`、`static readonly` でない `static` フィールドを読むこと、同じオブジェクトのフィールドを読むこと、オブジェクトや `List` を持つ `static readonly` を読むことは error である。定数どうしが互いを読むことも、自分を読むことも error である。
- 同じ型の `static readonly` を読むなら、読まれるほうを上に書く。下にあるものを読めば error である。`new Bat { }` は、`Bat` のフィールドの初期値が読むものを、そこで読むのと同じである。`const` に順はなく、下にあるものも読める。オブジェクトのフィールドの初期値も、`static` の初期値の途中で作るのでなければ、どこにある `static readonly` でも読める。型 A の `static` が型 B の `static readonly` を読み、B の `static` も A の `static readonly` を読むなら、どちらも error である。間にほかの型があっても同じである。C# はこのとき、まだ入っていない値を 0 や `null` として読む。
- こうすると、初期値がいつ入るかで結果は変わらない。変わるのは、作る途中で止まるときだけである ([17 章](#17-プログラムの入口))。
- 自分と同じ型のオブジェクトを初期値で作るクラス (`class Bat { Bat friend = new Bat { }; }`) は書けるが、作れば終わらないので、呼び出しが深くなりすぎた bug ([15 章](#15-動き)) として止まる。

### 7.2 メソッド

- 1 つの型の中で、1 つの名前のメンバーは 1 つである。同じ名前で引数の違うメソッドはなく、フィールドや部品とメソッドを同じ名前にすることも、メンバーを型と同じ名前にすることもできない。`enum` の名前どうしも違わなければならないが、`enum` そのものと同じ名前はあってよい。ライブラリだけが、数の種類の違う同じ名前のメソッドを書ける ([18 章](#18-ライブラリのファイルだけに書けるもの))。
- 引数は値で渡す。`ref` `out` `in` `params` はない。渡す数は、宣言した数より多くも、既定値のない引数より少なくもできない。
- 引数の既定値は、引数の型に自動で変わる定数 ([12 章](#12-定数と流れ)) か `null` で、既定値のある引数は後ろに並べる (15.6.2)。既定値の中では、その型の `const` は名前だけで読めるが、引数は、その引数自身も見えない ([4.2](#42-メソッドの中の名前))。省いた引数には既定値が入る。型が `union` の引数に既定値は書けない。`union` の `T?` なら、`null` だけを書ける。
- 中身は `{ }` か `=> 式;` である。戻り値のないメソッドの `=>` に書けるのは、値を返さない呼び出しと `throw` だけである。文に書くときと同じく、呼び出しを `( )` で囲むことはできない (`=> (Step());`)。
- C# が自分で付ける名前は使えない (15.3.10)。C# は、型の名前より先にメンバーの名前を探すので (12.8.4)、型の名前にも使えない。C# がその名前で付けるメソッドを呼ぶこともできない。`x.ToString()` は `$"{x}"`、`x.Equals(y)` は `x == y` と書く。

| どこで | 使えない名前 |
| --- | --- |
| どのメンバーでも (`enum` の名前とタプルの部品のほか) | `ToString` `Equals` `GetHashCode` `GetType` `ReferenceEquals` `MemberwiseClone` `Finalize` と、`get_` `set_` `op_` で始まる名前 |
| `record struct` のメンバー | ほかに `Deconstruct` `PrintMembers` `Clone` |
| `union` のメンバー | ほかに `Value` |
| 型と型引数 | ここまでの行のどの名前も |
| タプルの部品 (この行だけが当てはまる) | `ToString` `Equals` `GetHashCode` `CompareTo` `Deconstruct` `Rest` と、`Item1` のように `Item` に数字の付いた名前。部品どうしの名前は違わなければならない |

- `Main` という名前のメソッドは、[17 章](#17-プログラムの入口)の入口だけである。フィールド、部品、引数、型は `Main` という名前でもよい。

### 7.3 拡張メソッド

- `static class` に書き、最初の引数に `this` を付ける (15.6.10)。最初の引数の型は、型引数そのもの (`this T x`) にはできない。
- `a.F(…)` は、`a` の型に `F` というメンバーがあればそれになる。見えないメンバーでも、フィールドでも、引数が合わなくても、拡張メソッドは探さず、呼べなければ error である。
- ライブラリの型の、ゲームから見えないメンバーは、無いものとして数える。拡張メソッドは、ゲームのものもライブラリのものも、呼ぶ所から見えるものだけを数える。`public` のないものが見えるのは、それを書いた `static class` の中だけである。`xs.Count` は特別な書き方 ([19.1](#191-特別な書き方)) で、メンバーには数えない。だから `xs.Count(x => …)` は拡張メソッドである。
- `a` の型に `F` がなければ、拡張メソッドを、型の名前と同じ順に探す (12.8.10.3)。`a` の型が最初の引数に合うものが初めて見つかった所に、合うものがちょうど 1 つあれば、それに決まる。2 つあれば error である。ほかの引数は、決まった後で調べる。数や型が合わなくても、次は探さずに error になる。`Count<T>(this List<T> list)` を自分で書けば、`xs.Count(x => x > 1)` は標準ライブラリのものにはならない。C# は次を探す。ライブラリの、数の種類だけが違うメソッド ([18 章](#18-ライブラリのファイルだけに書けるもの)) は、ここでは 1 つに数える。
- 最初の引数に合うのは、同じ型、`List<T>` のように型引数を当てはめて同じになる型、`a` のクラスが実装した `interface` である。`int` は `long` にも `int?` にも合わない。C# と同じに、クラス (入れ物も)、`interface`、`string`、`Func` の型に付く `?` は、探すときには区別しない。`< >` の中に付くものも同じである。`Bat` は `this Bat? bat` に合い、`Bat` が `IActor` を実装していれば `this IActor? actor` にも合う。`Bat?` で見つかったものが `this Bat bat` なら、それに決まって error になる。`this IActor? actor` でも、`Bat?` は `IActor?` に変わらない ([5.3](#53-t)) ので error になる。
- `a.F<int>(…)` と型を書けば、その型を当てはめた最初の引数と比べる。`Bat` が `IMark<int>` と `IMark<string>` の両方を実装していれば、`bat.Marked<int>()` は `this IMark<T> mark` に合う。型を書かない `bat.Marked()` は、`T` が 1 つに決まらないので合わない。書いた型の数がメソッドと違えば、型を書かないときと同じに探し、見つかったところで error になる。C# は次を探す。
- 普通のメソッドとして `Kinds.Name(kind)` と呼んでもよい。
- .NET の型がもともと持つメソッドの名前は、その型の拡張メソッドに使えない。C# では、拡張メソッドより .NET のメソッドが先に選ばれるからである。`string?` のように、オブジェクトの型に `?` を付けても同じである。標準ライブラリの `Contains` などは、.NET のものと同じ答えになるように作ってある。

| 最初の引数の型 | 使えない名前 |
| --- | --- |
| `string` | `Clone` `CompareTo` `Contains` `CopyTo` `EndsWith` `EnumerateRunes` `GetEnumerator` `GetPinnableReference` `GetTypeCode` `IndexOf` `IndexOfAny` `Insert` `IsNormalized` `LastIndexOf` `LastIndexOfAny` `Normalize` `PadLeft` `PadRight` `Remove` `Replace` `ReplaceLineEndings` `Split` `StartsWith` `Substring` `ToCharArray` `ToLower` `ToLowerInvariant` `ToLowerOrdinal` `ToUpper` `ToUpperInvariant` `ToUpperOrdinal` `Trim` `TrimEnd` `TrimStart` `TryCopyTo` |
| 数、`bool` | `CompareTo` `GetTypeCode` `TryFormat` |
| `enum` | `CompareTo` `GetTypeCode` `HasFlag` |
| 数、`bool`、`enum`、`record struct`、`union` の `T?` | `GetValueOrDefault` |
| `Func` | `BeginInvoke` `Clone` `DynamicInvoke` `EndInvoke` `GetInvocationList` `GetObjectData` `Invoke` |
| 標準ライブラリの型 | `GetEnumerator`、`Dictionary` には `Add` も |

### 7.4 演算子

- `record struct` の中に、`+` `-` `*` `/` `%` と、前に付く `-` を書ける (15.10)。引数の少なくとも 1 つは、その型である。その型の `T?` は、これに数えない。C# は数える。引数に既定値は書けず、`Func` の引数も書けない。
- 結果の型は何でもよい。
- 同じ記号でも、左右の型の組が違えばいくつも書ける。前に付く `-` は、2 つの間の `-` とは別に数える。`(D, Bat)` と `(D, Bat?)` のように、オブジェクトの型に付く `?` だけが違う組は、C# が区別しないので、同じ組である。使った所では、左の型と右の型に書いてある演算子のうち、左右が引数の型に自動で変わる ([10 章](#10-変換)) ものを数える。ちょうど 1 つでなければ error である。C# は、いくつもあれば最も近いものを選ぶ。`'a'` は、引数が `int` `long` `float` `double` のどれでも合うと数える。
- 書いた演算子の左右に、それだけでは型の決まらない `null`、`[ ]`、`a ? 1 : null` は書けない。C# は、引数の型に合わせて読むことがある。変数に受けてから書く。
- `a += b` にも使える。演算子は `b` の型に書いてあってもよいので、`a` の型は何でもよい (数の `speed *= wind`、文字列の `text += mark`)。結果が `a` の型に自動で変わらなければ error である。

## 8. 文

- 局所変数は、必ず値を入れて宣言する。1 つの宣言に書く名前は 1 つである。`var` は右の式から型を決める。右の型に `?` がなければ、変数の型にも付かない。後から `null` を入れるなら `Bat? bat = …` と書く。`[ ]`、`null`、`union` に入れるときなど、右から決まらないときは型を書く。
- 代入の左に書けるのは、局所変数、引数、オブジェクトのフィールド、`static` フィールド、`xs[i]`、`map[key]`、`grid[x, y]` である。値の部品 (`v.X = 3`)、`this`、`const`、`static readonly` には代入できない。
- 代入は、左の中の式 (`xs[i]` の `xs` と `i`、`e.Hp` の `e`)、右の式、書き込みの順に動く。`i` が範囲の中かは、書き込むときに調べる。
- `x += y;` は、`x` を読み、`y` を計算し、結果を `x` に書く (12.24.5)。`x` の中の式は 1 度だけ計算する。書けるのは、次のどれかのときだけである。
  - `x` も `y` も数のとき。`y` は、`x` の型に自動で変わるものに限る。`int` の `n += 1.5f;` は error である。ずらす演算子 (`<<=` `>>=` `>>>=`) の `y` は、`x` の型と関係なく `int` か `byte` である。`byte` の `b += 1;` や `b <<= 1;` は、結果の下の 8 ビットを `b` に戻す。`x` が `int?` の `x += 1;` は error である。
  - `x` も `y` も `bool` で、`&=` `|=` `^=` のとき。
  - `x` か `y` が、演算子を書いた `record struct` のとき。[7.4](#74-演算子) の決まりで演算子を選ぶ。`y` は、その演算子の右の引数に変わればよい。`x` は、`string` でも `int?` でも、左の引数に変わればよい。
- `x++;` は `x += 1;` と、`x--;` は `x -= 1;` と同じで、`x` は数である。`T?` には書けない。
- 代入と `++` `--` は文で、値を持たない。
- 値を返すメソッドや `Func` を呼んで、結果を使わないときは `_ = F();` と書く。何も書かなければ error である。`_ =` の右には、型の決まる式を書く。
- 値を返さない呼び出しは、値にならない。書けるのは、文と、`for` の最後と、戻り値のないメソッドの `=>` の右だけである。`for` の最後に、値を返す呼び出しは書けない。
- `if`、`while`、`for`、`? :` の条件は `bool` である。
- `foreach` で回せるのは `List` だけである。`Dictionary` は `map.Pairs()`、`HashSet` と `Queue` は `Items()` を回す。変数の型は `var` と書く。要素がタプルなら `var (key, value)` と書いてばらせる。回す変数には、ばらした `key` と `value` にも、代入できない。
- `foreach` は、回す `List` を始めに 1 度だけ計算する。次の要素に進むときに `List` の長さが始めと違えば、bug として止まる。最後の要素の後でも調べる。長さを変えてすぐに抜けることはできる。次の要素とは、次の番号の要素である。1 つ取り除いて 1 つ足せば、長さは同じなので止まらず、ずれた要素は回らないことがある。要素を入れ替えることもでき、まだ回していないものは、入れ替えた後のものが回る。
- ループの前に `名前:` を付け、`break 名前;` `continue 名前;` で外側のループを指せる。名前はループにだけ付けられ、名前の付いたループは、`if` などの中身に `{ }` なしでは置けない。
- `break;` は、ループか `switch` 文の中にだけ書ける。最も近いループか `switch` を抜ける。`continue;` は、ループの中にだけ書ける。`switch` の中に書いた `continue;` は、その外側のループを続ける。`break 名前;` `continue 名前;` の名前は、それを囲むループのものである。
- 値を返すメソッドの `return` には値を書き、返さないメソッドの `return` には書かない。
- 来ることのない文と、使わない変数、引数、ループの名前、フィールド、メソッド、型、型引数、`using` は、あってもよい。
- `throw new Exception(文字列);` は bug を止める。ほかの例外の型はなく、捕まえる方法もない。

## 9. 式

- 演算の対象は左から、書いた順に計算する (12.4.1)。`a.F(b)` は `a`、`b` の順である。引数は、名前を付けて渡しても、書いた順に計算する (12.6.2.3)。
- `record struct` と `union` のメソッドを、代入できるフィールドに対して呼ぶとき、引数を計算してメソッドが終わるまでの間に、そのフィールドが別の値になるかもしれなければ error である。`at.Move(Step())` は、`Step` の中に `at = …;` があれば error で、`var pos = at;` と `pos.Move(Step())` の 2 文なら書ける。C# では、メソッドの `this` は呼んだフィールドそのもので (12.8.14)、途中でフィールドが変われば `this` も変わる。
  - フィールドは、`static` のものも、オブジェクトのものも、名前だけで書いたものも同じである。どのオブジェクトのフィールドかは区別しない。`Box<int>` と `Box<string>` の同じフィールドも区別しない。
  - 「かもしれない」には、引数とメソッドが呼ぶものを、その先まで全部数える。メソッド、演算子、引数に書いたラムダ式が呼ぶもの、`interface` のメソッドなら、それを実装したすべてのクラスのものである。外から受け取った `Func` を、引数の中で呼ぶか、メソッドに渡せば (`at.Map(f)` のように、呼ぶメソッド自身に渡しても)、それは何でもするものとして数える。そのフィールドに代入する code がどこにもなくても、error になる。変わった後で `this` を読むかは問わない。
  - `new Bat { Pos = … }` と、新しいオブジェクトの初期値は、`Pos` が変わることに数えない。`bat.Pos = …;` は、いま作ったばかりのオブジェクトでも数える。
  - C# も写しに対して呼ぶところには、この決まりはない。局所変数、引数、`static readonly`、`xs[i]`、値の部品 (`S.Pair.At.Move()`) である。拡張メソッド、演算子、`with` も、始めに値を受け取るので同じである。
- `&&` `||` `??` `? :` `switch` 式は、要る側だけを計算する。
- 名前を付けた引数は、付けない引数の後ろに書く。どの引数にも、値は 1 度だけ渡す。
- `new` の後ろに書くのは、クラスなら `{ }`、`record struct` なら `( )` である。標準ライブラリの入れ物は `new` で作れない。`[ ]` か `Grid<T>.Make` で作る。`union`、`enum`、数、`interface` にも `new` はない。`union` の値は、ケースの値をそのまま置いて作る。
- `new C { … }` はオブジェクトを作る。初期値を入れ、そのあと書いた順に `{ }` の中を入れる。入れるフィールドがなくても `{ }` を書く。入れられるのは、そこから見える、`static` でないフィールドで、1 つに 1 度だけである。
- `new V(…)` は `record struct` の値を作る。引数の書き方はメソッドの呼び出しと同じで、既定値のある部品は省ける。部品があるのに 1 つも書かないことはできない。C# はそのとき、既定値を書いた部品まで 0 にする。
- `v with { X = 1 }` は `record struct` の写しを作る。`v`、`{ }` の中を書いた順、の順に計算する。同じ部品は 1 度だけ書ける。クラス、`union`、タプル、`T?` には書けない。`( )` に入れただけの名前 (`(v)`、`(a.B)`) のすぐ後ろに `with` は書けない。C# は型の変換と読む。`(this.B)`、`(F().B)`、`(xs[0].B)`、`((v))` の後ろには書ける。
- `[a, .. b]` は `List`、`HashSet`、`Dictionary`、`Queue` を作る。どれを作るかは、置く所の型で決まる。だから、型の決まらない所 (`foreach (var x in [1, 2])`、`_ = [1];`) には書けず、`[ ]` のすぐ後ろに `.` や `[i]` も書けない。要素は左から計算する。`..` に続けるのは `List` だけで、`HashSet` と `Queue` は `.Items()`、`Dictionary` は `.Pairs()` を付ける。中身を取り出すのは、`List` を作るときは最後の `..` までを計算し終えたとき、ほかの入れ物を作るときはその番が来たときである (C# と同じ)。`Dictionary` の要素は部品が 2 つのタプルである。`(キー, 値)` と書くほか、タプルになる式なら何でも置けて、部品はキーと値の型の所に置いたのと同じに変わる。同じキーが 2 つあれば後の値になる。`Queue` は `[]` だけを書ける。`union` の所に `[ ]` は置けない。`List` の変数に受けてから置く。
- 新しいオブジェクトを作る場所は、クラスの `new`、`[ ]`、`$"…"`、`List` や文字列を返すメソッドである。
- ラムダ式は引数にだけ書ける。中身は式 1 つで、引数に型は書かない。引数の数は `Func` と同じで、互いに違う名前にする。`_` は使えない。中身は、呼ばれるたびに計算する。外の変数を読めるが、変えられない。`record struct` と `union` のメソッドの中のラムダ式は、`this` とその部品、その型の `static` でないメソッドを使えない。C# も error にする。
- `throw` は、`??` の右、`? :` の両側、`switch` 式の `=>` の右、メソッドの `=>` の右に書ける。
- `( )` に入れた式は、どこに書いても、入れない式と同じに働く (`(byte)('a')`、`x == (null)`)。違うのは、型の名前 (`(Kind).Bat`)、呼ぶ名前 (`(f)(x)`)、`with` の前の名前 (`(v) with { … }`)、`-` の後ろの最も小さい数 (`-(2147483648)`)、代入の左 (`(x) = 3;`)、ラムダ式 (`F((x => x))`) で、どれも error になる。

### 9.1 演算子の表

`数` は、左右を次の種類にそろえてから計算する。`double` があれば `double`、なければ `float`、なければ `long`、なければ `int` である (12.4.7)。`byte` どうしの計算も `int` になる。

| 演算子 | 左右 | 結果 |
| --- | --- | --- |
| `+` `-` `*` `/` `%` | 数 | そろえた種類 |
| `<` `<=` `>` `>=` | 数、同じ `enum` | `bool` |
| `==` `!=` | 数どうし、`bool` どうし、`string` どうし、同じ `enum`、同じ `record struct`、同じクラス (`Random` も)、同じ `interface`、クラスとその `interface` (どちらに `?` が付いていてもよい)。片方がそれらの `T?` なら、もう片方は `T?` に自動で変わるもの ([10 章](#10-変換))。数では、`T?` の `T` も左右でそろえるので、`int?` を `long?` や `1.5` と比べられる。`null` とは、`T` が何でも、どの `T?` も比べられる | `bool` |
| `&` `\|` `^` | 整数 (`byte` `int` `long`)、`bool` | そろえた種類、`bool` |
| `<<` `>>` `>>>` | 左は整数、右は `int` か `byte` | 左の種類 (`byte` は `int`) |
| `&&` `\|\|` | `bool` | `bool` |
| 前の `-` | 数 | その種類 (`byte` は `int`)。前の `+` はない |
| `~` | 整数 | その種類 (`byte` は `int`) |
| `!` | `bool` | `bool` |
| 書いた演算子 | [7.4](#74-演算子) | 書いた型 |

## 10. 変換

値を別の型の所に置くとき、自動で変わるのは次の表のものだけである。型の所とは、次の所である。`( )` は、その所を中の式にそのまま渡す。

- 宣言、代入の右、`return`、`=>` の右に書いたメソッドの中身。数の `x += y` の `y` も、`x` の型の所である。
- 引数。`Func` を呼ぶときの引数、`map[key]` のキー (`K` の引数と同じ)、`xs[i]` と `grid[x, y]` の添字 (`int` の引数と同じ) も同じである。
- フィールドの初期値、引数と部品の既定値、`new` と `with` の `{ }` の中。
- `[ ]` の要素。`..` に続けた `List` の要素も、1 つずつ同じに変わる。
- ラムダ式の中身。`Func` の結果の型の所になる。
- 型の所に置いた `? :` の両側と `switch` 式の行で、[11 章](#11-型の推論)の決まりで 1 つの型に決まらないもの。`??` の右は [5.3](#53-t) の決まりで変わる。
- 型の所に置いた `(a, b)` の部品。`(int At, List<int> Found) found = (3, []);` のように、部品ごとに、その部品の型の所になる。

`==` と `!=` の左右は、型の所ではない。それだけで型の決まる式か `null` を書く。`n == (on ? 97 : null)` は、`n` が `int?` でも error である。

| 変換 | 規格 |
| --- | --- |
| 同じ型 | 10.2.2 |
| 数が広いほうへ: `byte` → `int` → `long` → `float` → `double` | 10.2.3 |
| `'a'` のような文字 → `int` `long` `float` `double` ([5.7](#57-a)) | 10.2.3 |
| `byte` に入る `int` の定数 → `byte` | 10.2.11 |
| 型が `int` に決まり、どの行も `byte` に変わる `switch` 式 → `byte` | 12.12 |
| `null` → `T?` | 10.2.7 |
| ケースの型 → `union` | 規格になし |
| クラス → 実装した `interface` | 10.2.8 |
| 部品が同じ数で、同じ順番の部品がどれも変わるタプル → タプル | 10.2.13 |
| `[ ]` → 入れ物 | 規格になし |
| ラムダ式 → `Func` の引数 | 10.7 |
| `T?` でないもので、ここまでのどれかで `T` になるもの → `T?` | 10.2.6、10.6 |

- `union` へは、ケースの型そのものだけが変わる。`union Id(long, string)` に `3` は入らず、`3L` は入る。C# は `3` も入れる。
- `List<Bat>` は `List<IActor>` にも `List<Bat?>` にもならない。型引数の違う型は、別の型である。タプルの部品の名前だけが違う型引数も、違う型に数える。
- `null` は型を持たず、`T?` の所にだけ置ける。`null == null` は error である。
- 書いて変えるのは、数どうしの `(int)x` だけである (10.3.2)。同じ種類への変換も書ける。`T?` には書けない。

## 11. 型の推論

いくつかの型から 1 つを決める所は、C# の手順 (12.6.3) のうち、次のものだけを使う。定数が `byte` に入ることと、`null` と `'a'` は、型を決める手がかりにならない。

それだけでは型の決まらない式がある。`null`、`'a'`、`[ ]`、ラムダ式、下の決まりで 1 つに決まらない `? :` と `switch` 式、それらを部品に持つタプルである。ほかと並べて 1 つの型を決める所では、これらは候補にならず、決まった型の所に置けるかだけを調べる。`t` が `(int A, int? B)` なら `on ? (1, null) : t` は `t` の型になり、`xs` が `List<int>` なら `on ? (1, []) : (2, xs)` は `(2, xs)` の型になる。

- 型引数を書かない呼び出し: 引数の型から集める。引数の型がそのまま `T` に当たれば「ここから変換できる型」、`List<T>` などの中に当たれば「ちょうどこの型」である。`List<T>` か `HashSet<T>` の引数に書いた `[ ]` は、要素が 1 つずつ「ここから変換できる型」になり、`..` に続けた `List` は、その要素の型を足す。要素がまた `[ ]` なら、それは何も足さない (`All([[1, 2], [3]])` は error)。`Dictionary<K, V>` の引数に書いた `[(1, "a")]` は、部品を `K` と `V` に足す。引数の型が `T` そのものなら、`[ ]` と、型の決まらない `(1, null)` は、何も足さない (`Later([1], xs)` の `T` は、`xs` だけから決まる)。ラムダ式は、引数の型が決まりしだい 1 度だけ読み、中身の型を結果の `T` に足す。中身が `[ ]` なら、足すものはない。`T` を決めるのは、読めるラムダ式を全部読んだ後である。ラムダ式の引数の型のために決めた `T` は、その中身を読んでも変わらない。`Fold(xs, 0, (sum, x) => sum + 1L)` の `sum` は `int` で、`long` の中身は error になる。
  - 受け取った `Func` をそのまま渡せば、その引数の型も結果の型も「ちょうどこの型」である。`Func<IActor, int>` は `Func<Bat, int>` の所に渡せない。C# は渡せる。
  - 「ちょうどこの型」があれば、それに決まる。2 つの違う型があるか、ほかの型がそれに変換できなければ error である。
  - なければ、集めた型のうち、ほかの全部から変換できる型が 1 つならそれに決まる。
  - 引数の型が、当てはめる形と違えば (`List<T>` の所の `int` など)、何も足さない。`T` がほかから決まれば、その引数は [10 章](#10-変換)の変換で調べる。引数の型が `Box<T>?` で、渡すものに `?` がないとき、`Box` がクラスか `interface` なら (`List<T>?` なども) `T` を集め、値の型なら何も足さない。
  - 決まらない型引数が残れば error である。型引数を全部書けば、集めずに決まる。
  - `T` がオブジェクトか `string` の `T?` に決まり、その `?` が変数、フィールド、部品の値だけから来ているなら error である。`Twice<Bat?>(bat)` と型引数を書く。`Bat` のフィールド `Next` が `Bat?` なら、`bats.Select(b => b.Next)` も error で、`bats.Select<Bat, Bat?>(b => b.Next)` と書く。C# は、前の code から値があると分かる所では、`T` からこの `?` を外す。メソッドの結果、`xs[i]` `map[key]` `grid[x, y]`、`null`、`List<Bat?>` から来た `?` が 1 つでもあれば、書かなくてよい (`Same([bat, null])`)。タプルに決まった `T` の、部品の `?` は調べない (`Wrap((bat, 1))`)。ラムダ式の引数と `switch` 式の結果も、変数に数える。`a ?? b` の `?` は `b` から来たもの、`? :` の `?` は、メソッドの結果などが片側にでもあれば、そこから来たものである。
  - クラスを `IBox<T>` の引数に渡せば、クラスが実装した `IBox<int>` から決まる。`IBox` を 2 つ実装したクラスは、何も足さない。
  - `byte` の `List` の `bytes.Contains(5)` は、`5` が `int` なので error で、`bytes.Contains((byte)5)` と書く。引数の型が `T` によらずに決まっている `map[5]` や `map.ContainsKey(5)` は、キーが `byte` でも書ける。
- `? :` (12.21): 両側が同じ型ならその型、数どうしなら [9.1](#91-演算子の表) でそろえた種類、片方からもう片方へだけ変換できるなら変換先の型になる。片方が `[ ]` なら、もう片方の型になる。それで決まらなければ、置く所の型になる。片方が `null` なら、もう片方が `T?` のときはその `T?` に、そうでなければ置く所の型になる。だから `var x = a ? 1 : null;` と `var x = a ? bat : null;` は error で、`int? x = a ? 1 : null;` と書く。C# は、`null` でない側がオブジェクトなら `var` でも通す。部品の名前の違うタプルどうしと、名前のあるタプルと `(0, 0)` は、違う型なので決まらない。
- `switch` 式 (12.12): 行の型のうち、ほかの行がどれもそれに変わるものが 1 つあれば、その型になる (`1`、`int?` の値、`byte` の値の 3 行なら `int?`)。なければ、置く所の型になる。
- 1 つに決まった型が、置く所の型と違うときは、決まった型の値を作ってから変換する。
- 型が `int` に決まった `? :` は、`byte` の所に置けない。`byte b = isBat ? 1 : 2;` は error で、`(byte)(isBat ? 1 : 2)` と書く。`switch` 式なら、[10 章](#10-変換)の決まりで置ける。条件も両側も定数の `? :` は、それ自身が定数なので置ける。
- `? :` と `switch` 式を `union` の `T?` の所に置くとき、片方が `null` で、もう片方が `string` かオブジェクトか、それらをケースに持つ `union` なら error である。`null` が、片方に書いた `? :` や `switch` 式の中にあっても同じである (`on ? xs : (isOpen ? null : null)`)。ケースの `union` が、さらに何をケースに持つかは見ない。`if` で分けて書く。C# はこの `null` を、「無い」ではなく、中身が `null` の `union` にする。`switch` 式の `null` でない行が、`Hit` と `string` のように 1 つの型に決まらないときは、C# も `null` を「無い」にするので、書ける。
- `throw` の側は数えない。両側が、または全部の行が `throw` なら error である。置く所に型があっても同じである。`throw` は文で書く。

## 12. 定数と流れ

### 12.1 定数

- 定数は、リテラル、`const`、`enum` の名前、`int.MaxValue` や `float.NaN` のような数の型の定数 ([19.12](#1912-enum-と数の型)) と、それだけを使った `( )`、演算子、`? :`、数への変換と、文字列の定数だけを `{ }` に入れた `$"…"` (`{ }` のない `$"…"` も) である。`$"…"` の中の数や形式は、定数にならない。計算は C# の規則のままである (12.26)。
- 定数どうしの整数の計算があふれるか、0 で割るか、最も小さい数を -1 で割れば、`/` でも `%` でも error である。数の型に入らない定数の変換 (`(byte)300`、`(int)1e10`、`(int)float.NaN`) も error である。`<<` `>>` `>>>` はあふれず、はみ出したビットを捨てる。小数の計算と、`float` への変換は error にならず、無限大や NaN になる (`(float)1e300` は無限大)。小数から整数へは、切り捨てた数が入ればよい (`(byte)255.9` は 255)。割られる数が定数でなければ、整数を 0 で割っても (`n / 0`、`n % 0`、`n /= 0`) error ではなく、動かしたときに bug になる。

### 12.2 文の終わりに来るか

戻り値のあるメソッドの終わりと、`switch` 文の節の終わりには、来てはならない (13.2)。文の終わりに来るかは、次のように決まる。C# が通して TinyC# が error にするものはあるが、逆はない。

| 文 | 終わりに来ないのは |
| --- | --- |
| `return` `throw` `break` `continue` | いつも |
| block | 中の文のどれかの終わりに来ないとき。その後ろに文があってもよい |
| `if` | `else` があり、どちらの側の終わりにも来ないとき。条件が `true` でも、両方に行けるものとして読む |
| `while (true)` (`true` を `( )` で囲んでもよい。名前を付けてもよい) | そのループを抜ける `break` に来る道がないとき |
| ほかのループ | なし。条件が `true` の `const` でも、`!false` でも、`for (…; true; …)` でも、条件が偽になって抜ける道があるものとして読む |
| `switch` 文 | どの値にも合う節があり、その `switch` を抜ける `break` に来る道がないとき。その節がなければ、全部のケースが書いてあっても (`null` と `{ } v` でも)、後ろに抜ける道があるものとして読む |
| ほかの文 | なし |

- どの値にも合う節とは、`default:` と、`case var n:` と、部品がどれも `_` か `var n` か、またそれだけのタプルであるもの (`case (_, _):`、`case ((_, var b), _):`) である。
- ループを抜ける `break` は、そのループの `break;` と、中のループや `switch` に書いた `break 名前;` である。`switch` の中の `break;` は、外側のループを抜けない。
- C# は、`bool` や `null` の行のある `T?` の `switch` 文では、`default:` がなくても抜ける道がないと読むことがある。値を返すなら `switch` 式にする。

### 12.3 パターンの変数を読める所

パターンの変数は、パターンが合った道と、代入した後の道でだけ読める (9.4)。代入はどこでもできる。合った道は次のもので全部である。`(x is { } v) == true` のように、ここにない式の結果が `true` でも、合ったことにはならない。

- `x is P v` が `true` の側と、`x is not P v` が `false` の側。`!` で入れ替わる。
- `a && b` の `true` の側では、`a` と `b` のどちらの変数も読める。`b` の中では、`a` が `true` の側にいる。`a || b` は、`true` と `false` を入れ替えて同じである。`a` が `true` や `false` の定数でも、変わらない。
- `? :` では、条件の `true` の側と `false` の側に分かれる。`? :` の後ろで読めるのは、どちらの側を通っても合っているときだけで、結果が `true` か `false` かは見ない。`c ? x is { } v : false` は `c && x is { } v` と書く。片側が `throw` でも同じで、`if (on ? x is { } v : throw …)` の中で `v` は読めない。C# は読める。
- `throw` の側は数えない。`(x is { } v ? 1 : throw new Exception("…")) + v` の `v` は読める。
- `??` の右は、通らないことがある。その中で合った変数は、`??` の後ろでは読めない。
- `if`、`while`、`for`、`switch` 文の後ろでは、そこへ来るどの道でも合っているか代入しているときだけ読める。どの道が来るかは [12.2](#122-文の終わりに来るか) の表と同じで、`return`、`throw`、`break`、`continue` で抜けた道は数えない。`while (true)` の後ろへ来るのは、抜ける `break` からだけである。ほかのループの後ろへは、条件が偽になった道と、1 度も回らない道からも来る。`for` の最後の文へは、中身の終わりと `continue` から来る。どちらも、条件が `true` の側を通っている。
- ほかの文や、ほかの式の中で問うた変数は、合わなければ `throw` で抜けるとき (`var a = x is { } v ? 1 : throw new Exception("…");`) だけ、その後ろでも読める。先に計算する引数で問うて次の引数で読むときと、`switch` にかける式で問うて行の中で読むときも同じである。
- 来ることのない文の中でも、その前の文が終わりまで来たものとして、同じように調べる。`return a;` の後ろでも、`return` の前で読めた変数だけが読める。抜ける `break` のない `while (true)` の後ろでも、ループの前で読めた変数だけが読める。C# はそこを調べないが、近くにラムダ式があると調べることがある。
- ラムダ式の中では、ラムダ式を書いた所で読める変数を読める。

## 13. パターンと `switch`

- `x is Hit h` と `x is Hit` は、`union` か `union` の `T?` に書ける。`Hit` は、その `union` のケースでなければならない。`x is Hit or Miss` は、どちらかのケースかを問う。同じケースは 2 度書けない。全部のケースを書いてもよい。`x is not Hit` は、合わないかを問う。`T?` が `null` なら、どのケースにも合わない。ほかの型に、型を問う `is` は書けない。値は `==` で比べる。
- `switch` にかけられるのは、`byte` `int` `long`、`bool`、`string`、`enum`、`union`、それらの `T?` と、かけられるものだけを部品にしたタプルである。タプルの部品は、タプルでもよい。`float`、クラス、`record struct`、入れ物は、その `T?` も含めてかけられない。タプルの `T?` もかけられない。その場で並べるときは `switch ((a, b))`、`(a, b) switch { … }` と書く。`switch (a, b)` は error である。`(n, null)` のように、型の決まらない部品のあるものにはかけられない。かけた式は、始めに 1 度だけ計算する。
- 書けるパターンは、かけたものの型で決まる。`union` とその `T?` には、ケースの型 (`Hit` `Hit h`) を書く。`Hit` は、その `union` のケースでなければならない。値は書けない。ほかの型には、値を書く。型は書けない。`(a, b)` のパターンは、タプルにだけ、部品と同じ数だけ並べて書く。
- パターンの値は、かけたものの型に自動で変わる ([10 章](#10-変換)) 定数である。同じ値なら、書き方が違っても同じパターンである (`'a'` と `97`、`enum` の名前と、その名前を値に持つ `const`)。名前は [4.2](#42-メソッドの中の名前) の順に探し、`const` かケースの型に決まる。だから、ケースの型と同じ名前の変数やメンバーがある所では、`switch` の行の `Hit` と、`is` の `Hit or Miss` と `is not Hit` は error である。`Hit h` と `x is Hit` と `x is not Hit h` は型だけを探すので書ける。計算や `int.MaxValue` は書けないので、名前の付いた `const` にする。
- `null` と `{ } x` は、`T?` にかけたときだけ書ける。`{ } x` は `null` のほかの全部に合う。`_` と `var n` は、`null` も含めて、どの値にも合う。`T?` にかけたとき、`n` の型は `T?` のままである。`(1, var n)` のようなタプルのパターンは、部品が全部合えば合う。
- 行は上から順に試す。`or` の片方でも合えば合う。
- `switch` は、式でも文でも、全部の場合を書く (11.4)。足りなければ error である。残りをまとめるには、式では `_ =>`、文では最後の節に `default:` を書く。`default:` の後ろに `case` は書けない。文の `case _:` は error である。どの値にも合う `var n` と、タプルの `(_, _)` で残りをまとめることは、式でも文でもできる。どの `T?` も、`{ } x` と `null` で全部になる。ほかに、残りをまとめずに全部の場合を書けるのは、`bool`、`enum`、`union` と、それらの `T?` (`null` も書く) である。タプルは、部品の全部の組み合わせで全部になる。
- 前の行が全部受けていて、届かない行は error である (11.3)。全部の名前を書いた後の `_` と `default:` も、`or` で並べたものの 1 つだけが届かないとき (`1 or 1`、`true => 1, true or false => 2`) も同じである。タプルの部品に書いた `or` も、1 つずつ見る。ほかの部品のどの組み合わせでも届かないものがあれば error である。`(1, _) => 1, (1 or 2, _) => 2` の 2 行目の `1` は届かない。`(1, true) => 1, (1 or 2, true or false) => 2` の `1` は、`(1, false)` で届く。名前を足したとき、直す場所が error で分かる。
- `switch` 文の節には、文を 1 つ以上書く。`case 1: case 2:` と並べず、`case 1 or 2:` と書く。節は、終わりまで進んではならない ([12.2](#122-文の終わりに来るか))。`break;` `return` `throw` `continue` などで終わる。
- 条件で分けるときは、`if` と `? :` を書く。`< 3` や `and`、`when` はない。

## 14. 等しさ、キー、順序、表示

| 型 | `==` | キー | 並べ替え | `$"{x}"` |
| --- | --- | --- | --- | --- |
| 数 | 値 | できる | 大きさ | 値 |
| `bool` | 値 | できる | `false` が先 | `True` `False` |
| `string` | 中身 | できる | 文字の番号 (Unicode のコードポイント) の順 | 中身 |
| `enum` | 名前 | できる | 書いた順 ([6.5](#65-enum)) | 名前 |
| `record struct` | 全部の部品が等しい。どの部品も、`==` で比べられるか、キーにできること | 部品がどれもキーになること | できない | `Cell { X = 1, Y = 2 }`。部品がどれも表示できること |
| `union` | できない | ケースがどれもキーになること | できない | できない |
| クラス (`Random` も)、`interface` | 同じオブジェクト | 同じオブジェクト | できない | できない |
| `T?` | 両方無いか、中身が等しい。中身が `==` で比べられること。`null` とは、中身が何でも比べられる | 中身がキーになること | できない | できない |
| `List` などの入れ物、`Func`、タプル | できない | できない | できない | できない |

- 「キー」は、`Dictionary` のキー、`HashSet` の要素、`Contains` で探すものにできることである。`HashSet<List<int>>` のように、キーにできない型を当てはめたものは、フィールドや引数の型に書くだけで error である。「並べ替え」は、`OrderBy` などの `key` にできることである。
- `union` のキーは、ケースも中身も同じなら同じである。`union Id(int, long)` の `1` と `1L` は違う。`union` と `record struct` が互いを含んでいても (木)、ほかの部品とケースがキーになれば、キーになる。
- `$"…"` の形式は、`float` と `double` の `F`、整数の `D` と `X` である。小文字の `x` などはない。後ろの数は省けず、0 から 99 である。`{x:F2}` は小数点以下 2 桁、`{n:D3}` は 10 進で、`{n:X2}` は 16 進の大文字で、その桁数になるまで前を 0 で埋める。もっと長い数は、そのまま全部出る。`D0` と `X0` でも、1 桁は出る。負の数の `X` は、`int` なら 8 桁、`long` なら 16 桁の 2 の補数になる。`F` は、小数の正確な値を最も近い数に丸め、ちょうど真ん中なら偶数の側にする (`{2.5:F0}` は `2`)。符号は桁に数えない。-5 の `{n:D3}` は `-005` である。`F` でも、負の数が 0 に丸まれば `-0`、`NaN` と無限大は `NaN` `Infinity` `-Infinity` である。
- 小数の表示は、読み戻すと同じ値になる最も短い書き方で、いくつもあれば、元の値に最も近いものである (`5E-324`)。`123456789f` は `123456790` になる。整数の部分が `double` で 17 桁、`float` で 9 桁を超えるときと、0 でない数の大きさが 0.0001 より小さいときは、`1E+17` `-1.5E-05` のように書く。`E` の前は小数点より上が 1 桁で、`E` の後ろには符号と 2 桁以上の数が付く。`-0` は `-0`、ほかは `NaN` `Infinity` `-Infinity` である。どの国の設定でも変わらない。
- 部品のない値は `Title { }` と表示する。部品の文字列は、`"` を付けずにそのまま出る。型引数は出ない (`Pair { A = 1, B = 2 }`)。
- `NaN == NaN` は `false` である。`T?` どうしを `==` で比べるときも、中身の `NaN` は等しくない。`record struct` の部品 (型が `float?` などでも)、キー、`Contains` と `Remove` で探すものとしては、`NaN` は `NaN` と等しい。`0` と `-0` は、どれでも等しい。並べ替えと `MinByOrNull` `MaxByOrNull` では、`NaN` はどの数よりも小さく、`0` と `-0` は同じ大きさである。どれも C# と同じである。

## 15. 動き

- 整数の計算は、あふれたら折り返す。整数を 0 で割ることと、最も小さい数を -1 で割ることは、`/` でも `%` でも bug である。小数は 0 で割っても止まらない。`%` の結果の符号は、左と同じである。小数の `%` は、左から、右と商 (0 の側へ切り捨てたもの) の積を引いた正確な値である。右だけが無限大なら左がそのまま残り、左が無限大か、右が 0 なら `NaN` になる。
- 小数から整数への変換は、0 の側へ切り捨てる。範囲の外なら端の数、NaN なら 0 になる。`byte` へも同じである。整数から狭い整数への変換は、下のビットを取る。整数から小数へと、`double` から `float` への変換は、最も近い値になる。ちょうど真ん中なら、下のビットが 0 の側にする。`float` に入らない大きい `double` は、無限大になる。
- `float` どうしの計算は `float` の、`double` を含む計算は `double` の精度で、1 つずつ丸める。
- ずらす量は、`int` では下の 5 ビット、`long` では下の 6 ビットを使う。`>>` は符号のビットで、`>>>` は 0 で埋める。
- `List` の範囲の外を読み書きすること、`Dictionary` に無いキーを読むことは bug である。
- bug が起きると、いまのフレームのメソッドをそこで打ち切り、理由の文字列と場所をエンジンに渡す。途中まで変えた状態は戻らない。次のフレームでは、また `Frame` を始めから呼ぶ。`Init` で起きたときも、途中まで変えた状態のまま `Frame` へ進む。`Main` で起きれば、プログラムはそこで終わる。それまでに書いた行は残る。理由と場所をどこに出すかと、終了コードは、プログラムを動かす側が決める。初期値を作る途中で起きれば、始まらない ([17 章](#17-プログラムの入口))。
- 理由の文字列は、`throw new Exception(…)` に書いたもののほかは、決めない。
- 使わなくなったメモリは、自動で片付く。VM と C では、片付けるのは `Init` `Frame` `Main` が返った後だけである。1 回の呼び出しの中で作って捨てたものも、返るまでは残る。それでメモリが足りなくなれば、bug として止まる。
- 呼び出しが深くなりすぎても、bug として止まる。

動かし方は 3 つある。tcs VM、C、.NET で、どれでも結果は同じである。違ってよいのは、どの深さとどの大きさで止まるかと、初期値を作る途中で止まるときに何が先に動いているか ([17 章](#17-プログラムの入口)) だけである。

## 16. hot reload で残るもの

code を直して保存すると、動いているゲームの状態を残したまま、新しい code に入れ替わる。何が残るかは、名前で決まる。宣言、フィールド、部品、`enum` の名前、`union` のケースの順は変えてよい。名前を変えることは、消して、別の名前で足すことである。`int` を `int?` にするのも、型を直すことである。

続けられるときは、再起動せずに続ける。いまの値を保てなかったものは、どこの何が、なぜ、何になったかを log に出す。再起動するのは、続けるための値がどこにもないときだけで、そのときは理由を出す。

| 状態 | 直した後 |
| --- | --- |
| メソッド、ラムダ式、`const`、値だけでできた `static readonly` | 新しいものになる |
| そのほかの `static` フィールド | いまの値のまま。増えたものは初期値になる。`=` の右か型を直したものと、`=` の右に出てくる `const` か `static readonly` の値が変わったものは、初期値に戻る |
| オブジェクト | 同じオブジェクトのまま。フィールドはいまの値になる。増えたフィールドと、型を直したフィールドは初期値になる |
| `record struct` | 部品はいまの値になる。増えた部品と、型を直した部品は既定値になる |
| `enum` | 消した名前の値は、新しい `enum` の最初の名前になる |
| `union` | ケースは、型の名前で対応を取る。消したケースの値は、行き先を失う |
| `Dictionary` と `HashSet` のキー | 直した後に同じになったキーは、先に足したものだけが残る |

行き先を失った値は、それを持つものを外へたどって、次のどれかに最初に着いた所で決まる。

- `T?` なら、`null` になる。
- 初期値のある `static` とフィールド、既定値のある部品なら、それに戻る。
- `required` のフィールドなら、再起動する。

`List` や `Dictionary` など入れ物の要素、ケースの中身、既定値のない部品では決まらず、それを持つものが行き先を失う。だから、`List` の要素が 1 つ行き先を失えば、その `List` を持つフィールドが初期値に戻る。

次のものに当たったときも、再起動する。その型の値が 1 つも生きていなければ、どう直しても続ける。

- `required` のフィールドを足したか、その型を直したクラスのオブジェクト。
- 既定値のない部品を足したか、その型を直した `record struct` の値。
- 種類 (`class`、`record struct`、`union`、`enum`、`interface`) を変えた型の値。
- `interface` の所にあるオブジェクトで、そのクラスを消したか、クラスからその `interface` を外したもの。
- 動いているゲームのオブジェクトで、そのクラスを消したか (名前を変えるのも同じ)、クラスから `IGame` を外したもの。

`IGame` を実装したクラスが 1 つもないプログラムと、起動の引数で選んだクラスのないプログラムは、error のあるプログラムと同じに扱い、前のまま動かす。

## 17. プログラムの入口

- ゲームは、エンジンの名前空間 `Lub` にある `IGame` を実装したクラスである。`IGame` のメソッドは `void Init();` と `void Frame(float dt);` の 2 つである。`dt` は、前のフレームからの秒数で、最初のフレームでは 1/60 である。どんなに間が空いても 0.25 までである。ほかの名前空間の `IGame` は、ただの `interface` である。

```csharp
using Lub;

class Game : IGame
{
    float time = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        time += dt;
    }
}
```

- 始まるときは、`static` の初期値を全部作り、入口のクラスのオブジェクトを `new Game { }` と同じに作り、`Init` を 1 回呼ぶ。その後は、フレームごとに `Frame` を呼ぶ。`IGame` を実装したクラスは、選ばれないものも、ライブラリのものも、`required` のフィールドと型引数を持てない。
- 初期値を作る途中で止まれば (0 で割ったときなど)、ゲームは始まらず、`Init` も `Frame` も呼ばれない。
- `IGame` を実装したクラスがいくつもあるときは、動かすときに名前で選ぶ。`IGame` を実装したクラスも `Main` もないことは、compiler の error ではない。エンジンが、始めるときに理由を出して止まる。
- エンジンを使わないプログラムの入口は `static void Main()` である (7.1.2)。型引数のないクラスか `static class` に、プログラムで 1 つだけ書く。`public` を付けてもよいが、引数、戻り値、型引数は書けない。ほかのメソッドから呼んでもよい。`IGame` を実装したクラスのあるプログラムと、ライブラリのファイルには書けない。.NET で動かすと、`static` の初期値は `Main` の前ではなく、初めて使うときに作られる。結果が変わるのは、作る途中で止まるときだけである。

## 18. ライブラリのファイルだけに書けるもの

標準ライブラリ、エンジンの宣言、C で書いた拡張の宣言 (`*.ref.cs`) には、ほかに次の形を書ける。ゲームのファイルに書けば error である。ライブラリのファイルとは、`tcs` に `--lib` を付けて渡すファイルと、名前が `.ref.cs` で終わるファイルのことである。

| 形 | 使い道 | 規格 | SyntaxKind |
| --- | --- | --- | --- |
| `internal` の型とメンバー | ライブラリの中だけで使うもの。ゲームのファイルからは見えない。フィールド、`const`、拡張メソッドでない `static` のメソッドに付けられる | 7.5.2 | `ClassDeclaration`、`MethodDeclaration` |
| `partial` の型と、中身のない `partial` のメソッド | C で書いた関数の宣言。.NET 用の中身は、TinyC# でない別のファイルに書く。その関数が C の側にあるかは、tcs は調べない。なければ、VM では読み込むときに、C ではリンクするときに error になる。`static partial class` は、いくつかに分けて書いてもよい。ほかの `partial` の型の宣言は 1 つである | 15.2.7、15.6.9 | `MethodDeclaration` |
| 数の種類だけが違う同じ名前のメソッド | `Math.Max`、`Sum`。渡した数の型が全部、自動で変わる ([10 章](#10-変換)) もののうち、最も狭い種類のものに決まる。値の大きさは見ない。`'a'` は `int` に数える。`Func` の引数なら、ラムダ式の結果を渡した数として数える | 12.6.4 | `MethodDeclaration` |
| `where T : struct` と `where T : class` | メソッドの型引数を、値だけ、またはオブジェクトだけにする。その `T` には `?` を付けられる。`T?` を返す拡張メソッドを、値とオブジェクトのために 1 つずつ書けば、呼ぶ側からは 1 つに見える | 15.2.5 | `TypeParameterConstraintClause`、`StructConstraint`、`ClassConstraint` |
| `enum` の番号 | C の側の番号と合わせる。`int` に入る整数のリテラル (`L` は付けない) で書き、前に `-` を付けてもよい。書かない名前は、前の名前の次の番号になる。それが `int` に入らなければ error である。2 つの名前は同じ番号になれない。大小と並べ替えは番号の順、`Enum.GetValues` は書いた順である | 20.4 | `EqualsValueClause` |
| 引数の型の `Func<…>?` | 渡さなくてもよい関数。既定値に `= null` を書ける。`is { } g` か `is not { } g` で取り出せば、`g` は `Func` の引数と同じに使える (呼ぶ、ラムダ式の中で呼ぶ、渡す)。取り出さずに、`null` と比べることと、`Func<…>?` の引数に渡すこともできる。`??` と、入れ替えることは、`Func` と同じにできない | 8.9.3 | `NullableType` |
| `[Initial]` | メソッドか演算子の前に書けば、それを初期値 ([7.1](#71-フィールド)) の中で使える。`class`、`static class`、`record struct` の前に書けば、その型のメソッドと演算子の全部。定数でない `static` を読まず、何も変えないものにだけ付ける。そうなっているかは調べない。ほかの属性はない | 23.3 | `AttributeList`、`Attribute` |
| `namespace` の後ろの `using` | ゲームの型を見ずに名前を探す | 7.8、14.6.3 | `FileScopedNamespaceDeclaration`、`UsingDirective` |

[2 章](#2-文法)の文法は、ライブラリのファイルでは次の所が変わる。文法に合っていても、この章のほかの決まりで error になるものがある。たとえば `internal` は、`static` でないメソッドには付けられない。

```antlr
file         : namespace? using* type_declaration* ;
class        : initial? 'internal'? 'partial'? 'class' name type_parameters? (':' named_type (',' named_type)*)? '{' (field | method | partial_method)* '}' ;
static_class : initial? 'internal'? 'static' 'partial'? 'class' name '{' (field | method | extension | partial_method | partial_extension)* '}' ;
value        : initial? 'internal'? 'partial'? 'record' 'struct' name type_parameters? '(' parameters? ')' (';' | '{' (constant | method | operator | partial_method)* '}') ;
union        : 'internal'? 'partial'? 'union' name type_parameters? '(' type (',' type)+ ')' (';' | '{' (constant | method | partial_method)* '}') ;
enum         : 'internal'? 'enum' name '{' enum_member (',' enum_member)* ','? '}' ;
interface    : 'internal'? 'interface' name type_parameters? '{' signature* '}' ;
enum_member  : name ('=' '-'? integer)? ;
constraint   : 'where' name ':' ('struct' | 'class') ;
initial      : '[' 'Initial' ']' ;

field     : access? 'static'? type name '=' initial_value ';'
          | access 'required' type name ';'
          | constant ;
constant  : access? 'const' type name '=' expression ';'
          | access? 'static' 'readonly' type name '=' initial_value ';' ;
method    : initial? access? 'static'? method_head constraint* body ;
extension : initial? 'public'? 'static' extension_head constraint* body ;
operator  : initial? 'public' 'static' operator_head body ;
partial_method    : initial? access 'static'? 'partial' method_head constraint* ';' ;
partial_extension : initial? 'public' 'static' 'partial' extension_head constraint* ';' ;
access    : 'public' | 'internal' ;
```

- `using` は `namespace` の後ろに書く。C# は、そこに書いた `using` の名前空間を、名前空間の外より先に探す。TinyC# は、自分の名前空間、`using` した名前空間の順に探し、名前空間の外は見ない。`TinySystem` も、`List` などの名前を使うなら `using` に書く。`Func` `Exception` `Enum` と、`[ ]` や `foreach` のような書き方には要らない。
- `namespace` のないライブラリのファイルは、ゲームのファイルと同じに名前を探す。1 つのゲームが、自分だけの C の関数を宣言するときの形である。
- 数の種類だけが違うメソッドを並べられるのは、`static` のメソッドと拡張メソッドである。どの 2 つを比べても、違う所は、どこも同じ 1 つの種類 (`int`) から同じ 1 つの種類 (`long`) への違いでなければならない。`(int, int)` `(long, int)` `(long, long)` は並べられる。`(int, long)` と `(long, int)` は並べられない。だから、狭いほうがいつも決まる。違ってよいのは、引数の型そのものと、`Func` の引数の結果の型である。`byte`、`int?`、`List<int>`、拡張メソッドの `this` の引数は違ってはならない。引数の数と名前、既定値のあるなし、`public` か `internal` か、型引数の数は同じにする。メソッドの結果の型は違ってよい。
- `internal` を付けられるメソッドは、拡張メソッドでない `static` のメソッドだけである。要るオブジェクトは引数で渡す。.NET では、ゲームとライブラリは 1 つのプログラムになり、C# は、ゲームが `x.F()` と書いた所で、ライブラリの `internal` のメソッドも、ゲームの拡張メソッドと並べて探すからである。拡張メソッドでない `static` のメソッドは、そこでは選ばれない。
- `internal` の型を、ゲームから見えるメンバーの型に書いてもよい。ゲームは、その値を `var` で受け、ほかの値と同じに使える (渡し返す、`List` に入れる、`==` で比べる、`public` のメンバーを使う)。型の名前だけは書けない。
- `partial_method` と `partial_extension` は `partial` の型の中に書く。`public` も `internal` もない、中身のないメソッドは、C# が黙って消すので書けない。
- 中身のないメソッドは C で書く。C での名前は、名前空間、型、メソッドを `_` でつないだもので、同じ名前のメソッドが並ぶときは、後ろに最初の引数の型が付く (`Sound_Mixer_Of_float`)。2 つのメソッドの C での名前が同じになれば error である。`A_B` の `C` と、`A` の `B_C` がそうである。大文字と小文字は区別する。
- `where` に書くのは、そのメソッドの型引数の名前である。1 つの型引数に `where` は 1 つまで書ける。型の宣言には書けない。`struct` に合うのは、数、`bool`、`enum`、`record struct`、`union`、タプルと、`where T : struct` の付いた `T` である。`class` に合うのは、`string`、クラス、`interface`、入れ物と、`where T : class` の付いた `T` である。`T?` と、`where` のない `T` は、どちらにも合わない。
- 値とオブジェクトのための 2 つは、別の `static class` に書く。1 つの型の中に、同じ名前のメソッドは書けないからである。`where` は片方だけを書いてもよい。
- `static partial class` を分けて書くときは、どれにも `partial` を付ける。`internal` は、全部に付けるか、どれにも付けない。

## 19. 標準ライブラリ

名前は、働きが C# と同じなら C# の名前、違うなら違う名前にしてある。見つからないかもしれないものは `…OrNull` で終わり、`T?` を返す。どのメソッドも、その場で動く。後から動く LINQ はない。

ここに書いてあるものが、ゲームから使える全部である。ライブラリのソース (`src/tcs-system`) には、ライブラリの中だけで使うものもあるが、ゲームからは見えず、ゲームの型やメソッドに同じ名前を付けてもよい ([7.3](#73-拡張メソッド))。そういう型は `IRehash` `Keys` `Link` `Merge` `Primitives` `Show` である。`using` した別の名前空間に同じ名前の型があるときだけは、その名前を使えない ([4.1](#41-名前空間と型))。`Dictionary` の `int Rehash()` だけは見える。reload でキーの部品が変わったときに VM が呼ぶもので、ゲームが呼んでも何も変わらない。

表の「宣言」は、`static` のメソッドと `const` には型の名前を付けて書いてある。最初の引数に `this` のあるものは拡張メソッドで、`xs.Where(x => …)` と呼ぶ ([7.3](#73-拡張メソッド))。書いてある所は、`List<T>` のものが `Lists`、文字列のものが `Texts` である。`FirstOrNull` `MinByOrNull` `MaxByOrNull` `GetOrNull` だけは、値のためのものが `FindValue` に、オブジェクトのためのものが `FindThing` にある。`N` のあるものは、数の種類ごとに 1 つずつある。渡した数の型が全部、自動で変わる ([10 章](#10-変換)) もののうち、最も狭い種類のものに決まる。`Math.Sqrt(2)` は `float` になる。

`List<T>` を返すものは、いつも新しい `List` を作り、渡した `List` は変えない (`xs.Skip(0)` も写しである)。中のオブジェクトは写さず、同じものを並べる。

渡したラムダ式は、先頭の要素から順に、1 つに 1 度だけ呼ぶ。`Any` `All` `FirstOrNull` `IndexOrNull` は、答えが決まったところで止まり、残りの要素では呼ばない。

.NET の同じ名前のものと、設定や型によって答えが変わるものは、次のとおりに決まっている。

- 文字列の `StartsWith` `EndsWith` は、`==` や並べ替えと同じく、文字の番号で比べる。.NET はふつう、国と言語の決まりで比べる。`src/tcs-system/tcs-system.props` は、それを番号で比べる設定 (`InvariantGlobalization`) にする。
- `Math` の `float` のメソッドと `Math.PI` は、.NET の `MathF` のものである。.NET の `Math.Sqrt(2)`、`Math.PI`、`Math.Pow(x, y)`、`Math.Sin(x)` は `double` になる。
- `Sum` は、足している途中で合計が `int` か `long` に入らなくなれば bug である。`+` のようには折り返さない。
- `Math` の `Sin` `Cos` `Tan` `Atan2` `Pow` `Exp` `Log` は、どの動かし方でも、どの機械でも同じ答えになる。計算の仕方を自分で持つからである。`Sin` `Cos` `Tan` `Atan2` は、正しい値に最も近い `float` である (CORE-MATH の計算)。`Pow` `Exp` `Log` は musl 1.2.6 の計算で、最も近い `float` の隣になることがある。.NET の `MathF` の答えは、機械によって最後の桁が違うことがある。
- `NaN`、無限大、`-0` を渡した `Math` の答えは、IEEE 754 のとおりで、.NET の `MathF` と同じである。`Math.Pow(0, 0)` は 1、`Math.Atan2(0, -1)` は `PI`、無限大の `Math.Sin` は `NaN` である。
- ラムダ式を受け取るメソッドは、`foreach` と同じく、次の要素へ進むときと、最後の要素の後に `List` の長さを調べる。ラムダ式が長さを変えていれば bug である。`Any` や `FirstOrNull` のように、そこで答えが決まって先へ進まなければ、調べない。
- `Where` `FirstOrNull` `MinByOrNull` `OrderBy` のように要素を返すメソッドが返すのは、ラムダ式に渡した要素そのものである。ラムダ式がその場所にほかの値を入れても、`FirstOrNull` のラムダ式が答えの決まる回に要素を消しても、返すものは変わらない。

### 19.1 特別な書き方

言語が名前で知っている型と、その特別な書き方は次のとおりである。ゲームが `List` という型を作っても、特別に書けるのは標準ライブラリの `List` だけである。

| 書き方 | 使える型 | 働き |
| --- | --- | --- |
| `[a, .. b]` | `List<T>` `Dictionary<K, V>` `HashSet<T>`、`[]` だけなら `Queue<T>` も | 新しく作る ([9 章](#9-式)) |
| `x.Count` | `List<T>` `Dictionary<K, V>` `HashSet<T>` `Queue<T>` | 要素の数。型は `int` で、読むだけである。メンバーには数えない ([7.3](#73-拡張メソッド)) |
| `xs[i]` | `List<T>` | `i` 番目の要素。先頭は 0。範囲の外は bug である |
| `map[key]` | `Dictionary<K, V>` | キーの値。読むときに無ければ bug である。書けば、無いキーは足され、あるキーは値が変わる |
| `grid[x, y]` | `Grid<T>` | マスの値。盤の外は bug である |
| `foreach (var x in xs)` | `List<T>` | 先頭から順に回す ([8 章](#8-文)) |
| `throw new Exception(text)` | `Exception` | bug で止める ([8 章](#8-文)) |
| `Func<A, R>` | `Func<…>` | 引数の型 ([5.6](#56-func)) |

`xs[i]` `grid[x, y]` の添字は `int` の引数と同じで、`byte` も `'a'` も書ける。`map[key]` の `key` は `K` の引数と同じである。

### 19.2 `List<T>` と `Lists`

| 宣言 | 働き |
| --- | --- |
| `void Add(T item)` | 最後の要素の後ろに足す。 |
| `void Insert(int at, T item)` | `at` 番目の要素の前に入れる。`at` が `Count` なら、最後の要素の後ろに入れる。範囲の外は bug である。 |
| `void RemoveAt(int at)` | `at` 番目の要素を取り除く。後ろの要素は 1 つずつ前に詰まる。範囲の外は bug である。 |
| `void Clear()` | 要素を全部取り除く。 |
| `T? FirstOrNull<T>(this List<T> list, Func<T, bool> test)` | `test` に合う最初の要素。なければ `null`。 |
| `T? MinByOrNull<T, K>(this List<T> list, Func<T, K> key)` | `key` が最も小さい要素。いくつもあれば最初のもの。空の並びなら `null`。 |
| `T? MaxByOrNull<T, K>(this List<T> list, Func<T, K> key)` | `key` が最も大きい要素。いくつもあれば最初のもの。空の並びなら `null`。 |
| `List<T> Lists.Repeat<T>(T item, int count)` | 同じものを `count` 個並べたもの。オブジェクトなら、どれも同じ 1 つを指す。負の `count` は bug である。 |
| `List<T> Where<T>(this List<T> list, Func<T, bool> test)` | `test` に合うものだけを並べたもの。 |
| `List<R> Select<T, R>(this List<T> list, Func<T, R> make)` | 1 つずつ `make` で作り変えたもの。 |
| `bool Any<T>(this List<T> list, Func<T, bool> test)` | `test` に合うものがあるか。 |
| `bool All<T>(this List<T> list, Func<T, bool> test)` | 全部が `test` に合うか。空の並びなら `true`。 |
| `int Count<T>(this List<T> list, Func<T, bool> test)` | `test` に合うものの数。 |
| `int? IndexOrNull<T>(this List<T> list, Func<T, bool> test)` | `test` に合う最初の要素の番号。なければ `null`。 |
| `bool Contains<T>(this List<T> list, T wanted)` | `wanted` と等しいものがあるか。 |
| `void Remove<T>(this List<T> list, T wanted)` | `wanted` と等しい最初の要素を取り除く。なければ何もしない。 |
| `List<T> Take<T>(this List<T> list, int count)` | 先頭から `count` 個。足りなければ、あるだけ。`count` が負なら空になる。 |
| `List<T> Skip<T>(this List<T> list, int count)` | 先頭の `count` 個を除いた残り。`count` が負なら全部になる。 |
| `List<T> OrderBy<T, K>(this List<T> list, Func<T, K> key)` | `key` の小さい順に並べたもの。`key` が等しいものは、元の順のまま並ぶ。 |
| `List<T> OrderByDescending<T, K>(this List<T> list, Func<T, K> key)` | `key` の大きい順に並べたもの。`key` が等しいものは、元の順のまま並ぶ。 |
| `N Sum<T>(this List<T> list, Func<T, N> number)` (`N` は `int` `long` `float` `double`) | `number` の合計。空の並びなら 0。0 から始めて先頭から足し、途中で 1 度でも `int` か `long` に入らなくなれば bug である。`float` は `double` で足し、最後に 1 度だけ丸める。 |

### 19.3 `Dictionary<K, V>`

| 宣言 | 働き |
| --- | --- |
| `Dictionary<K, V>` | キーから値を引く。並びは、キーを最初に足した順である。ほかのキーを取り除いても、残りの順は変わらない。取り除いてから足し直したキーは、最後になる。等しいキーに入れれば値だけが変わり、キーは前のものが残る (`0` に続けて `-0` に入れても `0`)。 |
| `bool ContainsKey(K key)` | キーがあるか。 |
| `void Remove(K key)` | キーと値を取り除く。なければ何もしない。 |
| `void Clear()` | 全部取り除く。 |
| `List<(K Key, V Value)> Pairs()` | キーと値の組を、足した順に並べたもの。新しい `List` なので、回している間に元を変えてよい。 |
| `V? GetOrNull<K, V>(this Dictionary<K, V> map, K key)` | キーの値。キーがなければ `null`。 |

### 19.4 `HashSet<T>`

| 宣言 | 働き |
| --- | --- |
| `HashSet<T>` | 同じものを 1 つだけ持つ集まり。並びは、最初に足した順である。 |
| `void Add(T item)` | 足す。もうあれば何もしない。 |
| `bool Contains(T item)` | あるか。 |
| `void Remove(T item)` | 取り除く。なければ何もしない。 |
| `void Clear()` | 全部取り除く。 |
| `List<T> Items()` | 足した順に並べたもの。新しい `List` なので、回している間に元を変えてよい。 |

### 19.5 `Queue<T>`

| 宣言 | 働き |
| --- | --- |
| `Queue<T>` | 順番待ちの列。先に入れたものから出る。 |
| `void Enqueue(T item)` | 最後に並べる。 |
| `T Peek()` | 先頭のもの。列からは取り除かない。空の列では bug である。 |
| `T Dequeue()` | 先頭のものを取り出す。空の列では bug である。 |
| `void Clear()` | 全部取り除く。 |
| `List<T> Items()` | 先頭から順に並べたもの。新しい `List` なので、回している間に列を変えてよい。 |

### 19.6 `Grid<T>`

| 宣言 | 働き |
| --- | --- |
| `Grid<T>` | 大きさの決まった盤。`x` は右へ、`y` は下へ数える。 |
| `Grid<T> Grid<T>.Make(int width, int height, T fill)` | 全部のマスが `fill` の盤を作る。オブジェクトなら、どのマスも同じ 1 つを指す。負の大きさと、マスの数が `int` に入らない大きさは bug である。 |
| `int Width()` | 横のマスの数。 |
| `int Height()` | 縦のマスの数。 |
| `bool Has(int x, int y)` | 盤の中か。 |

### 19.7 文字列 (`Texts`)

ここで文字と呼ぶのは、Unicode のコードポイント 1 つである。`👨‍👩‍👧` のように、いくつかのコードポイントで 1 つに見えるものは、いくつかの文字になる。

文字列の中の位置は、UTF-8 で数えたバイト数である。先頭の文字の前が 0、最後の文字の後ろが `ByteCount()` になる。範囲の外の位置と、文字の途中を指す位置は bug である。

| 宣言 | 働き |
| --- | --- |
| `string Replace(this string text, string part, string other)` | `part` を前から順に全部 `other` に置き換える。空の `part` は bug である。 |
| `byte ByteAt(this string text, int at)` | 位置 `at` のバイト。ここだけは、文字の途中を指してもよい。範囲の外は bug である。 |
| `int CodeAt(this string text, int at)` | 位置 `at` から始まる文字の番号 (Unicode のコードポイント)。終わりの位置は bug である。 |
| `int NextAt(this string text, int at)` | 位置 `at` から始まる文字の、次の文字の位置。最後の文字なら `ByteCount()`。終わりの位置は bug である。 |
| `int PreviousAt(this string text, int at)` | 位置 `at` の前にある文字の位置。0 は bug である。 |
| `string Slice(this string text, int from, int? count = null)` | 位置 `from` から `count` バイトの文字列。`count` を書かなければ、終わりまで。負の `count` と、終わりより後ろか文字の途中に届く `count` は bug である。 |
| `int? IndexOrNull(this string text, string part, int from = 0)` | 位置 `from` から後ろで、最初の `part` の位置。なければ `null`。空の `part` は `from` にある。 |
| `int? LastIndexOrNull(this string text, string part)` | 最後の `part` の位置。なければ `null`。空の `part` は終わりにある。 |
| `string Texts.CharOf(int code)` | 番号 (Unicode のコードポイント) の文字。文字のない番号 (`0xD800` から `0xDFFF` まで、負の数、`0x10FFFF` より大きい数) は bug である。 |
| `List<string> Chars(this string text)` | 文字の並び。1 文字が 1 つの文字列になる。 |
| `List<byte> Utf8(this string text)` | UTF-8 のバイトの並び。 |
| `string? ToTextOrNull(this List<byte> utf8)` | UTF-8 として読んだ文字列。UTF-8 でなければ `null`。 |
| `bool Contains(this string text, string part)` | `part` を含むか。空の `part` は、どの文字列にも含まれる。 |
| `bool StartsWith(this string text, string part)` | `part` で始まるか。どの文字列も、空の `part` で始まる。 |
| `bool EndsWith(this string text, string part)` | `part` で終わるか。どの文字列も、空の `part` で終わる。 |
| `string Trim(this string text)` | 両端の空白を取り除く。空白は Unicode で空白とされる文字で、タブと改行も含む。 |
| `string ToLowerAscii(this string text)` | `A` から `Z` を小文字にする。ほかの文字は変えない。 |
| `string ToUpperAscii(this string text)` | `a` から `z` を大文字にする。ほかの文字は変えない。 |
| `List<string> SplitBy(this string text, string mark)` | `mark` で区切った並び。個数は `mark` の数より 1 つ多い。`mark` が空なら、全体が 1 つになる。 |
| `(string Before, string After)? Cut(this string text, string mark)` | 最初の `mark` の前と後ろ。`mark` がなければ `null`。`mark` が空なら、前は空になる。 |
| `string Join(this List<string> parts, string between)` | 間に `between` をはさんでつなぐ。 |
| `int? ToIntOrNull(this string text)` | 10 進の整数として読む。書けるのは、先頭の `+` か `-` と、`0` から `9` の数字だけである。数字が 1 つもないとき、空白が付いているとき、型に入らないときは `null`。 |
| `long? ToLongOrNull(this string text)` | 10 進の整数として読む。決まりは `ToIntOrNull` と同じ。 |
| `float? ToFloatOrNull(this string text)` | 小数として読む。書けるのは、`+` か `-`、数字、小数点、指数 (`e10` `E-3` `e+3`) をこの順に並べたものと、`$"{x}"` が書く `NaN` `Infinity` `-Infinity` である。小数点の前か後ろの数字は、片方だけなら省ける (`.5` `5.`)。ほかの書き方 (`+Infinity` `nan` `1e` `1_000`、前後の空白) は `null`。書いた数に最も近い数になる。大きすぎる数は `Infinity` に、0 に近すぎる数は 0 になり、`-` は残る。 |
| `double? ToDoubleOrNull(this string text)` | 小数として読む。決まりは `ToFloatOrNull` と同じ。 |
| `int ByteCount(this string text)` | UTF-8 のバイト数。 |

### 19.8 `Math`

| 宣言 | 働き |
| --- | --- |
| `N Math.Abs(N x)` (`N` は `int` `long` `float` `double`) | 絶対値。最も小さい整数には絶対値がなく、bug である。 |
| `int Math.Sign(N x)` (`N` は `int` `long` `float` `double`) | 負なら -1、0 なら 0、正なら 1。`NaN` は bug である。 |
| `N Math.Clamp(N x, N low, N high)` (`N` は `int` `long` `float` `double`) | `low` から `high` までの数のうち、`x` に最も近いもの。`x` がその中か端なら、`x` そのもの (`-0` も) になる。`low` が `high` より大きければ bug である。`x` が `NaN` なら `NaN`。`low` か `high` が `NaN` なら、その側では抑えない。 |
| `const float Math.PI = 3.14159265f` | 円周率。 |
| `N Math.Min(N a, N b)` (`N` は `int` `long` `float` `double`) | 小さいほう。どちらかが `NaN` なら `NaN`。`-0` は `0` より小さい。 |
| `N Math.Max(N a, N b)` (`N` は `int` `long` `float` `double`) | 大きいほう。どちらかが `NaN` なら `NaN`。`-0` は `0` より小さい。 |
| `N Math.Sqrt(N x)` (`N` は `float` `double`) | 平方根。負の数なら `NaN`。 |
| `N Math.Floor(N x)` (`N` は `float` `double`) | `x` 以下で最も大きい整数。 |
| `N Math.Ceiling(N x)` (`N` は `float` `double`) | `x` 以上で最も小さい整数。-1 と 0 の間の数は `-0` になる。 |
| `N Math.Round(N x)` (`N` は `float` `double`) | `x` に最も近い整数。ちょうど真ん中なら偶数のほうになる。負の数が 0 になるときは `-0` である。 |
| `float Math.Sin(float x)` | サイン。角度はラジアンで渡す。 |
| `float Math.Cos(float x)` | コサイン。角度はラジアンで渡す。 |
| `float Math.Tan(float x)` | タンジェント。角度はラジアンで渡す。 |
| `float Math.Atan2(float y, float x)` | 点 (`x`, `y`) の向き。`-PI` から `PI` までのラジアンになる。 |
| `float Math.Pow(float x, float y)` | `x` の `y` 乗。 |
| `float Math.Exp(float x)` | 自然対数の底の `x` 乗。 |
| `float Math.Log(float x)` | 自然対数。0 なら `-Infinity`、負の数なら `NaN`。 |

### 19.9 `Bits`

| 宣言 | 働き |
| --- | --- |
| `int Bits.OfFloat(float value)` | 小数の 32 ビット (IEEE 754)。`NaN` はいつも `0x7FC00000` になる。 |
| `float Bits.ToFloat(int bits)` | 32 ビットが表す小数。 |
| `long Bits.OfDouble(double value)` | 小数の 64 ビット (IEEE 754)。`NaN` はいつも `0x7FF8000000000000L` になる。 |
| `double Bits.ToDouble(long bits)` | 64 ビットが表す小数。 |

### 19.10 `Random`

`new Random { Seed = 1 }` で作る。

| 宣言 | 働き |
| --- | --- |
| `Random` | 乱数。同じ `Seed` と `Given` からは、どの動かし方でも、同じ数が同じ順に出る。数の作り方は SplitMix64 である。 |
| `required long Seed` | 並びを決める数。 |
| `long Given = 0` | いままでに出した数の個数。どのメソッドも、1 回呼べば 1 増える。書き換えれば、そこから続く。 |
| `long NextBits()` | 64 個のビット。どのビットも半分の割合で 1 になる。`Given` を 1 増やしてから、`z = Seed + Given * 0x9E3779B97F4A7C15` を作り、`z = (z ^ (z >>> 30)) * 0xBF58476D1CE4E5B9`、`z = (z ^ (z >>> 27)) * 0x94D049BB133111EB`、`z = z ^ (z >>> 31)` の順に混ぜる。計算は 64 ビットで折り返す。 |
| `int Next(int below)` | 0 以上 `below` 未満の整数。`below` が 0 なら 0 になる。負の `below` は bug である。`(NextBits() >>> 32) * below` を、2 の 32 乗で割って切り捨てる。 |
| `float NextSingle()` | 0 以上 1 未満の小数。`NextBits() >>> 40` を、2 の 24 乗で割る。 |
| `double NextDouble()` | 0 以上 1 未満の小数。`NextBits() >>> 11` を、2 の 53 乗で割る。 |
| `T Pick<T>(List<T> from)` | 並びの中の 1 つ。どれも同じ割合で出る。空の並びでは bug である。`from[Next(from.Count)]` と同じである。 |

### 19.11 `Console`

| 宣言 | 働き |
| --- | --- |
| `void Console.WriteLine(string text)` | `text` と改行を UTF-8 で書き出す。改行は、どの OS でも LF の 1 バイトである。 |

### 19.12 `Enum` と数の型

| 書き方 | 働き |
| --- | --- |
| `Enum.GetValues<E>()` | `enum` の名前を全部、書いた順に並べた新しい `List<E>`。`E` には `enum` の名前を書く。`T` のような型引数や `Kind?` は書けない。初期値 ([7.1](#71-フィールド)) の中では呼べない |
| `int.MaxValue` `int.MinValue`、`long` と `byte` の同じもの | 最も大きい数と最も小さい数。その型の定数である |
| `float.MaxValue` `float.MinValue` `float.PositiveInfinity` `float.NegativeInfinity` `float.NaN`、`double` の同じもの | その型の定数である |
| `float.IsNaN(x)` `float.IsFinite(x)`、`double` の同じもの | `x` が `NaN` か。`x` が `NaN` でも無限大でもないか。引数はその型に自動で変わる。初期値の中では呼べない |

## 20. C# から無くしたものと、その代わり

| C# の書き方 | TinyC# での書き方 | 無くした理由 |
| --- | --- | --- |
| `struct`、`readonly struct`、`record class` | `record struct` | 値の型を 1 つにする |
| 入れ替え `(a, b) = (b, a);` | `var old = a;` `a = b;` `b = old;` | ばらして入れる先は、新しい変数だけにする |
| 値の部品への代入 `v.X = 3` | `v = v with { X = 3 }` | どこでは書けるか、という規則がなくなる |
| 継承、`abstract`、`virtual`、`sealed`、`base` | 種類が決まっていれば `union` と `switch`、相手を知らないなら `interface` | 何が呼ばれるかを、その場で読めるようにする |
| コンストラクタ | `new Enemy { Hp = 3 }` と `required`、手順が要れば `static` のメソッド | 作りかけのオブジェクトがなくなる |
| プロパティ、インデクサー | フィールドとメソッド | `()` がなければ置いてある値、あれば計算 |
| 配列 | `List<T>`、`Grid<T>` | 列の型を 1 つにする |
| `ref`、`out`、`in`、`params` | タプル、`T?`、`record struct` を返す。列は `List` で渡す | 呼んだ先が何を変えるかを、書かなくても分かるようにする |
| `if (x != null) x.F();`、`x?.F()`、`x!`、`x ??= y` | `if (x is { } v) v.F();`、`if (x == null) x = y;` | 値でもオブジェクトでも、取り出し方を 1 つにする |
| `try`、`catch`、`finally`、`using` 文 | `T?` か `union` を返す。終わりのあるものは、メソッドを呼んで終える | 失敗することが、メソッドの型に書いてある |
| `delegate`、`Action`、`event`、`Func` をしまうこと | 起きたことはデータで返し、呼ぶ側が読む。途中で値を聞くなら引数のラムダ式。後で呼ぶなら `interface` を実装したオブジェクト | 残るのがデータだけになる |
| 同じ名前で引数の違うメソッド | 名前を分ける | 呼ぶ先が名前で決まる |
| メソッドの中のメソッド、文のあるラムダ式 | 型の中のメソッド | メソッドの置き場所を 1 つにする |
| `extension(…) { }` | 最初の引数に `this` を付けた `static` のメソッド | 拡張メソッドの書き方を 1 つにする |
| メソッドの中の `const` | 型の `const` | 定数の置き場所を 1 つにする |
| `xs[^1]`、`xs[1..3]` | `xs[xs.Count - 1]`、`xs.Skip(1).Take(2)` | 列の中を指す書き方を 1 つにする |
| `char`、`s[i]`、`s.Length`、`foreach` で文字を回すこと | `s.Chars()`、`s.Utf8()`、位置で見る `s.ByteAt(i)` `s.Slice(i, n)` | UTF-16 の単位で数えない |
| `"hp " + hp`、`string.Format`、`ToString()` | `$"hp {hp}"` | 文字列の組み立て方を 1 つにする |
| `$"{x,5}"` | 足りない文字数だけ空白を足す: `$"{Lists.Repeat(" ", Math.Max(0, 5 - s.Chars().Count)).Join("")}{s}"` | C# の幅は UTF-16 の単位で数える |
| `string.Join(", ", xs)`、`string.Empty`、`string.IsNullOrEmpty(s)` | `xs.Join(", ")`、`""`、`s == ""` | `string` から呼ぶものをなくす |
| `@"…"`、`"…"u8`、`$"""…"""` | `"""…"""`、`"…".Utf8()`、行ごとの `$"…"` | 文字列の書き方を減らす |
| `uint`、`short`、`ulong`、`decimal` など | `int` `long` `float` `double` `byte` | 用途ごとに 1 つにする |
| 後から動く LINQ、`IEnumerable`、query 式 | その場で動く `Where` `Select` など | 書いた順に動く |
| `yield`、`async`、`await`、`lock` | どこまで進んだかを持つフィールド | 途中で止まったメソッドは、直した code に運べない |
| `private`、`internal`、`protected`、`file`、型の `public` | メンバーの `public` か、何も付けないか | 見せる範囲を 2 つにする |
| `default`、初期値のない変数やフィールド | 初期値か `required` | 書いていない 0 がなくなる |
| 型の別名 `using X = …;`、`using static` | `record struct X(…);`、型の名前を書く | 名前が何を指すかを 1 つにする |
| 名前空間や型を付けた名前、型の中の型 | ほかと違う 1 語の名前 | 型の名前を引くだけで決まる |
| `switch` の `< 3` `and` `when`、`is` に書く値、`x is null`、`c is { X: 1 }`、`xs is [1, ..]` | `if` と `? :`、`==`、`x == null` | 条件で分ける書き方を 1 つにする |
| `case 1: case 2:` | `case 1 or 2:` | 並べ方を 1 つにする |
| `do`、`for (;;)`、変数を 1 つ作らない `for` | `while` | ループの書き方を、数える `for`、回す `foreach`、ほかの `while` の 3 つにする |
| `goto`、`checked`、`unsafe`、`fixed`、`stackalloc` | 名前の付いた `break` | 要る仕事がない |
| `typeof`、`nameof`、`sizeof`、`as`、`is` でクラスを問うこと | `union` | 型を値として持たない |
| `(int)kind`、`(Kind)n`、`enum` の `\|` | `switch` 式、`Enum.GetValues<Kind>()[n]`、`bool` のフィールドか整数の `const` | 名前と番号の対応を、見える所に書く |
| 属性、`#if`、`#region`、`#pragma` | `const bool` と `if` | 3 つの動かし方で同じ code を動かす |
| `x++` を式として使うこと、`a = b = c` | 文を分ける | 代入は文だけにする |
| 名前を受けない `Hit _`、`foreach (var _ in xs)` | `Hit`、使わない名前 | `_` は、値を捨てる `_ =` と、ばらす所と、パターンの全部に合う所だけにする |
| `(low: 1, high: 2)` | `(1, 2)` | 部品の名前は型に書く |
| 引数の最後の `,`、空の文 `;` | 書かない | 書いても何も変わらない |
| `new()`、`new[] { … }`、`new List<int> { … }`、`new Enemy()`、`[with(…)]` | 型を書いた `new`、`[ ]`、`new Enemy { }` | 作り方を 1 つにする |
| `static public`、`0x_FF`、`1E5`、`1e+5`、`{n:x2}`、`switch (a, b)`、`(x) = 3;`、`F((x => x))` | `public static`、`0xFF`、`1e5`、`{n:X2}`、`switch ((a, b))`、`x = 3;`、`F(x => x)` | 同じことの書き方を 1 つにする |
| `where T : …` | ラムダ式か `interface` で受け取る | 型引数の値は、しまう、渡す、返すだけにする |

### 20.1 .NET の名前

.NET にはあって TinyC# にはない名前を書くと、error の終わりに、下の書き方が出る。`xs` と `ys` は `List`、`d` は `Dictionary`、`q` は `Queue`、`s` は `string`、`x` はどの型の値でもよい。

| .NET の名前 | TinyC# での書き方 |
| --- | --- |
| `First` `Single` | `xs[0]`、`xs.FirstOrNull(x => …)` |
| `FirstOrDefault` `SingleOrDefault` `Find` | `xs.FirstOrNull(x => …)` |
| `Last` `LastOrDefault` | `xs[xs.Count - 1]` |
| `ElementAt` | `xs[i]` |
| `IndexOf` `FindIndex` | `xs.IndexOrNull(x => …)`、`s.IndexOrNull(part)` |
| `LastIndexOf` | `s.LastIndexOrNull(part)` |
| `FindAll` | `xs.Where(x => …)` |
| `ConvertAll` | `xs.Select(x => …)` |
| `Exists` | `xs.Any(x => …)` |
| `TrueForAll` | `xs.All(x => …)` |
| `Max` `MaxBy` | `xs.MaxByOrNull(x => …)`。最も大きい `key` ではなく、それを持つ要素を返す |
| `Min` `MinBy` | `xs.MinByOrNull(x => …)`。最も小さい `key` ではなく、それを持つ要素を返す |
| `Average` | `xs.Sum(x => …) / xs.Count`。整数どうしの割り算は切り捨てるので、`(float)xs.Count` で割る |
| `Aggregate` | `foreach` と変数 |
| `Count()` | `xs.Count` |
| `Any()` | `xs.Count > 0` |
| `Sum()` | `xs.Sum(x => x)` |
| `ToList` `ToArray` | 書かない。`Where` や `Select` は `List` を返す。写しは `[.. xs]` |
| `Sort` `Order` | `xs = xs.OrderBy(x => …)` |
| `ThenBy` | `OrderBy` は同じものの順を変えないので、2 番目のキーで先に並べる |
| `AddRange` `Concat` | `xs = [.. xs, .. ys]` |
| `RemoveAll` | 残すものを選ぶ `xs = xs.Where(x => …)` |
| `GetRange` | `xs.Skip(from).Take(count)` |
| `Reverse` | `for (var i = xs.Count - 1; i >= 0; i--)` |
| `ForEach` | `foreach (var x in xs)` |
| `SelectMany` | `foreach` と `Add` |
| `Zip` | `for` と、`xs[i]`、`ys[i]` |
| `Distinct` `ToHashSet` | `HashSet<T>` |
| `GroupBy` `ToDictionary` | `Dictionary<K, V>` |
| `Enumerable` | `for`、`Lists.Repeat(x, count)` |
| `Add` | `Dictionary` は `d[key] = value`、`Queue` は `q.Enqueue(x)` |
| `TryAdd` | `if (!d.ContainsKey(key)) d[key] = value;` |
| `TryGetValue` | `if (d.GetOrNull(key) is { } value)` |
| `GetValueOrDefault` | `d.GetOrNull(key) ?? 0` |
| `Keys` `Values` | `d.Pairs()` |
| `TryDequeue` `TryPeek` | 先に `q.Count > 0` を見る |
| `Length` `Count` | `List` は `xs.Count`。文字列は `s.Chars().Count` が文字の数、`s.ByteCount()` がバイトの数 |
| `Substring` | `s.Slice(from, count)`。バイトで数える |
| `Split` | `s.SplitBy(mark)` |
| `ToCharArray` | `s.Chars()` |
| `ToLower` `ToLowerInvariant` | `s.ToLowerAscii()` |
| `ToUpper` `ToUpperInvariant` | `s.ToUpperAscii()` |
| `TrimStart` `TrimEnd` | `s.Trim()`。両端から取り除く |
| `PadLeft` `PadRight` | 足りない空白 `Lists.Repeat(" ", Math.Max(0, n - s.Chars().Count)).Join("")` を足す |
| `Parse` `TryParse` | `s.ToIntOrNull()`、`s.ToFloatOrNull()` など |
| `Convert` | 数は `(int)x`、文字列は `s.ToIntOrNull()` など |
| `StringBuilder` | `List<string>` と `Join` |
| `ToString` | `$"{x}"` |
| `Equals` | `==` |
| `CompareTo` | 数と `enum` は `<`、文字列は `OrderBy` |
| `GetHashCode` | 要らない。比べられるものは、そのままキーになる |
| `GetType` | `union` と `switch` |
| `Write` | 1 行を作ってから `Console.WriteLine` |
| `MathF` | `Math` |
| `Atan` | `Math.Atan2(x, 1)` |
| `Asin` | `float` の `x` で `Math.Atan2(x, Math.Sqrt(1 - x * x))` |
| `Acos` | `float` の `x` で `Math.Atan2(Math.Sqrt(1 - x * x), x)` |
| `Log2` `Log10` | `Math.Log(x) / Math.Log(2)`、`Math.Log(x) / Math.Log(10)` |
| `Truncate` | `(int)x`。型は `int` に変わり、`int` に入らない数は端の数になる |
| `Shared` | `new Random { Seed = 1 }` をフィールドに持つ |
| `Array` `IEnumerable` `IList` `ICollection` `IReadOnlyList` `Span` `LinkedList` | `List<T>` |
| `Stack` | `List<T>` の `Add` と `RemoveAt(xs.Count - 1)` |
| `PriorityQueue` | `List<T>` と `MinByOrNull` |
| `IDictionary` `SortedDictionary` | `Dictionary<K, V>` |
| `ISet` `SortedSet` | `HashSet<T>` |
| `KeyValuePair` `Tuple` | `record struct` |
| `Nullable` | `T?` |
| `Action` `EventHandler` | 起きたことをデータで返す |
| `Predicate` | `Func<T, bool>` |
| `Task` | どこまで進んだかをフィールドに持つ |
