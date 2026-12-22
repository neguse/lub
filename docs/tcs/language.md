# TinyC# の言語仕様

TinyC# は C# 15 の一部だけを受け入れる言語である。TinyC# が受け入れたプログラムは C# のコンパイラでも通り、同じ動きをする。この文書に書いてある形だけが書ける。書いていない形は、どれも error になる。

3 つの文書で 1 組になっている。

- この文書: 書けるもの全部と、その意味。
- [C# 規格との対応](csharp-standard.md): C# 規格 (`third_party/csharpstandard`) の見出し全部に、入るか入らないかと、この文書のどこに書いてあるかを付けたもの。
- [Roslyn との対応](roslyn.md): C# のコンパイラが持つ一覧 (`SyntaxKind`、言語機能、変換、演算の種類) の項目全部に、同じ印を付けたもの。規格にまだ載っていない新しい機能は、こちらで分かる。

対応の 2 つの文書に抜けがないことと、印が本当であることは `scripts/tcs-spec.sh` が調べる。一覧は規格の文書と C# のコンパイラ自身から取り出し、「入る」と書いた形は受け入れる例 (`tests/tcs/accept`) に、「入らない」と書いた形は error にする例 (`tests/tcs/refuse`) に、実際に出てくることを確かめる。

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
method    : 'public'? 'static'? signature_head body ;
extension : 'public'? 'static' (type | 'void') name type_parameters? '(' 'this' parameter (',' parameter)* ')' body ;
operator  : 'public' 'static' type 'operator' ('+' | '-' | '*' | '/' | '%') '(' parameters ')' body ;
signature : signature_head ';' ;
signature_head : (type | 'void') name type_parameters? '(' parameters? ')' ;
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
named_type : name type_arguments? ;
tuple_type : '(' type name (',' type name)+ ')' ;
```

`bool` `byte` `int` `long` `float` `double` `string` は `named_type` として読む。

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
          | place '=' expression ';'
          | place ('+=' | '-=' | '*=' | '/=' | '%=' | '&=' | '|=' | '^=' | '<<=' | '>>=' | '>>>=') expression ';'
          | place ('++' | '--') ';'
          | '_' '=' expression ';'
          | call ';'
          | 'if' '(' expression ')' embedded ('else' embedded)?
          | 'switch' '(' expression ')' '{' section+ '}'
          | loop
          | 'break' name? ';'
          | 'continue' name? ';'
          | 'return' expression? ';'
          | throw ';' ;
section   : ('case' pattern | 'default') ':' statement+ ;
loop      : 'while' '(' expression ')' embedded
          | 'for' '(' ('var' | type) name '=' expression ';' expression ';' step ')' embedded
          | 'foreach' '(' 'var' (name | '(' designation (',' designation)+ ')') 'in' expression ')' embedded ;
step      : place assignment_operator expression | place ('++' | '--') | call ;
place     : name | expression '.' name | expression '[' expression (',' expression)? ']' ;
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
relational : shift (('<' | '>' | '<=' | '>=') shift | 'is' question | 'is' 'not' single)* ;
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
interpolated_string : '$"' (text | '{' expression (':' format)? '}')* '"' ;
format     : ('F' | 'D' | 'X') digit+ ;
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
question : single | named_type ('or' named_type)+ ;
single   : named_type name? | '{' '}' name ;
pattern  : alternative ('or' alternative)* ;
alternative
         : question
         | value_pattern
         | '_'
         | 'var' name
         | '(' pattern (',' pattern)+ ')' ;
value_pattern : '-'? integer | character | string | 'true' | 'false' | 'null' | name | name '.' name ;
```

`question` は `is` の後ろにも `switch` の中にも書ける。残りは `switch` の中だけに書ける。名前を受けるパターン (`Hit h`、`{ } x`、`var n`) は `or` で並べられない。

`is not` の後ろに書くのは 1 つだけである。`x is not A or B` は error で、`x is not A && x is not B` と書く。C# はこれを「`A` でないか、または `B`」と読む。

| 形 | 規格 | SyntaxKind |
| --- | --- | --- |
| `Hit` | 11.2.8 | `TypePattern`、`ConstantPattern` |
| `Hit h` | 11.2.2 | `DeclarationPattern`、`SingleVariableDesignation` |
| `{ } x` | 11.2.6 | `RecursivePattern`、`PropertyPatternClause` |
| `a or b` | 11.2.10 | `OrPattern` |
| 値 | 11.2.3 | `ConstantPattern` |
| `_` | 11.2.7 | `DiscardPattern`、`DiscardDesignation` |
| `var n` | 11.2.4 | `VarPattern` |
| `(a, b)` | 11.2.5 | `RecursivePattern`、`PositionalPatternClause`、`Subpattern` |

## 3. 字句

- ファイルは UTF-8 である。先頭の BOM は読み飛ばす。行の終わりは LF か CR LF、空白はスペースとタブである (規格 6.3.2、6.3.4)。
- 注釈は `//` と `/* */` (6.3.3)。`///` も注釈である。ライブラリの宣言の `///` からは文書を作る。
- `#` で始まる行はない (6.5)。
- 名前は英字、数字、`_` で書き、数字で始めない (6.4.3)。`@` の付いた名前、英字以外の文字はない。
- 名前に使えないのは、C# の keyword (6.4.4) と、`and` `or` `not` `when` `with` `where` `var` `record` `union` `required` `partial` `yield` `await` `async` `dynamic` `nameof` `extension` `scoped` `global` である。C# はこれらの多くを場所によっては名前として読む。型の名前には、ほかの contextual keyword と、言語が名前で知っている `Exception` `Enum` `Func` も使えない。`_` は名前ではない。
- 整数は `12` `1_000` `0xFF`、後ろに `L` を付けると `long` になる。`L` のない整数は `int` に入らなければ error である。C# は `uint` や `long` として読む。`-2147483648` は `int`、`-9223372036854775808L` は `long` に入る。
- 小数は `1.5` `1e9` `1.5e-3` が `double`、`f` を付けた `1.5f` `2f` が `float` である。
- 文字は `'a'`。型は 5.7 に書く。
- 文字列は `"…"` と `"""…"""`。`"…"` の中のエスケープは `\\` `\"` `\'` `\0` `\n` `\r` `\t` `\uXXXX` `\UXXXXXXXX` である。`"""` は、C# と同じく、閉じる `"""` の前の空白を各行から取る。
- `$"…"` は 1 行で書く。`{` と `}` の文字は `{{` と `}}` と書く。

keyword と記号は次のものだけを使う。

| 種類 | 使うもの |
| --- | --- |
| keyword | `bool` `break` `byte` `case` `class` `const` `continue` `default` `double` `else` `enum` `false` `float` `for` `foreach` `if` `in` `int` `interface` `is` `long` `namespace` `new` `null` `operator` `public` `readonly` `return` `static` `string` `struct` `switch` `this` `throw` `true` `using` `void` `while` |
| contextual keyword | `not` `or` `record` `required` `union` `var` `with` `_` |
| 記号 | `{` `}` `[` `]` `(` `)` `.` `,` `:` `;` `+` `-` `*` `/` `%` `&` `\|` `^` `!` `~` `=` `<` `>` `?` `??` `=>` `..` `&&` `\|\|` `==` `!=` `<=` `>=` `<<` `>>` `>>>` `++` `--` `+=` `-=` `*=` `/=` `%=` `&=` `\|=` `^=` `<<=` `>>=` `>>>=` |

## 4. ファイルと名前

- プログラムは、渡されたファイル全部で 1 つである。ファイルと型の並ぶ順に意味はない。
- 名前空間は 1 語で、1 ファイルに 1 つまで書ける。書かないファイルの型は、名前空間の外に置かれる。名前空間や型を前に付けて名前を呼ぶ書き方 (`Cave.World`) はない。
- 同じ名前空間に、同じ名前の型は 1 つである。型引数の数だけが違う同じ名前の型もない。
- 標準ライブラリの名前空間 `TinySystem` は、`using` を書かなくても見える。
- 型の名前は、C# と同じ順に探す (7.8)。自分の名前空間、名前空間の外、`using` した名前空間の順で、先に見つかったものに決まる。`using` した名前空間の 2 つに同じ名前があり、その名前を使えば error である。ゲームの型は、同じ名前のライブラリの型より先に選ばれる。
- メソッドの中の名前は、局所変数と引数、型引数、その型のメンバー、型の順に探す (12.8.4)。
- 局所変数と引数の名前は、外側の block にある局所変数や引数と同じにできない。並んだ別の block でなら、同じ名前を使える (7.3)。ラムダ式の引数は外の変数を隠せる。局所変数と引数は、フィールドを隠せる。隠れたフィールドは `this.x` と書く。
- フィールドの名前がその型の名前と同じ (`Kind Kind`) とき、`Kind.Bat` の `Kind` は、フィールドとしても型としても読める (12.8.7.2)。
- パターンの変数が見える範囲は C# と同じである (7.7)。`if` の条件の中の変数は、その `if` の後ろの文でも見える。`while` と `for` の条件の中の変数は、そのループの中だけで見える。
- 見せる範囲は 2 つである。`public` を付けたメンバーはどこからでも、付けないメンバーは同じ型の中からだけ見える (7.5)。型の宣言に `public` は付けない。型はプログラムのどこからでも見える。`enum` の名前、`record struct` の部品、`interface` のメソッドは、書かなくても見える。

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
| タプル `(int Low, int High)` | 変わらない | 戻り値と、局所変数と、そこに現れる `List<…>` や `…?` の中だけ | 8.3.11 |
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
- `T?` のままでは、中身を使えない。フィールドを読むこと、メソッドを呼ぶこと、計算、`<` は error である。`x != null` と調べた後でも同じである。C# はオブジェクトのときだけ、調べた後の使用を通す。
- できるのは、`x is { } v`、`x is not { } v`、`x ?? y`、`x == null`、`x != null`、`x == y`、`switch` にかけること、渡すこと、しまうことである。
- `T?` でないものに `== null`、`is { }`、`??` を書けば error である。
- `T??` はない。型引数 `T` に `?` は付けられない。

### 5.4 `string`

- 変わらない文字の並びである。中を見るのは、標準ライブラリの `Chars()` (文字ごとの文字列の `List`)、`Utf8()` (バイトの `List`)、UTF-8 のバイト数で数えた位置を使う `ByteAt(i)` や `Slice(i, n)` を通す ([19 章](#19-標準ライブラリ))。`s.Length`、`s[i]`、`foreach` で文字を回すことはない。C# の `Length` は UTF-16 の単位で数え、`"👍".Length` は 2 になる。
- 組み立てるのは `$"…"` だけである。`+` でつなぐことはない。

### 5.5 タプル

- メソッドの結果をいくつか一度に返すためにある。フィールド、引数、部品、`union` のケースの型には書けない。置いておく組には `record struct` で名前を付ける。
- 型には部品の名前を必ず書く。`r.Low` で読むか、`var (low, high) = Range(xs);` でばらす。
- `(a, b)` の式から型を決めるとき、部品に名前はない。ばらして受ける。
- `==`、キー、表示はない。

### 5.6 `Func`

- 引数の型にだけ書ける。`Func<R>` から `Func<A, B, C, D, R>` まで、受け取る値は 4 つまでである。
- できるのは、呼ぶことと、別のメソッドの `Func` の引数にそのまま渡すことである。変数、フィールド、`List` には入れられず、戻り値にもできない。
- 渡すのはラムダ式だけである。メソッドの名前をそのまま渡す書き方はない。`xs.Where(x => IsNear(x))` と書く。

### 5.7 `'a'`

`'a'` は、その文字の番号 (Unicode のコードポイント) を表す定数である。`int` `long` `float` `double` が要る所と、数との比較や計算、`(byte)'a'` などの数への変換、`int` にかけた `switch` のパターンに書ける。それ以外の、型が `char` のままになる所 (`var c = 'a';`、`$"{'a'}"`、`List<int>` でない `[ ]`) では error である。

## 6. 型の宣言

### 6.1 `class`

- 変わるものである。フィールドとメソッドだけを持つ。変数にはオブジェクトへの参照が入り、`==` は同じオブジェクトかを見る。
- フィールドには、初期値か `required` のどちらかを書く (15.5)。`required` のフィールドは `new` で必ず値を入れる。1 行に 1 つ書く。
- `class Bat : IActor` と書けば、`interface` を実装する。いくつ書いてもよい。クラスを継承することはない。
- コンストラクタ、プロパティ、インデクサー、イベント、デストラクタ、型の中の型、演算子はない。作るときに手順が要るなら、`static` のメソッドを書く。

### 6.2 `static class`

- `static` のフィールド、`const`、`static` のメソッドだけを持つ。オブジェクトは作れない。
- 拡張メソッドはここに書く。

### 6.3 `record struct`

- 部品でできた値である。`record struct Cell(int X, int Y);` と、部品を並べて宣言する。部品はどこからでも読める。部品への代入はない。部品の違う値が要れば `c with { X = 3 }` と書く。
- `==`、キー、表示は、部品から自動で決まる (14 章)。
- 部品には既定値を書ける。既定値は定数か `null` である。
- 中には、`const` と `static readonly` のフィールド、メソッド、演算子を書ける。
- 値の中に、自分をそのまま含めることはできない。`List` か `union` を通せば含められる。
- 部品のない値 `record struct Title();` も書ける。

### 6.4 `union`

- 並べた型 (ケース) のどれか 1 つである。`union Scene(Title, Run, Result);`。
- ケースは 2 つ以上で、互いに違う型でなければならない。`T?`、`interface`、タプル、`Func` はケースにできない。別の `union` はケースにできる。
- ケースの値は、そのまま `union` の要る所に置ける。取り出すのは `is` と `switch` である。
- 自分自身を含む `union` (木) も書ける。
- 中には、`const` と `static readonly` のフィールド、メソッドを書ける。

### 6.5 `enum`

- 名前の一覧である。番号は書けず、整数との変換もない。全部の名前は `Enum.GetValues<Kind>()` で取れる。
- 名前どうしは `==` のほか、`<` などで比べられる。順は書いた順である。
- メソッドを足すには、拡張メソッドを書く。

### 6.6 `interface`

- メソッドの名前と型だけの約束である。`class` が実装する。中身のあるメソッド、フィールド、`static` のメンバーはない。別の `interface` を継ぐこともない。
- メソッドは型引数を持てず、引数に既定値を書けない。
- 変数、フィールド、`List` に入れられる。値から、後ろのクラスが何かを問う `is` はない。種類を問いたいなら `union` にする。
- 使うのは、呼ぶ側が相手の型を知らないときである。種類の名前を並べて書けるなら `union` にする。

### 6.7 型引数

- `class`、`record struct`、`union`、`interface`、`static` でないメソッドも含むメソッドは、型引数を持てる (15.2.3)。`static class` と `enum` は持てない。
- 型引数 `T` の値にできるのは、しまう、渡す、返すことだけである。`==`、`$"{x}"`、メソッドの呼び出しはできない。要るものは、ラムダ式か `interface` で受け取る。`where` はない。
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

- `const` にできる型に `static readonly` と書けば error である。`readonly` は `static` にだけ付く。
- `static readonly` がオブジェクトや `List` を持つとき、入れ替わらないだけで、中は変わる。
- 初期値はデータだけである。書けるのは、リテラル、`const`、値だけでできた `static readonly`、`new`、`[ ]`、数と `bool` の計算、`? :`、初期値で使えると宣言されたライブラリのメソッド (`Lists.Repeat`、`Grid<T>.Make`、`Math` のメソッド) である。プログラムのメソッドの呼び出し、書いた演算子、状態を読むこと、`static readonly` が持つオブジェクトの中を読むことは error である。定数どうしが互いを読むことも error である。
- だから、初期値がいつ入るかで結果は変わらない。

### 7.2 メソッド

- 1 つの型の中で、1 つの名前のメソッドは 1 つである。フィールドとも同じ名前にできない。型と同じ名前にもできない。
- 引数は値で渡す。`ref` `out` `in` `params` はない。
- 引数の既定値は定数か `null` で、既定値のある引数は後ろに並べる (15.6.2)。
- 中身は `{ }` か `=> 式;` である。戻り値のないメソッドの `=>` に書けるのは、呼び出しだけである。
- C# が自分で付ける名前 (`ToString` `Equals` `GetHashCode` `GetType` `ReferenceEquals` `MemberwiseClone` `Finalize`、`record struct` の `Deconstruct` と `PrintMembers`、`union` の `Value`) は、メンバーの名前に使えない。

### 7.3 拡張メソッド

- `static class` に書き、最初の引数に `this` を付ける (15.6.10)。最初の引数の型は、型引数そのもの (`this T x`) にはできない。
- `a.F(…)` は、`a` の型に `F` があればそれになる。なければ拡張メソッドを、型の名前と同じ順に探す。先に見つかった所に、相手の型が合うものがちょうど 1 つあれば、それに決まる。2 つあれば error である。
- 型の `F` に引数が合わないとき、拡張メソッドは探さない。

### 7.4 演算子

- `record struct` の中に、`+` `-` `*` `/` `%` と、前に付く `-` を書ける (15.10)。引数の少なくとも 1 つは、その型である。
- 同じ記号でも、左右の型の組が違えばいくつも書ける。使った所の左右の型に合うものが、ちょうど 1 つでなければ error である。

## 8. 文

- 局所変数は、必ず値を入れて宣言する。`var` は右の式から型を決める。`[ ]`、`null`、`union` に入れるときなど、右から決まらないときは型を書く。
- 代入の左に書けるのは、変数、オブジェクトのフィールド、`static` フィールド、`xs[i]`、`map[key]`、`grid[x, y]` である。値の部品 (`v.X = 3`) は書けない。`this` にも代入できない。
- `x += y;` は `x = x + y;` と同じで、`x` の中の式は 1 度だけ計算する。`byte` の `b += 1;` は、C# と同じく結果を `byte` に戻す。
- 代入と `++` `--` は文で、値を持たない。
- 値を返すメソッドを呼んで、結果を使わないときは `_ = F();` と書く。何も書かなければ error である。
- `if` と `while` と `for` の条件は `bool` である。
- `foreach` で回せるのは `List` だけである。`Dictionary` は `map.Pairs()`、`HashSet` と `Queue` は `Items()` を回す。変数の型は `var` と書く。回す変数には代入できない。
- `foreach` の途中で `List` の長さが変われば、bug として止まる。要素を入れ替えることはできる。
- ループの前に `名前:` を付け、`break 名前;` `continue 名前;` で外側のループを指せる。名前はループにだけ付けられる。
- `switch` 文の `break;` は、その `switch` を抜ける。
- `return` の後ろなど、来ることのない文は、あってもよい。
- `throw new Exception(文字列);` は bug を止める。ほかの例外の型はなく、捕まえる方法もない。

## 9. 式

- 演算の対象は左から、書いた順に計算する (12.4.1)。引数は、名前を付けて渡しても、書いた順に計算する。
- `&&` `||` `??` `? :` `switch` 式は、要る側だけを計算する。
- 名前を付けた引数は、付けない引数の後ろに書く。
- `new C { … }` はオブジェクトを作る。初期値を入れ、そのあと書いた順に `{ }` の中を入れる。入れるフィールドがなくても `{ }` を書く。
- `new V(…)` は `record struct` の値を作る。既定値のある部品は省ける。部品があるのに 1 つも書かないことはできない。C# はそのとき、既定値を書いた部品まで 0 にする。
- `v with { X = 1 }` は `record struct` の写しを作る。クラスには書けない。
- `[a, .. b]` は `List`、`HashSet`、`Dictionary`、`Queue` を作る。どれを作るかは、置く所の型で決まる。`..` は `List` の中身を並べる。`Dictionary` の要素は `(キー, 値)` である。`Queue` は `[]` だけを書ける。
- 新しいオブジェクトを作る場所は、クラスの `new`、`[ ]`、`$"…"`、`List` や文字列を返すメソッドである。
- ラムダ式は引数にだけ書ける。中身は式 1 つで、引数に型は書かない。外の変数を読めるが、変えられない。`record struct` と `union` のメソッドの中のラムダ式は、`this` とその部品、その型の `static` でないメソッドを使えない。C# も error にする。
- `throw` は、`??` の右、`? :` の両側、`switch` 式の `=>` の右、メソッドの `=>` の右に書ける。

### 9.1 演算子の表

`数` は、左右を次の種類にそろえてから計算する。`double` があれば `double`、なければ `float`、なければ `long`、なければ `int` である (12.4.7)。`byte` どうしの計算も `int` になる。

| 演算子 | 左右 | 結果 |
| --- | --- | --- |
| `+` `-` `*` `/` `%` | 数 | そろえた種類 |
| `<` `<=` `>` `>=` | 数、同じ `enum` | `bool` |
| `==` `!=` | 数、`bool`、`string`、同じ `enum`、同じ `record struct`、クラス、`interface`、それらの `T?`、`T?` と `null` | `bool` |
| `&` `\|` `^` | 整数 (`byte` `int` `long`)、`bool` | そろえた種類、`bool` |
| `<<` `>>` `>>>` | 左は整数、右は `int` か `byte` | 左の種類 (`byte` は `int`) |
| `&&` `\|\|` | `bool` | `bool` |
| 前の `-` | 数 | その種類 (`byte` は `int`) |
| `~` | 整数 | その種類 (`byte` は `int`) |
| `!` | `bool` | `bool` |
| 書いた演算子 | 7.4 | 書いた型 |

## 10. 変換

自動で変わるのは次のものだけである。

| 変換 | 規格 |
| --- | --- |
| 同じ型 | 10.2.2 |
| 数が広いほうへ: `byte` → `int` → `long` → `float` → `double` | 10.2.3 |
| `byte` に入る `int` の定数 → `byte` | 10.2.11 |
| `null` → `T?` | 10.2.7 |
| ケースの型 → `union` | 規格になし |
| クラス → 実装した `interface` | 10.2.8 |
| 上のどれかで `T` になるもの → `T?` | 10.2.6、10.6 |
| 部品がどれも変わるタプル → タプル | 10.2.13 |
| `[ ]` → 入れ物 | 規格になし |
| ラムダ式 → `Func` の引数 | 10.7 |

- `union` へは、ケースの型そのものだけが変わる。`union Value(long, string)` に `3` は入らず、`3L` は入る。
- `List<Bat>` は `List<IActor>` にならない。
- 書いて変えるのは、数どうしの `(int)x` だけである (10.3.2)。

## 11. 型の推論

いくつかの型から 1 つを決める所は、C# と同じ手順で決める (12.6.3)。

- 型引数を書かない呼び出し: 引数の型から集める。引数の型がそのまま `T` に当たれば「ここから変換できる型」、`List<T>` などの中に当たれば「ちょうどこの型」である。ラムダ式は、引数の型が決まってから 1 度だけ読み、中身の型を結果の `T` に足す。集めた型のうち、ほかの全部から変換できる型が 1 つならそれに決まる。決まらなければ error である。
- `? :` (12.21): 両側が同じ型ならその型、片方からもう片方へだけ変換できるなら変換先の型になる。片方が `null` か `[ ]` なら、もう片方の型 (`null` なら `T?`) になる。決まらなければ、置く所の型になる。
- `switch` 式 (12.12): 行の型から、上と同じ手順で 1 つに決める。決まらなければ、置く所の型になる。
- `throw` の側は数えない。

## 12. 定数と流れ

- 定数の計算は C# の規則のままである (12.26)。定数どうしの計算があふれるか、0 で割れば error である。
- 戻り値のあるメソッドは、どの道も `return` か `throw` で終わる (13.2)。条件が定数の `if` は、両方に行けるものとして読む。終わらないループと読むのは `while (true)` だけである。
- `switch` 文は、`default` がなければ、全部のケースが書いてあっても、後ろに抜ける道があるものとして読む。C# も同じである。値を返すなら `switch` 式にする。
- パターンの変数は、パターンが合った道でだけ読める (9.4)。

## 13. パターンと `switch`

- `x is Hit h` は、`union` か `union` の `T?` に書ける。ほかの型に、型を問う `is` は書けない。値は `==` で比べる。
- `switch` にかけられるのは、`byte` `int` `long`、`bool`、`string`、`enum`、`union`、それらの `T?`、それらを `( , )` で並べたものである。
- `switch` は、式でも文でも、全部の場合を書く (11.4)。足りなければ error である。残りをまとめるには、式では `_ =>`、文では `default:` を書く。
- 前の行が全部受けていて、届かない行は error である (11.3)。全部の名前を書いた後の `_` も同じである。名前を足したとき、直す場所が error で分かる。
- `switch` 文の節は、終わりまで進んではならない。`break;` `return` `throw` `continue` のどれかで終わる。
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

- `$"…"` の形式は、`float` と `double` の `F`、整数の `D` と `X` である。`{x:F2}` は小数点以下 2 桁、`{n:D3}` は 3 桁になるまで 0 で埋め、`{n:X2}` は 16 進の大文字である。
- 小数の表示は、読み戻すと同じ値になる最も短い書き方である。どの国の設定でも変わらない。
- 値の中の小数が NaN のとき、値どうしは等しい。`NaN == NaN` は `false` である。どちらも C# と同じである。

## 15. 動き

- 整数の計算は、あふれたら折り返す。整数を 0 で割ることと、最も小さい数を -1 で割ることは bug である。
- 小数から整数への変換は、0 の側へ切り捨てる。範囲の外なら端の数、NaN なら 0 になる。`byte` へも同じである。整数から `byte` への変換は、下の 8 ビットを取る。
- ずらす量は、`int` では下の 5 ビット、`long` では下の 6 ビットを使う。
- `List` の範囲の外を読み書きすること、`Dictionary` に無いキーを読むことは bug である。
- bug が起きると、いまのフレームのメソッドをそこで打ち切り、理由の文字列と場所をエンジンに渡す。途中まで変えた状態は戻らない。
- 使わなくなったメモリは、自動で片付く。

動かし方は 3 つある。tcs VM、C、.NET で、どれでも結果は同じである。

## 16. hot reload で残るもの

code を直して保存すると、動いているゲームの状態を残したまま、新しい code に入れ替わる。何が残るかは、名前で決まる。

続けられるときは、再起動せずに続ける。直す前と違う値になったものは、どこの何が何になったかを log に出す。再起動するのは、続けるための値がどこにもないときだけで、そのときは理由を出す。

| 状態 | 直した後 |
| --- | --- |
| メソッド、ラムダ式、`const`、値だけでできた `static readonly` | 新しいものになる |
| そのほかの `static` フィールド | いまの値のまま。`=` の右か型を直したものと、初期値でそれを読むものは、初期値に戻る |
| オブジェクト | 同じオブジェクトのまま。フィールドはいまの値、増えたフィールドは初期値になる。増えたフィールドが `required` なら再起動する |
| `record struct` | 部品はいまの値。増えた部品は既定値、なければ再起動する |
| `enum` | 名前で対応を取る。順は変わってよい。使っている名前を消すと、その値は新しい `enum` の最初の名前になる |
| `union` | ケースの型の名前で対応を取る。順は変わってよい。使っているケースを消すと、それを持つフィールドが初期値に戻る。`T?` なら `null` になる |
| 使っている型を消した、使っている `interface` をクラスから外した、`required` のフィールドや既定値のない部品を足した、消したケースを `required` のフィールドが持っていた | 理由を出して再起動する |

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

- エンジンは、始まるときに `new Game { }` を作って `Init` を呼び、フレームごとに `Frame` を呼ぶ。入口のクラスは `required` のフィールドを持てない。
- `IGame` を実装したクラスがいくつもあるときは、動かすときに名前で選ぶ。
- エンジンを使わないプログラムの入口は `static void Main()` である。

## 18. ライブラリのファイルだけに書けるもの

標準ライブラリ、エンジンの宣言、C で書いた拡張の宣言 (`*.ref.cs`) には、ほかに次の形を書ける。ゲームのファイルに書けば error である。

| 形 | 使い道 | 規格 | SyntaxKind |
| --- | --- | --- | --- |
| `internal` の型とメンバー | ライブラリの中だけで使うもの。ゲームのファイルからは見えない | 7.5.2 | `ClassDeclaration`、`MethodDeclaration` |
| `partial` の型と、中身のない `partial` のメソッド | C で書いた関数の宣言。.NET 用の中身は、TinyC# でない別のファイルに書く | 15.2.7、15.6.9 | `MethodDeclaration` |
| 数の種類だけが違う同じ名前のメソッド | `Math.Max`、`Sum`。渡した数が全部入る、最も狭い種類のものに決まる | 12.6.4 | `MethodDeclaration` |
| `where T : struct` と `where T : class` | `T?` を返すメソッドを、値とオブジェクトのために 2 つ書く。呼ぶ側からは 1 つに見える | 15.2.5 | `TypeParameterConstraintClause`、`StructConstraint`、`ClassConstraint` |
| `enum` の番号 | C の側の番号と合わせる | 20.4 | `EqualsValueClause` |
| 引数の型の `Func<…>?` | 渡さなくてもよい関数 | 8.9.3 | `NullableType` |
| 属性 | 宣言から C とのつなぎを作る道具が読む | 23.3 | `AttributeList`、`Attribute`、`AttributeArgumentList`、`AttributeArgument` |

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

宣言は `src/tcs-system` にある。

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
| `try`、`catch`、`finally`、`using` 文 | `T?` か `union` を返す | 失敗することが、メソッドの型に書いてある |
| `delegate`、`Action`、`event`、`Func` をしまうこと | 起きたことはデータで返し、呼ぶ側が読む。途中で値を聞くなら引数のラムダ式。後で呼ぶなら `interface` を実装したオブジェクト | 残るのがデータだけになる |
| 同じ名前で引数の違うメソッド | 名前を分ける | 呼ぶ先が名前で決まる |
| メソッドの中のメソッド、文のあるラムダ式 | 型の中のメソッド | メソッドの置き場所を 1 つにする |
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
