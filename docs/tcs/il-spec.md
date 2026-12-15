# TinyC# IL 仕様 v0 (T211)

> Status: draft v0 (2026-07-18)。**意味論の正本**。位置づけは `docs/tcs/il-design.md`。
> 本文 §1-§15 は backend に依存せず規範を定める。各 backend の義務は付録。

## 1. スコープと適合

- IL は compiler (`Compiler`) が検査・診断した TinyC# プログラムの表現。IL は自前の型検査を持たず、型不整合な IL の挙動は未定義
- TinyC# プログラムの実行意味 = 本仕様が IL に与える意味。backend は
  **観測等価**な実行を提供する義務を負う。観測とは: Console 出力の列、
  エントリポイントの完了または fault (§12)、interop 境界 (§15) を通過する値
- backend は観測等価を保つ任意の変形を行ってよい。ただし §6 の f32 制約は
  観測等価の定義に含まれる（禁止事項は変形で導入できない）
- v0 の正規形は in-memory モデル（`Compiler/Il.cs` の object）。テキスト表記は診断用で非規範 (`tcs vm --dump-il`)。シリアライズ形式は決めていない (付録 C)

## 2. プログラム構造

module / class / record class / enum / interface / method / field。

- property・indexer・event・ループ構文・パターン・式位置の制御フロー・
  文字列補間は IL に存在しない（構築時 lowering 済み。examples 決定 1-2）
- enum は i32 定数の集合。実行時表現は i32。member の参照は IL を作るときに値の literal にする (--ref の enum も同じで、host には聞かない)。
  基底型に依る意味は IL を作るときに i32 の演算にする。
  8 / 16 bit の基底型への変換と演算の結果は基底型の範囲へ wrap する (符号なしは `v & 0xFF` / `v & 0xFFFF`、符号付きは `(v << 24) >> 24` / `(v << 16) >> 16`)。
  uint の enum の大小比較は両方の operand の符号の bit を反転してから比べ (`(a ^ int.MinValue) < (b ^ int.MinValue)`)、比較なしの `ListSort` は同じ比べ方の比較関数を渡す `ListSortBy(list, comparison)` にする
- 入れ子の型は外側の型と独立した型で、名前に外側の型の名前を `_` でつなぐ（`Outer_Inner`）
- interface は値を作らない型。class / record class は実装する interface の一覧を実行時に持ち、
  interface を対象とする type test（IlIsType）はこの一覧で判定する。
  一覧に載るのは source で宣言した generic でない interface で、入力は参照型に限る（それ以外は診断）
- エントリポイントは static Main 相当の単一 method

## 3. 型

`i32` / `f32` / `bool` / `string` / `ref C`（class / record class）/
`V`（struct / record struct）/ `T?`（Nullable、T は i32 /
f32 / bool / enum / V）/ `T[]` / `List<T>` / `Queue<T>` / `HashSet<T>` / `Dictionary<K,V>` /
関数型（closure）/ enum (= i32) / char (= i32 の code unit。文字列化は
`IlCall(CharToString, [c])` で 1 byte。literal は ASCII のみ、T251)。

- IL は generic を、program が使う閉じた型と method ごとに持つ (単相化)。型引数も閉じていない generic の型も IL には無い。IL ノードはすべて単型（examples 決定 3）
- null は ref・string・List・Queue・HashSet・Dict・関数型の値。i32 / f32 / bool / V は
  非 null
- `T?` は「値なし」を持つ独立した型（T244）で、IL は明示ノードで操作する: `IlNullableWrap` (T → T?)、`IlNullableHasValue`、`IlNullableValue` (値なしは fault §12)、`IlNullableGetOrDefault` (`??` / GetValueOrDefault。既定値は値なしのときだけ評価)、`IlLiftedBin` / `IlLiftedUn` (lifted 演算子: 片方でも値なしなら値なし、比較は false、Eq / Ne は両方値なしで等しい、`bool?` の `&` `|` は三値論理)。`x?.M` は receiver を一時の変数に 1 回評価し、null でないとき (`T?` receiver は `IlNullableHasValue` が真のとき) だけ続きを評価する。`T?` receiver の続きは `IlNullableValue` (copy) に対して member を参照する。結果が非 nullable 値型なら `IlNullableWrap` で `T?` に揃え、receiver が null の側は値なし (参照型なら null) になる。`??=` も `T?` では `not IlNullableHasValue` で判定する (T247)。式位置の `a ??= b` の値は代入後の a で、a が `T?` なら式の型 `T` に合わせて `IlNullableValue` で中の値を取り出す (代入後は必ず値がある)。意味論の規範は C# §12.4.8 で、dotnet differential がそれを検証する。文字列化 (`ValueToString`) は値なしを空文字列にする (C# の `string.Concat(null)` / 補間と同じ)。backend 表現は tcs VM が register では `bool has` と T の葉、heap では `{ bool has; T v; }`、C が `{ bool has; T v; }`。配列と List の要素、Dictionary の値は値なし (null) を持てる (§11)
- double / long はサブセット外（TCS1001。il-design §4）

## 4. 評価モデル

- 式の operand は**厳密に左→右**で評価する。副作用は逐次で、backend が
  観測可能な並べ替えをしてはならない
