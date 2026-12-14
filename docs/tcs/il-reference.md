# IL リファレンス — backend (tcs VM と C) の入力契約 (T217)

> 意味論の規範は `docs/tcs/il-spec.md`。本書は in-memory モデル（正規形）のノードカタログと取得 API。
> tcs VM の backend (`VmBackend`) と C の backend (`CBackend`) は本書 + il-spec の IL を読む。

## 取得 API (テストの入口 `tests/tcs/Entry/IlExport.cs`)

```csharp
var result = TinyCs.IlExport.Export(csharpSources);   // Tcs.ExportResult (Compiler/IlExport.cs)
// result.Diagnostics: TCS 診断 (非空なら対象プログラムはサブセット外を含む)
// result.Classes: List<ExClass>
//   .Name / .BaseName            — 基底 class。継承は TCS1001 (il-spec §9) なので
//                                  診断の無いプログラムでは null
//   .Fields: (Name, Type, IsStatic, Init)  auto property は field として
//            現れる。Init は初期値を返す body (文の並びで、最後が値の IlReturn。無ければ null → default 値)
//   .LayoutHash                  — migration metadata (il-spec §14)。
//                                  instance field の (名前:型;) 列の Hasher (Compiler/Hash.cs) の hash の先頭 32 bit。
//                                  struct 型 field は内部レイアウトへ再帰展開
//                                  (struct 内部変更が owner の hash に伝播)
//   .LazyStatics                 — static の初期化を始めでなく、static を初めて読み書きする時に
//                                  1 度だけ行う型 (C# §15.5.6.2)。static の initializer に定数 (literal の
//                                  組み合わせ) でないものがあると true。ExStruct も同じ field を持つ
//   .Methods: (Name, IsStatic, Parameters, Body, ReturnType, ParameterTypes)
//     Body == null は IL 未対応 method (診断構文等)。backend は拒否してよい。
//     custom property accessor は get_X/set_X 名でここに現れる (T224)
//     interface の property を自動 property で実装する型の accessor も同じ名前で、本体は field の読み書き。
//     interface は継承した member も自分の Methods に持つ
//   .Ctors: explicit constructor (Name/Parameters/ParameterTypes/Body)。空なら
//     default 初期化のみ。Body は field default + initializer 適用後に実行。
//     Name は呼び出しの IlNewObj.Ctor.Name / IlStaticCall の Callee.Name と同じ (型が宣言なしに持つものと record の positional は `new`、宣言したものは `new(int)`)
//   .IsRecord: record class (T243)。positional parameter が Fields の先頭に
//     並び (base へ渡すだけの parameter は C# 同様に合成しない)、Ctors の 1 つは
//     それらへの代入 + base 引数。==/!= は構造等価 (backend が field 比較を
//     生成、型が違えば false)、with は IlWith (実行時型の shallow copy)
//   .Interfaces: 実装する program の interface (継承したものも含む)。export の項の名前
//   .HostInterfaces: 実装する --ref の module の interface。host での名前
//   .HostValue: object が field の前に host の値を持つ (その class か base が --ref の data class。object-model §3)。
//     型の表の HOST_VALUE の flag になる
// result.Structs: List<ExStruct> — struct / record struct (il-spec §10)。
//   Fields (auto property / record struct の positional parameter 込み、
//   Init は explicit ctor 経由でのみ適用) / LayoutHash (migration metadata、
//   struct 値は reload 時に struct の field の対応で移す — object-model §6)
//   / Methods (method + custom property accessor + operator、呼び出しは
//   IlStaticCall("S", "M", [receiver, args])、IsStatic なら receiver なし) / StaticFields
//   (static field と static auto property。読み書きは IlStaticField("S", name))
//   / Ctors (explicit または positional、IlStaticCall("S", "new(float)", args)。positional は `ctor`)
//   / IsRecord (==/!= は IlStaticCall("S", "op_Equality"))
// result.Enums: enum 名 (hot reload の added field default 判定)
// result.EnumTypes: List<ExEnum> — enum の定数表 (Name / MemberNames (user の enum は C# の名前、--ref の enum は host の名前) /
//   MemberValues (int 値))。値を文字列にするときに引く。IL 上の enum の member の参照は値の Int の literal
//   (Ty は enum の型) で、この表を引かない
```

