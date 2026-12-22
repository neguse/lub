# TinyC# の言語仕様

TinyC# は C# 15 の一部だけを受け入れる言語である。TinyC# が受け入れたプログラムは C# のコンパイラでも通り、同じ動きをする。この文書に書いてある形だけが書ける。書いていない形は、どれも error になる。

3 つの文書で 1 組になっている。

- この文書: 書けるもの全部と、その意味。
- [C# 規格との対応](csharp-standard.md): C# 規格 (`third_party/csharpstandard`) の見出し全部に、入るか入らないかと、この文書のどこに書いてあるかを付けたもの。
- [Roslyn との対応](roslyn.md): C# のコンパイラが持つ一覧 (`SyntaxKind`、言語機能、変換、演算の種類) の項目全部に、同じ印を付けたもの。規格にまだ載っていない新しい機能は、こちらで分かる。

対応の 2 つの文書に抜けがないことと、印が本当であることは `scripts/tcs-spec.sh` が調べる。一覧は規格の文書と C# のコンパイラ自身から取り出す。規格の節は、「入る」なら受け入れる例が、「入らない」なら error にする例が、その節の番号を付けて `tests/tcs/standard` にあることを確かめる。C# のコンパイラの一覧の項目は、「入る」なら受け入れる例に、「入らない」なら error にする例だけに、実際に出てくることを確かめる。

## 1. 規則

何を入れるかは 3 つの規則で決まる。

1. 同じ仕事の書き方は 1 つにする。
2. 書き方の候補が 2 つあれば、そこだけ読んで意味が決まるほうを残す。
3. 迷ったら入れない。

結果として、code を読む人は次のことを、その場所だけを読んで知ることができる。

| 読んで分かること | 書き方 |
| --- | --- |
| 何が変わるか | 変わるのは `class` のフィールドと、`List` や `Dictionary` の中身だけ。`record struct`、`union`、`enum`、文字列は変わらない |
| 何が呼ばれるか | 1 つの型の中で 1 つの名前のメソッドは 1 つ。種類の違いは `enum` か `union` を `switch` で全部書く。相手の型を知らない側は `interface` を通して呼ぶ |
| 有るか無いか | 無いことがあるのは `T?` と書いた所だけ。`is { } x` か `??` で取り出す |
| いつ動くか | 書いた順に、その場で動く。フィールドを読むだけの所と、計算をする所 (`()` が付く) が見分けられる |
| 何が残るか | フレームをまたいで残るのはデータだけ。ラムダ式は引数に渡すだけで、どこにもしまえない |
| 失敗したら | 戻り値の `T?` か `union` に書いてある。`throw` は bug で止めるためだけにある |

C# と違う答えを出すことはない。TinyC# の規則が C# の規則より小さい所では、C# と同じ答えを出すか、error にするかのどちらかになる。

## 2. 文法

記法は C# 規格の 6.2.2 と同じである。右の列は、C# 規格の節と、Roslyn の `SyntaxKind` である。

文、式、型、パターンの入れ子は深さ 200 まで、`$"…"` の `{ }` は深さ 100 までである。`a + b + c` のように左へ続くものも、1 つごとに深さが 1 増える。それより深ければ error である。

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

### 2.5 式

優先順位は上ほど強く、C# 規格の 12.4.2 と同じである。同じ行の中は左から結び付く。`? :` と `??` だけは右から結び付く。`F(a < b, c > (d))` のように `<` が 2 通りに読める所は、C# と同じ決まりで 1 つに決まる (規格 6.2.5)。この例の `<b, c>` は型引数である。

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

`is` の後ろには `cases` か `single` を、`switch` の中には `pattern` を書く。名前を受けるパターン (`Hit h`、`{ } x`、`var n`) は `or` で並べられない。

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

- ファイルは UTF-8 である。先頭の BOM は読み飛ばす。行の終わりは LF か CR LF、空白はスペースとタブである (規格 6.3.2、6.3.4)。
- 行の終わりのほかの CR、タブのほかの制御文字、U+0085、U+2028、U+2029 は、注釈と文字列の中にも書けない。C# はこれらの多くを行の終わりとして読む。
- 注釈は `//` と `/* */` (6.3.3)。`///` も注釈である。ライブラリの宣言の `///` からは文書を作る。
- `#` で始まる行はない (6.5)。
- 名前は英字、数字、`_` で 255 文字まで書き、数字で始めない (6.4.3)。大文字と小文字は別の文字である。.NET は 1023 byte より長い名前を持てず、C# は書いた名前から、それより長い名前を作る。`__` を含む名前は、C# のコンパイラのために取ってあるので使えない。`@` の付いた名前、英字以外の文字はない。
- 名前に使えないのは、C# の keyword (6.4.4) と、`and` `or` `not` `when` `with` `where` `var` `record` `union` `required` `partial` `yield` `await` `async` `dynamic` `nameof` `extension` `scoped` `global` である。C# はこれらの多くを場所によっては名前として読む。`_` は名前ではない。
- 型と型引数の名前は、小文字の英字だけでは書けない。C# はそういう名前を、将来の keyword のために取っておく。言語が名前で知っている `Exception` `Enum` `Func` も使えない。
- 名前 `from` のすぐ後ろに `with` は書けない。C# は query と読む。別の名前にする。
- 整数は `12` `1_000` `0xFF`、後ろに `L` を付けると `long` になる。`L` のない整数は `int` に、`L` のある整数は `long` に入らなければ error である。C# は `uint` や `ulong` として読む。すぐ前に `-` を付けた `-2147483648` は `int`、`-9223372036854775808L` は `long` に入る。`0b101` はない。
- 小数は `1.5` `1e9` `1.5e-3` が `double`、`f` を付けた `1.5f` `2f` が `float` である。表せる範囲より大きければ error、0 に近すぎれば 0 になる。
- 文字は `'a'`。UTF-16 の 1 単位に入る文字だけを書ける (`'👍'` は error)。型は 5.7 に書く。
- 文字列は `"…"` と `"""…"""`。`"…"` は 1 行で書く。エスケープは `\\` `\"` `\'` `\0` `\n` `\r` `\t` `\uXXXX` `\UXXXXXXXX` である。`\uD83D` のような、文字ではない番号は error である。`"👍"` か `"\U0001F44D"` と書く。
- `"""` の間は、エスケープなしでそのまま読む。開くのも閉じるのも、ちょうど 3 つの `"` である。間に `"""` を含むものは書けない。
  - 1 行で書くときは、間に 1 文字以上を書く。`"` で始めることも、`"` で終えることもできない。
  - 何行かに分けるときは、開く `"""` の後ろと、閉じる `"""` の前には何も書かず、間に 1 行以上を書く。間の行は、閉じる `"""` の前と同じ空白で始め、その空白は C# と同じく取られる。同じ空白で始まらない行は error である。空白だけの行は、途中で終わってもよい。最後の行の終わりは入らない。ほかの行の終わりは、ファイルにあるまま (LF か CR LF) 入る。
- `$"…"` は 1 行で書く。`{` と `}` の文字は `{{` と `}}` と書く。`{ }` の中に `? :` を書くときは `( )` で囲む。形式は `:` のすぐ後ろに、空白なしで `}` まで書く。

keyword と記号は次のものだけを使う。

| 種類 | 使うもの |
| --- | --- |
| keyword | `bool` `break` `byte` `case` `class` `const` `continue` `default` `double` `else` `enum` `false` `float` `for` `foreach` `if` `in` `int` `interface` `is` `long` `namespace` `new` `null` `operator` `public` `readonly` `return` `static` `string` `struct` `switch` `this` `throw` `true` `using` `void` `while` |
| contextual keyword | `not` `or` `record` `required` `union` `var` `with` `_` |
| ライブラリのファイル ([18 章](#18-ライブラリのファイルだけに書けるもの)) だけの keyword | `internal` `partial` `where` |
| 記号 | `{` `}` `[` `]` `(` `)` `.` `,` `:` `;` `+` `-` `*` `/` `%` `&` `\|` `^` `!` `~` `=` `<` `>` `?` `??` `=>` `..` `&&` `\|\|` `==` `!=` `<=` `>=` `<<` `>>` `>>>` `++` `--` `+=` `-=` `*=` `/=` `%=` `&=` `\|=` `^=` `<<=` `>>=` `>>>=` |

## 4. ファイルと名前

### 4.1 名前空間と型

- プログラムは、渡されたファイル全部で 1 つである。ファイルと型の並ぶ順に意味はない。
- 名前空間は 1 語で、1 ファイルに 1 つまで書ける。書かないファイルの型は、名前空間の外に置かれる。名前空間を前に付けて名前を呼ぶ書き方 (`Cave.World`) はない。
- 名前空間と型を同じ名前にはできない。`System` と `Microsoft` は .NET が使っているので、どちらの名前にもできない。ゲームは、ライブラリの名前空間に型を足せない。
- 同じ名前空間に、同じ名前の型は 1 つである。型引数の数だけが違う同じ名前の型もない。
- `using` には、プログラムかライブラリにある名前空間を書く。標準ライブラリの名前空間 `TinySystem` は、書かなくても `using` してあるのと同じに見える。`using System;` のような .NET の名前空間は書かない。
- 型の名前は、C# と同じ順に探す (7.8)。自分の名前空間、名前空間の外、`using` した名前空間の順で、先に見つかったものに決まる。`using` した名前空間の 2 つに同じ名前があり、その名前を使えば error である。だから、自分の名前空間の型は、同じ名前のライブラリの型より先に選ばれる。
- ライブラリのファイルからゲームの型は見えない ([18 章](#18-ライブラリのファイルだけに書けるもの))。ゲームが `Key` や `Random` という型を作っても、ライブラリの中の `Key` と `Random` の意味は変わらない。
- 見せる範囲は 2 つである。`public` を付けたメンバーはどこからでも、付けないメンバーは同じ型の中からだけ見える (7.5)。型の宣言に `public` は付けない。型はプログラムのどこからでも見える。`enum` の名前、`record struct` の部品、`interface` のメソッドは、書かなくても見える。

### 4.2 メソッドの中の名前

- メソッドの中の名前は、局所変数と引数、型引数、その型のメンバー、型の順に探す (12.8.4)。先に見つかったものに決まり、使い方が合わなくても次は探さない。`Box<int>.Make()` の `Box` も、その型に、型引数の数が同じメソッド `Box<T>` があれば、メソッドに決まって error になる。
- 局所変数の範囲は、宣言のある block の全体である (7.7)。宣言より前と、宣言の右の式の中では、読めない。同じ名前のフィールドがあっても、フィールドにはならずに error になる。
- 局所変数と引数の名前は、範囲の重なるほかの局所変数や引数と同じにできない (7.3)。内側の block が先に書いてあっても同じである。並んだ別の block でなら、同じ名前を使える。ラムダ式の引数と、ラムダ式の中のパターンの変数は、外の変数を隠せる。
- 局所変数と引数は、フィールドを隠せる。隠れたフィールドは `this.x` と書く。
- 1 つの `switch` 文の節は、全部で 1 つの block である。2 つの節で同じ名前の局所変数は宣言できず、ほかの節の局所変数は使えない。`case` の中のパターンの変数の範囲はその節だけで、節ごとに同じ名前を使える。`switch` 式では、範囲は行ごとである。
- 条件や式の中のパターンの変数の範囲は、C# と同じである。`if` の条件、宣言、代入、呼び出し、`return`、`switch` 文の `( )` に書いた変数は、その文のある block の全体で、文の後ろでも見える。`while`、`for`、`foreach` の `( )` に書いた変数は、そのループの中だけである。`{ }` のない `if` やループの中身に書いた変数は、その 1 文の中だけである。
- ループの名前は、変数とは別に数える。範囲はループのある block で、範囲の重なるほかのループと同じ名前にはできない。
- 型引数の名前は、その型の名前、メンバー、メソッドの引数、局所変数と同じにできない。メソッドの型引数は、型の型引数とも同じにできない。
- 変数、引数、フィールド、部品の名前が、その型の名前と同じ (`Kind Kind`) とき、`Kind.Bat` の `Kind` は、変数としても型としても読める (12.8.7.2)。型を `var` と書いた変数の、右の式の中ではできない。
- `static` のメンバーは型の名前で (`Cave.Make()`)、そうでないメンバーはオブジェクトか値で (`cave.Step()`) 使う。同じ型の中では、どちらも名前だけで使える。`static` のメソッドの中に `this` はなく、`static` でないメンバーは名前だけでは使えない。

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
| タプル `(int Low, int High)` | 変わらない | 戻り値、局所変数、呼び出しの `< >` と、そこに書く `List<…>` や `…?` の中だけ | 8.3.11 |
| `Func<A, R>` | なし | 引数の型だけ | 8.2.8 |
| `List<T>` `Dictionary<K, V>` などの標準ライブラリの型 | 中身が変わる | どこでも | 規格になし |
| `void` | なし | メソッドの戻り値だけ | 15.6.11 |

使える型はこれで全部である。`sbyte` `short` `ushort` `uint` `ulong` `decimal` `char` `nint` `nuint` `object` `dynamic`、配列、ポインター、ほかの `delegate` はない。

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
- `T?` のままでは、中身を使えない。フィールドを読むこと、`T` のメソッドを呼ぶこと、計算、`<` は error である。呼べるのは、`this T? x` と書いた拡張メソッドだけである。`x != null` と調べた後でも同じである。C# はオブジェクトのときだけ、調べた後の使用を通す。
- できるのは、`x is { } v`、`x is not { } v`、`x ?? y`、`x == null`、`x != null`、`x == y`、`switch` にかけること、渡すこと、しまうことである。
- `x ?? y` は、`x` が `null` なら `y`、そうでなければ `x` の中身である (12.18)。型は、`y` が中身の型 `T` に自動で変わる (10 章) なら `T`、`y` が `T?` なら `T?`、`T` が `y` の型に自動で変わるなら `y` の型である。どれでもなければ error である。`b ?? 7` は、`b` が `byte?` なら `byte` になる。`x ?? null` は何も変えないので error である。
- `T?` でないものに `== null`、`is { }`、`??` を書けば error である。
- `T??` はない。型引数 `T` に `?` は付けられず、`T?` を返すライブラリのメソッドに、要素が `T?` の `List` は渡せない (`xs` が `List<int?>` のときの `xs.FirstOrNull(…)`)。
- `T?` が別の `U?` に自動で変わることはない。`int?` を `long?` の所に、`Bat?` を `IActor?` の所に置けば error である。

### 5.4 `string`

- 変わらない文字の並びである。中を見るのは、標準ライブラリの `Chars()` (文字ごとの文字列の `List`)、`Utf8()` (バイトの `List`)、UTF-8 のバイト数で数えた位置を使う `ByteAt(i)` や `Slice(i, n)` を通す ([19 章](#19-標準ライブラリ))。`s.Length`、`s[i]`、`foreach` で文字を回すことはない。C# の `Length` は UTF-16 の単位で数え、`"👍".Length` は 2 になる。
- 組み立てるのは `$"…"` だけである。`+` でつなぐことはない。

### 5.5 タプル

- メソッドの結果をいくつか一度に返すためにある。フィールド、引数、`record struct` とほかのタプルの部品、`union` のケースの型には書けない。置いておく組には `record struct` で名前を付ける。
- 型には部品の名前を必ず書く。`r.Low` で読むか、`var (low, high) = Range(xs);` でばらす。ばらせるのはタプルだけで、名前か `_` を部品の数だけ並べる。部品への代入はない。
- `(a, b)` の式から型を決めるとき、部品に名前はない。ばらして受けるか、名前のある型の所に置く。C# は変数の名前を部品の名前にする。
- 部品は、名前ではなく順番で対応する。
- `==`、キー、表示はない。
- `List<(int Low, int High)>` のように `List` の `< >` に書けるのは、戻り値と局所変数の型だけである。ほかの入れ物や、プログラムに書いた型の `< >` には書けない。型引数 `T` はタプルにもなり、呼び出しの `< >` には書ける (`Same<(int Low, int High)>(range)`)。

### 5.6 `Func`

- 引数の型にだけ書ける。`Func<R>` から `Func<A, B, C, D, R>` まで、受け取る値は 4 つまでである。
- できるのは、呼ぶこと、ラムダ式の中で呼ぶこと、別のメソッドの `Func` の引数にそのまま渡すことである。変数、フィールド、`List` には入れられず、戻り値にもできない。型引数 `T` が `Func` になることもない。
- 新しく渡すのはラムダ式だけである。メソッドの名前をそのまま渡す書き方はない。`xs.Where(x => IsNear(x))` と書く。

### 5.7 `'a'`

`'a'` は、その文字の番号 (Unicode のコードポイント) を表す定数である。書けるのは次の所だけである。

- 置く所の型が `int` `long` `float` `double` かその `T?` である所。`List<int>` の `[ ]` の中も同じである。`byte` の所には `(byte)'a'` と書く。
- 計算と比較の左右、`(byte)'a'` などの数への変換。計算では `int` になる。
- `? :` の片側、`??` の右、`switch` 式の行で、ほかの側か行が `int` `long` `float` `double` である所 (`isBat ? 1 : 'a'`)。
- `int` と `long` とその `T?` にかけた `switch` のパターン。

それ以外の、C# で型が `char` のままになる所 (`var c = 'a';`、`$"{'a'}"`、`Repeat('a', 3)`、`x ? 'a' : 'b'`) では error である。

## 6. 型の宣言

### 6.1 `class`

- 変わるものである。フィールドとメソッドだけを持つ。変数にはオブジェクトへの参照が入り、`==` は同じオブジェクトかを見る。
- フィールドには、初期値か `required` のどちらかを書く (15.5)。`required` のフィールドは `new` で必ず値を入れる。1 行に 1 つ書く。
- `class Bat : IActor` と書けば、`interface` を実装する。違うものならいくつ書いてもよい。`IBox<int>` と `IBox<string>` は違うものだが、クラスの型引数の付いた `IBox<T>` の隣には、別の `IBox` を書けない (19.6.3)。クラスを継承することはない。
- `interface` のメソッドごとに、名前と、`?` まで含めた引数の型、戻り値の型が同じ `public` のメソッドを書く (19.6.5)。`static` ではいけない。引数の名前は違ってよい。タプルを返すなら部品の名前も同じにする。2 つの `interface` に同じメソッドがあれば、1 つのメソッドが両方になる。
- コンストラクタ、プロパティ、インデクサー、イベント、デストラクタ、型の中の型、演算子はない。作るときに手順が要るなら、`static` のメソッドを書く。

### 6.2 `static class`

- `static` のフィールド、`const`、`static` のメソッドだけを持つ。オブジェクトは作れず、変数や `List` などの型にも書けない。
- 拡張メソッドはここに書く。

### 6.3 `record struct`

- 部品でできた値である。`record struct Cell(int X, int Y);` と、部品を並べて宣言する。部品はその型のメンバーで、どこからでも読める。部品への代入はない。部品の違う値が要れば `c with { X = 3 }` と書く。
- `==`、キー、表示は、部品から自動で決まる (14 章)。
- 部品には既定値を書ける。決まりはメソッドの引数と同じである (7.2)。ただし、既定値の中では、その型の `const` も型の名前を付けて読む (`Cell.Top`)。
- 中には、`const` と `static readonly` のフィールド、メソッド、演算子を書ける。
- 値の中に、自分をそのまま含めることはできない。`T?`、ほかの `record struct`、型引数を通しても同じである。`List`、クラス、`union` を通せば含められる。
- 部品の型が `Held<A>` のように型引数の付いた `record struct` か `union` なら、`< >` の中に書いた型も、その値が持たなくても部品と同じに数える。`record struct A(Held<A?> Next);` は書けない。.NET が読み込めないからである。`Held<A>` のように、自分だけを書くのはよい。
- 1 つの値が持てる値は 4096 個までである。中の `record struct` とタプルと `?` も 1 つずつ数え、その中も数える。`List`、クラス、`union` の中は数えない。
- 部品のない値 `record struct Title();` も書ける。

### 6.4 `union`

- 並べた型 (ケース) のどれか 1 つである。`union Scene(Title, Run, Result);`。
- ケースは 2 つ以上で、互いに違う型でなければならない。C# が区別しないものは、同じ型に数える。オブジェクトの型に付く `?` と、タプルの部品の名前である (`List<Bat>` と `List<Bat?>`)。`T?`、`interface`、タプル、`Func` はケースにできない。別の `union` はケースにできる。型引数 `T` をケースにしたときは、当てはめた型でこの決まりを調べる。
- ケースの値は、そのまま `union` の要る所に置ける。取り出すのは `is` と `switch` である。
- 自分自身を含む `union` (木) も書ける。
- 中には、`const` と `static readonly` のフィールド、メソッドを書ける。

### 6.5 `enum`

- 名前の一覧である。番号は書けず、整数との変換も、`+` や `++` もない。全部の名前は `Enum.GetValues<Kind>()` で取れる。
- 名前どうしは `==` のほか、`<` などで比べられる。順は書いた順である。
- メソッドを足すには、拡張メソッドを書く。

### 6.6 `interface`

- メソッドの名前と型だけの約束である。`class` が実装する。中身のあるメソッド、フィールド、`static` のメンバーはない。別の `interface` を継ぐこともない。
- メソッドは型引数を持てず、引数に既定値を書けない。
- 変数、フィールド、`List` に入れられる。値から、後ろのクラスが何かを問う `is` はない。種類を問いたいなら `union` にする。
- 使うのは、呼ぶ側が相手の型を知らないときである。種類の名前を並べて書けるなら `union` にする。

### 6.7 型引数

- `class`、`record struct`、`union`、`interface` と、`static` でもそうでなくても、メソッドは、型引数を持てる (15.2.3)。`static class` と `enum` と `interface` のメソッドは持てない。型引数どうしの名前は違わなければならない。
- 型引数 `T` の値にできるのは、しまう、渡す、返すこと、ケースが `T` の `union` へ変えることと取り出すことだけである。`==`、`$"{x}"`、`is`、メソッドの呼び出しはできない。要るものは、ラムダ式か `interface` で受け取る。`where` はない。
- 型引数のある型は、`static` と `const` のフィールドを持てない。
- 使った型ごとに別の code ができる。型引数がどこまでも深くなる再帰 (`F<T>` が `F<List<T>>` を呼ぶ) は error である。

## 7. メンバー

### 7.1 フィールド

| 書き方 | 意味 |
| --- | --- |
| `public int Hp = 3;` | オブジェクトごとの変数。初期値がいる |
| `public required Vec2 At;` | オブジェクトごとの変数。`new` で必ず入れる |
| `static int score = 0;` | プログラムに 1 つの変数。ゲームの状態 |
| `const int Lives = 3;` | 定数。数、`bool`、`string`、`enum` |
| `static readonly Vec2 Up = new Vec2(0, 1);` | 定数。`const` にできない型 |

- `const` にできる型に `static readonly` と書けば error である。`readonly` は `static` にだけ付く。`static readonly` への代入はない。
- `static readonly` がオブジェクトや `List` を持つとき、入れ替わらないだけで、中は変わる。
- 初期値はデータだけである。書けるのは次のものと、それを組み合わせたものである。
  - リテラル、`null`、`const`、`enum` の名前、文字列の `const` だけを `{ }` に入れた `$"…"`。
  - 値だけでできた `static readonly` と、その部品 (`Up.X`)。値だけでできた型とは、数、`bool`、`string`、`enum` と、それだけでできた `record struct`、`union`、`T?` である。
  - `new`、`[ ]`、`with`。
  - 数と `bool` の計算と変換、`enum` の大小、`==` と `!=` (文字列、`enum`、`record struct`、`T?` どうしも)、`? :`。`throw` は書けない。
  - ライブラリが `[Initial]` ([18 章](#18-ライブラリのファイルだけに書けるもの)) を付けたメソッドと演算子。計算だけをするもので、`Math`、`Lists.Repeat`、`Grid<T>.Make`、エンジンの `Vec2` `Vec3` `Vec4` `Quat` `Mat4` `Color` `MathUtil` がそうである (`new Vec3(1, 2, 3).Normalize()`、`Color.Hex(0xEDC782)`)。
- だから、プログラムのメソッドの呼び出し、プログラムに書いた演算子、`static readonly` でない `static` フィールドを読むこと、同じオブジェクトのフィールドを読むこと、`static readonly` が持つオブジェクトの中を読むことは error である。定数どうしが互いを読むことも error である。
- 同じ型の `static readonly` を読むなら、読まれるほうを上に書く。下にあるものを読めば error である。型 A の `static` が型 B の `static readonly` を読み、B の `static` も A の `static readonly` を読むなら、どちらも error である。間にほかの型があっても同じである。C# はこのとき、まだ入っていない値を 0 や `null` として読む。
- こうすると、初期値がいつ入るかで結果は変わらない。

### 7.2 メソッド

- 1 つの型の中で、1 つの名前のメンバーは 1 つである。同じ名前で引数の違うメソッドはなく、フィールドや部品とメソッドを同じ名前にすることも、メンバーを型と同じ名前にすることもできない。`enum` の名前どうしも違わなければならない。
- 引数は値で渡す。`ref` `out` `in` `params` はない。
- 引数の既定値は、引数の型に自動で変わる定数 (12 章) か `null` で、既定値のある引数は後ろに並べる (15.6.2)。省いた引数には既定値が入る。型が `union` かその `?` の引数の既定値は、`null` だけである。
- 中身は `{ }` か `=> 式;` である。戻り値のないメソッドの `=>` に書けるのは、値を返さない呼び出しと `throw` だけである。
- C# が自分で付ける名前は使えない (15.3.10)。C# は、型の名前より先にメンバーの名前を探すので (12.8.4)、型の名前にも使えない。

| どこで | 使えない名前 |
| --- | --- |
| どのメンバーでも (`enum` の名前のほか) | `ToString` `Equals` `GetHashCode` `GetType` `ReferenceEquals` `MemberwiseClone` `Finalize` と、`get_` `set_` `op_` で始まる名前 |
| `record struct` のメンバー | ほかに `Deconstruct` `PrintMembers` `Clone` |
| `union` のメンバー | ほかに `Value` |
| 型と型引数 | ここまでの行のどの名前も |
| タプルの部品 | `ToString` `Equals` `GetHashCode` `CompareTo` `Deconstruct` `Rest` と、`Item1` のように `Item` に数字の付いた名前。部品どうしの名前は違わなければならない |

- `Main` という名前のメソッドは、17 章の入口だけである。

### 7.3 拡張メソッド

- `static class` に書き、最初の引数に `this` を付ける (15.6.10)。最初の引数の型は、型引数そのもの (`this T x`) にはできない。
- `a.F(…)` は、`a` の型に `F` というメンバーがあればそれになる。見えないメンバーでも、フィールドでも、引数が合わなくても、拡張メソッドは探さず、呼べなければ error である。
- `a` の型に `F` がなければ、拡張メソッドを、型の名前と同じ順に探す (12.8.10.3)。`a` の型が最初の引数に合うものが初めて見つかった所に、合うものがちょうど 1 つあれば、それに決まる。2 つあれば error である。
- 最初の引数に合うのは、同じ型、`List<T>` のように型引数を当てはめて同じになる型、`a` のクラスが実装した `interface` である。`int` は `long` にも `int?` にも合わない。C# と同じに、クラス、`interface`、`string`、`Func` の型に付く `?` は、探すときには区別しない。`Bat` は `this Bat? bat` に合う。`Bat?` で見つかったものが `this Bat bat` なら、それに決まって error になる。
- 普通のメソッドとして `Kinds.Name(kind)` と呼んでもよい。
- .NET の型がもともと持つメソッドの名前は、その型の拡張メソッドに使えない。C# では、拡張メソッドより .NET のメソッドが先に選ばれるからである。`string?` のように、オブジェクトの型に `?` を付けても同じである。標準ライブラリの `Contains` などは、.NET のものと同じ答えになるように作ってある。

| 最初の引数の型 | 使えない名前 |
| --- | --- |
| `string` | `Clone` `CompareTo` `Contains` `CopyTo` `EndsWith` `EnumerateRunes` `GetEnumerator` `GetPinnableReference` `GetTypeCode` `IndexOf` `IndexOfAny` `Insert` `IsNormalized` `LastIndexOf` `LastIndexOfAny` `Normalize` `PadLeft` `PadRight` `Remove` `Replace` `ReplaceLineEndings` `Split` `StartsWith` `Substring` `ToCharArray` `ToLower` `ToLowerInvariant` `ToLowerOrdinal` `ToUpper` `ToUpperInvariant` `ToUpperOrdinal` `Trim` `TrimEnd` `TrimStart` `TryCopyTo` |
| 数、`bool` | `CompareTo` `GetTypeCode` `TryFormat` |
| `enum` | `CompareTo` `GetTypeCode` `HasFlag` |
| 数、`bool`、`enum`、`record struct`、`union` の `T?` | `GetValueOrDefault` |
| `Func` | `BeginInvoke` `Clone` `DynamicInvoke` `EndInvoke` `GetInvocationList` `GetObjectData` `Invoke` |
| 標準ライブラリの型 | `GetEnumerator` `Storage`、`Dictionary` には `Add` も |

### 7.4 演算子

- `record struct` の中に、`+` `-` `*` `/` `%` と、前に付く `-` を書ける (15.10)。引数の少なくとも 1 つは、その型である。引数に既定値は書けない。
- 同じ記号でも、左右の型の組が違えばいくつも書ける。使った所では、左の型と右の型に書いてある演算子のうち、左右が引数の型に自動で変わる (10 章) ものを数える。ちょうど 1 つでなければ error である。C# は、いくつもあれば最も近いものを選ぶ。
- 書いた演算子の左右に、それだけでは型の決まらない `null`、`[ ]`、`a ? 1 : null` は書けない。C# は、引数の型に合わせて読むことがある。変数に受けてから書く。
- `a += b` にも使える。結果が `a` の型に自動で変わらなければ error である。

## 8. 文

- 局所変数は、必ず値を入れて宣言する。`var` は右の式から型を決める。右の型に `?` がなければ、変数の型にも付かない。後から `null` を入れるなら `Bat? bat = …` と書く。`[ ]`、`null`、`union` に入れるときなど、右から決まらないときは型を書く。
- 代入の左に書けるのは、局所変数、引数、オブジェクトのフィールド、`static` フィールド、`xs[i]`、`map[key]`、`grid[x, y]` である。値の部品 (`v.X = 3`)、`this`、`const`、`static readonly` には代入できない。
- 代入は、左の中の式 (`xs[i]` の `xs` と `i`、`e.Hp` の `e`)、右の式、書き込みの順に動く。`i` が範囲の中かは、書き込むときに調べる。
- `x += y;` は、`x` を読み、`y` を計算し、結果を `x` に書く (12.24.5)。`x` の中の式は 1 度だけ計算する。`y` は、ずらす演算子のほかは、`x` の型に自動で変わるものに限る。`int` の `n += 1.5f;` は error である。`byte` の `b += 1;` は、結果の下の 8 ビットを `b` に戻す。
- `x++;` は `x += 1;` と、`x--;` は `x -= 1;` と同じで、`x` は数である。
- 代入と `++` `--` は文で、値を持たない。
- 値を返すメソッドを呼んで、結果を使わないときは `_ = F();` と書く。何も書かなければ error である。`_ =` の右には、型の決まる式を書く。
- `if` と `while` と `for` の条件は `bool` である。
- `foreach` で回せるのは `List` だけである。`Dictionary` は `map.Pairs()`、`HashSet` と `Queue` は `Items()` を回す。変数の型は `var` と書く。要素がタプルなら `var (key, value)` と書いてばらせる。回す変数には代入できない。
- `foreach` は、回す `List` を始めに 1 度だけ計算する。次の要素に進むときに `List` の長さが始めと違えば、bug として止まる。要素を入れ替えることと、長さを変えてすぐに抜けることはできる。
- ループの前に `名前:` を付け、`break 名前;` `continue 名前;` で外側のループを指せる。名前はループにだけ付けられ、名前の付いたループは、`if` などの中身に `{ }` なしでは置けない。
- `switch` 文の `break;` は、その `switch` を抜ける。
- 値を返すメソッドの `return` には値を書き、返さないメソッドの `return` には書かない。
- 来ることのない文、使わない変数、使わない引数、使わないループの名前は、あってもよい。
- `throw new Exception(文字列);` は bug を止める。ほかの例外の型はなく、捕まえる方法もない。

## 9. 式

- 演算の対象は左から、書いた順に計算する (12.4.1)。`a.F(b)` は `a`、`b` の順である。引数は、名前を付けて渡しても、書いた順に計算する (12.6.2.3)。
- `record struct` と `union` のメソッドを、代入できるフィールドに対して呼ぶとき、引数を計算してメソッドが終わるまでの間に、そのフィールドが別の値になるかもしれなければ error である。先に局所変数に入れて、`var pos = S.Pos;`、`pos.Move()` と書く。C# では、メソッドの `this` は呼んだフィールドそのもので (12.8.14)、途中でフィールドが変われば `this` も変わる。
  - フィールドは、`static` のものも、オブジェクトのものも、名前だけで書いたものも同じである。どのオブジェクトのフィールドかは区別しない。
  - 「かもしれない」には、引数とメソッドが呼ぶものを、その先まで全部数える。メソッド、演算子、引数に書いたラムダ式が呼ぶもの、`interface` のメソッドなら、それを実装したすべてのクラスのものである。外から受け取った `Func` を引数の中で使えば、それは何でもするものとして数える。変わった後で `this` を読むかは問わない。
  - C# も写しに対して呼ぶところには、この決まりはない。局所変数、引数、`static readonly`、`xs[i]`、値の部品 (`S.Pair.At.Move()`) である。拡張メソッド、演算子、`with` も、始めに値を受け取るので同じである。
- `&&` `||` `??` `? :` `switch` 式は、要る側だけを計算する。
- 名前を付けた引数は、付けない引数の後ろに書く。どの引数にも、値は 1 度だけ渡す。
- `new C { … }` はオブジェクトを作る。初期値を入れ、そのあと書いた順に `{ }` の中を入れる。入れるフィールドがなくても `{ }` を書く。入れられるのは、そこから見える、`static` でないフィールドで、1 つに 1 度だけである。
- `new V(…)` は `record struct` の値を作る。引数の書き方はメソッドの呼び出しと同じで、既定値のある部品は省ける。部品があるのに 1 つも書かないことはできない。C# はそのとき、既定値を書いた部品まで 0 にする。
- `v with { X = 1 }` は `record struct` の写しを作る。`v`、`{ }` の中を書いた順、の順に計算する。同じ部品は 1 度だけ書ける。クラスには書けない。`( )` に入れただけの名前 (`(v)`、`(a.B)`) のすぐ後ろに `with` は書けない。C# は型の変換と読む。
- `[a, .. b]` は `List`、`HashSet`、`Dictionary`、`Queue` を作る。どれを作るかは、置く所の型で決まる。だから、`[ ]` のすぐ後ろに `.` は書けない。要素は左から計算する。`..` に続けるのは `List` だけで、`HashSet` と `Queue` は `.Items()`、`Dictionary` は `.Pairs()` を付ける。中身を取り出すのは、`List` を作るときは最後の `..` までを計算し終えたとき、ほかの入れ物を作るときはその番が来たときである (C# と同じ)。`Dictionary` の要素は `(キー, 値)` で、同じキーが 2 つあれば後の値になる。`Queue` は `[]` だけを書ける。`union` の所に `[ ]` は置けない。`List` の変数に受けてから置く。
- 新しいオブジェクトを作る場所は、クラスの `new`、`[ ]`、`$"…"`、`List` や文字列を返すメソッドである。
- ラムダ式は引数にだけ書ける。中身は式 1 つで、引数に型は書かない。引数の数は `Func` と同じで、互いに違う名前にする。外の変数を読めるが、変えられない。`record struct` と `union` のメソッドの中のラムダ式は、`this` とその部品、その型の `static` でないメソッドを使えない。C# も error にする。
- `throw` は、`??` の右、`? :` の両側、`switch` 式の `=>` の右、メソッドの `=>` の右に書ける。

### 9.1 演算子の表

`数` は、左右を次の種類にそろえてから計算する。`double` があれば `double`、なければ `float`、なければ `long`、なければ `int` である (12.4.7)。`byte` どうしの計算も `int` になる。

| 演算子 | 左右 | 結果 |
| --- | --- | --- |
| `+` `-` `*` `/` `%` | 数 | そろえた種類 |
| `<` `<=` `>` `>=` | 数、同じ `enum` | `bool` |
| `==` `!=` | 数どうし、`bool` どうし、`string` どうし、同じ `enum`、同じ `record struct`、同じクラス、同じ `interface`、クラスとその `interface`。片方がそれらの `T?` なら、もう片方は `T?` に自動で変わるもの (10 章)。数では、`T?` の `T` も左右でそろえるので、`int?` を `long?` や `1.5` と比べられる | `bool` |
| `&` `\|` `^` | 整数 (`byte` `int` `long`)、`bool` | そろえた種類、`bool` |
| `<<` `>>` `>>>` | 左は整数、右は `int` か `byte` | 左の種類 (`byte` は `int`) |
| `&&` `\|\|` | `bool` | `bool` |
| 前の `-` | 数 | その種類 (`byte` は `int`)。前の `+` はない |
| `~` | 整数 | その種類 (`byte` は `int`) |
| `!` | `bool` | `bool` |
| 書いた演算子 | 7.4 | 書いた型 |

## 10. 変換

値を別の型の所 (宣言、代入、引数、`return`、フィールド、部品、`[ ]` の要素) に置くとき、自動で変わるのは次のものだけである。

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
| `T?` でないもので、上のどれかで `T` になるもの → `T?` | 10.2.6、10.6 |
| 部品が同じ数で、同じ順番の部品がどれも変わるタプル → タプル | 10.2.13 |
| `[ ]` → 入れ物 | 規格になし |
| ラムダ式 → `Func` の引数 | 10.7 |

- `union` へは、ケースの型そのものだけが変わる。`union Value(long, string)` に `3` は入らず、`3L` は入る。C# は `3` も入れる。
- `List<Bat>` は `List<IActor>` にも `List<Bat?>` にもならない。型引数の違う型は、別の型である。タプルの部品の名前だけが違う型引数も、違う型に数える。
- `null` は型を持たず、`T?` の所にだけ置ける。
- 書いて変えるのは、数どうしの `(int)x` だけである (10.3.2)。`T?` には書けない。

## 11. 型の推論

いくつかの型から 1 つを決める所は、C# の手順 (12.6.3) のうち、次のものだけを使う。定数が `byte` に入ることと、`null` と `'a'` は、型を決める手がかりにならない。

- 型引数を書かない呼び出し: 引数の型から集める。引数の型がそのまま `T` に当たれば「ここから変換できる型」、`List<T>` などの中に当たれば「ちょうどこの型」である。引数に書いた `[ ]` は、要素が 1 つずつ「ここから変換できる型」になる。ラムダ式は、引数の型が決まりしだい 1 度だけ読み、中身の型を結果の `T` に足す。中身が `[ ]` なら、足すものはない。`T` を決めるのは、読めるラムダ式を全部読んだ後である。
  - 「ちょうどこの型」があれば、それに決まる。2 つの違う型があるか、ほかの型がそれに変換できなければ error である。
  - なければ、集めた型のうち、ほかの全部から変換できる型が 1 つならそれに決まる。
  - 決まらない型引数が残れば error である。型引数を全部書けば、集めずに決まる。
  - `T` がオブジェクトか `string` の `T?` に決まり、その `?` が変数、フィールド、部品の値だけから来ているなら error である。`Twice<Bat?>(bat)` と型引数を書く。C# は、前の code から値があると分かる所では、`T` からこの `?` を外す。メソッドや `xs[i]` の結果、`null`、`List<Bat?>` から来た `?` なら、書かなくてよい。
  - クラスを `IBox<T>` の引数に渡せば、クラスが実装した `IBox<int>` から決まる。`IBox` を 2 つ実装したクラスからは決まらない。
- `? :` (12.21): 両側が同じ型ならその型、数どうしなら 9.1 でそろえた種類、片方からもう片方へだけ変換できるなら変換先の型になる。片方が `[ ]` なら、もう片方の型になる。それで決まらなければ、置く所の型になる。片方が `null` のときも、置く所の型で決まる。だから `var x = a ? 1 : null;` は error で、`int? x = a ? 1 : null;` と書く。C# は、`null` でない側がオブジェクトなら `var` でも通す。
- `switch` 式 (12.12): 行の型から、上と同じ手順で 1 つに決める。決まらなければ、置く所の型になる。
- 1 つに決まった型が、置く所の型と違うときは、決まった型の値を作ってから変換する。
- `? :` と `switch` 式を `union` の `T?` の所に置くとき、片方が `null` で、もう片方が `string` かオブジェクトか、それらをケースに持つ `union` なら error である。`if` で分けて書く。C# はこの `null` を、「無い」ではなく、中身が `null` の `union` にする。
- `throw` の側は数えない。

## 12. 定数と流れ

- 定数は、リテラル、`const`、`enum` の名前と、それだけを使った `( )`、演算子、`? :`、数への変換、文字列の `const` だけを `{ }` に入れた `$"…"` である。計算は C# の規則のままである (12.26)。
- 定数どうしの整数の計算があふれるか、0 で割るか、最も小さい数を -1 で割れば error である。数の型に入らない定数の変換 (`(byte)300`、`(int)1e10`) も error である。小数の計算は error にならず、無限大や NaN になる。
- 戻り値のあるメソッドは、どの道も `return` か `throw` で終わる (13.2)。条件が定数の `if` は、両方に行けるものとして読む。終わらないループと読むのは、抜ける `break` のない `while (true)` だけである。C# が通して TinyC# が error にするものはあるが、逆はない。
- `switch` 文は、`default` がなければ、全部のケースが書いてあっても、後ろに抜ける道があるものとして読む。C# は、`bool` や `null` の行のある `T?` では、抜ける道がないと読むことがある。値を返すなら `switch` 式にする。
- パターンの変数は、パターンが合った道と、代入した後の道でだけ読める (9.4)。代入はどこでもできる。合った道は次のように決まる。
  - `x is P v` が `true` の側と、`x is not P v` が `false` の側。`!` で入れ替わる。
  - `a && b` の `true` の側では、`a` と `b` のどちらの変数も読める。`b` の中では、`a` が `true` の側にいる。`a || b` は、`true` と `false` を入れ替えて同じである。
  - `? :` では、条件の `true` の側と `false` の側に分かれる。`? :` の後ろで読めるのは、どちらの側を通っても合っているときだけで、結果が `true` か `false` かは見ない。`c ? x is { } v : false` は `c && x is { } v` と書く。
  - `if`、`while`、`for` の後ろでは、そこへ来るどの道でも合っているか代入しているときだけ読める。`return`、`throw`、`break`、`continue` で抜けた道は数えない。
  - ほかの文の中で問うた変数は、合わなければ `throw` で抜けるとき (`var a = x is { } v ? 1 : throw new Exception("…");`) だけ、その文の後ろでも読める。
  - 来ることのない文の中でも、来るものとして同じように調べる。C# はそこを調べないが、近くにラムダ式があると調べることがある。

## 13. パターンと `switch`

- `x is Hit h` は、`union` か `union` の `T?` に書ける。`Hit` は、その `union` のケースでなければならない。`T?` が `null` なら、どのケースにも合わない。ほかの型に、型を問う `is` は書けない。値は `==` で比べる。
- `switch` にかけられるのは、`byte` `int` `long`、`bool`、`string`、`enum`、`union`、それらの `T?`、それらを部品にしたタプルである。その場で並べるときは `switch ((a, b))`、`(a, b) switch { … }` と書く。かけた式は、始めに 1 度だけ計算する。
- パターンの値は、かけたものの型に自動で変わる (10 章) 定数である。名前は 4.2 の順に探し、`const` かケースの型に決まる。
- 行は上から順に試す。`or` の片方でも合えば合う。
- `switch` は、式でも文でも、全部の場合を書く (11.4)。足りなければ error である。残りをまとめるには、式では `_ =>`、文では最後の節に `default:` を書く。文で `case _:` とは書かない。全部の場合を書ける型は、`bool`、`enum`、`union` と、それらの `T?` (`null` も書く) と、それらを並べたものである。
- 前の行が全部受けていて、届かない行は error である (11.3)。全部の名前を書いた後の `_` も、`or` で並べたものの 1 つだけが届かないときも同じである。名前を足したとき、直す場所が error で分かる。
- `switch` 文の節は、終わりまで進んではならない。`break;` `return` `throw` `continue` か、終わらないループで終わる。
- 条件で分けるときは、`if` と `? :` を書く。`< 3` や `and`、`when` はない。

## 14. 等しさ、キー、順序、表示

| 型 | `==` | キー | 並べ替え | `$"{x}"` |
| --- | --- | --- | --- | --- |
| 数 | 値 | できる | 大きさ | 値 |
| `bool` | 値 | できる | `false` が先 | `True` `False` |
| `string` | 中身 | できる | 文字の番号の順 | 中身 |
| `enum` | 名前 | できる | 書いた順 | 名前 |
| `record struct` | 全部の部品が等しい。部品がどれも `==` か、キーになること | 部品がどれもキーになること | できない | `Cell { X = 1, Y = 2 }`。部品がどれも表示できること |
| `union` | できない | ケースがどれもキーになること | できない | できない |
| クラス、`interface` | 同じオブジェクト | 同じオブジェクト | できない | できない |
| `T?` | 両方無いか、中身が等しい | 中身がキーになること | できない | できない |
| `List` などの入れ物、`Func`、タプル | できない | できない | できない | できない |

- 「キー」は、`Dictionary` のキー、`HashSet` の要素、`Contains` で探すものにできることである。「並べ替え」は、`OrderBy` などの `key` にできることである。
- `$"…"` の形式は、`float` と `double` の `F`、整数の `D` と `X` である。後ろの数は省けず、0 から 99 である。`{x:F2}` は小数点以下 2 桁、`{n:D3}` は 3 桁になるまで 0 で埋め、`{n:X2}` は 16 進の大文字である。負の数の `X` は、`int` なら 8 桁、`long` なら 16 桁の 2 の補数になる。`F` は、小数の正確な値を最も近い数に丸め、ちょうど真ん中なら偶数の側にする (`{2.5:F0}` は `2`)。
- 小数の表示は、読み戻すと同じ値になる最も短い書き方である。整数の部分が `double` で 17 桁、`float` で 9 桁を超えるときと、0.0001 より小さいときは、`1E+17` `1.5E-05` のように書く。`-0` は `-0`、ほかは `NaN` `Infinity` `-Infinity` である。どの国の設定でも変わらない。
- 部品のない値は `Title { }` と表示する。部品の文字列は、`"` を付けずにそのまま出る。
- 値の中の小数が NaN のとき、値どうしは等しい。`NaN == NaN` は `false` である。`0` と `-0` は、どちらでも等しい。どれも C# と同じである。

## 15. 動き

- 整数の計算は、あふれたら折り返す。整数を 0 で割ることと、最も小さい数を -1 で割ることは、`/` でも `%` でも bug である。小数は 0 で割っても止まらない。`%` の結果の符号は、左と同じである。
- 小数から整数への変換は、0 の側へ切り捨てる。範囲の外なら端の数、NaN なら 0 になる。`byte` へも同じである。整数から狭い整数への変換は、下のビットを取る。整数から小数へと、`double` から `float` への変換は、最も近い値になる。
- `float` どうしの計算は `float` の、`double` を含む計算は `double` の精度で、1 つずつ丸める。
- ずらす量は、`int` では下の 5 ビット、`long` では下の 6 ビットを使う。`>>` は符号のビットで、`>>>` は 0 で埋める。
- `List` の範囲の外を読み書きすること、`Dictionary` に無いキーを読むことは bug である。
- bug が起きると、いまのフレームのメソッドをそこで打ち切り、理由の文字列と場所をエンジンに渡す。途中まで変えた状態は戻らない。
- 使わなくなったメモリは、自動で片付く。
- 呼び出しが深くなりすぎても止まる。どの深さで止まるかは、動かし方によって違う。

動かし方は 3 つある。tcs VM、C、.NET で、どれでも結果は同じである。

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

- ゲームは、エンジンの `IGame` を実装したクラスである。

```csharp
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

- 始まるときは、`static` の初期値を全部作り、入口のクラスのオブジェクトを `new Game { }` と同じに作り、`Init` を 1 回呼ぶ。その後は、フレームごとに `Frame` を呼ぶ。入口のクラスは `required` のフィールドを持てない。
- 初期値を作る途中で止まれば (0 で割ったときなど)、ゲームは始まらず、`Init` も `Frame` も呼ばれない。
- `IGame` を実装したクラスがいくつもあるときは、動かすときに名前で選ぶ。
- エンジンを使わないプログラムの入口は `static void Main()` である (7.1.2)。型引数のないクラスか `static class` に、プログラムで 1 つだけ書く。.NET で動かすと、`static` の初期値は `Main` の前ではなく、初めて使うときに作られる。結果が変わるのは、作る途中で止まるときだけである。

## 18. ライブラリのファイルだけに書けるもの

標準ライブラリ、エンジンの宣言、C で書いた拡張の宣言 (`*.ref.cs`) には、ほかに次の形を書ける。ゲームのファイルに書けば error である。

| 形 | 使い道 | 規格 | SyntaxKind |
| --- | --- | --- | --- |
| `internal` の型とメンバー | ライブラリの中だけで使うもの。ゲームのファイルからは見えない | 7.5.2 | `ClassDeclaration`、`MethodDeclaration` |
| `partial` の型と、中身のない `partial` のメソッド | C で書いた関数の宣言。.NET 用の中身は、TinyC# でない別のファイルに書く | 15.2.7、15.6.9 | `MethodDeclaration` |
| 数の種類だけが違う同じ名前のメソッド | `Math.Max`、`Sum`。渡した数が全部入る、最も狭い種類のものに決まる | 12.6.4 | `MethodDeclaration` |
| `where T : struct` と `where T : class` | `T?` を返すメソッドを、値とオブジェクトのために 2 つ書く。呼ぶ側からは 1 つに見える | 15.2.5 | `TypeParameterConstraintClause`、`StructConstraint`、`ClassConstraint` |
| `enum` の番号 | C の側の番号と合わせる。整数のリテラルで書き、前に `-` を付けてもよい。書かない名前は、前の名前の次の番号になる | 20.4 | `EqualsValueClause` |
| 引数の型の `Func<…>?` | 渡さなくてもよい関数 | 8.9.3 | `NullableType` |
| `[Initial]` | メソッドか演算子の前に書けば、それを初期値 (7.1) の中で使える。`class` か `record struct` の前に書けば、その型のメソッドと演算子の全部。定数でない `static` を読まず、何も変えないものにだけ付ける。ほかの属性はない | 23.3 | `AttributeList`、`Attribute` |
| `namespace` の後ろの `using` | ゲームの型を見ずに名前を探す | 7.8、14.6.3 | `FileScopedNamespaceDeclaration`、`UsingDirective` |

2 章の文法は、ライブラリのファイルでは次の所が変わる。

```antlr
file         : namespace? using* type_declaration* ;
class        : initial? 'internal'? 'partial'? 'class' name type_parameters? (':' named_type (',' named_type)*)? constraint* '{' (field | method | partial_method)* '}' ;
static_class : initial? 'internal'? 'static' 'partial'? 'class' name '{' (field | method | extension | partial_method | partial_extension)* '}' ;
value        : initial? 'internal'? 'partial'? 'record' 'struct' name type_parameters? '(' parameters? ')' constraint* (';' | '{' (constant | method | operator | partial_method)* '}') ;
union        : 'internal'? 'partial'? 'union' name type_parameters? '(' type (',' type)+ ')' constraint* (';' | '{' (constant | method | partial_method)* '}') ;
enum         : 'internal'? 'enum' name '{' enum_member (',' enum_member)* ','? '}' ;
interface    : 'internal'? 'interface' name type_parameters? constraint* '{' signature* '}' ;
enum_member  : name ('=' '-'? integer)? ;
constraint   : 'where' name ':' ('struct' | 'class') ;
initial      : '[' 'Initial' ']' ;

field     : access? 'static'? type name '=' initial_value ';'
          | access 'required' type name ';'
          | constant ;
constant  : access? 'const' type name '=' expression ';'
          | access? 'static' 'readonly' type name '=' initial_value ';' ;
method    : initial? access? 'static'? method_head constraint* body ;
extension : initial? access? 'static' extension_head constraint* body ;
operator  : initial? 'public' 'static' operator_head body ;
partial_method    : initial? access 'static'? 'partial' method_head constraint* ';' ;
partial_extension : initial? access 'static' 'partial' extension_head constraint* ';' ;
access    : 'public' | 'internal' ;
```

- `using` は `namespace` の後ろに書く。C# は、そこに書いた `using` の名前空間を、名前空間の外より先に探す。TinyC# は、自分の名前空間、`using` した名前空間の順に探し、名前空間の外は見ない。`TinySystem` も、使うなら `using` に書く。
- `namespace` のないライブラリのファイルは、ゲームのファイルと同じに名前を探す。1 つのゲームが、自分だけの C の関数を宣言するときの形である。
- `partial_method` と `partial_extension` は `partial` の型の中に書く。`public` も `internal` もない、中身のないメソッドは、C# が黙って消すので書けない。
- `where` に書くのは、その宣言の型引数の名前である。1 つの型引数に `where` は 1 つまで書ける。

言語が名前で知っている型と、その特別な書き方は次のとおりである。

| 書き方 | 型 |
| --- | --- |
| `x[i]`、`x.Count`、`foreach`、`[ ]` | `List<T>` |
| `x[key]`、`x.Count`、`[ ]` | `Dictionary<K, V>` |
| `x.Count`、`[ ]` | `HashSet<T>`、`Queue<T>` |
| `x[i, j]` | `Grid<T>` |
| `throw new Exception(…)` | `Exception` |
| `Enum.GetValues<E>()` | `Enum` |
| `int.MaxValue` `int.MinValue` など | 数の型 |
| 引数の型 | `Func<…>` |

## 19. 標準ライブラリ

名前は、働きが C# と同じなら C# の名前、違うなら違う名前にしてある。見つからないかもしれないものは `…OrNull` で終わり、`T?` を返す。どのメソッドも、その場で動く。後から動く LINQ はない。

文字列の中の位置は、UTF-8 で数えたバイト数である。先頭の文字の前が 0、最後の文字の後ろが `ByteCount()` になる。文字の途中を指す位置は bug である。

宣言は `src/tcs-system` にある。`FirstOrNull` `MinByOrNull` `MaxByOrNull` `GetOrNull` は、値のための `FindValue` と、オブジェクトのための `FindThing` に 1 つずつある。`Dictionary` の `Rehash` は、reload でキーの部品が変わったときに VM が呼ぶもので、ゲームが呼ぶ必要はない。ライブラリの中だけで使う型は、名前空間 `TinyInside` にあるので、ゲームの型と同じ名前でもぶつからない。

.NET の同じ名前のものと、設定や型によって答えが変わるものは、次のとおりに決まっている。

- 文字列の `StartsWith` `EndsWith` は、`==` や並べ替えと同じく、文字の番号で比べる。.NET はふつう、国と言語の決まりで比べる。`src/tcs-system/tcs-system.props` は、それを番号で比べる設定 (`InvariantGlobalization`) にする。
- `Math` の `float` のメソッドと `Math.PI` は、.NET の `MathF` のものである。.NET の `Math.Sqrt(2)`、`Math.PI`、`Math.Pow(x, y)`、`Math.Sin(x)` は `double` になる。
- `Sum` は、合計が `int` か `long` に入らなくなれば bug である。`+` のようには折り返さない。
- `Where` `Select` などのラムダ式が、いま回している `List` の要素の数を変えれば、`foreach` と同じく bug である。

| 型 | メソッド |
| --- | --- |
| `List<T>` | `Add` `Insert` `RemoveAt` `Clear` |
| `List<T>` の拡張 (`Lists`) | `Where` `Select` `Any` `All` `Count` `IndexOrNull` `FirstOrNull` `MinByOrNull` `MaxByOrNull` `Contains` `Remove` `Take` `Skip` `Sum` `OrderBy` `OrderByDescending` `Lists.Repeat` |
| `Dictionary<K, V>` | `GetOrNull` `ContainsKey` `Remove` `Clear` `Pairs` |
| `HashSet<T>` | `Add` `Contains` `Remove` `Clear` `Items` |
| `Queue<T>` | `Enqueue` `Dequeue` `Peek` `Clear` `Items` |
| `Grid<T>` | `Grid<T>.Make` `Has` `Width` `Height` |
| `string` の拡張 (`Texts`) | `Chars` `Utf8` `Contains` `StartsWith` `EndsWith` `Replace` `Trim` `ToLowerAscii` `ToUpperAscii` `SplitBy` `Cut` `ToIntOrNull` `ToLongOrNull` `ToFloatOrNull` `ToDoubleOrNull`。位置で見るもの: `ByteCount` `ByteAt` `CodeAt` `NextAt` `PreviousAt` `Slice` `IndexOrNull` `LastIndexOrNull`。`List<string>` の `Join`、`List<byte>` の `ToTextOrNull`、文字の番号から作る `Texts.CharOf` |
| `Math` | どの種類の数にも: `Abs` `Sign` `Min` `Max` `Clamp`。`float` と `double` に: `Sqrt` `Floor` `Ceiling` `Round`。`float` だけに: `Sin` `Cos` `Tan` `Atan2` `Pow` `Exp` `Log`、`PI` |
| `Bits` | `float` の 32 ビットを `int` で見る `OfFloat` と、その逆の `ToFloat`。`double` と `long` では `OfDouble` `ToDouble` |
| `Random` | `new Random { Seed = 1 }` で作る。`Next` `NextSingle` `NextDouble` `NextBits` `Pick`、フィールド `Seed` `Given` |
| `Console` | `WriteLine` |
| `Enum` | `Enum.GetValues<E>()` |
| 数の型 | `int` `long` `byte` の `MaxValue` `MinValue`。`float` `double` の `MaxValue` `MinValue` `PositiveInfinity` `NegativeInfinity` `NaN` と、メソッド `float.IsNaN(x)` `float.IsFinite(x)` |

## 20. C# から無くしたものと、その代わり

| C# の書き方 | TinyC# での書き方 | 無くした理由 |
| --- | --- | --- |
| `struct`、`readonly struct`、`record class` | `record struct` | 値の型を 1 つにする |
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
| `xs[^1]`、`xs[1..3]` | `xs[xs.Count - 1]`、`xs.Skip(1).Take(2)` | 列の中を指す書き方を 1 つにする |
| `char`、`s[i]`、`s.Length`、`foreach` で文字を回すこと | `s.Chars()`、`s.Utf8()`、位置で見る `s.ByteAt(i)` `s.Slice(i, n)` | UTF-16 の単位で数えない |
| `"hp " + hp`、`string.Format`、`ToString()` | `$"hp {hp}"` | 文字列の組み立て方を 1 つにする |
| `$"{x,5}"` | 足りない文字数だけ空白を足す: `$"{Lists.Repeat(" ", 5 - s.Chars().Count).Join("")}{s}"` | C# の幅は UTF-16 の単位で数える |
| `uint`、`short`、`ulong`、`decimal` など | `int` `long` `float` `double` `byte` | 用途ごとに 1 つにする |
| 後から動く LINQ、`IEnumerable`、query 式 | その場で動く `Where` `Select` など | 書いた順に動く |
| `yield`、`async`、`await`、`lock` | どこまで進んだかを持つフィールド | 途中で止まったメソッドは、直した code に運べない |
| `private`、`internal`、`protected`、`file`、型の `public` | メンバーの `public` か、何も付けないか | 見せる範囲を 2 つにする |
| `default`、初期値のない変数やフィールド | 初期値か `required` | 書いていない 0 がなくなる |
| 型の別名 `using X = …;`、`using static` | `record struct X(…);`、型の名前を書く | 名前が何を指すかを 1 つにする |
| 名前空間や型を付けた名前、型の中の型 | ほかと違う 1 語の名前 | 型の名前を引くだけで決まる |
| `switch` の `< 3` `and` `when`、`is` に書く値 | `if` と `? :`、`==` | 条件で分ける書き方を 1 つにする |
| `case 1: case 2:` | `case 1 or 2:` | 並べ方を 1 つにする |
| `do`、`goto`、`checked`、`unsafe`、`fixed`、`stackalloc` | `while`、名前の付いた `break` | 要る仕事がない |
| `typeof`、`nameof`、`sizeof`、`as`、`is` でクラスを問うこと | `union` | 型を値として持たない |
| 属性、`#if`、`#region`、`#pragma` | `const bool` と `if` | 3 つの動かし方で同じ code を動かす |
| `x++` を式として使うこと、`a = b = c` | 文を分ける | 代入は文だけにする |
| `new()`、`new[] { … }`、`new List<int> { … }` | 型を書いた `new`、`[ ]` | 作り方を 1 つにする |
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
| `Max` `MaxBy` | `xs.MaxByOrNull(x => …)` |
| `Min` `MinBy` | `xs.MinByOrNull(x => …)` |
| `Average` | `xs.Sum(x => …) / xs.Count` |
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
| `TrimStart` `TrimEnd` | `s.Trim()` |
| `PadLeft` `PadRight` | 足りない空白 `Lists.Repeat(" ", n).Join("")` を足す |
| `Parse` `TryParse` | `s.ToIntOrNull()`、`s.ToFloatOrNull()` など |
| `Convert` | 数は `(int)x`、文字列は `s.ToIntOrNull()` など |
| `StringBuilder` | `List<string>` と `Join` |
| `ToString` | `$"{x}"` |
| `Equals` | `==` |
| `CompareTo` | `<`、`OrderBy` |
| `GetHashCode` | 要らない。比べられるものは、そのままキーになる |
| `GetType` | `union` と `switch` |
| `Write` | 1 行を作ってから `Console.WriteLine` |
| `MathF` | `Math` |
| `Atan` | `Math.Atan2(x, 1)` |
| `Asin` | `Math.Atan2(x, Math.Sqrt(1 - x * x))` |
| `Acos` | `Math.Atan2(Math.Sqrt(1 - x * x), x)` |
| `Log2` `Log10` | `Math.Log(x) / Math.Log(2)`、`Math.Log(x) / Math.Log(10)` |
| `Truncate` | `(int)x` |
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
