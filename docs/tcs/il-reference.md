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
//            現れる。Init は initializer の IL (無ければ null → default 値)
//   .LayoutHash                  — migration metadata (il-spec §14)。
//                                  instance field の (名前:型;) 列の FNV-1a。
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
//     Name は呼び出しの IlNewObj.Ctor / IlStaticCall("S", Name) と同じ (`new`、`new__int`)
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
//   / Ctors (explicit または positional、IlStaticCall("S", "ctor", args)、複数なら `ctor__float` の形)
//   / IsRecord (==/!= は IlStaticCall("S", "op_Equality"))
// result.Enums: enum 名 (hot reload の added field default 判定)
// result.EnumTypes: List<ExEnum> — enum の定数表 (Name / MemberNames (user の enum は C# の名前、--ref の enum は host の名前) /
//   MemberValues (int 値))。値を文字列にするときに引く。IL 上の enum の member の参照は値の Int の literal
//   (Ty は enum の型) で、この表を引かない
```

シリアライズ形式は定義しない（v0 決定 — il-spec §1）。backend は compiler と同じ process で in-memory の IL を読む (tcs VM の `.tcsb` は IL ではなく VM の bytecode)。`tests/tcs/Entry/IlExport.cs` の `TinyCs.IlExport.Export` は .NET のテストのための入口で、`specializeGenerics` を真にすると tcs VM と C が読むのと同じ単相化した IL を返す。

## ノードカタログ (`Compiler/Il.cs`)

意味論は il-spec の該当節に従う。tcs VM と C の backend が読まない field はそう書く。

型を持つ field (node の Type、ElementType、KeyType、ObjectType、TargetType と、export の field、引数、戻り値の型) は `IlType` (`Compiler/IlType.cs`) である。
`IlTypes.Type` が検査済みの型 (`TypeSym`) から作り、種類 (`IlTypeKind`) で次を見分ける。

- 組み込みの型: Void、Int、Float、Bool、String、Object、Char、Byte、UInt、Short、Utf8Bytes、Random。
- 宣言した型: Class、Struct、Interface、Enum。program の型も `--ref` の型も tuple も同じで、`Name` は export の項 (`ExClass.Name` など) の名前 (`IlTypes.EntryName` が決める)。
- HostInterface: `--ref` の module の interface。host が宣言し、export に項は無い。`Name` は host での名前。
- 形のある型: Array、Nullable、List、Dict、HashSet、Queue、KeyValuePair、DictKeys、DictValues、Func。要素や引数は `Args`、戻り値は `Ret`。
- Generic: 閉じていない generic の型 (単相化していない IL)。
- Named: どの backend にも無い型 (subset の外の double、型引数)。backend はそこで止める。

tcs VM と C は種類と `Name` を自分の型に写し、表示名から型を引かない。
`IlType.Text` は型の表示名で、layout hash、lambda の本文の指紋、error の message に使う。
宣言した型を名前で指す field (IlNewObj の TypeName、IlCast の TypeRef など) は export の項の名前の文字列である。

### 式 (IlExpr)

式はどれも `Ty` (`IlType?`) を持つ。C# の式 1 つから作った IL の式には、その式の検査済みの型が入る。
builder が自分で組み立てた式は、literal、文字列化の呼び出し、object の生成のように型が決まっているものと、二項・単項演算、括弧、struct の copy、nullable の操作、cast、型の検査、三項、添字、lifted の演算、一直線で最後にだけ return がある iife のように operand から型が決まるもの (`Compiler/IlTyping.cs`) が `Ty` を持つ。builder が宣言した一時の変数、`self`、field の参照は、宣言した型か、入れる値の型を持つ。
呼び出しは返す値の型を持つ (値を返さなければ `void`。out で返る値の型は、受ける変数が持つ)。
診断の無い program の IL で `Ty` が null なのは、`null` の literal と、それを包む括弧だけである。`null` は行き先 (代入先、引数、比較の相手) が型を決める。local (`IlLocal`) の型は、宣言の Type か、初期値の `Ty` が持つ (どちらも無いのは捨てる変数 `_` だけ)。この 2 つの条件は export のたびに検査し (`Compiler/IlTypeCheck.cs`)、外れた式と local は内部 error にする。

同じ検査が、演算の operand の型も見る。backend はこれを通った IL だけを受け取り、同じことを検査し直さない。整数の型は int、char、byte、uint、short、ushort、sbyte、enum で、数値はそれに float を加えたもの。

| 演算 | operand |
|---|---|
| `IlBin` の AddNum、Sub、Mul、DivNum、RemNum、Lt、Le、Gt、Ge | 両方が整数か、両方が float (int と float が出会う所は、builder が int を float に変換する。演算は int を float に上げない) |
| `IlBin` の And、Or | 両方が bool |
| `IlBin` の Concat | 両方が string (整数は `__tcs_str`、float は `__tcs_fstr` などで文字列にして渡す) |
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
| `IlTernary`、`IlIf` の枝、`IlWhile`、`IlRepeat` の条件 | bool |
| `IlNumericFor` の Start と Limit | 整数 |
| `IlIndex` の Idx | 受け手が List、配列、Dictionary の Keys と Values、string、Utf8Bytes なら整数。Dictionary なら key の型の場所 |
| `IlLen` の E | List、配列、Dictionary の Keys と Values、string |
| `IlForeachList` の Coll | List、配列、Dictionary の Keys と Values、HashSet、Queue |
| `IlForeachDict` の Coll、`IlForeachRunes` の Str | Dictionary、string |
| `IlCall` の引数 | callee は組み込みの一覧 (`Compiler/IlBuiltins.cs`) にある名前で、引数はその一覧が書く個数と種類 (要素、key、value は、最初の引数の容器が持つ型の場所。backend が変換のときに読む引数は literal) |
| `IlStructCopy` の E | struct (Nullable なら、その `T?`)。`T?` へ包む値は、包む前に copy する |

値が入る場所は型を持ち、値の型は場所の型と同じである。builder が値を場所の型に合わせ、backend は行き先を見て値を変えない。同じ検査がこれも見る。参照型の `?` は型を変えない (`string?` と `string` は同じ型。`IlType` の Kind はどちらも Nullable で、IsAnnotation が参照型の `?` を、IsNullableValue が値型の `T?` を表す)。null の literal は場所の型になる。closure と method group は場所の delegate の型になる。

| 場所 | 場所の型 |
|---|---|
| `IlAssign` の値 | 代入先の `Ty` |
| `IlLocal` の初期値 | local の Type |
| field の初期値 (`ExField.Init`) | field の Type |
| `IlReturn` の値 | それを囲む method の ReturnType。closure の中では closure の返す型、`IlIife` の中ではその `Ty` |
| 式が本体の closure の本体 | closure の返す型 |
| `IlStaticCall`、`IlInvoke`、`IlNewObj`、`IlHostCall`、`IlDynCall` の引数 | 呼び出し先の仮引数の型 (receiver は除く)。引数は仮引数より多くない |
| base の constructor の引数 (`ExCtor.BaseArgs`) | base の constructor の仮引数の型 |
| 仮引数の省略時の値 (`ParameterDefaults`) | 仮引数の型 |
| `IlTernary` の 2 つの枝 | `IlTernary` の `Ty` |
| `IlTable` の要素と key | ElementType と KeyType |
| `IlNewArray` の Default | ElementType |
| `IlNullableWrap` の E | Type |
| `IlNullableGetOrDefault` の Default | `IlNullableGetOrDefault` の `Ty` |
| `IlWith` の上書きの値、object 初期化子の `IlTable` の名前つきの値 | その名前の field の型 |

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
| IlVar(Name) | local / parameter / `self`。型や namespace の名前は入らない (static な参照は `IlStaticCall`、`IlStaticField`、`IlHostCall`、`IlHostValue`、enum の member は `IlLit`) |
| IlField(Recv, Name) | field place 読み (il-spec §10)。class の field の Recv は IlNonNull を通すか、null にならない式 |
| IlNonNull(E) | 参照 E の null の検査。null なら fault、そうでなければ E の値 (il-spec §9) |
| IlStaticField(Owner, Name) | program が宣言した型の static field (static auto property も) の place。読みと、代入の target。Owner は型の export の項の名前、Name は field の名前 (`ExField.Name`) |
| IlIndex(Recv, Idx, PlusOne, Unchecked) | 要素 place。PlusOne が真なら List / 配列の 0 始まりの添字、偽なら Dictionary の key。Unchecked (要素が null になりうる配列) は tcs VM と C が読まない |
| IlLen(E) | List.Count / 配列の Length |
| IlBin(Op, L, R) | 型解決済み二項演算 (§4-6)。op は AddNum / Concat / Sub / Mul / DivNum (float の除算) / RemNum (float の剰余) / Eq / Ne / Lt / Le / Gt / Ge / And / Or / BitAnd / BitOr / BitXor / Shl / Shr / Coalesce (参照の `??`、および連結の中で null の string を "" にする所)。整数の除算と剰余は IlCall("__tcs_idiv" / "__tcs_irem")、float→int cast は IlCall("__tcs_trunc") (0 方向 truncation)、`(char)x` は IlCall("__tcs_char") (0〜255 の外は fault。char / byte と範囲内の定数からの cast には付かない)。And / Or は bool の短絡。Coalesce は null の合体 (左が null でなければ左、null なら右を評価する。文字列の連結の operand の null を `""` にする `x Coalesce ""` など)。Shl / Shr は C# 意味論 (count & 31、Shr は算術。tcs VM は `SHL_I32` / `SHR_I32`、C は `tcs_shl` / `tcs_shr`) |
| IlUn(Op, E) | Neg / Not / BitNot / ToFloat (ToFloat は IlLiftedUn でだけ使う) |
| IlParen(E) | 括弧 (評価順は §4 で規定済み — 表示用) |
| IlTernary(Cond, T, F) | 条件式。tcs VM は分岐と結果の register、C は `?:` |
| IlCall(Callee, Args) | 組み込みの呼び出し。callee の名前と受ける引数は `Compiler/IlBuiltins.cs` の一覧にあるものだけである (検査が見る)。主なもの (§13: Math.*, String.*, List.* (List.Add、List.RemoveAt は 0 始まりの添字。List.Clear と Dict.Clear は receiver だけを引数に取り、runtime の clear になる), Dict.*, Char.*, TinySystem.*, \_\_tcs_writeline / \_\_tcs_write (Console.WriteLine / Write), \_\_tcs_getenv, \_\_tcs_iparse / \_\_tcs_fparse (int.Parse / float.Parse), \_\_tcs_cstr (char → 1 byte string), \_\_tcs_upper / \_\_tcs_lower, \_\_tcs_fmod (f32 の %), \_\_tcs_refeq (参照の比較), \_\_tcs_gc_collect (GC.Collect), \_\_tcs_idiv, \_\_tcs_irem, \_\_tcs_str / \_\_tcs_fstr / \_\_tcs_bstr / \_\_tcs_nstr (文字列化) など) |
| IlStaticCall(Owner, Method, Args) | program が宣言した関数の呼び出し。Owner は型の export の項の名前 (`ExClass.Name` / `ExStruct.Name`)、Method はその method (`ExMethod.Name`) か constructor (`ExCtor.Name`) の名前。static method と static accessor (`get_X` / `set_X`) は引数だけ、struct の member は receiver を先頭に取る。class の instance method を Owner を決めて呼ぶ形 (文字列化で呼ぶ `ToString` の override) も receiver が先頭。組み込みと同じ名前の型 (`Char`、`Random`) でも program の関数を指す。--ref の型の関数はこの node にならない |
| IlHostCall(Name, Args) | host の関数 (--ref の型の method) の呼び出し。Name は関数の項の名前 (`ExForeignMethod.Name`)。static method は引数だけ、receiver を持つ method は receiver を先頭に取り、host の実装を直接呼ぶ。out を持つ関数は `IlMultiAssign` の値に置く |
| IlHostValue(Name) | host の値 (--ref の型の static field)。読むたびに host に聞く。Name は値の項の名前 (`ExForeignValue.Name`) |
| IlDynCall(Callee, Args) | 値の式 callee (delegate の変数、field、式) の呼び出し。Callee は IlNonNull を通すか、null にならない式 |
| IlInvoke(Recv, Method, Args) | インスタンスメソッド (interface の呼び出しは実行時型で解決 §9)。Recv は IlNonNull を通すか、null にならない式 |
| IlNewObj(TypeName, Args, Ctor) | class 生成 (§9: default 初期化→ctor)。Ctor は constructor の名前 (既定は `new`)。struct は引数の無い zero 値 |
| IlTable(Entries, ElementType, KeyType, IsArray, ObjectType) | List / 配列 / Dictionary の literal と object initializer の項の並び。entry = 配列項 / Key つきの項 / NameKey つきの項 (`name = v`)。ElementType は配列 / List の要素型、KeyType は Dictionary の key の型、IsArray は配列、ObjectType は NameKey の項で作る型 (`--ref` の data class か struct) |
| IlNewArray(ElementType, Length, Default) | 固定長配列生成 (§11)。Default は要素の default 値 (値型は IL、struct は IlNewObj の zero 値、参照型は null)。tcs VM と C は zero 初期化で、Default を読まない |
| IlNewQueue(Type) / IlNewHashSet(Type) | 空の Queue / HashSet の生成。Type は作る型 |
| IlNumericConvert(Value, TargetType, Unbox) | 数の変換 (TargetType は int / float)。object の値からなら unbox で、実行時の型が違えば fault。Unbox はその印で、tcs VM と C は読まない (Value の型と TargetType から検査を作る) |
| IlRefCast(Value, TargetType) | 参照の値の cast。tcs VM と C は TargetType から実行時の型の検査を作る |
| IlStructCopy(E, Nullable) | 値型の copy 地点 (§10)。Nullable は E が struct の T? (値があるときだけ中を copy)。tcs VM は register の move か heap との間の葉の load / store、C は素の値代入 |
| IlIsType(E, Target) | 型 test (null 偽 §9)。Target は Class (T またはその派生)、Interface か HostInterface (実装の test) |
| IlIsPrimType(E, Type) | object の中の値のプリミティブの型 test。Type (`IlPrimType`) は String / Bool / Int / Float / Number (int か float)。tcs VM は box の型を見る。C は未対応 (emit error) |
| IlIife(Stats) | 式位置の逐次実行 (switch 式・?. 等の lowering 産物)。tcs VM は結果の register を持つ block に、C は GNU statement expression に展開する |
| IlClosure(Params, Body / ExprBody, Free) | closure。capture は変数単位 (§7)。Free は外から捕捉する変数の名前 (初めて現れる順。入れ子の closure が捕捉するものも含む)。builder が closure を作るときに決め (`Compiler/IlCaptures.cs`)、backend は Free に載った名前の変数を cell に置く。ExprBody は変数を宣言しない。bound tree を通る body の closure は、order した後の body が値の return 1 つか、値を捨てる式 1 つなら ExprBody、それ以外 (一時の変数や、`is` の pattern と `out var` の local を持つものを含む) は Body になる。`IlBuild` が作る closure は、式本体の lambda が ExprBody、変数を宣言する式本体と block の lambda が Body になる |
| IlMethodGroup(TypeRef, Method) | static method の method group (delegate への変換)。tcs VM は関数を指す closure、C は値渡しの thunk で、どちらも struct の parameter を値で渡す (§10) |
| IlWith(Src, Overrides) | record with (shallow copy + 上書き)。record class なら実行時型の layout で copy、record struct なら値 copy |
| IlStructDescriptor(TypeName, NewArgs, HasToString) | struct を入れた型引数の既定値の作り方。単相化した IL には現れない |
| IlNullableWrap(E, Type) | T → T? (Type = T) |
| IlUpcast(E) | 広い型への暗黙の変換。`Ty` が行き先の型: class → 基底 class、class → 実装する interface、interface → 継承元の interface、参照 → object、値 → object (box) |
| IlAs(E) | 狭い型への変換 (C# の `as`)。`Ty` が行き先の class、interface、string: 実行時の型がそれに合えばその参照、合わなければ null。pattern の変数は入力をこれで受け取り、その後で変数に対して pattern を照合する |
| IlNullableHasValue(E) | HasValue / `!= null` / `is not null` |
| IlNullableValue(E) | .Value (値なしは fault) |
| IlNullableGetOrDefault(E, Default) | `??` / GetValueOrDefault。Default は T か T?、値なしのときだけ評価 |
| IlLiftedBin(Op, L, R) / IlLiftedUn(Op, E) | lifted 演算子 (il-spec §3)。op は IlLiftedOp (DivInt / RemInt を含む) |
| IlCast(E, TypeRef) | user class / record への明示 downcast。upcast と同型は IL に現れない (透過)。実行時型が TypeRef 系でなければ fault |

### 文 (IlStat) — Origin (IlPos。C# のファイル、行、列) を持つ。`tcs vm --trace` と VM の行の情報が使い、意味論には関わらない

| ノード | 意味 |
|---|---|
| IlBlock(Stats) | 文列 (scope。IlIf 等の arm が持つ) |
| IlLocal(Name, Init?, Type?) | 変数導入 (identity は §7)。Type は宣言型 (var も推論型、is-pattern / out var の前宣言も symbol 型)。Init が null の literal / closure / 派生型のときは backend は Type を優先する |
| IlAssign(Target, Value) | place への store (§10) |
| IlMultiAssign(Targets, Values, Declare) | 多重代入 (分解 / out 引数)。自作メソッドの out の呼び出しは `Targets` = [戻り値 (void なら無し), out...]、`Values` = [out を除いた引数の call] で、out の順は `ExMethod.OutParameters` の順。Math.TryParse* と Dict.TryGet も同じ形 (Targets = [見つかったか, 値]) |
| IlBreakScope(Body) | break スコープ: 本文内のループに束縛されない IlBreak がここを抜ける (switch 文の早期 break)。continue は外側ループ束縛のまま。C は block + goto label |
| IlCallStat(Call) | 呼び出し文 |
| IlIf(Arms, Else?) | if/elseif 連鎖 |
| IlWhile(Cond, Body, Trailer?) | while。Trailer は for 脱糖の incrementors |
| IlRepeat(Body, Cond) | do-while |
| IlNumericFor(Var, Start, Limit, Inclusive, Body) | 数値 for 最適化形。int の Var を Start にし、`Var < Limit` (Inclusive なら `Var <= Limit`) の間、本文の後に Var を 1 増やして (wrap する) 繰り返す。Limit は Start の後に 1 回だけ評価する。制御変数が int か char か int を元にする enum (`++` が 32 bit の符号つきの加算だけになる型) で、比較が int どうし (char と enum も) で、Limit が for の間に変わらず (定数か、lambda を含む member の本体のどこでも書かれない局所変数)、本文が制御変数に書かず捕捉もしないと builder が示せた場合のみ現れる。backend は比較を C# の条件のまま素の for にしてよい (while + 単一変数と観測等価) |
| IlForeachList(Var, Coll, Body) | List / 配列 / Queue の foreach (反復変数は反復ごと §7)。List と Queue は長さと変更の回数を始めに読み、反復に進むたびに (終わりを見つける回も) 比べて、変わっていれば fault する |
| IlForeachDict(Var, Coll, Body) | Dictionary の foreach (KeyValuePair 相当) |
| IlForeachRunes(Var, Str, Body) | `string.EnumerateRunes()` の foreach (runtime/utf8 で code point を読む) |
| IlBreak / IlContinue / IlReturn(Value?) | 制御 (§8) |
| IlDo(Body) | スコープ隔離 (temp local) |

## C backend が負う義務

il-spec 付録 B（signed wrap、-ffp-contract=off、excess precision 排除、bounds/null/zero check、fault の決定性）。C backend は GNU statement expression（gcc/clang 拡張）に依存する — 対象 toolchain (arm-none-eabi-gcc) では成立するが MSVC 非対応の移植性制約として明記する。object model は `docs/tcs/object-model.md`。digest 検証は `tests/tcs/DigestKernels/` の kernel（期待値は `perf/CONTRACT.md` 末尾）。

## tcs VM が負う義務

il-spec 付録 A。

## 未カバー（backend 側で拒否してよい）

- Body == null の method（診断構文、method group 参照等）
(2026-07-18 時点で契約は完備: top-level 文は export が作る class (`Result.TopLevelClass`。`TopLevel`) の static な `Main` の本体、entry は `Compiler/IlEntry.cs` が決める (`static void Main()` を持つ class。top-level 文があればそれ)、operator は
`IlNames.OperatorName` の名前 (`__add`、overload は `__mul__V__float` のように parameter の型を付ける) の static ExMethod として Methods に現れ、呼び出し箇所は IlCall)