シリアライズ形式は定義しない（v0 決定 — il-spec §1）。backend は compiler と同じ process で in-memory の IL を読む (tcs VM の `.tcsb` は IL ではなく VM の bytecode)。`tests/tcs/Entry/IlExport.cs` の `TinyCs.IlExport.Export` は .NET のテストのための入口で、tcs VM と C が読むのと同じ IL を返す。

## ノードカタログ (`Compiler/Il.cs`)

意味論は il-spec の該当節に従う。tcs VM と C の backend が読まない field はそう書く。

型を持つ field (node の Type、ElementType、KeyType、ObjectType、TargetType と、export の field、引数、戻り値の型) は `IlType` (`Compiler/IlType.cs`) である。
`IlTypes.Type` が検査済みの型 (`TypeSym`) から作り、種類 (`IlTypeKind`) で次を見分ける。

- 組み込みの型: Void、Int、Float、Bool、String、Object、Char、Byte、UInt、Short、Utf8Bytes、Random。
- 宣言した型: Class、Struct、Interface、Enum。program の型も `--ref` の型も tuple も同じで、`Name` は export の項 (`ExClass.Name` など) の名前で、型の C# の path (`Game.Player`、`N.Box<int>`。`Compiler/Names.cs` が作る)。
- HostInterface: `--ref` の module の interface。host が宣言し、export に項は無い。`Name` は host での名前。
- 形のある型: Array、Nullable、List、Dict、HashSet、Queue、KeyValuePair、DictKeys、DictValues、Func。要素や引数は `Args`、戻り値は `Ret`。
- Named: どの backend にも無い型 (subset の外の double)。backend はそこで止める。

tcs VM と C は種類と `Name` を自分の型に写し、表示名から型を引かない。
`IlType.Text` は型の表示名で、layout hash、lambda の本文の指紋、error の message に使う。
entity (型、field、method、accessor、constructor) を指す node の field は `IlRef` (`Compiler/Il.cs`) で、entity の symbol (型の `TypeDeclSym` と member の `Symbol`、accessor なら property とその役) を持つ。名前の文字列は持たない。
`IlRef` を作るのは `Compiler/IlNames.cs` だけで、entity ごとに 1 つ作り、text が要る所 (IL の text、C の識別子、tcs VM の module の名前の表) のための名前 (`Owner` は型の export の項の名前、`Name` は member の名前) を、名前の text を作る唯一の module `Compiler/Names.cs` から 1 度だけ得る。method の名前 (text) は `Names.Method` が宣言から決める: C# の名前 (keyword と同じ綴りなら `@` を付ける) と parameter の型 (`Add(int,List<Node>)`、out は `out int`、宣言した型は path、参照型の `?` は付けない)。型がほかに何を宣言しているかには依らないので、overload を足しても元の method の text は変わらない。識別子は `(` を持てないので、同じ型の 2 つの member が同じ text になることは無い。interface の method を実装する method は、その interface の method と同じ text を持つ (型の 1 つの slot である)。closed な generic method は名前の後に型引数を持つ (`Map<int,string>(List<int>)`)。closed な型の member で parameter の型が型 parameter を含むものは、閉じた型の後に宣言の型を持つ (`Put(int:!0)`。`Box<int>` の `Put(T)` と `Put(int)` を分ける)。宣言した constructor は `new(int)` (`new` という名前の method は `@new(int)`)、operator は metadata の名前の `op_Multiply(Vec,float)`。`ExMethod.CsName` は C# の名前で、host が method を名前で引く所 (下) が使う。
下の表は `IlRef` を、それが指すものの名前で書く。
型 (`IlType`) の宣言した型と、enum の型を渡す組み込みの呼び出し (`String.FormatEnum` の引数) は、export の項の名前の文字列で型を指す。

