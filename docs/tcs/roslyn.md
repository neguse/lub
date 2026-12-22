# Roslyn との対応

C# のコンパイラ Roslyn が自分の中に持つ 4 つの一覧の項目全部に、TinyC# に入るか入らないかと、[言語仕様](language.md) のどこに書いてあるかを付けたもの。印の意味は [C# 規格との対応](csharp-standard.md) と同じである。一覧は `scripts/tcs-spec.sh` がコンパイラから取り出し、抜けがないことと、印が例と合っていることを調べる。

| 一覧 | 中身 |
| --- | --- |
| [`MessageID`](#messageid) | 言語機能。C# のコンパイラが「版 N から使える」と言うときの単位。版の列は、入った C# の版 |
| [`SyntaxKind`](#syntaxkind) | 書いた形の種類 |
| [`ConversionKind`](#conversionkind) | 値を別の型にするやり方の種類 |
| [`BoundKind`](#boundkind) | 書いた形をコンパイラがどう受け取ったかの種類 |

## MessageID

### C# 1 から 6

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `Generics` | 2 | 一部 | 型引数のある型とメソッド [6.7](language.md#67-型引数) |
| `AnonDelegates` | 2 | 入らない | ラムダ式 [9](language.md#9-式) |
| `GlobalNamespace` | 2 | 入らない | `global::` はない。型の名前は 1 語 [4.1](language.md#41-名前空間と型) |
| `FixedBuffer` | 2 | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `Pragma` | 2 | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `StaticClasses` | 2 | 一部 | 型引数は付かない [6.7](language.md#67-型引数) |
| `PartialTypes` | 2 | 一部 | ライブラリのファイルだけで、`partial` の型も 1 か所にだけ書く [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `PropertyAccessorMods` | 2 | 入らない | フィールドかメソッド [6.1](language.md#61-class) |
| `ExternAlias` | 2 | 入らない | ライブラリの別名はない |
| `Iterators` | 2 | 入らない | `List` に足すか、どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `Default` | 2 | 入らない | 値を書く [20](language.md#20-c-から無くしたものとその代わり) |
| `ModuleAttrLoc` | 1 | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `SwitchOnBool` | 2 | 入る | [13](language.md#13-パターンと-switch) |
| `Nullable` | 2 | 一部 | `T?` [5.3](language.md#53-t) |
| `ImplicitArray` | 3 | 入らない | `[a, b]` [9](language.md#9-式) |
| `ImplicitLocal` | 3 | 一部 | `var x = …;` [8](language.md#8-文) |
| `AnonymousTypes` | 3 | 入らない | `record struct` に名前を付ける [6.3](language.md#63-record-struct) |
| `AutoImplementedProperties` | 3 | 入らない | フィールド [7.1](language.md#71-フィールド) |
| `ObjectInitializer` | 3 | 一部 | `new Bat { Hp = 3 }`。クラスだけ [9](language.md#9-式) |
| `CollectionInitializer` | 3 | 入らない | `[a, b]` [9](language.md#9-式) |
| `Lambda` | 3 | 一部 | 引数に書く、式 1 つのもの [9](language.md#9-式) |
| `QueryExpression` | 3 | 入らない | `Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `ExtensionMethod` | 3 | 一部 | [7.3](language.md#73-拡張メソッド) |
| `PartialMethod` | 3 | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `Dynamic` | 4 | 入らない | `union` [6.4](language.md#64-union) |
| `NamedArgument` | 4 | 一部 | 付けない引数の後ろ [9](language.md#9-式) |
| `OptionalParameter` | 4 | 一部 | [7.2](language.md#72-メソッド) |
| `TypeVariance` | 4 | 入らない | `List<Bat>` は `List<IActor>` にならない [10](language.md#10-変換) |
| `Async` | 5 | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `ExceptionFilter` | 6 | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `AutoPropertyInitializer` | 6 | 入らない | フィールド [7.1](language.md#71-フィールド) |
| `NullPropagatingOperator` | 6 | 入らない | `if (x is { } v)` [5.3](language.md#53-t) |
| `ExpressionBodiedMethod` | 6 | 一部 | 戻り値のないメソッドの `=>` の右は、呼び出しと `throw` だけ [7.2](language.md#72-メソッド) |
| `ExpressionBodiedProperty` | 6 | 入らない | メソッド [7.2](language.md#72-メソッド) |
| `ExpressionBodiedIndexer` | 6 | 入らない | メソッド [7.2](language.md#72-メソッド) |
| `Nameof` | 6 | 入らない | 名前を文字列で書く |
| `DictionaryInitializer` | 6 | 入らない | `[(key, value)]` [9](language.md#9-式) |
| `UsingStatic` | 6 | 入らない | 型の名前を書く [4.2](language.md#42-メソッドの中の名前) |
| `InterpolatedStrings` | 6 | 一部 | 形式は `F` `D` `X` だけ [14](language.md#14-等しさキー順序表示) |
| `ReadonlyAutoImplementedProperties` | 6 | 入らない | `record struct` の部品 [6.3](language.md#63-record-struct) |
| `AwaitInCatchAndFinally` | 6 | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |

### C# 7

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `BinaryLiteral` | 7.0 | 入らない | `0xFF` [3](language.md#3-字句) |
| `DigitSeparator` | 7.0 | 一部 | 数字の間だけ [3](language.md#3-字句) |
| `LocalFunctions` | 7.0 | 入らない | 型の中のメソッド [7.2](language.md#72-メソッド) |
| `RefLocalsReturns` | 7.0 | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |
| `PatternMatching` | 7.0 | 一部 | [13](language.md#13-パターンと-switch) |
| `ThrowExpression` | 7.0 | 一部 | [9](language.md#9-式) |
| `OutVar` | 7.0 | 入らない | 結果を `T?` かタプルで返す [7.2](language.md#72-メソッド) |
| `Tuples` | 7.0 | 一部 | 戻り値と局所変数だけ [5.5](language.md#55-タプル) |
| `Discards` | 7.0 | 一部 | `_ = F();` と、ばらすときの `_` [8](language.md#8-文) |
| `ExpressionBodiedAccessor` | 7.0 | 入らない | メソッド [7.2](language.md#72-メソッド) |
| `ExpressionBodiedDeOrConstructor` | 7.0 | 入らない | コンストラクタはない [6.1](language.md#61-class) |
| `AsyncMain` | 7.1 | 入らない | `static void Main()` [17](language.md#17-プログラムの入口) |
| `DefaultLiteral` | 7.1 | 入らない | 値を書く [20](language.md#20-c-から無くしたものとその代わり) |
| `InferredTupleNames` | 7.1 | 入らない | 部品の名前は、戻り値の型に書く [5.5](language.md#55-タプル) |
| `GenericPatternMatching` | 7.1 | 入らない | 型引数 `T` の値に型を問わない [6.7](language.md#67-型引数) |
| `LeadingDigitSeparator` | 7.2 | 入らない | `0xFF` のように、数字から書く [3](language.md#3-字句) |
| `NonTrailingNamedArguments` | 7.2 | 入らない | 名前を付けた引数は後ろに書く [9](language.md#9-式) |
| `ReadOnlyReferences` | 7.2 | 入らない | 引数は値で渡す [7.2](language.md#72-メソッド) |
| `RefStructs` | 7.2 | 入らない | `record struct` [6.3](language.md#63-record-struct) |
| `ReadOnlyStructs` | 7.2 | 入らない | `record struct` はいつも変わらない [6.3](language.md#63-record-struct) |
| `RefExtensionMethods` | 7.2 | 入らない | 変えた値を結果で返す [7.3](language.md#73-拡張メソッド) |
| `PrivateProtected` | 7.2 | 入らない | 継承はない [6.1](language.md#61-class) |
| `RefConditional` | 7.2 | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |
| `AttributesOnBackingFields` | 7.3 | 入らない | プロパティも属性もない [6.1](language.md#61-class) |
| `ImprovedOverloadCandidates` | 7.3 | 入らない | 1 つの型に、1 つの名前のメソッドは 1 つ [7.2](language.md#72-メソッド) |
| `RefReassignment` | 7.3 | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |
| `RefFor` | 7.3 | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |
| `RefForEach` | 7.3 | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |
| `EnumGenericTypeConstraint` | 7.3 | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `DelegateGenericTypeConstraint` | 7.3 | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `UnmanagedGenericTypeConstraint` | 7.3 | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `StackAllocInitializer` | 7.3 | 入らない | `[a, b]` [9](language.md#9-式) |
| `TupleEquality` | 7.3 | 入らない | 部品を 1 つずつ比べるか、`record struct` にする [5.5](language.md#55-タプル) |
| `ExpressionVariablesInQueriesAndInitializers` | 7.3 | 入らない | 初期値の中で `is` は問えない [7.1](language.md#71-フィールド) |
| `ExtensibleFixedStatement` | 7.3 | 入らない | ポインターはない |
| `IndexingMovableFixedBuffers` | 7.3 | 入らない | ポインターはない |

### C# 8

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `NullableReferenceTypes` | 8.0 | 一部 | `T?` は、値でもオブジェクトでも同じに働く [5.3](language.md#53-t) |
| `RecursivePatterns` | 8.0 | 一部 | `{ } x` と `(a, b)` だけ [2.6](language.md#26-パターン) |
| `SwitchExpression` | 8.0 | 一部 | [13](language.md#13-パターンと-switch) |
| `NameShadowingInNestedFunctions` | 8.0 | 入る | ラムダ式の引数は、外の変数を隠せる [4.2](language.md#42-メソッドの中の名前) |
| `AltInterpolatedVerbatimStrings` | 8.0 | 入らない | `$"…"` [3](language.md#3-字句) |
| `CoalesceAssignmentExpression` | 8.0 | 入らない | `if (x == null) x = y;` [20](language.md#20-c-から無くしたものとその代わり) |
| `UnconstrainedTypeParameterInNullCoalescingOperator` | 8.0 | 入らない | 型引数 `T` に `?` は付かない [5.3](language.md#53-t) |
| `NotNullGenericTypeConstraint` | 8.0 | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `IndexOperator` | 8.0 | 入らない | `xs[xs.Count - 1]` [20](language.md#20-c-から無くしたものとその代わり) |
| `RangeOperator` | 8.0 | 入らない | `Skip` と `Take` [19](language.md#19-標準ライブラリ) |
| `AsyncStreams` | 8.0 | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `AsyncUsing` | 8.0 | 入らない | 終わりのあるものは、メソッドを呼んで終える [20](language.md#20-c-から無くしたものとその代わり) |
| `UsingDeclarations` | 8.0 | 入らない | 終わりのあるものは、メソッドを呼んで終える [20](language.md#20-c-から無くしたものとその代わり) |
| `DisposalPattern` | 8.0 | 入らない | 終わりのあるものは、メソッドを呼んで終える [20](language.md#20-c-から無くしたものとその代わり) |
| `StaticLocalFunctions` | 8.0 | 入らない | 型の中のメソッド [7.2](language.md#72-メソッド) |
| `UnmanagedConstructedTypes` | 8.0 | 入らない | ポインターはない |
| `ObsoleteOnPropertyAccessor` | 8.0 | 入らない | プロパティも属性もない [6.1](language.md#61-class) |
| `ReadOnlyMembers` | 8.0 | 入らない | `record struct` のメソッドは、いつも何も変えない [6.3](language.md#63-record-struct) |
| `NestedStackalloc` | 8.0 | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `NullPointerConstantPattern` | 8.0 | 入らない | ポインターはない |
| `OverrideWithConstraints` | 8.0 | 入らない | 継承はない [6.1](language.md#61-class) |
| `DefaultInterfaceImplementation` | 8.0 | 入らない | 中身は、クラスか拡張メソッドに書く [6.6](language.md#66-interface) |

### C# 9

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `TypePattern` | 9.0 | 一部 | `union` のケース [13](language.md#13-パターンと-switch) |
| `OrPattern` | 9.0 | 一部 | `a or b`。`is` の後ろでは `union` のケースだけを並べ、`is not` の後ろでは並べない [2.6](language.md#26-パターン) |
| `NotPattern` | 9.0 | 一部 | `is not` のすぐ後ろの、`union` のケースか `{ } x` の 1 つだけ。`is not null` は `!= null` と書く [2.6](language.md#26-パターン) |
| `AndPattern` | 9.0 | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `RelationalPattern` | 9.0 | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `ParenthesizedPattern` | 9.0 | 入らない | `( )` で囲まない [2.6](language.md#26-パターン) |
| `ExtendedPartialMethods` | 9.0 | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `Records` | 9.0 | 一部 | `record struct` だけ [6.3](language.md#63-record-struct) |
| `TargetTypedConditional` | 9.0 | 一部 | [11](language.md#11-型の推論) |
| `StaticAnonymousFunction` | 9.0 | 入らない | ラムダ式は `static` を付けずに書く [9](language.md#9-式) |
| `LambdaDiscardParameters` | 9.0 | 入らない | 使わない引数にも名前を付ける [9](language.md#9-式) |
| `LocalFunctionAttributes` | 9.0 | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `ExternLocalFunctions` | 9.0 | 入らない | C の関数は、ライブラリのファイルに宣言する [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `MemberNotNull` | 9.0 | 入らない | フィールドは、いつも初期値か `required` を持つ [7.1](language.md#71-フィールド) |
| `NativeInt` | 9.0 | 入らない | `long` [5.2](language.md#52-数) |
| `ImplicitObjectCreation` | 9.0 | 入らない | 型を書いた `new Bat { }` [9](language.md#9-式) |
| `FunctionPointers` | 9.0 | 入らない | ポインターはない |
| `InitOnlySetters` | 9.0 | 入らない | `required` のフィールド [7.1](language.md#71-フィールド) |
| `ModuleInitializers` | 9.0 | 入らない | 初期値はデータだけ [7.1](language.md#71-フィールド) |
| `CovariantReturnsForOverrides` | 9.0 | 入らない | 継承はない [6.1](language.md#61-class) |
| `DefaultTypeParameterConstraint` | 9.0 | 入らない | 継承はない [6.1](language.md#61-class) |
| `ExtensionGetEnumerator` | 9.0 | 入らない | `foreach` で回すのは `List` だけ [8](language.md#8-文) |
| `ExtensionGetAsyncEnumerator` | 9.0 | 入らない | `foreach` で回すのは `List` だけ [8](language.md#8-文) |
| `VarianceSafetyForStaticInterfaceMembers` | 9.0 | 入らない | `interface` に `static` のメンバーはない [6.6](language.md#66-interface) |
| `TopLevelStatements` | 9.0 | 入らない | `static void Main()` [17](language.md#17-プログラムの入口) |

### C# 10

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `ConstantInterpolatedStrings` | 10.0 | 一部 | 文字列の `const` だけを入れたもの [12](language.md#12-定数と流れ) |
| `RecordStructs` | 10.0 | 一部 | [6.3](language.md#63-record-struct) |
| `WithOnStructs` | 10.0 | 一部 | `record struct` だけ [9](language.md#9-式) |
| `FileScopedNamespace` | 10.0 | 一部 | 1 語だけ [4.1](language.md#41-名前空間と型) |
| `MixedDeclarationsAndExpressionsInDeconstruction` | 10.0 | 入らない | `var (a, b) = …;` で受ける [5.5](language.md#55-タプル) |
| `SealedToStringInRecord` | 10.0 | 入らない | 表示は部品から決まる [14](language.md#14-等しさキー順序表示) |
| `PositionalFieldsInRecords` | 10.0 | 入らない | 部品は `( )` に並べる [6.3](language.md#63-record-struct) |
| `GlobalUsing` | 10.0 | 入らない | `using` はファイルごとに書く [4.1](language.md#41-名前空間と型) |
| `InferredDelegateType` | 10.0 | 入らない | 関数は変数に入れない [5.6](language.md#56-func) |
| `LambdaAttributes` | 10.0 | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `LambdaReturnType` | 10.0 | 入らない | 型は `Func` から決まる [9](language.md#9-式) |
| `WithOnAnonymousTypes` | 10.0 | 入らない | `record struct` に名前を付ける [6.3](language.md#63-record-struct) |
| `ExtendedPropertyPatterns` | 10.0 | 入らない | `{ X: 3 }` のパターンはない [13](language.md#13-パターンと-switch) |
| `ImplicitImplementationOfNonPublicMembers` | 10.0 | 入らない | `interface` のメソッドは、いつも見える [4.1](language.md#41-名前空間と型) |
| `ImprovedInterpolatedStrings` | 10.0 | 入らない | `$"…"` は、いつも `string` になる [14](language.md#14-等しさキー順序表示) |
| `ParameterlessStructConstructors` | 10.0 | 入らない | コンストラクタはない [6.3](language.md#63-record-struct) |
| `StructFieldInitializers` | 10.0 | 入らない | `record struct` の部品の既定値 [6.3](language.md#63-record-struct) |
| `AsyncMethodBuilderOverride` | 10.0 | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |

### C# 11

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `RawStringLiterals` | 11.0 | 一部 | `"` は 3 つずつ。`$` は付かない [3](language.md#3-字句) |
| `UnsignedRightShift` | 11.0 | 一部 | 整数だけ [9.1](language.md#91-演算子の表)。`operator >>>` は書けない [7.4](language.md#74-演算子) |
| `RequiredMembers` | 11.0 | 一部 | `public required` のフィールド [7.1](language.md#71-フィールド) |
| `StaticAbstractMembersInInterfaces` | 11.0 | 入らない | ラムダ式で受け取る [6.7](language.md#67-型引数) |
| `GenericAttributes` | 11.0 | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `NewLinesInInterpolations` | 11.0 | 入らない | `$"…"` は 1 行で書く [3](language.md#3-字句) |
| `ListPattern` | 11.0 | 入らない | `xs.Count` と `xs[i]` を `if` で調べる [13](language.md#13-パターンと-switch) |
| `SpanCharConstantPattern` | 11.0 | 入らない | `string` を `==` で比べる [14](language.md#14-等しさキー順序表示) |
| `CacheStaticMethodGroupConversion` | 11.0 | 対象外 | できる code の工夫で、書くものは変わらない |
| `AutoDefaultStructs` | 11.0 | 入らない | `record struct` は、部品に全部の値がある [6.3](language.md#63-record-struct) |
| `CheckedUserDefinedOperators` | 11.0 | 入らない | 整数はあふれたら折り返す [15](language.md#15-動き) |
| `Utf8StringLiterals` | 11.0 | 入らない | `"…".Utf8()` [5.4](language.md#54-string) |
| `RelaxedShiftOperator` | 11.0 | 入らない | 書ける演算子は `+` `-` `*` `/` `%` [7.4](language.md#74-演算子) |
| `RefFields` | 11.0 | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |
| `FileTypes` | 11.0 | 入らない | 型はどこからでも見える [4.1](language.md#41-名前空間と型) |

### C# 12

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `CollectionExpressions` | 12.0 | 一部 | `List`、`HashSet`、`Dictionary`、`Queue` [9](language.md#9-式) |
| `LambdaOptionalParameters` | 12.0 | 入らない | 引数に既定値は書かない [9](language.md#9-式) |
| `LambdaParamsArray` | 12.0 | 入らない | `List` で渡す [7.2](language.md#72-メソッド) |
| `PrimaryConstructors` | 12.0 | 入らない | `new Bat { … }` と `required` [6.1](language.md#61-class) |
| `UsingTypeAlias` | 12.0 | 入らない | `record struct` に名前を付ける [20](language.md#20-c-から無くしたものとその代わり) |
| `InstanceMemberInNameof` | 12.0 | 入らない | 名前を文字列で書く |
| `InlineArrays` | 12.0 | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `RefReadonlyParameters` | 12.0 | 入らない | 引数は値で渡す [7.2](language.md#72-メソッド) |

### C# 13

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `StringEscapeCharacter` | 13.0 | 入らない | `\e` はない。`\u001B` と書く [3](language.md#3-字句) |
| `ImplicitIndexerInitializer` | 13.0 | 入らない | `new` の `{ }` には、フィールドだけを書く [9](language.md#9-式) |
| `LockObject` | 13.0 | 入らない | 同時に動くものがない |
| `ParamsCollections` | 13.0 | 入らない | `List` で渡す [7.2](language.md#72-メソッド) |
| `RefUnsafeInIteratorAsync` | 13.0 | 入らない | 止まって続くメソッドはない [20](language.md#20-c-から無くしたものとその代わり) |
| `RefStructInterfaces` | 13.0 | 入らない | `interface` を実装するのはクラスだけ [6.6](language.md#66-interface) |
| `PartialProperties` | 13.0 | 入らない | フィールドかメソッド [6.1](language.md#61-class) |
| `AllowsRefStructConstraint` | 13.0 | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `OverloadResolutionPriority` | 13.0 | 入らない | 1 つの型に、1 つの名前のメソッドは 1 つ [7.2](language.md#72-メソッド) |

### C# 14

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `FieldKeyword` | 14.0 | 入らない | フィールドとメソッドを書く [6.1](language.md#61-class) |
| `FirstClassSpan` | 14.0 | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `UnboundGenericTypesInNameof` | 14.0 | 入らない | 名前を文字列で書く |
| `SimpleLambdaParameterModifiers` | 14.0 | 入らない | 引数は値で渡す [7.2](language.md#72-メソッド) |
| `PartialEventsAndConstructors` | 14.0 | 入らない | イベントもコンストラクタもない [6.1](language.md#61-class) |
| `Extensions` | 14.0 | 入らない | `this` の付いた拡張メソッド [7.3](language.md#73-拡張メソッド) |
| `NullConditionalAssignment` | 14.0 | 入らない | `if (x is { } v) v.Hp = 3;` [5.3](language.md#53-t) |
| `ExpressionOptionalAndNamedArguments` | 14.0 | 入らない | code をデータにする `Expression` はない |
| `UserDefinedCompoundAssignmentOperators` | 14.0 | 入らない | `a += b` は `+` から決まる [7.4](language.md#74-演算子) |

### C# 15

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `CollectionExpressionArguments` | 15.0 | 入らない | `[ ]` は、作り方の引数を持たない [9](language.md#9-式) |
| `Unions` | 15.0 | 一部 | [6.4](language.md#64-union) |
| `LabeledBreakContinue` | 15.0 | 一部 | 名前はループだけに付く [8](language.md#8-文) |
| `ClosedClasses` | 15.0 | 入らない | 種類の決まったものは `union` [6.4](language.md#64-union) |
| `ExtensionIndexers` | 15.0 | 入らない | 拡張メソッド [7.3](language.md#73-拡張メソッド) |
| `StaticMembersInInterfaces` | 15.0 | 対象外 | 古い .NET で動かすときだけの調べ。書き方は前からある |

### 次の C#

| 機能 | 版 | 印 | TinyC# |
| --- | --- | --- | --- |
| `UnsafeEvolution` | preview | 入らない | ポインターはない |

## SyntaxKind

### 記号

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `TildeToken` | 一部 | 計算だけ [9.1](language.md#91-演算子の表)。デストラクタの `~` はない |
| `ExclamationToken` | 一部 | `!x` だけ。`x!` はない [9.1](language.md#91-演算子の表) |
| `PercentToken` | 入る | `%` [3](language.md#3-字句) |
| `CaretToken` | 一部 | 計算だけ [9.1](language.md#91-演算子の表)。`xs[^1]` はない |
| `AmpersandToken` | 一部 | 計算だけ [9.1](language.md#91-演算子の表) |
| `AsteriskToken` | 一部 | 計算だけ [9.1](language.md#91-演算子の表) |
| `OpenParenToken` | 入る | `(` [3](language.md#3-字句) |
| `CloseParenToken` | 入る | `)` [3](language.md#3-字句) |
| `MinusToken` | 入る | `-` [3](language.md#3-字句) |
| `PlusToken` | 一部 | 2 つの間だけ [9.1](language.md#91-演算子の表)。前の `+x` はない |
| `EqualsToken` | 入る | `=` [3](language.md#3-字句) |
| `OpenBraceToken` | 入る | `{` [3](language.md#3-字句) |
| `CloseBraceToken` | 入る | `}` [3](language.md#3-字句) |
| `OpenBracketToken` | 入る | `[` [3](language.md#3-字句) |
| `CloseBracketToken` | 入る | `]` [3](language.md#3-字句) |
| `BarToken` | 入る | `\|` [3](language.md#3-字句) |
| `ColonToken` | 入る | `:` [3](language.md#3-字句) |
| `SemicolonToken` | 入る | `;` [3](language.md#3-字句) |
| `LessThanToken` | 一部 | 比べる式と型引数だけ [9.1](language.md#91-演算子の表)。パターンの `< 3` はない |
| `CommaToken` | 入る | `,` [3](language.md#3-字句) |
| `GreaterThanToken` | 一部 | 比べる式と型引数だけ [9.1](language.md#91-演算子の表)。パターンの `> 3` はない |
| `DotToken` | 入る | `.` [3](language.md#3-字句) |
| `QuestionToken` | 一部 | `T?` と `? :` だけ。`?.` はない [5.3](language.md#53-t) |
| `SlashToken` | 入る | `/` [3](language.md#3-字句) |
| `DotDotToken` | 一部 | `[ ]` の中だけ [9](language.md#9-式) |
| `BarBarToken` | 入る | `\|\|` [3](language.md#3-字句) |
| `AmpersandAmpersandToken` | 入る | `&&` [3](language.md#3-字句) |
| `MinusMinusToken` | 一部 | 文の `x--;` だけ [8](language.md#8-文)。前に付けることと、値として使うことはない |
| `PlusPlusToken` | 一部 | 文の `x++;` だけ [8](language.md#8-文)。前に付けることと、値として使うことはない |
| `QuestionQuestionToken` | 一部 | `x ?? y` [5.3](language.md#53-t) |
| `ExclamationEqualsToken` | 入る | `!=` [3](language.md#3-字句) |
| `EqualsEqualsToken` | 入る | `==` [3](language.md#3-字句) |
| `EqualsGreaterThanToken` | 入る | `=>` [3](language.md#3-字句) |
| `LessThanEqualsToken` | 一部 | 比べる式だけ [9.1](language.md#91-演算子の表)。パターンの `<= 3` はない |
| `LessThanLessThanToken` | 入る | `<<` [3](language.md#3-字句) |
| `LessThanLessThanEqualsToken` | 入る | `<<=` [3](language.md#3-字句) |
| `GreaterThanEqualsToken` | 一部 | 比べる式だけ [9.1](language.md#91-演算子の表)。パターンの `>= 3` はない |
| `GreaterThanGreaterThanToken` | 入る | `>>` [3](language.md#3-字句) |
| `GreaterThanGreaterThanEqualsToken` | 入る | `>>=` [3](language.md#3-字句) |
| `SlashEqualsToken` | 入る | `/=` [3](language.md#3-字句) |
| `AsteriskEqualsToken` | 入る | `*=` [3](language.md#3-字句) |
| `BarEqualsToken` | 入る | `\|=` [3](language.md#3-字句) |
| `AmpersandEqualsToken` | 入る | `&=` [3](language.md#3-字句) |
| `PlusEqualsToken` | 入る | `+=` [3](language.md#3-字句) |
| `MinusEqualsToken` | 入る | `-=` [3](language.md#3-字句) |
| `CaretEqualsToken` | 入る | `^=` [3](language.md#3-字句) |
| `PercentEqualsToken` | 入る | `%=` [3](language.md#3-字句) |
| `GreaterThanGreaterThanGreaterThanToken` | 入る | `>>>` [3](language.md#3-字句) |
| `GreaterThanGreaterThanGreaterThanEqualsToken` | 入る | `>>>=` [3](language.md#3-字句) |
| `UnderscoreToken` | 一部 | `_ = F();`、`var (a, _)`、`switch` の残り [3](language.md#3-字句) |
| `HashToken` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `ColonColonToken` | 入らない | `global::` はない。型の名前は 1 語 [4.1](language.md#41-名前空間と型) |
| `MinusGreaterThanToken` | 入らない | ポインターはない |
| `QuestionQuestionEqualsToken` | 入らない | `if (x == null) x = y;` と書く |
| `DollarToken` | 対象外 | 名前があるだけで、木には出てこない。`$"` は `InterpolatedStringStartToken` |
| `BackslashToken` | 対象外 | 名前があるだけで、木には出てこない |
| `DoubleQuoteToken` | 対象外 | 名前があるだけで、木には出てこない |
| `SingleQuoteToken` | 対象外 | 名前があるだけで、木には出てこない |

### keyword

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `BoolKeyword` | 入る | `bool` [3](language.md#3-字句) |
| `ByteKeyword` | 入る | `byte` [3](language.md#3-字句) |
| `IntKeyword` | 入る | `int` [3](language.md#3-字句) |
| `LongKeyword` | 入る | `long` [3](language.md#3-字句) |
| `DoubleKeyword` | 入る | `double` [3](language.md#3-字句) |
| `FloatKeyword` | 入る | `float` [3](language.md#3-字句) |
| `StringKeyword` | 入る | `string` [3](language.md#3-字句) |
| `VoidKeyword` | 入る | `void` [3](language.md#3-字句) |
| `NullKeyword` | 入る | `null` [3](language.md#3-字句) |
| `TrueKeyword` | 入る | `true` [3](language.md#3-字句) |
| `FalseKeyword` | 入る | `false` [3](language.md#3-字句) |
| `IfKeyword` | 入る | `if` [3](language.md#3-字句) |
| `ElseKeyword` | 入る | `else` [3](language.md#3-字句) |
| `WhileKeyword` | 入る | `while` [3](language.md#3-字句) |
| `ForKeyword` | 入る | `for` [3](language.md#3-字句) |
| `ForEachKeyword` | 入る | `foreach` [3](language.md#3-字句) |
| `SwitchKeyword` | 入る | `switch` [3](language.md#3-字句) |
| `CaseKeyword` | 入る | `case` [3](language.md#3-字句) |
| `BreakKeyword` | 入る | `break` [3](language.md#3-字句) |
| `ContinueKeyword` | 入る | `continue` [3](language.md#3-字句) |
| `ReturnKeyword` | 入る | `return` [3](language.md#3-字句) |
| `ThrowKeyword` | 一部 | `throw new Exception(…)` だけ [8](language.md#8-文) |
| `ConstKeyword` | 一部 | フィールドだけ [7.1](language.md#71-フィールド)。メソッドの中の `const` はない |
| `IsKeyword` | 一部 | `union` のケースと、`{ } x` を問うときだけ [13](language.md#13-パターンと-switch)。`x is 3`、`x is null`、クラスを問う `is` はない |
| `NamespaceKeyword` | 一部 | ファイルの先頭の `namespace Cave;` だけ [4.1](language.md#41-名前空間と型)。`{ }` は付かない |
| `ClassKeyword` | 入る | `class` [3](language.md#3-字句) |
| `InterfaceKeyword` | 入る | `interface` [3](language.md#3-字句) |
| `EnumKeyword` | 入る | `enum` [3](language.md#3-字句) |
| `DefaultKeyword` | 一部 | `switch` 文の `default:` だけ [13](language.md#13-パターンと-switch)。値の `default` はない |
| `PublicKeyword` | 一部 | メンバーだけに付く。型には付けない [4.1](language.md#41-名前空間と型) |
| `InternalKeyword` | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `ReadOnlyKeyword` | 一部 | `static readonly` だけ [7.1](language.md#71-フィールド) |
| `NewKeyword` | 一部 | 値を作る `new` だけ [9](language.md#9-式)。隠すための `new` はない |
| `InKeyword` | 一部 | `foreach` の `in` だけ [8](language.md#8-文) |
| `UsingKeyword` | 一部 | ファイルの先頭の `using` だけ [4.1](language.md#41-名前空間と型) |
| `StructKeyword` | 一部 | `record struct` だけ [6.3](language.md#63-record-struct) |
| `OperatorKeyword` | 一部 | `record struct` の `+` `-` `*` `/` `%` [7.4](language.md#74-演算子) |
| `ThisKeyword` | 一部 | オブジェクト自身と、拡張メソッドの最初の引数 [7.3](language.md#73-拡張メソッド) |
| `StaticKeyword` | 一部 | `static class`、`static` のメンバー [6.2](language.md#62-static-class) |
| `SByteKeyword` | 入らない | `int` か `byte` [5.2](language.md#52-数) |
| `ShortKeyword` | 入らない | `int` [5.2](language.md#52-数) |
| `UShortKeyword` | 入らない | `int` [5.2](language.md#52-数) |
| `UIntKeyword` | 入らない | `long`。ビットの並びなら `int` [5.2](language.md#52-数) |
| `ULongKeyword` | 入らない | `long` [5.2](language.md#52-数) |
| `DecimalKeyword` | 入らない | `long` で小さい単位を数える [5.2](language.md#52-数) |
| `CharKeyword` | 入らない | 文字は `string`、番号は `int` [5.4](language.md#54-string) |
| `ObjectKeyword` | 入らない | `union` か `interface` [6.4](language.md#64-union) |
| `TypeOfKeyword` | 入らない | 型を値として持たない。`union` [6.4](language.md#64-union) |
| `SizeOfKeyword` | 入らない | メモリの大きさは見えない |
| `DoKeyword` | 入らない | `while` [8](language.md#8-文) |
| `TryKeyword` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `CatchKeyword` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `FinallyKeyword` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `LockKeyword` | 入らない | 同時に動くものがない |
| `GotoKeyword` | 入らない | 名前の付いた `break` [8](language.md#8-文) |
| `PrivateKeyword` | 入らない | 何も付けないメンバーは、その型の中だけで見える [4.1](language.md#41-名前空間と型) |
| `ProtectedKeyword` | 入らない | 継承はない [6.1](language.md#61-class) |
| `SealedKeyword` | 入らない | 継承はない [6.1](language.md#61-class) |
| `FixedKeyword` | 入らない | ポインターはない |
| `StackAllocKeyword` | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `VolatileKeyword` | 入らない | 同時に動くものがない |
| `OverrideKeyword` | 入らない | `interface` か `union` [6.6](language.md#66-interface) |
| `AbstractKeyword` | 入らない | `interface` [6.6](language.md#66-interface) |
| `VirtualKeyword` | 入らない | `interface` か `union` [6.6](language.md#66-interface) |
| `EventKeyword` | 入らない | 起きたことはデータで返す [20](language.md#20-c-から無くしたものとその代わり) |
| `ExternKeyword` | 入らない | C の関数は、ライブラリのファイルに `partial` で宣言する [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `RefKeyword` | 入らない | 変えた値を結果で返す [7.2](language.md#72-メソッド) |
| `OutKeyword` | 入らない | 結果を `T?` かタプルで返す [7.2](language.md#72-メソッド) |
| `AsKeyword` | 入らない | `union` を `is` で調べる [13](language.md#13-パターンと-switch) |
| `ParamsKeyword` | 入らない | `List` で渡す [7.2](language.md#72-メソッド) |
| `ArgListKeyword` | 入らない | `List` で渡す [7.2](language.md#72-メソッド) |
| `MakeRefKeyword` | 入らない | 変数への参照はない |
| `RefTypeKeyword` | 入らない | 変数への参照はない |
| `RefValueKeyword` | 入らない | 変数への参照はない |
| `BaseKeyword` | 入らない | 継承はない [6.1](language.md#61-class) |
| `DelegateKeyword` | 入らない | 引数の `Func` とラムダ式 [5.6](language.md#56-func) |
| `CheckedKeyword` | 入らない | 整数はあふれたら折り返す [15](language.md#15-動き) |
| `UncheckedKeyword` | 入らない | 整数はいつも折り返す [15](language.md#15-動き) |
| `UnsafeKeyword` | 入らない | ポインターはない |
| `ExplicitKeyword` | 入らない | 変えるメソッドを書く [10](language.md#10-変換) |
| `ImplicitKeyword` | 入らない | 変えるメソッドを書く [10](language.md#10-変換) |

### 所によって keyword になる語

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `OrKeyword` | 入る | `or` [3](language.md#3-字句) |
| `NotKeyword` | 入る | `not` [3](language.md#3-字句) |
| `WithKeyword` | 入る | `with` [3](language.md#3-字句) |
| `RequiredKeyword` | 入る | `required` [3](language.md#3-字句) |
| `UnionKeyword` | 入る | `union` [3](language.md#3-字句) |
| `VarKeyword` | 入る | `var` [3](language.md#3-字句) |
| `RecordKeyword` | 一部 | `record struct` だけ [6.3](language.md#63-record-struct) |
| `PartialKeyword` | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `WhereKeyword` | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `YieldKeyword` | 入らない | `List` に足すか、どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `AsyncKeyword` | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `AwaitKeyword` | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `AliasKeyword` | 入らない | ライブラリの別名はない |
| `GlobalKeyword` | 入らない | `global using` も `global::` もない [4.1](language.md#41-名前空間と型) |
| `AssemblyKeyword` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `ModuleKeyword` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `TypeKeyword` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `FieldKeyword` | 入らない | 属性も、プロパティの裏のフィールドもない [6.1](language.md#61-class) |
| `MethodKeyword` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `ParamKeyword` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `PropertyKeyword` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `TypeVarKeyword` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `GetKeyword` | 入らない | プロパティはない。フィールドかメソッド [6.1](language.md#61-class) |
| `SetKeyword` | 入らない | プロパティはない。フィールドかメソッド [6.1](language.md#61-class) |
| `InitKeyword` | 入らない | `required` のフィールド [7.1](language.md#71-フィールド) |
| `AddKeyword` | 入らない | イベントはない [6.1](language.md#61-class) |
| `RemoveKeyword` | 入らない | イベントはない [6.1](language.md#61-class) |
| `FromKeyword` | 入らない | query 式はない。`Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `GroupKeyword` | 入らない | query 式はない。`Dictionary` に集める [19](language.md#19-標準ライブラリ) |
| `JoinKeyword` | 入らない | query 式はない。`Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `IntoKeyword` | 入らない | query 式はない。`Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `LetKeyword` | 入らない | query 式はない。局所変数 [8](language.md#8-文) |
| `ByKeyword` | 入らない | query 式はない。`OrderBy` [19](language.md#19-標準ライブラリ) |
| `SelectKeyword` | 入らない | query 式はない。`Select` [19](language.md#19-標準ライブラリ) |
| `OrderByKeyword` | 入らない | query 式はない。`OrderBy` [19](language.md#19-標準ライブラリ) |
| `OnKeyword` | 入らない | query 式はない。`Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `EqualsKeyword` | 入らない | query 式はない。`Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `AscendingKeyword` | 入らない | query 式はない。`OrderBy` [19](language.md#19-標準ライブラリ) |
| `DescendingKeyword` | 入らない | query 式はない。`OrderByDescending` [19](language.md#19-標準ライブラリ) |
| `NameOfKeyword` | 対象外 | 木には出てこない。`nameof(x)` は、名前の呼び出しとして読まれる |
| `WhenKeyword` | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `AndKeyword` | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `ManagedKeyword` | 入らない | 関数へのポインターはない |
| `UnmanagedKeyword` | 入らない | 関数へのポインターも、型引数の条件もない [6.7](language.md#67-型引数) |
| `ScopedKeyword` | 入らない | 変数への参照はない |
| `FileKeyword` | 入らない | 型はどこからでも見える [4.1](language.md#41-名前空間と型) |
| `AllowsKeyword` | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `ExtensionKeyword` | 入らない | `this` の付いた拡張メソッド [7.3](language.md#73-拡張メソッド) |
| `ClosedKeyword` | 入らない | 種類の決まったものは `union` [6.4](language.md#64-union) |
| `SafeKeyword` | 入らない | ポインターはない |

### 前処理の語

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `ElifKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `EndIfKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `RegionKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `EndRegionKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `DefineKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `UndefKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `WarningKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `ErrorKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `LineKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `PragmaKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `HiddenKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `ChecksumKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `DisableKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `RestoreKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `ReferenceKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `LoadKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `NullableKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `EnableKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `WarningsKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `AnnotationsKeyword` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |

### 名前、値、文字列の字句

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `IdentifierToken` | 一部 | 英字、数字、`_`。`@` と、英字でない文字はない [3](language.md#3-字句) |
| `NumericLiteralToken` | 一部 | `12` `0xFF` `12L` `1.5` `1.5f` `1e9`。`0b`、`u`、`m`、`d` はない [3](language.md#3-字句) |
| `CharacterLiteralToken` | 一部 | `'a'` は文字の番号 [5.7](language.md#57-a) |
| `StringLiteralToken` | 一部 | `"…"`。`@"…"` はない [3](language.md#3-字句) |
| `SingleLineRawStringLiteralToken` | 一部 | `"""…"""` を 1 行で。`"` は 3 つずつ [3](language.md#3-字句) |
| `MultiLineRawStringLiteralToken` | 一部 | `"""` を行に分けて。`"` は 3 つずつ [3](language.md#3-字句) |
| `InterpolatedStringStartToken` | 入る | `$"` [2.5](language.md#25-式) |
| `InterpolatedStringTextToken` | 入る | `{ }` の外の文字 [2.5](language.md#25-式) |
| `InterpolatedStringEndToken` | 入る | 閉じる `"` [2.5](language.md#25-式) |
| `InterpolatedVerbatimStringStartToken` | 入らない | `$@"` はない。`$"…"` [3](language.md#3-字句) |
| `InterpolatedSingleLineRawStringStartToken` | 入らない | `$"""` はない。`$"…"` [3](language.md#3-字句) |
| `InterpolatedMultiLineRawStringStartToken` | 入らない | `$"""` はない。`$"…"` [3](language.md#3-字句) |
| `InterpolatedRawStringEndToken` | 入らない | `$"""` はない。`$"…"` [3](language.md#3-字句) |
| `Utf8StringLiteralToken` | 入らない | `"…".Utf8()` [5.4](language.md#54-string) |
| `Utf8SingleLineRawStringLiteralToken` | 入らない | `"""…""".Utf8()` [5.4](language.md#54-string) |
| `Utf8MultiLineRawStringLiteralToken` | 入らない | `"""…""".Utf8()` [5.4](language.md#54-string) |
| `OmittedTypeArgumentToken` | 入らない | `List<>` のように、型引数を空けた名前はない |
| `OmittedArraySizeExpressionToken` | 入らない | 配列はない。`List` か `Grid` [19](language.md#19-標準ライブラリ) |
| `EndOfFileToken` | 入る | ファイルの終わり [3](language.md#3-字句) |
| `EndOfDirectiveToken` | 入らない | `#` で始まる行の終わり。その行はない [3](language.md#3-字句) |
| `BadToken` | 入らない | C# の記号でない文字 [3](language.md#3-字句) |
| `InterpolatedStringToken` | 対象外 | 読む途中だけにある。木に出るときは `InterpolatedStringExpression` になっている |
| `RazorContentToken` | 対象外 | 別の道具 (Razor) のファイルだけに出る |
| `None` | 対象外 | 種類がないことを表す |
| `List` | 対象外 | 並びをまとめる入れ物で、書いた形ではない |

### 空白、注釈、前処理の行

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `EndOfLineTrivia` | 一部 | LF か CR LF だけ [3](language.md#3-字句) |
| `WhitespaceTrivia` | 一部 | スペースとタブ [3](language.md#3-字句) |
| `SingleLineCommentTrivia` | 入る | `//`。`///` も注釈 [3](language.md#3-字句) |
| `MultiLineCommentTrivia` | 入る | `/* */` [3](language.md#3-字句) |
| `DisabledTextTrivia` | 入らない | `#if` で外した行。`#` で始まる行はない [3](language.md#3-字句) |
| `PreprocessingMessageTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `IfDirectiveTrivia` | 入らない | `const bool` と `if` [20](language.md#20-c-から無くしたものとその代わり) |
| `ElifDirectiveTrivia` | 入らない | `const bool` と `if` [20](language.md#20-c-から無くしたものとその代わり) |
| `ElseDirectiveTrivia` | 入らない | `const bool` と `if` [20](language.md#20-c-から無くしたものとその代わり) |
| `EndIfDirectiveTrivia` | 入らない | `const bool` と `if` [20](language.md#20-c-から無くしたものとその代わり) |
| `RegionDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `EndRegionDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `DefineDirectiveTrivia` | 入らない | `const bool` [20](language.md#20-c-から無くしたものとその代わり) |
| `UndefDirectiveTrivia` | 入らない | `const bool` [20](language.md#20-c-から無くしたものとその代わり) |
| `ErrorDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `WarningDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `LineDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `LineSpanDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `LineDirectivePosition` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `PragmaWarningDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `PragmaChecksumDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `ReferenceDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `LoadDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `ShebangDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `IgnoredDirectiveTrivia` | 入らない | `#` で始まる行はない [3](language.md#3-字句) |
| `NullableDirectiveTrivia` | 入らない | `null` の調べはいつも働く。`#` で始まる行はない [3](language.md#3-字句) |
| `BadDirectiveTrivia` | 入らない | C# も知らない `#` の行 |
| `SkippedTokensTrivia` | 入らない | 文法に合わない所を C# のコンパイラが読み飛ばした跡 |
| `ConflictMarkerTrivia` | 入らない | git がぶつかった所に残す印 |

### 注釈の中の XML

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `SlashGreaterThanToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `LessThanSlashToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlCommentStartToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlCommentEndToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlCDataStartToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlCDataEndToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlProcessingInstructionStartToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlProcessingInstructionEndToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `EndOfDocumentationCommentToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlEntityLiteralToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlTextLiteralToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlTextLiteralNewLineToken` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `DocumentationCommentExteriorTrivia` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `SingleLineDocumentationCommentTrivia` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `MultiLineDocumentationCommentTrivia` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlElement` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlElementStartTag` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlElementEndTag` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlEmptyElement` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlTextAttribute` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlCrefAttribute` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlNameAttribute` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlName` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlPrefix` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlText` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlCDataSection` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlComment` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `XmlProcessingInstruction` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `TypeCref` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `QualifiedCref` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `NameMemberCref` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `IndexerMemberCref` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `OperatorMemberCref` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `ConversionOperatorMemberCref` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `CrefParameterList` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `CrefBracketedParameterList` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `CrefParameter` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |
| `ExtensionMemberCref` | 対象外 | `///` は注釈で、文書を作る道具だけが中を読む |

### 名前と型

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `IdentifierName` | 一部 | 1 語の名前 [2.5](language.md#25-式) |
| `GenericName` | 入る | `List<int>` [2.3](language.md#23-型) |
| `TypeArgumentList` | 入る | `<int>` [2.3](language.md#23-型) |
| `PredefinedType` | 一部 | `bool` `byte` `int` `long` `float` `double` `string` `void` [5.1](language.md#51-一覧) |
| `NullableType` | 一部 | `T?` [5.3](language.md#53-t) |
| `TupleType` | 一部 | `(int Low, int High)`。部品の名前がいる [5.5](language.md#55-タプル) |
| `TupleElement` | 一部 | `int Low`。名前がいる [5.5](language.md#55-タプル) |
| `QualifiedName` | 入らない | 名前空間を前に付けない。`using` [4.1](language.md#41-名前空間と型) |
| `AliasQualifiedName` | 入らない | `global::` はない [4.1](language.md#41-名前空間と型) |
| `OmittedTypeArgument` | 入らない | `List<>` のように、型引数を空けた名前はない |
| `ArrayType` | 入らない | `List<T>` か `Grid<T>` [19](language.md#19-標準ライブラリ) |
| `ArrayRankSpecifier` | 入らない | `List<T>` か `Grid<T>` [19](language.md#19-標準ライブラリ) |
| `PointerType` | 入らない | ポインターはない |
| `FunctionPointerType` | 入らない | 関数へのポインターはない |
| `FunctionPointerParameterList` | 入らない | 関数へのポインターはない |
| `FunctionPointerParameter` | 入らない | 関数へのポインターはない |
| `FunctionPointerCallingConvention` | 入らない | 関数へのポインターはない |
| `FunctionPointerUnmanagedCallingConventionList` | 入らない | 関数へのポインターはない |
| `FunctionPointerUnmanagedCallingConvention` | 入らない | 関数へのポインターはない |
| `RefType` | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |
| `ScopedType` | 入らない | 変数への参照はない [7.2](language.md#72-メソッド) |

### 式

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `ParenthesizedExpression` | 一部 | `(x)` [2.5](language.md#25-式)。代入と `++` の左は `( )` で囲まない |
| `ConditionalExpression` | 一部 | `a ? b : c`。片方が `null` のときは、`var` では受けられない [11](language.md#11-型の推論) |
| `InvocationExpression` | 一部 | `F(x)` `a.F(x)`。変数にしまった関数はない [7.2](language.md#72-メソッド) |
| `ElementAccessExpression` | 一部 | `List`、`Dictionary`、`Grid` の `a[i]` [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `ArgumentList` | 入る | `(a, b)` [9](language.md#9-式) |
| `BracketedArgumentList` | 一部 | `[i]` `[x, y]` [2.5](language.md#25-式)。値だけで、引数の名前は付けない |
| `Argument` | 一部 | 値だけ。`ref` `out` `in` はない [9](language.md#9-式) |
| `NameColon` | 一部 | 名前を付けた引数 `by: 3` [9](language.md#9-式) |
| `CastExpression` | 一部 | 数どうしの `(int)x` [10](language.md#10-変換) |
| `SimpleLambdaExpression` | 一部 | 引数に書く `x => 式` [9](language.md#9-式) |
| `ParenthesizedLambdaExpression` | 一部 | 引数に書く `(a, b) => 式`。型は書かない [9](language.md#9-式) |
| `ObjectCreationExpression` | 一部 | `new Bat { … }` と `new Cell(1, 2)` [9](language.md#9-式) |
| `ObjectInitializerExpression` | 一部 | `{ Hp = 3 }`。クラスだけ [9](language.md#9-式) |
| `CollectionExpression` | 一部 | `[a, .. b]` [9](language.md#9-式) |
| `ExpressionElement` | 入る | `[ ]` の中の値 [9](language.md#9-式) |
| `SpreadElement` | 一部 | `..` に続けた `List` だけ [9](language.md#9-式)。`HashSet` と `Queue` は `.Items()`、`Dictionary` は `.Pairs()` を付ける |
| `InterpolatedStringExpression` | 一部 | `$"…"` [14](language.md#14-等しさキー順序表示) |
| `InterpolatedStringText` | 入る | `{ }` の外の文字 [2.5](language.md#25-式) |
| `Interpolation` | 一部 | `{x}` [14](language.md#14-等しさキー順序表示) |
| `InterpolationFormatClause` | 一部 | `:F2` `:D3` `:X2` [14](language.md#14-等しさキー順序表示) |
| `TupleExpression` | 一部 | `(a, b)`。部品に名前は付けない [5.5](language.md#55-タプル) |
| `DeclarationExpression` | 一部 | `var (a, b) = …;` と `foreach (var (a, b) in …)` だけ [5.5](language.md#55-タプル) |
| `SingleVariableDesignation` | 一部 | パターンの `x` と、`var (a, b)` の中の名前 [2.6](language.md#26-パターン) |
| `ParenthesizedVariableDesignation` | 一部 | `var (a, b)` の `(a, b)`。中に `( )` は書けない [5.5](language.md#55-タプル) |
| `DiscardDesignation` | 一部 | `var (a, _)` の `_` [5.5](language.md#55-タプル) |
| `ThrowExpression` | 一部 | `??`、`? :`、`=>` の右の `throw new Exception(…)` [9](language.md#9-式) |
| `WithExpression` | 一部 | `record struct` だけ [9](language.md#9-式) |
| `WithInitializerExpression` | 一部 | `{ X = 3 }`。空の `{ }` は書けない [9](language.md#9-式) |
| `SwitchExpression` | 一部 | [13](language.md#13-パターンと-switch) |
| `SwitchExpressionArm` | 一部 | `パターン => 値`。`when` はない [13](language.md#13-パターンと-switch) |
| `IsPatternExpression` | 一部 | `x is Hit h`、`x is not Hit`、`x is { } v` [13](language.md#13-パターンと-switch) |
| `IsExpression` | 一部 | `x is Hit`。`union` だけ [13](language.md#13-パターンと-switch) |
| `SimpleMemberAccessExpression` | 一部 | `a.B` [2.5](language.md#25-式)。名前空間は前に付けない [4.1](language.md#41-名前空間と型) |
| `ThisExpression` | 一部 | オブジェクトか値の中だけ [4.2](language.md#42-メソッドの中の名前) |
| `AddExpression` | 一部 | 数と、`operator +` を書いた `record struct` [9.1](language.md#91-演算子の表)。文字列は `$"…"`、`T?` は取り出してから |
| `SubtractExpression` | 一部 | 数と、`operator -` を書いた `record struct` [9.1](language.md#91-演算子の表)。`enum` どうしの差はなく、`T?` は取り出してから |
| `MultiplyExpression` | 一部 | 数と、`operator *` を書いた `record struct` [9.1](language.md#91-演算子の表)。`T?` は取り出してから |
| `DivideExpression` | 一部 | 数と、`operator /` を書いた `record struct` [9.1](language.md#91-演算子の表)。`T?` は取り出してから |
| `ModuloExpression` | 一部 | 数と、`operator %` を書いた `record struct` [9.1](language.md#91-演算子の表)。`T?` は取り出してから |
| `LeftShiftExpression` | 一部 | 右は `int` か `byte` [9.1](language.md#91-演算子の表) |
| `RightShiftExpression` | 一部 | 右は `int` か `byte` [9.1](language.md#91-演算子の表) |
| `UnsignedRightShiftExpression` | 一部 | 右は `int` か `byte` [9.1](language.md#91-演算子の表) |
| `LogicalOrExpression` | 入る | [9.1](language.md#91-演算子の表) |
| `LogicalAndExpression` | 入る | [9.1](language.md#91-演算子の表) |
| `BitwiseOrExpression` | 一部 | 整数と `bool` [9.1](language.md#91-演算子の表) |
| `BitwiseAndExpression` | 一部 | 整数と `bool` [9.1](language.md#91-演算子の表) |
| `ExclusiveOrExpression` | 一部 | 整数と `bool` [9.1](language.md#91-演算子の表) |
| `EqualsExpression` | 一部 | `==` のある型だけ [14](language.md#14-等しさキー順序表示) |
| `NotEqualsExpression` | 一部 | `==` のある型だけ [14](language.md#14-等しさキー順序表示) |
| `LessThanExpression` | 一部 | 数と `enum` [9.1](language.md#91-演算子の表) |
| `LessThanOrEqualExpression` | 一部 | 数と `enum` [9.1](language.md#91-演算子の表) |
| `GreaterThanExpression` | 一部 | 数と `enum` [9.1](language.md#91-演算子の表) |
| `GreaterThanOrEqualExpression` | 一部 | 数と `enum` [9.1](language.md#91-演算子の表) |
| `CoalesceExpression` | 一部 | `T?` だけ [5.3](language.md#53-t) |
| `SimpleAssignmentExpression` | 一部 | 文の `x = y;` と、`new` と `with` の中 [8](language.md#8-文) |
| `AddAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `SubtractAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `MultiplyAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `DivideAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `ModuloAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `AndAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `ExclusiveOrAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `OrAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `LeftShiftAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `RightShiftAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `UnsignedRightShiftAssignmentExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `UnaryMinusExpression` | 一部 | 数と、前の `-` を書いた `record struct` [9.1](language.md#91-演算子の表)。`T?` は取り出してから |
| `BitwiseNotExpression` | 一部 | 整数だけ [9.1](language.md#91-演算子の表) |
| `LogicalNotExpression` | 一部 | `bool` だけ [9.1](language.md#91-演算子の表) |
| `PostIncrementExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `PostDecrementExpression` | 一部 | 文だけ [8](language.md#8-文) |
| `NumericLiteralExpression` | 一部 | [3](language.md#3-字句) |
| `StringLiteralExpression` | 一部 | `"…"` と `"""…"""` [3](language.md#3-字句) |
| `CharacterLiteralExpression` | 一部 | [5.7](language.md#57-a) |
| `TrueLiteralExpression` | 入る | [2.5](language.md#25-式) |
| `FalseLiteralExpression` | 入る | [2.5](language.md#25-式) |
| `NullLiteralExpression` | 一部 | `T?` の所だけ [5.3](language.md#53-t) |
| `AnonymousMethodExpression` | 入らない | ラムダ式 [9](language.md#9-式) |
| `CollectionInitializerExpression` | 入らない | `[a, b]` [9](language.md#9-式) |
| `ComplexElementInitializerExpression` | 入らない | `[(key, value)]` [9](language.md#9-式) |
| `ArrayInitializerExpression` | 入らない | `[a, b]` [9](language.md#9-式) |
| `ImplicitElementAccess` | 入らない | `new` の `{ }` には、フィールドだけを書く [9](language.md#9-式) |
| `AnonymousObjectCreationExpression` | 入らない | `record struct` に名前を付ける [6.3](language.md#63-record-struct) |
| `AnonymousObjectMemberDeclarator` | 入らない | `record struct` に名前を付ける [6.3](language.md#63-record-struct) |
| `ArrayCreationExpression` | 入らない | `[a, b]` か `Lists.Repeat` [19](language.md#19-標準ライブラリ) |
| `ImplicitArrayCreationExpression` | 入らない | `[a, b]` [9](language.md#9-式) |
| `StackAllocArrayCreationExpression` | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `ImplicitStackAllocArrayCreationExpression` | 入らない | `[a, b]` [9](language.md#9-式) |
| `OmittedArraySizeExpression` | 入らない | 配列はない |
| `ImplicitObjectCreationExpression` | 入らない | 型を書いた `new Bat { }` [9](language.md#9-式) |
| `WithElement` | 入らない | `[ ]` は、作り方の引数を持たない [9](language.md#9-式) |
| `RangeExpression` | 入らない | `Skip` と `Take` [19](language.md#19-標準ライブラリ) |
| `IndexExpression` | 入らない | `xs[xs.Count - 1]` [20](language.md#20-c-から無くしたものとその代わり) |
| `AsExpression` | 入らない | `union` を `is` で調べる [13](language.md#13-パターンと-switch) |
| `PointerMemberAccessExpression` | 入らない | ポインターはない |
| `PointerIndirectionExpression` | 入らない | ポインターはない |
| `AddressOfExpression` | 入らない | ポインターはない |
| `ConditionalAccessExpression` | 入らない | `if (x is { } v)` [5.3](language.md#53-t) |
| `MemberBindingExpression` | 入らない | `if (x is { } v)` [5.3](language.md#53-t) |
| `ElementBindingExpression` | 入らない | `if (x is { } v)` [5.3](language.md#53-t) |
| `SuppressNullableWarningExpression` | 入らない | `x is { } v` か `??` [5.3](language.md#53-t) |
| `CoalesceAssignmentExpression` | 入らない | `if (x == null) x = y;` [20](language.md#20-c-から無くしたものとその代わり) |
| `UnaryPlusExpression` | 入らない | `+` を書かない [9.1](language.md#91-演算子の表) |
| `PreIncrementExpression` | 入らない | `x++;` [8](language.md#8-文) |
| `PreDecrementExpression` | 入らない | `x--;` [8](language.md#8-文) |
| `AwaitExpression` | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `BaseExpression` | 入らない | 継承はない [6.1](language.md#61-class) |
| `FieldExpression` | 入らない | プロパティはない [6.1](language.md#61-class) |
| `DefaultLiteralExpression` | 入らない | 値を書く [20](language.md#20-c-から無くしたものとその代わり) |
| `DefaultExpression` | 入らない | 値を書く [20](language.md#20-c-から無くしたものとその代わり) |
| `Utf8StringLiteralExpression` | 入らない | `"…".Utf8()` [5.4](language.md#54-string) |
| `TypeOfExpression` | 入らない | 型を値として持たない |
| `SizeOfExpression` | 入らない | メモリの大きさは見えない |
| `CheckedExpression` | 入らない | 整数はあふれたら折り返す [15](language.md#15-動き) |
| `UncheckedExpression` | 入らない | 整数はいつも折り返す [15](language.md#15-動き) |
| `ArgListExpression` | 入らない | `List` で渡す [7.2](language.md#72-メソッド) |
| `MakeRefExpression` | 入らない | 変数への参照はない |
| `RefValueExpression` | 入らない | 変数への参照はない |
| `RefTypeExpression` | 入らない | 変数への参照はない |
| `RefExpression` | 入らない | 変えた値を結果で返す [7.2](language.md#72-メソッド) |
| `UnsafeExpression` | 入らない | ポインターはない |
| `ExpressionColon` | 入らない | `{ X.Y: 3 }` のパターンはない [13](language.md#13-パターンと-switch) |

### query 式

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `QueryExpression` | 入らない | `Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `QueryBody` | 入らない | `Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `FromClause` | 入らない | `Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `LetClause` | 入らない | 局所変数 [8](language.md#8-文) |
| `JoinClause` | 入らない | `Dictionary` で引く [19](language.md#19-標準ライブラリ) |
| `JoinIntoClause` | 入らない | `Dictionary` で引く [19](language.md#19-標準ライブラリ) |
| `WhereClause` | 入らない | `Where` [19](language.md#19-標準ライブラリ) |
| `OrderByClause` | 入らない | `OrderBy` [19](language.md#19-標準ライブラリ) |
| `AscendingOrdering` | 入らない | `OrderBy` [19](language.md#19-標準ライブラリ) |
| `DescendingOrdering` | 入らない | `OrderByDescending` [19](language.md#19-標準ライブラリ) |
| `SelectClause` | 入らない | `Select` [19](language.md#19-標準ライブラリ) |
| `GroupClause` | 入らない | `Dictionary` に集める [19](language.md#19-標準ライブラリ) |
| `QueryContinuation` | 入らない | `Where` や `Select` を続ける [19](language.md#19-標準ライブラリ) |

### 文

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `Block` | 入る | `{ … }` [2.4](language.md#24-文) |
| `LocalDeclarationStatement` | 一部 | 値がいる。`const` と `using` は付かない [8](language.md#8-文) |
| `VariableDeclaration` | 一部 | 1 つずつ書く [8](language.md#8-文) |
| `VariableDeclarator` | 一部 | 1 つずつ書く [8](language.md#8-文) |
| `EqualsValueClause` | 一部 | 変数、フィールド、引数の既定値の `= 値` [2.4](language.md#24-文)。`enum` の番号はライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `ExpressionStatement` | 一部 | 代入、`x++;`、呼び出し [8](language.md#8-文) |
| `IfStatement` | 入る | [8](language.md#8-文) |
| `ElseClause` | 入る | [8](language.md#8-文) |
| `WhileStatement` | 入る | [8](language.md#8-文) |
| `ForStatement` | 一部 | 変数は 1 つで、3 つの部分はどれもいる [2.4](language.md#24-文) |
| `ForEachStatement` | 一部 | `List` だけ。型は `var` [8](language.md#8-文) |
| `ForEachVariableStatement` | 一部 | `foreach (var (key, value) in …)` [8](language.md#8-文) |
| `SwitchStatement` | 一部 | [13](language.md#13-パターンと-switch) |
| `SwitchSection` | 一部 | `case` は 1 つ [13](language.md#13-パターンと-switch) |
| `CaseSwitchLabel` | 一部 | `case 3:` [13](language.md#13-パターンと-switch) |
| `CasePatternSwitchLabel` | 一部 | `case Hit h:`。`when` はない [13](language.md#13-パターンと-switch) |
| `DefaultSwitchLabel` | 一部 | 最後の節だけ [13](language.md#13-パターンと-switch) |
| `LabeledStatement` | 一部 | ループだけに付く [8](language.md#8-文) |
| `BreakStatement` | 入る | `break;` `break rows;` [8](language.md#8-文) |
| `ContinueStatement` | 入る | `continue;` `continue rows;` [8](language.md#8-文) |
| `ReturnStatement` | 入る | [8](language.md#8-文) |
| `ThrowStatement` | 一部 | `throw new Exception("…");` [8](language.md#8-文) |
| `EmptyStatement` | 入らない | `{ }` [2.4](language.md#24-文) |
| `LocalFunctionStatement` | 入らない | 型の中のメソッド [7.2](language.md#72-メソッド) |
| `GlobalStatement` | 入らない | `Main` [17](language.md#17-プログラムの入口) |
| `GotoStatement` | 入らない | 名前の付いた `break` [8](language.md#8-文) |
| `GotoCaseStatement` | 入らない | `case 1 or 2:` [13](language.md#13-パターンと-switch) |
| `GotoDefaultStatement` | 入らない | `case 1 or 2:` [13](language.md#13-パターンと-switch) |
| `YieldReturnStatement` | 入らない | `List` に足す [20](language.md#20-c-から無くしたものとその代わり) |
| `YieldBreakStatement` | 入らない | `return` [20](language.md#20-c-から無くしたものとその代わり) |
| `DoStatement` | 入らない | `while` [8](language.md#8-文) |
| `UsingStatement` | 入らない | 終わりのあるものは、メソッドを呼んで終える [20](language.md#20-c-から無くしたものとその代わり) |
| `FixedStatement` | 入らない | ポインターはない |
| `CheckedStatement` | 入らない | 整数はあふれたら折り返す [15](language.md#15-動き) |
| `UncheckedStatement` | 入らない | 整数はいつも折り返す [15](language.md#15-動き) |
| `UnsafeStatement` | 入らない | ポインターはない |
| `LockStatement` | 入らない | 同時に動くものがない |
| `TryStatement` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `CatchClause` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `CatchDeclaration` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `CatchFilterClause` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `FinallyClause` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |

### 宣言

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `CompilationUnit` | 一部 | `using`、名前空間、型の順 [2.1](language.md#21-ファイル) |
| `UsingDirective` | 一部 | `using 名前空間;` だけ [4.1](language.md#41-名前空間と型) |
| `FileScopedNamespaceDeclaration` | 一部 | 1 語だけ [4.1](language.md#41-名前空間と型) |
| `ClassDeclaration` | 一部 | [6.1](language.md#61-class) |
| `RecordStructDeclaration` | 一部 | [6.3](language.md#63-record-struct) |
| `UnionDeclaration` | 一部 | [6.4](language.md#64-union) |
| `EnumDeclaration` | 一部 | 番号の型は書かない [6.5](language.md#65-enum) |
| `EnumMemberDeclaration` | 一部 | 番号はライブラリのファイルだけ [6.5](language.md#65-enum) |
| `InterfaceDeclaration` | 一部 | [6.6](language.md#66-interface) |
| `BaseList` | 一部 | クラスが実装する `interface` だけ [6.1](language.md#61-class) |
| `SimpleBaseType` | 一部 | クラスが実装する `interface` だけ [6.1](language.md#61-class) |
| `FieldDeclaration` | 一部 | [7.1](language.md#71-フィールド) |
| `MethodDeclaration` | 一部 | [7.2](language.md#72-メソッド) |
| `OperatorDeclaration` | 一部 | `record struct` の `+` `-` `*` `/` `%` [7.4](language.md#74-演算子) |
| `ParameterList` | 一部 | [7.2](language.md#72-メソッド) |
| `Parameter` | 一部 | `ref` `out` `in` `params` はない [7.2](language.md#72-メソッド) |
| `TypeParameterList` | 一部 | `out` `in` はない [6.7](language.md#67-型引数) |
| `TypeParameter` | 一部 | `out` `in` はない [6.7](language.md#67-型引数) |
| `ArrowExpressionClause` | 一部 | メソッドと演算子だけ [7.2](language.md#72-メソッド) |
| `AttributeList` | 一部 | ライブラリのファイルの `[Initial]` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `Attribute` | 一部 | ライブラリのファイルの `[Initial]` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `TypeParameterConstraintClause` | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `ClassConstraint` | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `StructConstraint` | 一部 | ライブラリのファイルだけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `NamespaceDeclaration` | 入らない | `namespace Cave;` [4.1](language.md#41-名前空間と型) |
| `ExternAliasDirective` | 入らない | ライブラリの別名はない |
| `NameEquals` | 入らない | `using X = …;` はない。`record struct` に名前を付ける [20](language.md#20-c-から無くしたものとその代わり) |
| `AttributeTargetSpecifier` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `AttributeArgumentList` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `AttributeArgument` | 入らない | 属性はない [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `StructDeclaration` | 入らない | `record struct` [6.3](language.md#63-record-struct) |
| `RecordDeclaration` | 入らない | `record struct` か `class` [6.3](language.md#63-record-struct) |
| `DelegateDeclaration` | 入らない | 引数の `Func` [5.6](language.md#56-func) |
| `ExtensionBlockDeclaration` | 入らない | `this` の付いた拡張メソッド [7.3](language.md#73-拡張メソッド) |
| `ConstructorDeclaration` | 入らない | `new Bat { … }` か、`static` のメソッド [6.1](language.md#61-class) |
| `BaseConstructorInitializer` | 入らない | 継承はない [6.1](language.md#61-class) |
| `ThisConstructorInitializer` | 入らない | `new Bat { … }` か、`static` のメソッド [6.1](language.md#61-class) |
| `PrimaryConstructorBaseType` | 入らない | 継承はない [6.1](language.md#61-class) |
| `DestructorDeclaration` | 入らない | メモリは自動で片付く [15](language.md#15-動き) |
| `PropertyDeclaration` | 入らない | フィールドかメソッド [6.1](language.md#61-class) |
| `IndexerDeclaration` | 入らない | メソッド [6.1](language.md#61-class) |
| `BracketedParameterList` | 入らない | メソッド [6.1](language.md#61-class) |
| `EventDeclaration` | 入らない | 起きたことはデータで返す [20](language.md#20-c-から無くしたものとその代わり) |
| `EventFieldDeclaration` | 入らない | 起きたことはデータで返す [20](language.md#20-c-から無くしたものとその代わり) |
| `AccessorList` | 入らない | フィールドかメソッド [6.1](language.md#61-class) |
| `GetAccessorDeclaration` | 入らない | フィールドかメソッド [6.1](language.md#61-class) |
| `SetAccessorDeclaration` | 入らない | フィールドかメソッド [6.1](language.md#61-class) |
| `InitAccessorDeclaration` | 入らない | `required` のフィールド [7.1](language.md#71-フィールド) |
| `AddAccessorDeclaration` | 入らない | 起きたことはデータで返す [20](language.md#20-c-から無くしたものとその代わり) |
| `RemoveAccessorDeclaration` | 入らない | 起きたことはデータで返す [20](language.md#20-c-から無くしたものとその代わり) |
| `UnknownAccessorDeclaration` | 入らない | C# も知らない、プロパティの中の語 |
| `ConversionOperatorDeclaration` | 入らない | 変えるメソッドを書く [10](language.md#10-変換) |
| `ExplicitInterfaceSpecifier` | 入らない | `public` のメソッドで実装する [6.1](language.md#61-class) |
| `ConstructorConstraint` | 入らない | 作るラムダ式を渡す [6.7](language.md#67-型引数) |
| `TypeConstraint` | 入らない | ラムダ式か `interface` で受け取る [6.7](language.md#67-型引数) |
| `DefaultConstraint` | 入らない | 継承はない [6.1](language.md#61-class) |
| `AllowsConstraintClause` | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `RefStructConstraint` | 入らない | 型引数の条件はない [6.7](language.md#67-型引数) |
| `IncompleteMember` | 入らない | C# も読めない、途中までのメンバー |

### パターン

| SyntaxKind | 印 | TinyC# |
| --- | --- | --- |
| `TypePattern` | 一部 | `union` のケース [13](language.md#13-パターンと-switch) |
| `DeclarationPattern` | 一部 | `Hit h` [13](language.md#13-パターンと-switch) |
| `ConstantPattern` | 一部 | `switch` の中の値と、`union` のケースの名前 [13](language.md#13-パターンと-switch) |
| `RecursivePattern` | 一部 | `{ } x` と `(a, b)` だけ [2.6](language.md#26-パターン) |
| `PropertyPatternClause` | 一部 | 空の `{ }` だけ [2.6](language.md#26-パターン) |
| `PositionalPatternClause` | 一部 | 並べたものを `(a, b)` で [13](language.md#13-パターンと-switch) |
| `Subpattern` | 一部 | `(a, b)` の中。名前は付けない [13](language.md#13-パターンと-switch) |
| `DiscardPattern` | 一部 | `switch` の中の `_` [13](language.md#13-パターンと-switch) |
| `VarPattern` | 一部 | `switch` の中の `var n` [13](language.md#13-パターンと-switch) |
| `OrPattern` | 一部 | `a or b`。`is` の後ろでは `union` のケースだけを並べ、`is not` の後ろでは並べない [2.6](language.md#26-パターン) |
| `NotPattern` | 一部 | `is not` のすぐ後ろの、`union` のケースか `{ } x` の 1 つだけ。`is not null` は `!= null` と書く [2.6](language.md#26-パターン) |
| `AndPattern` | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `RelationalPattern` | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `ParenthesizedPattern` | 入らない | `( )` で囲まない [2.6](language.md#26-パターン) |
| `ListPattern` | 入らない | `xs.Count` と `xs[i]` を `if` で調べる [13](language.md#13-パターンと-switch) |
| `SlicePattern` | 入らない | `Skip` と `Take` [19](language.md#19-標準ライブラリ) |
| `WhenClause` | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `InterpolationAlignmentClause` | 入らない | 足りない分の空白を `Lists.Repeat` で足す [20](language.md#20-c-から無くしたものとその代わり) |

## ConversionKind

### 自動で変わるもの

| ConversionKind | 印 | TinyC# |
| --- | --- | --- |
| `Identity` | 入る | 同じ型 [10](language.md#10-変換) |
| `ImplicitNumeric` | 一部 | `byte` → `int` → `long` → `float` → `double` [10](language.md#10-変換) |
| `ImplicitConstant` | 一部 | `byte` に入る `int` の定数 [10](language.md#10-変換) |
| `ImplicitNullable` | 一部 | `T` → `T?`。`T?` → `U?` はない [10](language.md#10-変換) |
| `NullLiteral` | 入る | `null` → `T?` [10](language.md#10-変換) |
| `ImplicitReference` | 一部 | クラス → 実装した `interface` [10](language.md#10-変換) |
| `Union` | 一部 | ケースの型そのもの [10](language.md#10-変換) |
| `ImplicitTupleLiteral` | 一部 | `(1, 2)` → 部品の型の決まったタプル [10](language.md#10-変換) |
| `ImplicitTuple` | 一部 | 部品がどれも変わるタプル [10](language.md#10-変換) |
| `CollectionExpression` | 一部 | `[ ]` → 入れ物 [10](language.md#10-変換) |
| `AnonymousFunction` | 一部 | ラムダ式 → `Func` の引数 [10](language.md#10-変換) |
| `SwitchExpression` | 一部 | 行の型が 1 つに決まらないとき、置く所の型になる [11](language.md#11-型の推論) |
| `ConditionalExpression` | 一部 | 両側の型が 1 つに決まらないとき、置く所の型になる [11](language.md#11-型の推論) |
| `ImplicitThrow` | 一部 | `throw` の側は型を持たない [11](language.md#11-型の推論) |
| `Deconstruction` | 一部 | タプルを `var (a, b)` で受ける [5.5](language.md#55-タプル) |
| `ImplicitEnumeration` | 一部 | 省いた引数に、C# が `enum` の最初の名前を入れるときだけ [7.2](language.md#72-メソッド)。`0` は `enum` にならない [6.5](language.md#65-enum) |
| `ImplicitDynamic` | 入らない | `dynamic` はない |
| `ImplicitUserDefined` | 入らない | 変えるメソッドを書く [10](language.md#10-変換) |
| `MethodGroup` | 入らない | `x => F(x)` と書く [5.6](language.md#56-func) |
| `Boxing` | 入らない | `object` はない。`union` [6.4](language.md#64-union) |
| `DefaultLiteral` | 入らない | 値を書く [20](language.md#20-c-から無くしたものとその代わり) |
| `ObjectCreation` | 入らない | 型を書いた `new Bat { }` [9](language.md#9-式) |
| `InterpolatedString` | 入らない | `$"…"` は、いつも `string` になる [14](language.md#14-等しさキー順序表示) |
| `InterpolatedStringHandler` | 入らない | `$"…"` は、いつも `string` になる [14](language.md#14-等しさキー順序表示) |
| `ImplicitSpan` | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `InlineArray` | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `ImplicitNullToPointer` | 入らない | ポインターはない |
| `ImplicitPointerToVoid` | 入らない | ポインターはない |
| `ImplicitPointer` | 入らない | 関数へのポインターはない |

### 書いて変えるもの

| ConversionKind | 印 | TinyC# |
| --- | --- | --- |
| `ExplicitNumeric` | 一部 | 数どうしの `(int)x`。`byte` の `b += 1;` が結果を戻すときも同じ [10](language.md#10-変換) |
| `ExplicitNullable` | 一部 | 省いた `K?` の引数に、C# が `enum` の既定値を入れるときだけ [7.2](language.md#72-メソッド)。取り出すのは `x is { } v` か `??` [5.3](language.md#53-t) |
| `ExplicitTupleLiteral` | 入らない | 部品を 1 つずつ変える [10](language.md#10-変換) |
| `ExplicitTuple` | 入らない | 部品を 1 つずつ変える [10](language.md#10-変換) |
| `ExplicitEnumeration` | 一部 | 省いた引数に、C# が `enum` のほかの名前を入れるときだけ [7.2](language.md#72-メソッド)。書いて変えることはない [6.5](language.md#65-enum) |
| `ExplicitReference` | 入らない | `union` を `is` で調べる [13](language.md#13-パターンと-switch) |
| `Unboxing` | 入らない | `object` はない。`union` [6.4](language.md#64-union) |
| `ExplicitDynamic` | 入らない | `dynamic` はない |
| `ExplicitUserDefined` | 入らない | 変えるメソッドを書く [10](language.md#10-変換) |
| `ExplicitPointerToPointer` | 入らない | ポインターはない |
| `ExplicitIntegerToPointer` | 入らない | ポインターはない |
| `ExplicitPointerToInteger` | 入らない | ポインターはない |
| `ExplicitSpan` | 入らない | `List` [19](language.md#19-標準ライブラリ) |

### ほか

| ConversionKind | 印 | TinyC# |
| --- | --- | --- |
| `NoConversion` | 入らない | 変わらない所に置けば error [10](language.md#10-変換) |
| `FunctionType` | 対象外 | ラムダ式の型を決める途中だけにある |
| `IntPtr` | 対象外 | 名前だけが残っている。いまは数どうしの変換になる |
| `StackAllocToPointerType` | 対象外 | `stackalloc` は変換ではなく、値の種類として記される |
| `StackAllocToSpanType` | 対象外 | `stackalloc` は変換ではなく、値の種類として記される |
| `PinnedObjectToPointer` | 対象外 | `fixed` を書き直した後だけにある |

## BoundKind

### 値と計算

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `Literal` | 一部 | [3](language.md#3-字句) |
| `Local` | 入る | [8](language.md#8-文) |
| `Parameter` | 一部 | [7.2](language.md#72-メソッド) |
| `ThisReference` | 一部 | [4.2](language.md#42-メソッドの中の名前) |
| `FieldAccess` | 一部 | フィールド、タプルの部品、`enum` の名前 [7.1](language.md#71-フィールド)。`record struct` の部品は `PropertyAccess` になる |
| `PropertyAccess` | 一部 | `record struct` の部品と、ライブラリの `x.Count` [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `IndexerAccess` | 一部 | ライブラリの `x[i]` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `Call` | 一部 | [7.2](language.md#72-メソッド) |
| `UnaryOperator` | 一部 | `-` `!` `~` [9.1](language.md#91-演算子の表) |
| `BinaryOperator` | 一部 | [9.1](language.md#91-演算子の表) |
| `NullCoalescingOperator` | 一部 | [5.3](language.md#53-t) |
| `ConditionalOperator` | 一部 | `a ? b : c`。片方が `null` のときは、`var` では受けられない [11](language.md#11-型の推論) |
| `Conversion` | 一部 | [10](language.md#10-変換) |
| `IncrementOperator` | 一部 | 文の `x++;` `x--;` だけ [8](language.md#8-文) |
| `AssignmentOperator` | 一部 | 文の `x = y;` と、`new` と `with` の中 [8](language.md#8-文) |
| `CompoundAssignmentOperator` | 一部 | 文だけ [8](language.md#8-文) |
| `DeconstructionAssignmentOperator` | 一部 | `var (a, b) = …;` と `foreach (var (a, b) in …)` だけ [5.5](language.md#55-タプル) |
| `TupleLiteral` | 一部 | [5.5](language.md#55-タプル) |
| `ConvertedTupleLiteral` | 一部 | [5.5](language.md#55-タプル) |
| `ObjectCreationExpression` | 一部 | `new Bat { … }` と `new Cell(1, 2)` [9](language.md#9-式) |
| `ObjectInitializerExpression` | 一部 | [9](language.md#9-式) |
| `ObjectInitializerMember` | 一部 | `new` の `{ }` のフィールドと、`with` の `{ }` の部品 [9](language.md#9-式) |
| `WithExpression` | 一部 | `record struct` だけ [9](language.md#9-式) |
| `UnconvertedCollectionExpression` | 一部 | 型の決まっていない `[ ]` [9](language.md#9-式) |
| `CollectionExpression` | 一部 | `[a, .. b]` [9](language.md#9-式) |
| `CollectionElementInitializer` | 一部 | `[ ]` の中の、`Add` で足す値 [9](language.md#9-式) |
| `CollectionExpressionSpreadElement` | 一部 | `.. b` [9](language.md#9-式) |
| `Lambda` | 一部 | [9](language.md#9-式) |
| `UnboundLambda` | 一部 | 型の決まっていないラムダ式 [9](language.md#9-式) |
| `UnconvertedInterpolatedString` | 一部 | `$"…"` [14](language.md#14-等しさキー順序表示) |
| `InterpolatedString` | 一部 | `$"…"` [14](language.md#14-等しさキー順序表示) |
| `StringInsert` | 一部 | `{x:F2}` [14](language.md#14-等しさキー順序表示) |
| `ThrowExpression` | 一部 | [9](language.md#9-式) |
| `UnconvertedSwitchExpression` | 一部 | 型の決まっていない `switch` 式 [11](language.md#11-型の推論) |
| `ConvertedSwitchExpression` | 一部 | `switch` 式 [13](language.md#13-パターンと-switch) |
| `SwitchExpressionArm` | 一部 | [13](language.md#13-パターンと-switch) |
| `IsPatternExpression` | 一部 | [13](language.md#13-パターンと-switch) |
| `DiscardExpression` | 一部 | `_ = F();` の `_` [8](language.md#8-文) |
| `TypeExpression` | 一部 | 値の前や型の所に書いた型の名前 [4.2](language.md#42-メソッドの中の名前) |
| `Attribute` | 一部 | ライブラリのファイルの `[Initial]` だけ [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `FieldEqualsValue` | 一部 | フィールドの初期値 [7.1](language.md#71-フィールド) |
| `ParameterEqualsValue` | 一部 | 引数の既定値 [7.2](language.md#72-メソッド) |

### パターン

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `ConstantPattern` | 一部 | [13](language.md#13-パターンと-switch) |
| `DeclarationPattern` | 一部 | [13](language.md#13-パターンと-switch) |
| `TypePattern` | 一部 | [13](language.md#13-パターンと-switch) |
| `RecursivePattern` | 一部 | `{ } x` と `(a, b)` だけ [2.6](language.md#26-パターン) |
| `PositionalSubpattern` | 一部 | `(a, b)` の中 [13](language.md#13-パターンと-switch) |
| `DiscardPattern` | 一部 | [13](language.md#13-パターンと-switch) |
| `BinaryPattern` | 一部 | `or` だけ [13](language.md#13-パターンと-switch) |
| `NegatedPattern` | 一部 | `is not` [2.6](language.md#26-パターン) |
| `PropertySubpattern` | 入らない | `{ X: 3 }` のパターンはない [13](language.md#13-パターンと-switch) |
| `PropertySubpatternMember` | 入らない | `{ X: 3 }` のパターンはない [13](language.md#13-パターンと-switch) |
| `RelationalPattern` | 入らない | `if` か `? :` [13](language.md#13-パターンと-switch) |
| `ListPattern` | 入らない | `xs.Count` と `xs[i]` を `if` で調べる [13](language.md#13-パターンと-switch) |
| `SlicePattern` | 入らない | `Skip` と `Take` [19](language.md#19-標準ライブラリ) |
| `ITuplePattern` | 入らない | `object` はない。`union` [6.4](language.md#64-union) |

### 文

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `Block` | 入る | [2.4](language.md#24-文) |
| `NonConstructorMethodBody` | 一部 | [7.2](language.md#72-メソッド) |
| `LocalDeclaration` | 一部 | [8](language.md#8-文) |
| `ExpressionStatement` | 一部 | [8](language.md#8-文) |
| `IfStatement` | 入る | [8](language.md#8-文) |
| `WhileStatement` | 入る | [8](language.md#8-文) |
| `ForStatement` | 一部 | [8](language.md#8-文) |
| `ForEachStatement` | 一部 | `List` だけ [8](language.md#8-文) |
| `ForEachDeconstructStep` | 一部 | `foreach (var (key, value) in …)` [8](language.md#8-文) |
| `SwitchStatement` | 一部 | [13](language.md#13-パターンと-switch) |
| `SwitchSection` | 一部 | [13](language.md#13-パターンと-switch) |
| `SwitchLabel` | 一部 | [13](language.md#13-パターンと-switch) |
| `LabeledStatement` | 一部 | ループだけに付く [8](language.md#8-文) |
| `Label` | 一部 | ループの名前 [8](language.md#8-文) |
| `BreakStatement` | 入る | [8](language.md#8-文) |
| `ContinueStatement` | 入る | [8](language.md#8-文) |
| `ReturnStatement` | 入る | [8](language.md#8-文) |
| `ThrowStatement` | 一部 | [8](language.md#8-文) |
| `NoOpStatement` | 入らない | `{ }` [2.4](language.md#24-文) |
| `MultipleLocalDeclarations` | 入らない | 1 つずつ書く [8](language.md#8-文) |
| `LocalFunctionStatement` | 入らない | 型の中のメソッド [7.2](language.md#72-メソッド) |
| `UsingLocalDeclarations` | 入らない | 終わりのあるものは、メソッドを呼んで終える [20](language.md#20-c-から無くしたものとその代わり) |
| `UsingStatement` | 入らない | 終わりのあるものは、メソッドを呼んで終える [20](language.md#20-c-から無くしたものとその代わり) |
| `YieldReturnStatement` | 入らない | `List` に足す [20](language.md#20-c-から無くしたものとその代わり) |
| `YieldBreakStatement` | 入らない | `return` [20](language.md#20-c-から無くしたものとその代わり) |
| `DoStatement` | 入らない | `while` [8](language.md#8-文) |
| `GotoStatement` | 入らない | 名前の付いた `break` [8](language.md#8-文) |
| `LockStatement` | 入らない | 同時に動くものがない |
| `TryStatement` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `CatchBlock` | 入らない | 失敗は `T?` か `union` で返す [20](language.md#20-c-から無くしたものとその代わり) |
| `FixedStatement` | 入らない | ポインターはない |
| `FixedLocalCollectionInitializer` | 入らない | ポインターはない |
| `ConstructorMethodBody` | 入らない | コンストラクタはない [6.1](language.md#61-class) |

### C# だけの値と計算

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `PropertyEqualsValue` | 入らない | フィールドの初期値 [7.1](language.md#71-フィールド) |
| `NullCoalescingAssignmentOperator` | 入らない | `if (x == null) x = y;` [20](language.md#20-c-から無くしたものとその代わり) |
| `UserDefinedConditionalLogicalOperator` | 入らない | `&&` は `bool` だけ [9.1](language.md#91-演算子の表) |
| `TupleBinaryOperator` | 入らない | 部品を 1 つずつ比べるか、`record struct` にする [5.5](language.md#55-タプル) |
| `IsOperator` | 入らない | `is` は `union` だけ [13](language.md#13-パターンと-switch) |
| `AsOperator` | 入らない | `union` を `is` で調べる [13](language.md#13-パターンと-switch) |
| `MethodGroup` | 入らない | `x => F(x)` と書く [5.6](language.md#56-func) |
| `DelegateCreationExpression` | 入らない | ラムダ式 [9](language.md#9-式) |
| `EventAccess` | 入らない | 起きたことはデータで返す [20](language.md#20-c-から無くしたものとその代わり) |
| `EventAssignmentOperator` | 入らない | 起きたことはデータで返す [20](language.md#20-c-から無くしたものとその代わり) |
| `BaseReference` | 入らない | 継承はない [6.1](language.md#61-class) |
| `ConditionalAccess` | 入らない | `if (x is { } v)` [5.3](language.md#53-t) |
| `ConditionalReceiver` | 入らない | `if (x is { } v)` [5.3](language.md#53-t) |
| `DefaultExpression` | 一部 | 省いた引数に、C# が既定値の `null` を入れるときだけ [7.2](language.md#72-メソッド)。`default` は書けない [20](language.md#20-c-から無くしたものとその代わり) |
| `NewT` | 入らない | 作るラムダ式を渡す [6.7](language.md#67-型引数) |
| `AnonymousObjectCreationExpression` | 入らない | `record struct` に名前を付ける [6.3](language.md#63-record-struct) |
| `AnonymousPropertyDeclaration` | 入らない | `record struct` に名前を付ける [6.3](language.md#63-record-struct) |
| `CollectionInitializerExpression` | 入らない | `[a, b]` [9](language.md#9-式) |
| `UnconvertedWithElement` | 入らない | `[ ]` は、作り方の引数を持たない [9](language.md#9-式) |
| `ArrayCreation` | 入らない | `[a, b]` か `Lists.Repeat` [19](language.md#19-標準ライブラリ) |
| `ArrayInitialization` | 入らない | `[a, b]` [9](language.md#9-式) |
| `ArrayAccess` | 入らない | `List` か `Grid` [19](language.md#19-標準ライブラリ) |
| `ArrayLength` | 入らない | `x.Count` [18](language.md#18-ライブラリのファイルだけに書けるもの) |
| `StackAllocArrayCreation` | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `ConvertedStackAllocExpression` | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `InlineArrayAccess` | 入らない | `List` [19](language.md#19-標準ライブラリ) |
| `FromEndIndexExpression` | 入らない | `xs[xs.Count - 1]` [20](language.md#20-c-から無くしたものとその代わり) |
| `RangeExpression` | 入らない | `Skip` と `Take` [19](language.md#19-標準ライブラリ) |
| `ImplicitIndexerAccess` | 入らない | `xs[xs.Count - 1]` [20](language.md#20-c-から無くしたものとその代わり) |
| `QueryClause` | 入らない | `Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `RangeVariable` | 入らない | `Where` や `Select` [19](language.md#19-標準ライブラリ) |
| `AwaitExpression` | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `AwaitableInfo` | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `NamespaceExpression` | 入らない | 名前空間を前に付けない [4.1](language.md#41-名前空間と型) |
| `NameOfOperator` | 入らない | 名前を文字列で書く |
| `TypeOfOperator` | 入らない | 型を値として持たない |
| `SizeOfOperator` | 入らない | メモリの大きさは見えない |
| `Utf8String` | 入らない | `"…".Utf8()` [5.4](language.md#54-string) |
| `DynamicMemberAccess` | 入らない | `dynamic` はない |
| `DynamicInvocation` | 入らない | `dynamic` はない |
| `DynamicObjectCreationExpression` | 入らない | `dynamic` はない |
| `DynamicObjectInitializerMember` | 入らない | `dynamic` はない |
| `DynamicCollectionElementInitializer` | 入らない | `dynamic` はない |
| `DynamicIndexerAccess` | 入らない | `dynamic` はない |
| `AddressOfOperator` | 入らない | ポインターはない |
| `UnconvertedAddressOfOperator` | 入らない | ポインターはない |
| `PointerIndirectionOperator` | 入らない | ポインターはない |
| `PointerElementAccess` | 入らない | ポインターはない |
| `FunctionPointerInvocation` | 入らない | ポインターはない |
| `RefTypeOperator` | 入らない | 変数への参照はない |
| `MakeRefOperator` | 入らない | 変数への参照はない |
| `RefValueOperator` | 入らない | 変数への参照はない |
| `ArgList` | 入らない | `List` で渡す [7.2](language.md#72-メソッド) |
| `ArgListOperator` | 入らない | `List` で渡す [7.2](language.md#72-メソッド) |
| `BadExpression` | 入らない | C# のコンパイラが意味を決められなかった式 |
| `BadStatement` | 入らない | C# のコンパイラが意味を決められなかった文 |

### 計算の途中の値の代わり

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `ValuePlaceholder` | 一部 | 型を変える前の値。`x += y`、`x ?? y`、`[ ]` の要素で使う [10](language.md#10-変換) |
| `DeconstructValuePlaceholder` | 一部 | ばらす前のタプル [5.5](language.md#55-タプル) |
| `ObjectOrCollectionValuePlaceholder` | 一部 | 作っている途中のオブジェクト [9](language.md#9-式) |
| `CollectionBuilderElementsPlaceholder` | 一部 | `[ ]` の中の値の並び [9](language.md#9-式) |
| `CollectionExpressionSpreadExpressionPlaceholder` | 一部 | `..` に続けた `List` [9](language.md#9-式) |
| `InterpolatedStringHandlerPlaceholder` | 一部 | 組み立てている途中の文字列 [14](language.md#14-等しさキー順序表示) |
| `AwaitableValuePlaceholder` | 入らない | どこまで進んだかをフィールドに持つ [20](language.md#20-c-から無くしたものとその代わり) |
| `ImplicitIndexerValuePlaceholder` | 入らない | `xs[xs.Count - 1]` [20](language.md#20-c-から無くしたものとその代わり) |
| `ImplicitIndexerReceiverPlaceholder` | 入らない | `xs[xs.Count - 1]` [20](language.md#20-c-から無くしたものとその代わり) |
| `ListPatternReceiverPlaceholder` | 入らない | `xs.Count` と `xs[i]` を `if` で調べる [13](language.md#13-パターンと-switch) |
| `ListPatternIndexPlaceholder` | 入らない | `xs.Count` と `xs[i]` を `if` で調べる [13](language.md#13-パターンと-switch) |
| `SlicePatternReceiverPlaceholder` | 入らない | `Skip` と `Take` [19](language.md#19-標準ライブラリ) |
| `SlicePatternRangePlaceholder` | 入らない | `Skip` と `Take` [19](language.md#19-標準ライブラリ) |
| `TupleOperandPlaceholder` | 対象外 | ほかの項目の中にしまわれ、木には出てこない |
| `DisposableValuePlaceholder` | 対象外 | ほかの項目の中にしまわれ、木には出てこない |
| `InterpolatedStringArgumentPlaceholder` | 対象外 | ほかの項目の中にしまわれ、木には出てこない |
| `CapturedReceiverPlaceholder` | 対象外 | 変数への参照がどこまで使えるかを調べる間だけ |

### 意味を決める途中だけの項目

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `TypeOrValueExpression` | 対象外 | `Kind.Bat` の `Kind` が型か値かを決めるまでの間だけ |
| `UnconvertedConditionalOperator` | 対象外 | `? :` の型を決めるまでの間だけ |
| `UnconvertedObjectCreationExpression` | 対象外 | `new()` の型を決めるまでの間だけ |
| `DefaultLiteral` | 対象外 | `default` の型を決めるまでの間だけ |
| `PropertyGroup` | 対象外 | C# が COM の型だけに使う |
| `NoPiaObjectCreationExpression` | 対象外 | C# が COM の型だけに使う |
| `ImplicitReceiver` | 対象外 | ほかの項目の中にしまわれ、木には出てこない |
| `OutVariablePendingInference` | 対象外 | `out var x` や `var (a, b)` の型を決めるまでの間だけ |
| `DeconstructionVariablePendingInference` | 対象外 | `out var x` や `var (a, b)` の型を決めるまでの間だけ |
| `OutDeconstructVarPendingInference` | 対象外 | `out var x` や `var (a, b)` の型を決めるまでの間だけ |
| `ExpressionWithNullability` | 対象外 | `null` を調べる間だけ |
| `ValueForNullableAnalysis` | 対象外 | `null` を調べる間だけ |
| `GlobalStatementInitializer` | 対象外 | C# のスクリプトだけ |
| `PreviousSubmissionReference` | 対象外 | C# のスクリプトだけ |
| `HostObjectMemberReference` | 対象外 | C# のスクリプトだけ |
| `PseudoVariable` | 対象外 | デバッガーで式を試すときだけ |

### パターンを調べる順に並べたもの

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `DecisionDag` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `EvaluationDecisionDagNode` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `TestDecisionDagNode` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `WhenDecisionDagNode` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `LeafDecisionDagNode` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagTemp` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagTypeTest` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagNonNullTest` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagExplicitNullTest` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagValueTest` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagRelationalTest` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagDeconstructEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagTypeEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagFieldEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagPropertyEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagIndexEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagIndexerEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagSliceEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagAssignmentEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |
| `DagPassThroughEvaluation` | 対象外 | パターンを調べる順を決めた後のもの。書く形は [パターン](#パターン) にある |

### 書き直した後だけの項目

| BoundKind | 印 | TinyC# |
| --- | --- | --- |
| `Dup` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `PassByCopy` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ExtractedFinallyBlock` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `FunctionPointerLoad` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `RefArrayAccess` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `BlockInstrumentation` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `MethodDefIndex` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `LocalId` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ParameterId` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `StateMachineInstanceId` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `MaximumMethodDefIndex` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `InstrumentationPayloadRoot` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ThrowIfModuleCancellationRequested` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ModuleCancellationTokenExpression` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ModuleVersionId` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ModuleVersionIdString` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `SourceDocumentIndex` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `MethodInfo` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `FieldInfo` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ReadOnlySpanFromArray` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `SequencePoint` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `SequencePointWithSpan` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `SavePreviousSequencePoint` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `RestorePreviousSequencePoint` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `StepThroughSequencePoint` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `Scope` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `StateMachineScope` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `SwitchDispatch` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `LabelStatement` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `StatementList` | 入らない | `for` の進める所に 2 つ並べること。1 つだけを書く [2.4](language.md#24-文) |
| `ConditionalGoto` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `SequencePointExpression` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `Sequence` | 対象外 | 意味を決めた後、code にするために書き直したもの。その前には、コンストラクタの `: this(…)` に書いた `out var x` にだけ出る |
| `SpillSequence` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `LoweredConditionalAccess` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `ComplexConditionalReceiver` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `HoistedFieldAccess` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `TypeOrInstanceInitializers` | 対象外 | 意味を決めた後、code にするために書き直したもの |
| `PatternWithUnionMatching` | 対象外 | 意味を決めた後、code にするために書き直したもの |