- IL は、operand を評価する順に依らない形で backend に渡る。何かをする node (program の code を走らせる、何かを書く、identity のある object を作る、fault しうる) を operation と呼ぶ。文は operation を高々 1 つ行い、式は何もしない。operation が現れるのは、文の値の全体としてだけである: local の初期値 (`IlLocal`、`IlTemp`)、local への代入の値 (`IlAssign`)、return の値 (`IlReturn`)、式文 (`IlCallStat`)、out を持つ呼び出し (`IlCallOut`)。object の field、要素、static field への代入は、文そのものが operation である。operation の operand と、ほかのすべての式 (if と loop の条件、loop の範囲、foreach の collection、operation である代入の値、引数) は何もしない
  operation は、呼び出し (`IlInvoke`、`IlDynCall`、`IlStaticCall`、`IlHostCall`、Effect が Operation の `IlCall`)、static の値の読み (`IlStaticField`、`IlHostValue`)、fault しうる読みと変換 (`IlNonNull`、検査つきの受け手を持つ `IlField` と、その先の struct の field、`IlIndex`、`IlLen`、`IlNullableValue`、`IlCast`、`IlRefCast`、object から数を取り出す `IlNumericConvert`、整数の除算と剰余の lifted)、新しい object を作る式 (`IlNewObj`、`IlNewArray`、`IlNewList`、`IlNewDict`、`IlNewQueue`、`IlNewHashSet`、`IlClone`) である。struct の zero 値の `IlNewObj`、Effect が Pure の組み込みの操作 (`IntToString` などの文字列化、書式、`FloatRem`、`RefEq`)、closure は値を作るだけなので入らない。組み込みの操作がどちらかは、組み込みの操作の表 (`Compiler/BuiltinTable.cs`) の行の Effect が決め、order も IL の検査もそれを読む
  この形にするのは Compiler (`Compiler/Order.cs`) で、文の値の全体でない operation は、左から順に一時の変数 (`<tN>`) に置く。1 度だけ読まれる一時の変数は `IlTemp` で、同じ block の後ろの文が読む。operation より左にあって、その operation が値を変えうる operand (literal、`self`、その間に書かれない local、一時の変数のどれでもないもの) は、operation より前に一時の変数に置く。backend は文を 1 つずつ写し、式の中で順を決めない
  受け手の null の検査 (`IlNonNull`、§9) は、それを受ける operation 自身のもので、operand (何もしない) を読んだ後に来る。受け手は新しい object (`IlNewObj`) そのものでもよい: object を作ってから operation が走る。struct の instance method の受け手の変数 (場所) は、場所を見つける値 (field を持つ object、配列と添字) が operand になる
  必要な時だけ評価する operand (`and`、`or`、`IlTernary`、`IlNullableGetOrDefault` の既定値) も何もしない。そこに operation がある C# の式は文になる: 条件の位置 (if と loop の条件) では、operand を 1 つずつ test して label の付いた文 (`IlLabeled`) を抜ける (`IlLeave`) 形にし、条件を値にしない。ほかの位置では、if が一時の変数に値を書く
  export のたびに検査し (`Compiler/IlOrderCheck.cs`)、外れた所は内部 error にする。bound tree から作らない IL も同じ検査を通る
- 演算ノードは型解決済み・単型。overload 解決・暗黙変換の挿入・定数畳み込みの可否判断は compiler の束縛の層で完了している
- 短絡 `and` / `or` は bool のノード（右 operand は必要時のみ評価）。参照型の operand の `or` は null の合体で、左が null でなければ左、null なら右を評価する (`??` と文字列の連結の operand)。
  条件式 `?:` は、腕が何もしなければ IlTernary (選んだ腕だけを評価)、腕に operation があれば if が一時の変数に値を書く文になる

## 5. i32 意味論

- 32bit 2 の補数。add / sub / mul は wrap（C# unchecked と同一）。checked 文脈の add / sub / mul と単項 neg は `IlCall(CheckedAdd | CheckedSub | CheckedMul | CheckedNeg)` で、結果が i32 の範囲外なら fault（C# の OverflowException 相当）
- div / rem: 0 方向切り捨て、rem の符号は被除数。除数 0 は fault。
  `INT_MIN / -1` および `INT_MIN % -1` は fault（C# の OverflowException 相当）
- 比較・ビット演算・シフトはサポート演算子集合（support-matrix §4.2 が正）
  について C# unchecked と同一の意味
- i32 ↔ f32 変換は明示ノード。f32 → i32 は 0 方向丸め。変換元が NaN または
  i32 で表現できない値のときは fault（C# は unchecked では値未規定のため、
  決定的な定義を IL が与えても C# サブセットと矛盾しない。digest workload と
  fuzz はこの入力を生成しない）

## 6. f32 意味論

- IEEE 754 binary32。各演算ノードは single rounding（演算ごとに f32 へ丸める）
- **再結合・縮約（fma 化）・精度の昇格/降格は観測等価とみなさない**。
  backend は式の演算列を IL のまま保存する
- NaN / ±Inf / −0 は IEEE 準拠。比較は IEEE（NaN との順序比較・`==` は
  false、`!=` は true。−0 == +0）
- **fp モード**: 上記 strict が既定。出荷ビルド単位の明示 opt-in で
  **relaxed-fp** を選択でき、縮約（fma 化）・再結合・中間精度の昇格を許可
  する。relaxed でも IEEE special values の意味論（NaN / Inf / −0 の比較・
  伝播）は維持する — finite-math 系（NaN 不存在仮定）は許可しない。
  relaxed 下では f32 の丸め列が実装定義になるため、f32 値に依存する観測
  （出力値、値依存の fault 位置）の backend 間一致は保証されず、digest
  一致ゲートは strict モードでのみ適用される
- リテラルは 10 進表記から最近接丸めで f32 へ写す。この丸めは IL 構築時に
  **一度だけ**起こり、IL はリテラルを f32 bit 値として保持する（10 進
  テキストを backend へ渡さない。double 経由の二重丸めは 1 bit の差を生む）

## 7. 変数・スコープ・capture

- 変数は名前ではなく identity を持つ実体。scope（block 構造）が寿命を定める
- closure は**変数を捕捉**する（値ではない。examples 決定 5）。同じ変数を
  捕捉する closure 同士・外側 scope は、その変数の読み書きを共有する
- closure conversion (`Compiler/ClosureConversion.cs`) が、関数値を持ち上げた関数 (`IlLifted`) にし、
  関数値を、それが捕捉する cell の上の closure (`IlMakeClosure`) にする。関数値が使う local は cell で、
  宣言 (`IlCellLocal`) が実行のたびに新しい cell を作り、読み書きは cell を通る (`IlCellVar`)。
  捕捉される parameter は関数の先頭で新しい cell に写し、以後はその cell を使う。関数値が読む class の `this` は、
  body が先頭で作る cell から読む。backend は IL が名指す cell だけを作り、捕捉を自分では決めない