### 式 (IlExpr)

式はどれも `Ty` (`IlType?`) を持つ。C# の式 1 つから作った IL の式には、その式の検査済みの型が入る。
builder が自分で組み立てた式は、literal、文字列化の呼び出し、object の生成のように型が決まっているものと、二項・単項演算、struct の copy、nullable の操作、cast、型の検査、三項、添字、lifted の演算のように operand から型が決まるもの (`Compiler/IlTyping.cs`) が `Ty` を持つ。builder が宣言した一時の変数、`self`、field の参照は、宣言した型か、入れる値の型を持つ。
呼び出しは返す値の型を持つ (値を返さなければ `void`。out で返る値の型は、受ける変数が持つ)。
診断の無い program の IL で `Ty` が null なのは、`null` の literal だけである。`null` は行き先 (代入先、引数、比較の相手) が型を決める。local (`IlLocal`) の型は、宣言の Type か、初期値の `Ty` が持つ (どちらも無いのは捨てる変数 `_` だけ)。この 2 つの条件は export のたびに検査し (`Compiler/IlTypeCheck.cs`)、外れた式と local は内部 error にする。

同じ検査が、演算の operand の型も見る。backend はこれを通った IL だけを受け取り、同じことを検査し直さない。整数の型は int、char、byte、uint、short、ushort、sbyte、enum で、数値はそれに float を加えたもの。

| 演算 | operand |
|---|---|
| `IlBin` の AddNum、Sub、Mul、DivNum、RemNum、Lt、Le、Gt、Ge | 両方が整数か、両方が float (int と float が出会う所は、builder が int を float に変換する。演算は int を float に上げない) |
| `IlBin` の And、Or | 両方が bool |
| `IlBin` の Concat | 両方が string (整数は `IntToString`、float は `FloatToString` などで文字列にして渡す) |
| `IlBin` の Eq、Ne | 同じ型。片方が null の literal でもよい。整数の型どうしは違う型でもよい。型の違う参照 (interface と class など) は、両方を `IlUpcast` で object にして比べる |
| `IlBin` の Coalesce | 同じ型の参照 (右は null の literal でもよい)。左が null でなければ左、null なら右。右は左が null のときだけ評価する |
| `IlBin` の BitAnd、BitOr、BitXor、Shl、Shr | 両方が整数 |
| `IlUn` の Neg | 数値 |
| `IlUn` の Not | bool |
| `IlUn` の BitNot、ToFloat | 整数 |
| `IlLiftedBin`、`IlLiftedUn`、`IlNullableHasValue`、`IlNullableValue`、`IlNullableGetOrDefault` の E | 値型の `T?` (null の literal も可) |
| `IlLiftedBin` の And、Or | 両方が `bool?` |
| `IlLiftedUn` | Not は `bool?`、BitNot は整数の `T?`、他は数値の `T?` |
| `IlNullableWrap` の Type | 値型 (`--ref` の型は名前で引くので通す) |
| `IlIsType`、`IlCast`、`IlAs` の E、`IlRefCast` の Value | 参照 (null の literal も可)。値を自分の型へ cast する所に node は無く、値そのものになる |
| `IlNumericConvert` の Value | 数値、数値の `T?`、object、型引数の値 |
| `IlWith` の Src | class か struct (`--ref` の型は名前で引くので通す) |
| `IlDynCall` の Callee | delegate |
| `IlTernary`、`IlIf` の枝、`IlWhile` の条件 | bool |
| `IlNumericFor` の Start と Limit | 整数 |
| `IlIndex` の Idx | 受け手が List、配列、Dictionary の Keys と Values、string、Utf8Bytes なら整数。Dictionary なら key の型の場所 |
| `IlLen` の E | List、配列、Dictionary の Keys と Values、string |
| `IlForeachList` の Coll | List、配列、Dictionary の Keys と Values、HashSet、Queue |
| `IlForeachDict` の Coll、`IlForeachRunes` の Str | Dictionary、string |
| `IlCall` の引数 | 組み込みの操作の表 (`Compiler/BuiltinTable.cs`) の行が書く個数と種類 (要素、key、value は、最初の引数の容器が持つ型の場所。backend が変換のときに読む引数は literal。関数と Random は null の検査を通したもの) |
| `IlStructCopy` の E | struct (Nullable なら、その `T?`)。`T?` へ包む値は、包む前に copy する |