- ループは IL に来る前に while + block へ脱糖済み。「`for` の制御変数は
  ループ全体で 1 個」「`foreach` の反復変数は反復ごと」という C# の規定は、
  脱糖結果の scope 構造として表現される（現行バグ T221 はこの規範で修正）

## 8. 制御フロー

block / if / loop (`IlLoop`) / return と、label の付いた文 (`IlLabeled`) と、それと loop を抜ける `IlLeave` のみ（examples 決定 6）。foreach も同じ loop で、collection の版、長さ、slot を読む組み込みの操作 (`ListVersion`、`ListCheck`、`QueueAt`、`DictUsed`、`DictLive`、`DictPair`、`RuneNext` など) を呼ぶ。
`IlLabeled` は文の並びで、中の `IlLeave` がその終わりへ進む (前へしか進まない)。switch 文の途中の break、loop の continue (body を囲む `IlLabeled` を抜ける)、operation を持つ条件の短絡がこれになる。while、for、do は、条件を満たさなければ抜ける `IlIf` を body の先頭 (do は最後) に持つ `IlLoop` である。
goto は無い。例外機構は無い — try / throw はサブセット外（TCS1001 維持）で、
実行時の異常は fault (§12) として扱う。

## 9. 参照型

- class インスタンスは identity を持つ heap 値。フィールドは place (§10)
- new: 全フィールドを default 値（i32=0, f32=0.0, bool=false,
  ref/string/List/Dict/関数型=null）で初期化した後、constructor 本体を実行
- type test（`is T`、T は class か interface — §2）: 実行時型が T またはその派生、
  T を実装する class なら真。null は常に偽（現行バグ T222 はこの規範で修正）
- cast: compiler が安全と検査済みの位置では無検査。明示 cast の失敗は fault。object の値への数と bool の型 pattern (`o is int`、`o is bool b` など。BoxedValuePattern) と、`--ref` の generic でない class / interface への型 test と cast (RefTypeTest / RefCast / RefInterfaceTypeTest) はサブセット外（TCS1001。`tcs vm` は `--ref` の型への 3 つを止めない）
- class / record class の継承は無い（基底 class、virtual /
  abstract / override / sealed / protected / new による隠蔽、base は build を
  止める TCS1001）。多態は interface の実装と type test で書く
- class の参照比較（operator 定義が無い `==`）は identity 比較
- 呼び出しの受け手 (class の instance method、interface、delegate、TinySystem.Random) の null は、受け手と引数を評価した後の呼び出しで fault する。
  class の field への代入 (`o.F = v`) の受け手と Dictionary への代入 (`d[k] = v`) の受け手の null も、値を評価した後に fault する (C# と同じ順序)
  object や配列の中の struct への代入 (`o.S.X = v`、`a[i].X = v`) は、struct の場所を先に求めるので、null の object、null の配列、範囲外の添字は値を評価する前に fault する (C# と同じ順序)。IL では値より前に検査 (`IlNonNull` か、要素の読み捨て) が来る
- null の検査は IL の node `IlNonNull(e)` が持つ (e が null なら fault、そうでなければ e の値)。class の field の読み書き (`IlField`) の受け手、呼び出しの受け手 (`IlInvoke` の Recv、`IlDynCall` の Callee)、`IlClone` の E、組み込みの操作が呼ぶ関数と Random の引数 (組み込みの操作の表の `fn` と `random`) は、`IlNonNull` を通すか、null にならない式 (receiver の `<this>` とそれを入れた cell、`IlNewObj`、`IlMakeClosure`、`IlMethodGroup`、`IlNonNull`) である。IL の検査がこれを確かめ、backend はこれらの受け手を自分では確かめない。IL が証明するのは class の object と関数の値 (delegate) の参照で、string、List、Dictionary などの組み込みの型の値は、それを受ける操作 (runtime の関数や VM の命令) 自身が確かめる
  検査を置くのは Compiler (`Compiler/Order.cs`) で、いつ検査するかを IL の形に書く。検査は、それを受ける operation の文で、operand を読んだ後に行う。field への代入 (`o.F = v`) と呼び出しは値と引数の後に検査する: 値と引数の operation は前の文で一時の変数 (`<tN>`) に置いてあるので、検査はその後になる。object の中の struct への代入 (`o.S.X = v`) は値の前に検査する: 値に operation があるときは、検査 (`IlNonNull`) を値より前の文にする

## 10. place と値型（struct / record struct。field + member + static + operator +
ctor。override は ToString だけ、T246 で契約完成）

place = 格納場所。変数、フィールド path、配列/List 要素 path の 3 種。

- place への store は in-place 更新であり copy を伴わない
  （`s.F = v`、`a[i].X = v`）
- copy 地点に `IlStructCopy` を置くのは Compiler で、value semantics の pass (`Compiler/ValueSemantics.cs`) が、評価の順を決めた後の木 (`Compiler/Order.cs` が作った一時の変数を含む) の上で置く。変数 (その場で書き換わる格納場所) か値かは binder (`Compiler/Lvalues.cs`) が決め、method と accessor の受け手が変数なら `PlaceArg` として木に書く。IL では受け手の `IlByRef` で、backend はそれを読み、変数かどうかを自分では決めない
- 値型 V の **copy 地点**（この列挙が規範。examples 決定 7）:
  1. 代入（`var p = q` / place への V 値の store）
  2. 引数渡し（値渡し）
  3. return
  4. 値文脈での place 読み出し（`var p = a[i]`、`var q = s.Inner`）

  1 には field / property / object / collection / 配列の initializer、
  `with` の上書き値、分解の成分、foreach の反復変数、out への書き出し、
  `??=` の右辺を含む。2 には property setter の `value`、`base(...)` の引数、
  `?.` 経由の呼び出しの引数、user operator の operand (複合代入を含む) を含む。3 には式本体 (`=>`) の lambda / method / property / accessor / operator の値を含む (void の本体は式文なので含まない)
- 引数の copy は観測できなければ省いてよい。tcs VM は struct を葉の register の値として callee の frame へ写し、C は値渡しなので、どちらも IL の引数の copy 地点をそのまま読む (値の受け渡しが copy になる)
- 式位置の代入 (`F(a[i] = v)`) の値は代入した値の copy で、格納先とは
  独立した値（受けた側の変更は格納先に残らない）。custom property への代入は
  setter に copy を渡し、setter が `value` を変えても式の値は変わらない
- 分岐で値を選ぶ式 (switch 式 / `?:` / `??` / `GetValueOrDefault(x)`) の値は
  選んだ値そのもの (格納先の値でありうる) で、copy 地点で copy する。switch 式は arm の値を arm ごとに copy して
  一時の変数に置く (新しく作った値の arm は copy しない)
- struct の `T?` の値 (`c ? h.F : null`、`h?.F`) も格納先の値でありうるので、
  copy 地点で値があれば中の struct を copy する (IlStructCopy の Nullable)。
  `T?` の値は `.Value` も含めて書き換えられない (CS1612) ので、`T?` の格納先
  どうしの共有は観測できず、foreach の反復変数 / lambda の parameter /
  copy constructor の要素の `T?` は copy しない
- lambda の struct parameter は入口で copy する（runtime の関数は要素を
  copy せずに渡すため、呼び出し側では copy できない）。copy constructor
  (`new List<T>(source)`) は新しい List に要素の copy を入れる
- static method の method group (IlMethodGroup) の struct parameter も、lambda と同じく受ける側で copy する。readonly struct と `T?` の parameter は copy しない。tcs VM の method group は関数を直接指す closure で struct を葉の register の値で渡し、C は値渡しの thunk なので、どちらも copy を足さない
- out parameter は呼び出しごとの新しい変数で、呼び出しの正常な完了で値が渡る。自作メソッドの受け手は `out var` / `out _` と、呼び出しの中から見えない局所変数 (lambda に capture されない物) だけなので (TCS1001)、out を別名で観測する手段は無い。IL は method の out parameter を `ExMethod.OutParameters` に並べ (本文は parameter に代入する)、呼び出しを `IlCallOut` (受け手は [戻り値, out...] の local、Call は out を除いた引数の呼び出し) で表す。tcs VM は戻り値の後ろの register で、C はポインタで写す
- struct 配列の要素は互いに独立した place。連続メモリ配置は backend 表現の
  自由であり IL の意味論ではない
- 値型の変数 (local / field / 配列の要素とその struct の field) を受け手にした組み込みの method (int / float の `CompareTo`、`T?` の `GetValueOrDefault(x)`) は、受け手の格納先を決めてから引数を評価し、その変数の今の値で呼ぶ (C# §12.6.6)。
  格納先の null の object と範囲外の添字は引数より先に fault する。
  IL は受け手の場所を最初の引数とする `IlCall` で、operation を持つ引数は前の文で一時の変数に置き、格納先を見つける値 (参照型の prefix と添字) もその前に一時の変数へ固定して、呼び出しの文で格納先を読む。配列の要素の中の格納先は、引数の前に要素を一度読み捨てて、範囲外の添字をそこで fault させる。`GetValueOrDefault` は呼び出しでなく値についての式 (`IlNullableGetOrDefault`) なので、fault しうる格納先の読みを前の文で一時の変数に置く
- struct の instance member は静的ディスパッチの自由関数
  `IlStaticCall("S", "M", [receiver, args...])`。receiver が C# の「変数」(local /
  parameter / field / 配列要素 / this) なら place をそのまま渡し、変異は
  その場に残る。rvalue (property / List indexer / 呼び出し結果) は copy を
  渡し、変異は捨てられる (C# と同じ)。rvalue の struct の field (auto-property を含む
  property の結果の `.Inner`) と、宣言した型の constructor の外の readonly field も値で、copy を渡す。backend は place のアドレス渡し
  (C: `Tcs_S *self`) で copy を省いてよい
- explicit ctor は `IlStaticCall("S", "new(float)", args)` (名前は `new` と parameter の型): zero 値 → field initializer →
  本文の順。`new S()` は ctor を通らない zero 値 (IlNewObj、initializer も
  走らない)。record struct の positional ctor は宣言順の代入
- KeyValuePair は `Key` と `Value` の 2 つの field を持つ struct で、field は書き換えられない。copy 地点は struct と同じで、foreach が Dictionary の slot から読む pair (`DictPair`) も反復変数の初期値として copy する。slot は後で Dictionary が書き換えうるので、反復変数とそれを capture した lambda が持つのは読んだ時の pair である。C は pair を key と value の struct の値で、tcs VM は葉の register で持ち、どちらも slot を指さない
- タプルは struct (`Item1` からの field)。IL に専用の型は無い。代入や引数渡しなどの copy 地点も struct と同じで、literal の要素と分解の成分は要素ごとに copy 地点になる。
  分解は左辺の受け手と添字、右辺、左から順の代入の順に評価する (`(a[0], a[0]) = (1, 2)` は 2 が残る)。
  左辺が配列の要素 (とその中の struct の field) のときは、要素の場所を右辺より先に求めるので、null の配列と範囲外の添字は右辺を評価する前に fault する (C# と同じ順序)。object の field への代入の受け手の null は、右辺の後の代入で fault する。
  タプルの型は library の `System.ValueTuple` を閉じた struct (`System.ValueTuple<int,float>` の形の名前) で、戻り値の宣言がタプルの method はその struct の値を返す (tcs VM は葉の register の列で、C は struct の値で返す)
- 値等価は memberwise (ネスト struct は推移的)。record struct と record class の `==` / `!=` は、型の等価の member `IlStaticCall("S", "op_Equality", [a, b])` / `IlStaticCall("S", "op_Inequality", [a, b])` の呼び出しで、member は compiler が IL の関数として作る (`Compiler/Equality.cs`。member ごとに EqualityComparer<T>.Default で比べる)。record と null の literal の `==` は参照の比較である。
  要素を比べる組み込みの操作 (List.Contains / IndexOf / Remove、Queue.Contains) は、比べ方を最後の引数に受ける: 数、string、参照の要素は方法 (`ElementEquality`: 同じ値、float.Equals、同じ text、同じ object、実行の時の型の等価) の int の literal、struct、tuple、KeyValuePair、`T?` の要素は 2 つの要素を比べる関数 (struct と tuple は型の等価の member、KeyValuePair は key と value を、`T?` は値の有無と値を比べる関数)。compiler が要素の型から選び、backend と runtime は引数の通りに比べる。部分を持つ値 (struct、KeyValuePair、Utf8Bytes、それらの `T?`) の `==` / `!=` は IL に無く、比べ方の方法はそれらの要素を受けない (IL の検査が断る)。record struct の `with` は値の copy の一時変数と member への代入
- `new S[n]` / `new int[n]` の要素は default 値 (struct は zero 値)。tcs VM と C は要素を zero の bit 列で初期化し、これがどの要素型でも default 値になる

## 11. 配列・List・Dictionary・string

- `T[]`: 固定長、**0-based**。範囲外 index は fault。`new T[n]` は
  default 値で初期化
- List / Queue / HashSet / Dict: IL は runtime 型として扱い、メンバー呼び出しは intrinsic call (§13)。意味論の規範は TinySystem dotnet facade（T209 で System 委譲実装済み）+ `known-differences.json`。配列と List の要素、Dictionary の値は null を持てる (長さで作る配列の要素は default で、参照型 / `T?` / 型引数の要素は null)
- string: **不変の octet 列**で、UTF-8 と定める。source literal は UTF-8 符号化で octet 列へ写す。孤立 surrogate を含む literal はこの写像が存在しないためサブセット外（診断）。
  .NET の string だけが UTF-16 で位置を扱う API の結果が backend で揃わないので、Length・index・IndexOf・Substring・`foreach (char c in s)` はサブセット外（TCS1002）。
  文字と byte の位置は TinySystem.Text（§13）。
  octet 列は valid UTF-8 を不変条件としない（host の値や `Utf8Bytes.Slice`）。壊れた並びの読み方は §13
- string の `==` は内容比較。参照等価は観測に含まれない（intern の自由）
- string の順序 (比較なしの Sort、`string.CompareOrdinal` の符号。TinySystem.Linq の OrderBy / Min / Max はこれを使う) は .NET の ordinal (UTF-16 code unit の順) で、culture にも C の locale (strcoll) にも依らない。
  octet 列の byte の順とは、U+10000 以上 (UTF-16 では surrogate D800–DBFF) と U+E000–U+FFFF の間だけ逆になる。
  .NET 実行は InvariantGlobalization (tcs-system.props) で既定の比較が ordinal になることを前提にする

## 12. fault

fault = 決定的に検出される実行時異常。発生した fault は実行中の entry の呼び出しを即時に打ち切り、プログラムの中に回復手段は無い。
host は打ち切られた後に次の entry を呼べる: tcs VM は `tvm_call` が error を返す。C の `--lib` は、host が `tcs_lib_on_fault` で置いた handler が entry を呼んだ frame へ longjmp で抜け、`tcs_lib_unwind` を呼んでから次の entry を呼ぶ。handler が無いか handler が戻れば process を止める。実行形 (`main`) の C は process を止める。

- 種別: 除数 0 (§5)、i32 除算 overflow (§5)、f32→i32 変換不能 (§5)、
  null 参照への member アクセス、配列/List/Utf8Bytes の範囲外 index、
  明示 cast の失敗 (§9)、switch 式の no-match（discard の無い非網羅
  switch 式で一致 arm が無い場合。C# の SwitchExpressionException 相当 —
  例外がサブセット外のため fault として定義）、
  runtime intrinsic が定義する error
- 種類の名前と文言の表は `src/tcs-runtime/fault/tcs_fault.h` に 1 つ置く。C は名前を stderr に出して handler に渡し (`TinyC# fault: <名前>`)、tcs VM は名前と文言を `tvm_error` に入れる (`fault: <名前>: <文言>`)。host の関数が自分で起こす fault (`tcs_fault_host`、`tvm_host_fault`) は表に載らない。
- IL の switch 式の if の連鎖は、discard の arm が無ければ else に `IlCall(NoMatch)` の文を置く。
- string の明示の `ToString()` は `IlNonNull(s)` で、参照の値をそのまま返し、null なら fault する (補間・連結・Console の null の string は空文字列のまま)。静的型が object の値の明示の `ToString()` も、`IlNonNull` を通してから文字列にするので null なら fault する
- 同一入力・同一プログラムなら、どの backend・どの lowering モードでも
  同一の観測列の後に fault する（fault の位置も観測の一部）
- fault 時の診断情報（メッセージ、source 位置）は品質事項であり適合条件では
  ない
- 実装は上記に加えて実装定義の資源 fault（allocation 失敗等）を持ってよい。
  資源 fault の発生位置は backend 間一致の対象外

## 13. intrinsic

- TinySystem runtime 表面（Math / String / List / Queue / HashSet / Dict / Random / Console）
  の member 集合が intrinsic 集合。member 一覧は support-matrix Part II が正。
  LINQ (TinySystem.Linq) は intrinsic ではなく、`TinySystem/Linq.cs` を user のコードと同じく IL にする
- intrinsic は 1 つの表 (`Compiler/gen-builtins.py` が書く `Compiler/BuiltinTable.cs`) の行 (`BuiltinOp`) で、行は受ける引数の種類と、operation か値を作るだけか (Effect) を持つ。catalog の member は自分の行を持ち、IL の `IlCall` は行の操作を持つ。操作の番号は表の並びの位置で、tcs VM はその番号で runtime の関数を結び (`.tcsb` の header に表の hash を持つ)、C は操作ごとに runtime の関数か数行の C にする
- 意味論の規範 = TinySystem dotnet facade + known-differences.json。
  IL 仕様はこれを重複記述しない（conformance sweep / differential が
  実行可能な正本として既に担保している）
- 数値→文字列（連結・補間・Console 出力・ToString・`string.Join` の要素）:
  i32 は 10 進最短表記。
  f32 は .NET の `float.ToString()`（InvariantCulture）と同じ文字列で、round-trip する最短の桁を、科学表記の指数 X が -5 < X < 9 なら固定小数（`1000000`、`0.0001`）、それ以外は `d.dddE+XX` / `d.dddE-XX`（指数は 2 桁以上。`1E+09`、`1E-05`）で書く。
  -0 は `-0`、NaN は `NaN`、±∞ は `Infinity` / `-Infinity`。
  bool は `True` / `False`（`IlCall(BoolToString)`、C# の `bool.ToString()` と同じ）。
  静的型が object の値は中の値で文字列にし (float は f32 の規則)、null は空文字列。string と box (int / float / bool) の他の object は実行時に fault する (`to-string`)。
  runtime/fmt の 1 つの C の実装 (tcs VM は link し、C は生成 C に埋め込む) が文字列を作る (`tcs_format_i32` / `tcs_format_f32` / `tcs_format_bool`。種類で選ぶ `tcs_format_value`)。
- 補間の f32（と f32 の `T?`）の書式 `G` / `E` / `F` / `N`（小文字と精度つきも。`{f:G3}`、`{f:e2}`、`{f:N}`）は `IlCall(FormatFloat, [v, spec])` で、.NET の `float.ToString(format)`（InvariantCulture）と同じ文字列。
  spec は書式の文字と精度（9 桁までの数。`G03` は `G3` に直す）の string literal。
  `G` と `G0` は上の既定の文字列化と同じ。
  精度 p の `G` は正確な値を有効数字 p 桁に丸め（ちょうど中間は偶数へ）、指数 X が -5 < X < p なら固定小数、それ以外は `d.dddE+XX` で書く（末尾の 0 は書かない）。
  `E` は正確な値を小数部 p 桁（精度が無ければ 6）に同じく丸めた `d.ddddddE+XXX`（指数は 3 桁以上）。
  `F` / `N` は正確な値を小数部 p 桁（精度が無ければ 2）に同じく丸めた固定小数で、`N` は整数部を 3 桁ごとに `,` で区切る。-0 と、丸めて 0 になる負の値は `-0.00` のように符号を残す。
  `R` / `r` は精度を見ず、精度なしの `G` / `g` と同じ。
  小文字の書式は指数の文字も小文字。NaN と ±∞ は既定の文字列化と同じ、`T?` の値なしは空文字列。
- 補間の i32（と i32 の `T?`）の書式 `G` / `E` / `F` / `N` / `D` / `X` / `R`（小文字と精度つきも）は `IlCall(FormatInt, [v, spec])` で、.NET の `int.ToString(format)`（InvariantCulture）と同じ文字列。
  `G`、`G0`、`R` は全部の桁。精度 p の `G` は有効数字 p 桁に丸めて、指数 X が X < p なら固定小数、それ以外は `d.dddE+XX` で書く（末尾の 0 は書かない）。`E`、`F`、`N` の形は f32 と同じで、`E` と `G` の丸めのちょうど中間は絶対値の大きい方へ。
  `D` は符号を除いて p 桁以上。`X` は 32 bit の 2 の補数の 16 進で p 桁以上。`T?` の値なしは空文字列。
  runtime/fmt の同じ実装が文字列を作る。
  補間の配置幅 (`{x,幅}`) は `IlCall(StringAlign, [s, 幅])`。s は文字列にした後の値、幅は整数の literal。幅の絶対値まで空白で詰め、正なら左に、負なら右に空白を置く。文字は .NET と同じ数え方 (UTF-16 の単位。`あ` は 1、`😀` は 2)。すでにその長さがあればそのまま。null は空文字列。runtime/fmt の `tcs_align_length` / `tcs_align_write` が作る
- 文字列→数値（`int.Parse` / `float.Parse` は `IlCall(IntParse)` / `IlCall(FloatParse)`、TryParse は `IntTryParse` / `FloatTryParse`）は、.NET の `int.Parse(string)` / `float.Parse(string)`（InvariantCulture）と同じ文字列を受けて同じ値を返す。
  int は NumberStyles.Integer、float は NumberStyles.Float | AllowThousands（小数点、指数、小数点より前で数字の後の桁区切り `,`）。
  前後の空白は空白と HT、LF、VT、FF、CR で、末尾の NUL は読み飛ばす。
  float は数として読めなければ、前後の空白（`char.IsWhiteSpace`）を除いた `Infinity` / `NaN` を大文字小文字を問わずに受け、前に符号を 1 つ置ける。
  float の値は 10 進の正確な値に最も近い f32（ちょうど中間は仮数が偶数の方、範囲を超えれば ±∞）。
  runtime/fmt の 1 つの C の実装 (tcs VM は link し、C は生成 C に埋め込む) が読む。
  Parse は読めない文字列と int の範囲を超える値で fault する（.NET は FormatException / OverflowException）
- enum (と enum の `T?`) の文字列化は `IlCall(FormatEnum, [v, type, format])`。type は enum の型の名前の string literal で、member は module の enum の metadata (`ExEnum`) にある。format は string literal の `"G"` / `"F"` / `"D"`。`T?` の値なしは空文字列
  `G` は値を持つ member の名前、`[Flags]` の enum は名前を `", "` でつないだ組み合わせ。`F` は `[Flags]` でない enum も組み合わせで書く。`D` は値を数で書く。名前で表せない値も数で書き、uint の enum は符号なしの 10 進、それ以外は符号付き。値は実行時の 32 bit の 2 の補数 (uint の 0x80000000 は int.MinValue)
  同じ値の member からどの名前を選ぶかは .NET と同じ。member は .NET の EnumInfo と同じ並び (値の符号なし昇順) で持ち、`[Flags]` でない enum は member が 32 個以下ならその並びで最初のもの、それより多ければ二分探索が当たるもの。組み合わせは並びの後ろから含まれる bit を取る
  値から名前を引くのは runtime/model の 1 つの C の実装 (`tcs_enum_names`。tcs VM は link し、C は生成 C に埋め込む) で、enum ごとの hash の表を引く。1 つの名前は確保せずに返す (C は起動のときに作る string、tcs VM は string の定数)
  `JoinEnum(sep, values, type)` は要素ごとに `G` の文字列を作ってつなぐ
- `string.Join` は要素の種類ごとの操作になる。backend は要素の型を見て選び直さない。
  `JoinString` / `JoinInt` / `JoinFloat` / `JoinBool` / `JoinChar` (sep, values) は List か配列 (Dictionary の Keys / Values は List) の要素を連結と同じ文字列にしてつなぐ。char は 1 byte の文字、byte / short / uint と名前を書かない enum は `JoinInt`。enum は上の `JoinEnum`。
  `JoinArgs(sep, a, b, ...)` は引数に並べた string をつなぐ。
  null の separator と null の要素は空文字列。結果が INT32_MAX byte を超えると fault する (`string-length-overflow`)。
  文字列にできない要素 (`T?`、object) は `tcs check` が TCS1001 (`UnsupportedToString`) にする。generic の method を閉じて初めて決まる要素は、instantiate がその instance を同じ TCS1001 にする。
  つなぐ所は runtime/fmt の 1 つの C の実装 (`tcs_join_length` / `tcs_join_write`) で、実行系は要素の文字を返す関数を渡す
- List.Sort の結果と比較関数の呼び出し列 (回数・順・引数) は .NET の introsort (dotnet/runtime の ArraySortHelper<T>。比較なしの float は NaN を先頭に寄せてから残りを並べる) と同じで、同値の要素の並びも一致する。runtime/sort の 1 つの C の実装 (`tcs_sort`。tcs VM は link し、C は生成 C に埋め込む) が並べる。
- List と Queue の foreach は、回している途中で自分が変わると fault する (`collection-modified`)。変更と見るのは .NET の List\<T\> / Queue\<T\> が列挙を無効にする操作と同じで、List は Add / Insert / RemoveAt / 要素を消した Remove と RemoveAll / Clear / Sort (要素が 1 個以下でも) / 添字への代入 (同じ値でも)、Queue は Enqueue / Dequeue / Clear。loop は長さと変更の回数を始めに読み (`ListVersion`、`QueueVersion`)、各回の後の step で比べる (`ListCheck`、`QueueCheck`。終わりを見つける回の前も比べる。最初の回の前は、変わりようが無いので比べない)。Dictionary の foreach は、key を足した順の slot を辿り、各回の後に版を比べる (`DictCheck`)。回数を増やすのは長さが元に戻り得る操作 (消す操作、Clear、Sort、添字への代入) で、Add と Insert は長さで分かる。body が loop を抜ければ比べない。配列は見ない
- `GC.Collect()` は `IlCall(GcCollect, [])`。その場で回収する。回収は普段、tcs の関数が 1 つも走っていない時 (host が frame の境界で呼ぶ時) にしか走らないので、`Main` が 1 回走るだけの長い program はこれで途中に回収を挟む。
  C の出力で書けるのは入口の method (static の `Main` か top-level の文) の本体の直下だけで、その `Main` を program の中から呼ぶことも method group として使うこともできない (binder が診断にし、`tcs c` だけを止める)。走っている tcs の関数がその 1 つだけなので、参照を持つ local が全部分かる。tcs VM ではどこに書いてもよい。
  C は、その時点で見えている local のうち参照を持つもの (参照、closure が捕まえた local の cell、参照を持つ struct。foreach が回しているものも local である) の場所を `tcs_gc_collect_here` に渡し、回収は動かした object を指す local を書き換える。tcs VM は命令 `GC_COLLECT` で、frame を保存してから回収する (register が root)。C の module と混ぜて動かすとき (shared heap) の tcs VM の `GC_COLLECT` は何もしない
- `Dictionary.Add(key, value)` は `IlCall(DictAdd, [dict, key, value])` で、既にある key は fault する (`duplicate-key`)。Dictionary の初期化子の項も Add と同じ。`dict[key] = value` (`IlCall(DictSet, [dict, key, value])`) は無ければ足し、あれば上書きする。`dict[key]` の読み (`DictGet`) は key が無ければ fault する
  比較関数が不整合で走査が区間の外に出る位置で、.NET は例外、tcs は fault になる
- 数学関数は全 backend とプラットフォームでビット一致する。Sqrt / Floor / Ceil / Abs / Round は IEEE-754 で値が決まる。超越関数 (Sin / Cos / Tan / Exp / Log / Atan2 / Pow) は runtime/math の 1 つの C の実装 (tcs VM は link し、C は生成 C に埋め込む。.NET は TinySystem.Math の同じ手順の C# 版) が値を決める。
  digest workload は数学関数を使わない（perf の libm 排除方針と同一）
- TinySystem.Text は `IlCall` の `RuneCount` / `RuneSubstring` / `Utf8New` / `Utf8At` / `Utf8Slice` / `Utf8ToString` と `IlField(u, "Length")`。
  文字の位置と U+FFFD は runtime/utf8 の 1 つの C の実装 (tcs VM は link し、C は生成 C に埋め込む。.NET は TinySystem/Utf8.cs の同じ結果を返す C# 版) が決める。
  壊れた byte 列は .NET の `Encoding.UTF8` と同じく、続けられない位置までを U+FFFD 1 文字に読む。
  `StringTrim` と引数なしの Split (`StringSplitWhite`) の空白も runtime/utf8 が決め、.NET の `char.IsWhiteSpace` と同じ集合
- Random の合意 PRNG は xoshiro256** (64 bit の状態 4 つ) で、runtime/random の 1 つの C の実装 (`tcs_random_*`。tcs VM は link し、C は生成 C に埋め込む) が列を作る。.NET の TinySystem (`src/tcs-system/RuntimeFacades.cs`) は同じ手順の C# 版。
  seed n は状態を `{n, 0xff, 0, 0}` にして先頭の 16 個の出力を捨てる。
  整数の `[low, up]` は出力の下位 32 bit を `up - low` を覆う最小の `2^k - 1` で mask し、`up - low` を超えたら次の出力で取り直して `low` を足す (32 bit の演算。`low > up` は fault)。`Next(min, max)` は `[min, max - 1]` (空の範囲 `max == min` は列から 1 つ引いて min を返し、`max < min` は fault)、`Range(min, max)` は `[min, max]`。`Next()` は `Next(0, 2147483647)`、`Next(max)` は `Next(0, max)` で、builder が `Next(min, max)` の形にする。
  float (`NextFloat` / `NextSingle`) は出力の上位 24 bit に 2^-24 を掛けた `[0, 1)` の値。
  `Random` は System.Random と同じ形 (T248): `Random.Shared` は process に 1 つの instance で、`Random.Seed(n)` は Shared を `new Random(n)` と同じ状態にする。`new Random(seed)` は同じアルゴリズムの独立 instance (tcs VM は状態を持つ object、C は GC object `TcsRandom`)。
  IL は `IlNewObj("TinySystem.Random", [seed?])` と `IlCall(RandomNext, [r, min, max])`、`IlCall(RandomRange, [r, min, max])`、`IlCall(RandomNextFloat, [r])` (`NextSingle` も)、`IlCall(RandomShared, [])`、`IlCall(RandomSeed, [n])`。同じ seed なら instance と Shared、tcs VM と C と .NET の列が bit 一致する。
  seed 未指定時はどの実行でも起動ごと・instance ごとに異なるが、時刻などから作る 32bit の seed なので予測できる。敵対的な用途 (サーバ権威のロールやシャッフルなど) には向かない。

## 14. migration metadata

class ごとに: layout version hash / field 列（名前、IL 型、initializer）/
rename 注釈（`[RenamedFrom]` 相当）/ ユーザーフック（`OnReload` 相当）。
プロトコルの語彙と適用規則は il-design §6（CLOS 型 eager migration）。
tcs VM の hot reload は layout hash、field 列 (名前で対応させる)、initializer、`OnReload` を使う。rename 注釈は IL に無い (docs/tcs/hot-reload-design.md)。

## 15. interop 境界

- 境界面 = class の public メンバー（method・field・lowering 済み accessor）
- 外部コードとの相互作用は境界面の呼び出し・読み書きのみが規約内。
  インスタンス表現への直接操作は規約外（backend は表現を自由に選べる）
- release 実行では境界面のうち到達可能な export のみが保証対象

## 付録 A: tcs VM の義務（dev-lowering）

- i32 の add / sub / mul / neg / shl は符号なしの演算で wrap させる (C の符号付きの overflow に頼らない) (§5)
- strict f32 (§6): tcsvm は `-ffp-contract=off -fno-fast-math` (MSVC は `/fp:precise`) で build する (runtime/math と同じ flag)
- fault の検出は命令が持つ (§12): `DIV` / `REM` の除数 0 と `INT_MIN / -1`、`F2I` の NaN と範囲外、配列 / List の要素の読み書きの範囲外と null の受け手、`CAST` の失敗。呼び出しが slot stack を溢れさせたら資源 fault
- 値型は葉の register の列で持ち、copy 地点 (§10) は register の move、heap との間は葉の load / store にする。型ごとの copy 関数は無い
- 1 度だけ読まれる一時の変数 (`IlTemp`) には register を割り当てなくてよい。その operation を、読む所が値を欲しい register に直接書かせる。operation を走らせるのは、その文と読む文の間に他の命令も label も置かない場合に限る (docs/tcs/vm-design.md §7.3)
- generic は閉じた型ごとに単相化した IL を読み (§3)、型引数を実行時に持たない
- hot reload (§14) は heap と static を新しい版の型に移し、関数表の本文を差し替える (docs/tcs/hot-reload-design.md)

## 付録 B: C backend の義務（release-lowering）

- signed wrap の保証（`-fwrapv` 相当）
- strict（既定）: `-ffp-contract=off`、fast-math 系最適化の禁止、
  excess precision の排除（`FLT_EVAL_METHOD=0` 相当）(§6)
- relaxed-fp（opt-in）: `-ffp-contract=fast` と再結合を許可。
  `-ffinite-math-only` / `-ffast-math` 一括指定は不可（NaN/Inf 意味論を
  壊すため）(§6)
- bounds / null / 除算 check の生成。省略は観測等価を証明できる場合のみ
- C は引数や演算子の両辺を評価する順を決めない。IL は operand を評価する順に依らない (§4) ので、C backend は文を C の文に、式を C の式 1 つにそのまま写す。一時の変数 (`IlTemp`) は C の local、`IlLabeled` は文の並びとその後ろの label、`IlLeave` は goto である。代入 (`IlAssign`) も C の代入 1 つで、write barrier が要る代入だけ、書き込む先の object を C の local に置いて barrier に渡す
- object model（class 表現・struct 配列表現）は IL-native: class は type id 付きの C の struct、struct は C の値型、配列と List の要素は inline の連続配置 (`docs/tcs/object-model.md`)
- fault の trap 実装（§12 の決定性を満たすこと）

## 付録 C: 未決事項

- relaxed-fp (§6) の粒度を module 単位まで細分するか（mixed-mode ABI と
  絡むため v0 は出荷ビルド単位のみ）
- シリアライズ形式
- mixed-mode の module 境界 ABI（il-design §5）