値が入る場所は型を持ち、値の型は場所の型と同じである。builder が値を場所の型に合わせ、backend は行き先を見て値を変えない。同じ検査がこれも見る。参照型の `?` は型を変えない (`string?` と `string` は同じ型。`IlType` の Kind はどちらも Nullable で、IsAnnotation が参照型の `?` を、IsNullableValue が値型の `T?` を表す)。null の literal は場所の型になる。closure と method group は場所の delegate の型になる。

| 場所 | 場所の型 |
|---|---|
| `IlAssign` の値 | 代入先の `Ty` |
| `IlLocal`、`IlTemp` の初期値 | local の Type |
| field の初期値 (`ExField.Init`) | field の Type |
| `IlReturn` の値 | それを囲む method の ReturnType。closure の中では closure の返す型、field の初期値の body では field の Type |
| 式が本体の closure の本体 | closure の返す型 |
| `IlStaticCall`、`IlInvoke`、`IlNewObj`、`IlHostCall`、`IlDynCall` の引数 | 呼び出し先の仮引数の型 (receiver は除く)。引数は仮引数より多くない |
| base の constructor の引数 (`ExCtor.BaseArgs`) | base の constructor の仮引数の型 |
| 仮引数の省略時の値 (`ParameterDefaults`) | 仮引数の型 |
| `IlTernary` の 2 つの枝 | `IlTernary` の `Ty` |
| `IlNewList`、`IlArrayOf` の要素、`IlNewDict` の key と value | ElementType、KeyType と ValueType |
| `IlNullableWrap` の E | Type |
| `IlNullableGetOrDefault` の Default | `IlNullableGetOrDefault` の `Ty` |
| `IlWith` の上書きの値、`IlNewRecord` の member の値 | その名前の field の型 |

型を変えるのは次の node である。

- 値型の `T?` の場所へ `T` の値: `IlNullableWrap` で包む。
- 整数の型: 実行時には 1 つの整数なので、builder は literal や演算を int で組むが、式には C# で検査した型 (char、byte、enum など) を付け、複合代入と `++`・`--` の新しい値には場所の型を付ける。
- object、class、interface、string の場所へ別の型の値: 広い型へは `IlUpcast` (値型から object へは box になる)、狭い型へは `IlAs`。
- int から float へ: `IlUn` の ToFloat か `IlNumericConvert` (定数は float の literal になる)。double は float として計算するので、double への変換も同じである。

文字列にする処理 (`Console.WriteLine`、連結、補間) は、変換の前の型の値から文字列を作るので、`IlUpcast` を通さない値を受け取る。
double の場所は subset の外で、backend が報告する (double の式の値は float なので、この検査は double の場所へ入る float を通す)。

`Ty` は値の型である: double の式は float、Rune の式は int になる (il-spec §3)。null の literal は自分の型を持たず、置かれる先が型を決めるので `Ty` は null である。
tcs VM と C は、`Ty` のある式ではそれを自分の型に写して使い、`Ty` の無い式だけを自分で推論する。
下の表は `Ty` と `Origin` を省いて書く。

| ノード | 意味 |
|---|---|
| IlLit(Kind, I, F, S) | literal の値。Kind (`IlLitKind`: Null / Bool / Int / Float / String) が読む member を決める: Bool と Int は I (bool は 0 / 1、char は code unit、uint は同じ 32 bit の int、int.MinValue もそのまま。enum の member は値で、Ty が enum の型)、Float は F (f32 の値。NaN と ±∞ も値のまま)、String は S (escape の無い値)。作り方と診断の表示は `IlLiterals` |
| IlVar(Name) | local / parameter / receiver (`<this>`)。compiler が作る local は `<t0>` のように `<` を持ち、program の local と同じ名前にならない。型や namespace の名前は入らない (static な参照は `IlStaticCall`、`IlStaticField`、`IlHostCall`、`IlHostValue`、enum の member は `IlLit`) |
| IlField(Recv, Field) | field place 読み (il-spec §10)。Field は field (auto property と record の positional parameter はその field。KeyValuePair の Key と Value、Utf8Bytes の Length は組み込みの member) への参照。class の field の Recv は IlNonNull を通すか、null にならない式 |
| IlNonNull(E) | 参照 E の null の検査。null なら fault、そうでなければ E の値 (il-spec §9) |
| IlStaticField(Field) | program が宣言した型の static field (static auto property も) の place。読みと、代入の target。Field の Owner は型の export の項の名前、Name は field の名前 (`ExField.Name`) |
| IlIndex(Recv, Idx, PlusOne) | 要素 place。PlusOne が真なら List / 配列の 0 始まりの添字、偽なら Dictionary の key |
| IlLen(E) | List.Count / 配列の Length |
| IlBin(Op, L, R) | 型解決済み二項演算 (§4-6)。op は AddNum / Concat / Sub / Mul / DivNum (float の除算) / RemNum (float の剰余) / Eq / Ne / Lt / Le / Gt / Ge / And / Or / BitAnd / BitOr / BitXor / Shl / Shr / Coalesce (参照の `??`、および連結の中で null の string を "" にする所)。整数の除算と剰余は IlCall(IntDiv / IntRem)、float→int cast は IlCall(FloatToInt) (0 方向 truncation)、`(char)x` は IlCall("__tcs_char") (0〜255 の外は fault。char / byte と範囲内の定数からの cast には付かない)。And / Or は bool の短絡。Coalesce は null の合体 (左が null でなければ左、null なら右を評価する。文字列の連結の operand の null を `""` にする `x Coalesce ""` など)。Shl / Shr は C# 意味論 (count & 31、Shr は算術。tcs VM は `SHL_I32` / `SHR_I32`、C は `tcs_shl` / `tcs_shr`) |
| IlUn(Op, E) | Neg / Not / BitNot / ToFloat (ToFloat は IlLiftedUn でだけ使う) |
| IlTernary(Cond, T, F) | 条件式。tcs VM は分岐と結果の register、C は `?:` |
| IlCall(Op, Args) | 組み込みの runtime の操作。Op は `BuiltinOp` で、受ける引数と、operation か値を作るだけか (Effect) は `Compiler/BuiltinTable.cs` の行が決める (検査が見る)。主なもの (§13: `Math*`、`String*`、`List*` (`ListAdd`、`ListRemoveAt` は 0 始まりの添字。`ListClear` と `DictClear` は receiver だけを引数に取り、runtime の clear になる)、`Dict*`、`HashSet*`、`Queue*`、`Char*`、`Utf8*`、`Random*` (Random を最初の引数に取る)、`WriteLine` / `WriteLineEmpty` / `Write` (Console.WriteLine / Write)、`GetEnv`、`IntParse` / `FloatParse` (int.Parse / float.Parse)、`CharToString` (char → 1 byte string)、`StringToUpper` / `StringToLower`、`FloatRem` (f32 の %)、`RefEq` (参照の比較)、`GcCollect` (GC.Collect)、`IntDiv`、`IntRem`、`IntToString` / `FloatToString` / `BoolToString` / `ValueToString` (文字列化) など)。数の型で違う runtime の関数になる操作は型ごとの行 (`MathMinInt` / `MathMinFloat`) で、省ける引数を持つ method は行が分かれる (`MathRound` / `MathRoundDigits`、`StringSplit` / `StringSplitWhite`、`ListSort` / `ListSortBy`) |
| IlStaticCall(Callee, Args) | program が宣言した関数の呼び出し。Callee は method、accessor、struct の constructor、struct の等価 (`op_Equality`) への参照で、Owner は型の export の項の名前 (`ExClass.Name` / `ExStruct.Name`)、Name はその method (`ExMethod.Name`) か constructor (`ExCtor.Name`) の名前。static method と static accessor (`get_X` / `set_X`) は引数だけ、struct の member は receiver を先頭に取る。class の instance method を Owner を決めて呼ぶ形 (文字列化で呼ぶ `ToString` の override) も receiver が先頭。組み込みと同じ名前の型 (`Char`、`Random`) でも program の関数を指す。--ref の型の関数はこの node にならない |
| IlHostCall(Callee, Args) | host の関数 (--ref の型の method) の呼び出し。Callee.Full (`Owner.Name`) が関数の項の名前 (`ExForeignMethod.Name`)。static method は引数だけ、receiver を持つ method は receiver を先頭に取り、host の実装を直接呼ぶ。out を持つ関数は `IlCallOut` の Call に置く |
| IlHostValue(Value) | host の値 (--ref の型の static field)。読むたびに host に聞く。Value.Full が値の項の名前 (`ExForeignValue.Name`) |
| IlDynCall(Callee, Args) | 値の式 callee (delegate の変数、field、式) の呼び出し。Callee は IlNonNull を通すか、null にならない式 |
| IlInvoke(Recv, Method, Args) | Method は method か accessor への参照 (Random の method は組み込みの操作の `IlCall`)。インスタンスメソッド (interface の呼び出しは実行時型で解決 §9)。Recv は IlNonNull を通すか、null にならない式 |
| IlNewObj(Ctor, Args) | class 生成 (§9: default 初期化→ctor)。Ctor は constructor への参照で、Owner が型、Name が constructor の名前 (型が宣言なしに持つものは `new`)。struct は引数の無い zero 値 |
| IlNewList(ElementType, Items) | 新しい List。Items の要素を順に持つ (無ければ空の List) |
| IlArrayOf(ElementType, Items) | Items の要素を持つ新しい配列 (`new T[] { ... }`) |
| IlNewDict(KeyType, ValueType, Pairs) | 新しい Dictionary。Pairs の key と value の組を順に Add と同じに足す (同じ key が 2 度あれば fault。無ければ空の Dictionary) |
| IlNewRecord(ObjectType, Members) | host が宣言した型 (`--ref` の data class か struct) の新しい値。Members は名前と値の組 (`name = v`) で、順に書く |
| IlNewArray(ElementType, Length) | 固定長配列生成 (§11)。要素は ElementType の default 値 (zero、struct の zero 値、null) で、tcs VM と C は zero で初期化する |
| IlNewQueue(Type) / IlNewHashSet(Type) | 空の Queue / HashSet の生成。Type は作る型 |
| IlNumericConvert(Value, TargetType, Unbox) | 数の変換 (TargetType は int / float)。object の値からなら unbox で、実行時の型が違えば fault。Unbox はその印で、tcs VM と C は読まない (Value の型と TargetType から検査を作る) |
| IlRefCast(Value, TargetType) | 参照の値の cast。tcs VM と C は TargetType から実行時の型の検査を作る |
| IlStructCopy(E, Nullable) | 値型の copy 地点 (§10)。Nullable は E が struct の T? (値があるときだけ中を copy)。tcs VM は register の move か heap との間の葉の load / store、C は素の値代入 |
| IlIsType(E, Target) | 型 test (null 偽 §9)。Target は Class (T またはその派生)、Interface か HostInterface (実装の test)、List (要素の型まで同じ List) |
| IlIsPrimType(E, Type) | object の中の値のプリミティブの型 test。Type (`IlPrimType`) は String / Bool / Int / Float / Number (int か float)。tcs VM は box の型を見る。C は未対応 (emit error) |
| IlClosure(Ordinal, Params, Body / ExprBody, Free) | closure。Ordinal は、それが書かれた body の closure のうち何番目か (書かれた順。入れ子の closure は外側の closure の body の中で数える) で、その body の identity と合わせて関数の identity になる (tcs VM の関数の名前は `外側の関数<lambdaN:本文の指紋>`、C は `tcs_closureN_of_外側の関数`。field の初期値の body の closure は `型.field` を外側の名前にする)。診断用のテキストと本文の指紋には入らない。capture は変数単位 (§7)。Free は外から捕捉する変数の名前 (初めて現れる順。入れ子の closure が捕捉するものも含む)。builder が closure を作るときに決め (`Compiler/IlCaptures.cs`)、backend は Free に載った名前の変数を cell に置く。ExprBody は変数を宣言しない。order した後の body が値の return 1 つか、値を捨てる式 1 つなら ExprBody (その式は文の値の全体なので operation でもよい)、それ以外 (一時の変数や、`is` の pattern と `out var` の local を持つものを含む) は Body になる |
| IlMethodGroup(Method) | static method の method group (delegate への変換)。tcs VM は関数を指す closure、C は値渡しの thunk で、どちらも struct の parameter を値で渡す (§10) |
| IlWith(Src, Overrides) | record with (shallow copy + 上書き)。Overrides は member (field への参照) と値の組。record class なら実行時型の layout で copy、record struct なら値 copy |
| IlNullableWrap(E, Type) | T → T? (Type = T) |
| IlUpcast(E) | 広い型への暗黙の変換。`Ty` が行き先の型: class → 基底 class、class → 実装する interface、interface → 継承元の interface、参照 → object、値 → object (box) |
| IlAs(E) | 狭い型への変換 (C# の `as`)。`Ty` が行き先の class、interface、string: 実行時の型がそれに合えばその参照、合わなければ null。pattern の変数は入力をこれで受け取り、その後で変数に対して pattern を照合する |
| IlNullableHasValue(E) | HasValue / `!= null` / `is not null` |
| IlNullableValue(E) | .Value (値なしは fault) |
| IlNullableGetOrDefault(E, Default) | `??` / GetValueOrDefault。Default は T か T?、値なしのときだけ評価 |
| IlLiftedBin(Op, L, R) / IlLiftedUn(Op, E) | lifted 演算子 (il-spec §3)。op は IlLiftedOp (DivInt / RemInt を含む) |
| IlCast(E, Type) | user class / record への明示 downcast。Type は型への参照。upcast と同型は IL に現れない (透過)。実行時型が Type 系でなければ fault |

### 文 (IlStat) — Origin (IlPos。C# のファイル、行、列) を持つ。`tcs vm --trace` と VM の行の情報が使い、意味論には関わらない

| ノード | 意味 |
|---|---|
| IlBlock(Stats) | 文列 (scope。IlIf 等の arm が持つ) |
| IlTemp(Name, Init, Type) | 一時の変数。Init の値を持ち、同じ block の後ろの文がちょうど 1 度読む。文の値の全体でない operation の値を order が置く。tcs VM は register を割り当てず、operation に、読む所の register へ値を書かせてよい (vm-design §7.3) |
| IlLocal(Name, Init?, Type?) | 変数導入 (identity は §7)。Type は宣言型 (var も推論型、is-pattern / out var の前宣言も symbol 型)。Init が null の literal / closure / 派生型のときは backend は Type を優先する |
| IlAssign(Target, Value) | place への store (§10) |
| IlCallOut(Targets, Call) | 場所も書く呼び出し (out 引数を持つ呼び出し)。Call が走り、その後で `Targets` = [戻り値 (void なら無し), out...] の local が値を受け取る。Call は out を除いた引数の呼び出しで、out の順は `ExMethod.OutParameters` の順。`IntTryParse` / `FloatTryParse` と `DictTryGet` も同じ形 (Targets = [見つかったか, 値]) |
| IlLabeled(Label, Body) | Body の文の並び。中の `IlLeave(Label)` がこの文の終わりへ進む。Body は scope ではない (中で宣言した local は外の block のもの)。switch 文の途中の break と、operation を持つ条件の短絡 (il-spec §4) がこれになる。tcs VM は終わりの label への jump、C は後ろの label への goto |
| IlLeave(Label) | それを囲む `IlLabeled(Label)` の終わりへ進む。loop の break / continue とは別で、loop をまたいでもよい |
| IlCallStat(Call) | 呼び出し文 |
| IlIf(Arms, Else?) | if/elseif 連鎖 |
| IlWhile(Cond, Body, Trailer?) | while。Trailer は body の後、次の test の前に走る (body が continue しても走る): for の incrementors と、do-while の test (条件は true の literal で、Trailer の最後が `IlIf(!cond) { IlBreak }`)。Trailer の中の IlBreak は loop を抜ける |
| IlNumericFor(Var, Start, Limit, Inclusive, Body) | 数値 for 最適化形。int の Var を Start にし、`Var < Limit` (Inclusive なら `Var <= Limit`) の間、本文の後に Var を 1 増やして (wrap する) 繰り返す。Limit は Start の後に 1 回だけ評価する。制御変数が int か char か int を元にする enum (`++` が 32 bit の符号つきの加算だけになる型) で、比較が int どうし (char と enum も) で、Limit が for の間に変わらず (定数か、lambda を含む member の本体のどこでも書かれない局所変数)、本文が制御変数に書かず捕捉もしないと builder が示せた場合のみ現れる。backend は比較を C# の条件のまま素の for にしてよい (while + 単一変数と観測等価) |
| IlForeachList(Var, Coll, Body) | List / 配列 / Queue の foreach (反復変数は反復ごと §7)。List と Queue は長さと変更の回数を始めに読み、反復に進むたびに (終わりを見つける回も) 比べて、変わっていれば fault する |
| IlForeachDict(Var, Coll, Body) | Dictionary の foreach (KeyValuePair 相当) |
| IlForeachRunes(Var, Str, Body) | `string.EnumerateRunes()` の foreach (runtime/utf8 で code point を読む) |
| IlBreak / IlContinue / IlReturn(Value?) | 制御 (§8)。IlBreak と IlContinue は最も内側の loop のもの |
| IlDo(Body) | スコープ隔離 (temp local) |

## C backend が負う義務

il-spec 付録 B（signed wrap、-ffp-contract=off、excess precision 排除、bounds/null/zero check、fault の決定性）。C backend は GNU statement expression（gcc/clang 拡張）に依存する — 対象 toolchain (arm-none-eabi-gcc) では成立するが MSVC 非対応の移植性制約として明記する。object model は `docs/tcs/object-model.md`。digest 検証は `tests/tcs/DigestKernels/` の kernel（期待値は `perf/CONTRACT.md` 末尾）。

## tcs VM が負う義務

il-spec 付録 A。

## 未カバー（backend 側で拒否してよい）

- Body == null の method（診断構文、method group 参照等）
(2026-07-18 時点で契約は完備: top-level 文は export が作る class (`Result.TopLevelClass`。`TopLevel`) の static な `Main` の本体、entry は `Compiler/IlEntry.cs` が決める (`static void Main()` を持つ class。top-level 文があればそれ)、operator は
`Names.Operator` の名前 (`op_Addition(V,V)`、`op_Multiply(V,float)` のように parameter の型を持つ) の static ExMethod として Methods に現れ、呼び出し箇所は IlStaticCall)
