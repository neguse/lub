# tcs のセルフホスト設計

> Status: 実装。tcs の compiler、CLI、C backend、tcs VM の backend は TinyC# で書いた 1 つの実装 (`src/tcs/` の `Compiler/`、`CBackend/`、`VmBackend/`、`Api/`、`Cli/`) で、.NET、C (tcs2c で tcs 自身を C にしたもの)、wasm で同じソースが動く。gate は bootstrap の固定点と、.NET の tcs と C の tcs の出力の一致 (§9.1)、Roslyn の受理の判定と .NET での実行を正解にした比較 (§9.2)。
>
> Scope: tcs 自身を TinyC# のサブセットで書き、tcs 自身で C にして動かす構成。

## 1. 結論

- tcs の実装は TinyC# で書いた 1 つ。字句、構文、宣言、束縛、準拠検査、generic の instantiate、IL の組み立て (`Compiler/`)、IL を C にする backend (`CBackend/`)、IL を tcs VM の `.tcsb` にする backend (`VmBackend/`)、使う側が呼ぶ API (`Api/`)、CLI (`Cli/`) のどれも同じサブセットで書く
- 同じソースが 3 つの host で動く。.NET (`src/tcs/Dotnet/` の host。出力は `tcs.dll`)、C (tcs2c で tcs 自身を C にした native の tcs)、wasm (同じ C を emcc で build したもの)
- Roslyn と .NET は compiler の外の道具として使う。IDE の Roslyn Analyzer (`src/tcs-analyzers` は `Compiler` を netstandard2.0 で取り込み、`tcs check` と同じ診断を出す)、playground の補完と hover、検証の正解 (C# として正しいかの判定と、同じソースを .NET で動かした結果) の 3 つ
- bootstrap の最初の段は .NET の tcs が tcs 自身を C にすること。compiler のソースは常に .NET の build で動くので、seed の binary をリポジトリに置かない

## 2. 何のためにやるか

- 開発ループと配布から .NET を外す。配る tcs は C にした実行ファイルと、一緒に配るファイル (`runtime/` の C、`lib/` の TinySystem のソース) で、dotnet の無い環境でも変換できる (§10)
- compiler 自身が最大の TinyC# のプログラムになる。サブセットの書き味、tcs VM と C と .NET の一致、tcs2c の GC を大きな実プログラムで試せる
- 実装が 1 つなので、受理する言語、診断、IL が host ごとに変わらない

## 3. objective との関係

objective の選定基準 6 は「C# コンパイラ (Roslyn) が受理しないものを tcs は受理せず、tcs 独自の緩和を入れない」と書く。
tcs の compiler は自前の型検査器を持ち、基準 6 を次の形で保つ。

- tcs の compiler が受理する集合は、Roslyn が受理する集合の部分集合に限る。サブセットの外の C# はサブセットの診断 (TCS1001〜1003) で報告し、Roslyn が受理する C# を C# の誤り (CSxxxx) で拒否したら compiler の不具合とする (§9.2)
- 意味 (IL) に影響しない C# の検査の一部は tcs の compiler では判定せず、IDE の C# compiler (Roslyn) に任せる (§9.3)

## 4. 全体構成

```text
tcs/
  Compiler/            compiler (namespace Tcs)
    Text.cs              ソース (Utf8Bytes)、行の表、診断、parse の anchor の表 (FileAnchors: 宣言と top-level の文の先頭の token と signature の token。後ろの層が syntax を読まずに位置を今の parse で引く)
    BuiltinTable.cs      組み込みの runtime の操作の表 (BuiltinOp と、行ごとの引数の種類と Effect)。番号は VM の runtime 関数の番号 (gen-builtins.py が tcsvm_builtins.h と一緒に作る。古いとテスト tools.gen-builtins が落ちる)
    Lexer.cs             字句 (補間、verbatim、raw、raw の補間を含む)。file の token を並列の配列 (TokenList) に書く
    Syntax.cs            構文木の定義 (family の interface と、種類ごとの record) と、parse した file (SyntaxFile: token、木、宣言の一覧、anchor の表、token の hash)。node は書かれたものだけを持ち、parser が作った後は誰も書かない
    SyntaxNodes.cs       Syntax.cs から gen-syntaxnodes.py が作る: 子の列挙、node を報告する token、子の token が親の中にあることの検査 (古いとテスト tools.gen-syntaxnodes が落ちる)
    Parser.cs            再帰下降の parser
    Types.cs             型、symbol、定数。型は compile ごとの TypeTable が intern して作り、作った後は変えない
    TypeFacts.cs         型の述語 (種類、何を持つか、値をなす member)。binder、lowering、export が聞く
    EntityId.cs          entity (namespace、型、member、accessor、閉じた instance) の identity (EntityId) の形
    Identity.cs          identity を宣言から決める唯一の module。session が 1 つ持ち、export も同じ表を持つ
    Labels.cs            IL と export が identity で名指す entity の text (label) の表。backend が書く名前の元で、参照ではない
    Signatures.cs        宣言の行の hash (Sig): 宣言を名指す body がそこから読むもの (kind、flag、名前、signature の型の identity。型は各 member の identity と Sig も)。bound body の hash が、名指す symbol ごとに入れる
    DeclaredProgram.cs   宣言した program (Compilation): file とその syntax、symbol table、診断、host の名前の使い道。Declare が作り、binder が読む
    TypeNames.cs         scope (TypeScope) と、そこに書いた型の名前の解決。Declare が signature の、binder が body の型を解決する
    Declarer.cs          宣言の表、host (--ref) の名前
    Builtins.cs          BCL と TinySystem の member の表。runtime の操作である member は BuiltinTable の行を持つ。数の書式と string.Join の要素の扱い
    BclCatalog.cs        .NET の参照アセンブリにある BCL の型と member の名前 (生成物)
    Binder.cs            宣言を辿り、body を 1 つずつ bound tree に bind する。binder の部品が共有する状態は BinderState.cs、bind した body の表は Bodies.cs
    BindExpressions.cs、BindAccess.cs、BindCalls.cs、BindOperators.cs、BindNew.cs、BindPatterns.cs、BindStatements.cs  式 (Synthesize と Check)、名前と member の参照、呼び出し、演算子、new と初期化、pattern、文
    Lookup.cs            名前と member の lookup (候補を全部返す)
    Overloads.cs         overload 解決と generic の型推論
    Conversions.cs       変換 (暗黙と明示の分類、変換の node)
    Lvalues.cs           代入の先と、書ける場所かどうか。bound tree の place (変数を表す node: local、struct の this、object の field、struct の field、static field、property、配列の要素、List と Dictionary の要素、discard) は、binder がここでだけ作る。method と accessor の受け手が実行の時に変数 (local、struct の this、object の field、static field、配列の要素、変数の中の struct の field) なら、受け手を PlaceArg にする。order と copy はこれを読む
    BodySummary.cs       body の要約: 使う generic な entity と type parameter (位置と一緒に)、entry の Main を名指すか、GC.Collect を呼ぶか。assemble が木を読まずに要る instance を集めるためのもので、木の hash (BoundBody.Bound) と同じく必要なときだけ作る
    LocalFacts.cs        body の bind の終わりに、local と lambda に番号と、何が書くか (式の途中で書かれる、別の lambda が書く) を書く。order の pass が読む
    Constants.cs         literal の値と constant folding
    Subset.cs            subset が C# から外すものを、型と symbol についての述語にしたもの (struct の boxing、値で比べる key、double を持つ型、宣言できる operator など)。Declare と binder が聞く
    Bound.cs、BoundTypes.cs  bound tree (1 つの body を、symbol と型で表した木。syntax の形を持たない) と、bound node を作るときに聞く型の述語。Bound.cs の record が木の定義で、各 kind が持てる stage (binder、instantiate、pattern、order、copy の出口) も record の前の行に書く。BoundNodes.cs (node の子の列挙、子が変わらなければ同じ node を返す書き換え、木の hash、stage ごとの検査) は gen-boundnodes.py が Bound.cs から作る (古いとテスト tools.gen-boundnodes が落ちる)
    Reach.cs             bound tree の上で、制御が届くか (C# §13.2。文、break と continue、全体が定数の条件) を決める。body の終わりに届くかと、終わりに届く switch の section を返す。binder (lambda の戻り値の型の推論) と flow analysis が読む
    Flow.cs              bound tree の上の flow analysis。1 つの bound body を受け取り、local が代入済みかを評価の順にたどって、代入されていない local と out parameter (CS0165、CS0269、CS0177) と body の終わりの事実を値で返す
    Desugar.cs           bound tree の上で、C# がほかの文と式で定義する構文 (pattern の判定、while、for、do、foreach、??、?.、with、初期化子、配列の literal、文字列の補間) を、その文と式にする。order の前に走る
    Order.cs             bound tree の上で、operand を評価する順と、null の receiver を見つける地点を決める。何かをする node (operation) を文の値の全体にし、それ以外の位置の operation を左から順に一時の変数に置く。compound assignment を read、演算、write に開き、値の位置の代入、out 引数を持つ呼び出し、文の並びを持つ式を文にする。必要な時だけ評価する operand に operation があれば、条件の位置では label の付いた文を抜ける jump に、ほかでは if が一時の変数に書く文にする。lambda の body は、外側の body に入れ子の body として同じ規則で order する。struct の値が変数 (その場で書き換わる格納場所) か値かで読む時点を分け、変数に対する method の呼び出しと field への代入は、場所を見つける値 (object、配列と添字) を先に評価する。分解 (deconstruction)、`??=`、HashSet の初期化子もここで文に開く
    ValueSemantics.cs    order を通した bound tree の上で、値について C# がすることを明示する: property の読み書きを accessor の呼び出し (BoundGet、BoundSet) に、変換を種類ごとの node (BoundBox、BoundNumConvert など) に、List と Dictionary の要素の読み書きを runtime の操作に、record と struct の等価を型の等価の member の呼び出しにし、要素を比べる組み込みの操作に比べ方の引数を足し、struct の値を copy する地点 (il-spec §10) に BoundCopy を置く。IL の IlStructCopy は、ここが置いた BoundCopy と、method group を呼ぶ closure の parameter の copy (IlGen.cs) から出る
    CopyCheck.cs         value semantics の出口の形の検査: struct の値は copy する地点のどれでも自分だけの値 (BoundCopy か新しい値) である
    ClosureConversion.cs value semantics を通した bound tree の関数値を、それぞれ自分の関数 (LoweredFunction) に持ち上げ、関数値を捕捉する cell の上の closure (BoundMakeClosure) にする。関数値が使う local は cell (宣言 BoundCellDecl、読み書き CellPlace) で、捕捉される parameter は関数の先頭で cell に写す。関数値の無い body は歩かない
    LowerMemo.cs         lowering の memo: unit ごとに lowering した IL、持ち上げた関数、名指す等価の member と、export が自分で作る関数、entity の label。session が symbol table ごとに 1 つ持つ
    Equality.cs          record と struct の等価の member (op_Equality、op_Inequality) の IL の本体: member を layout の順に EqualityComparer<T>.Default の決まりで比べる
    Il.cs                IL の型。entity を指す node は identity (EntityId) を持ち、symbol も名前の文字列も持たない。IL の型と identity は IlNames.cs が作り、label に Names.cs (名前の text を作る唯一の module。C# の表示、host の名前、C の識別子) の text を入れる。IlType.cs (IL の型)、IlTyping.cs (operand から型が決まる式)、IlLiterals.cs (literal と数の text)、LocalNames.cs (IL の名前の決まり) は道具
    IlGen.cs             order と copy を通した bound tree から IL を作る。IL と型から IL の形を決める道具 (組み込みの呼び出し、型の test、text、既定値、cast) もここにある
    IlNodes.cs、IlTyped.cs  IL の node の子の列挙、診断用のテキスト、木の hash、型と位置を替えた写し (gen-ilnodes.py が Il.cs から作る。古いとテスト tools.gen-ilnodes が落ちる)
    IlTypeCheck.cs       export した IL が IL の決まり (式と local の型、演算の operand の型、値が入る場所の型、参照を辿る受け手の null の検査) に合うことの検査
    IlOrderCheck.cs      export した IL が operand を評価する順に依らないことの検査: 文は operation を高々 1 つ、その値の全体として行い、operand は何もしない (il-spec §4)
    IlEntry.cs           program の entry (static void Main() を持つ class) を決める
    IlExport.cs          tcs c と tcs vm への入力 (型ごとの metadata と本文の IL、本文ごとのその compile の parse での置き場所 BodyPlace)
    Assemble.cs          program が持つ generic の閉じた instance (型と method の symbol) を、body の要約 (BodySummary.cs) だけを読んで lowering の前に全部作り、型引数ごとに形の無い使い方を断る
    Instantiate.cs       bound tree への型引数の substitution (断らない)
    EnumSort.cs          enum の名前の表を .NET と同じ順に並べる (ArraySortHelper の introsort の写し)
    Session.cs           増分の session と Step の driver
    Compiler.cs          compile の結果 (CompileResult)
  CBackend/            IL を C にする (tcs c)。CModel.cs (C の型と名前、最初の誤りの記録 CFail)、CFacts.cs (IL から引く型と method の事実)、CEmitter.cs (本体)
  VmBackend/           IL を tcs VM の .tcsb にする (tcs vm)。VModel.cs、ModuleBuilder.cs (型 / 定数 / static / 関数の表と .tcsb の書き出し)、FunctionCompiler.cs (関数を命令列にする)、VmEmitter.cs (module と reload の組み立て)、ReloadPlan.cs、ReloadRules.cs (hot reload で live に当てられない編集の規則)、VBytes.cs、Op.cs (src/tcs-vm/gen-ops.py が tcsvm_ops.h から作る)
  Api/                 tcs を使う側 (CLI、lub-gen、テスト、player) が呼ぶ API。入力を受け取り、結果を返す。結果は書かない
    TcsResult.cs         結果 (種類、診断、理由、注記、生成した C と .tcsb)
    TcsInputs.cs         入力 (source と参照)。配る library を入れる 1 か所
    TcsCompile.cs        tcs check の検査と、backend が読む IL
    TcsToC.cs            C の source
    TcsToVm.cs           tcs VM の module と、旧版からの reload
    TcsSession.cs        編集をまたいで続く tcs VM の build
    TcsFiles.cs          tcs が file について外に求める関数の宣言 (C の build では --ref の stub)
  Cli/                 CLI。引数を API の呼び出しに直し、結果を file、標準出力、標準エラー、終了 code に直す
    Cli.cs               引数の解釈と tcs check
    CRun.cs              tcs c
    VmRun.cs             tcs vm
    Sessions.cs          名前で持つ複数の TcsSession の入口 (open、update、close。結果は host が指す path に書く)
    CliProcess.cs        CLI が process に求める関数の宣言 (標準出力、標準エラー、待つ。C の build では --ref の stub)
    ToolText.cs          数の読み取り
  Native/              C の実装。files.c (OS の file の操作。文字列の型に依らない)、files_tcs.c (tcs c が作る module の文字列との橋渡し)、main.c (CLI の program)
  Dotnet/              .NET の実装。Files.cs、Process.cs、Program.cs (CLI の program)
  sources.sh           tcs 自身の source を渡す引数の一覧
  to-c.sh              tcs 自身を C にする
  cflags.sh            tcs c が作る C を compile する flag
  shipped.txt、ship.sh  tcs と一緒に配る file の一覧と、それを置く script
  build-native.sh      native の tcs の build
  tcs.csproj           .NET の build (tcs.dll)
tests/tcs/Entry/       テストが compiler と VM の backend を文字列で動かす入口 (Checker.cs、IlExport.cs、SelfHostVm.cs、VmSession.cs)
tests/tcs-backends/SelfHostC.cs  テストが C の backend を文字列で動かす入口
```

## 5. compiler の段

### 5.1 ソースと位置

- ソースは `Utf8Bytes` で読み、lexer は byte の列を直接走査する (サブセットの string は位置の API を持たない)
- 位置は UTF-8 の byte offset で持ち、診断に出すときだけ行と列に直す

### 5.2 構文

- 再帰下降の parser。generic な method の型引数の `<` と比較、lambda と括弧式などの曖昧さは先読みで決める
- 誤りは診断に積んで読み進める (例外は無い)
- token は file ごとに 1 つの並列の配列 (`TokenList`: 種類、開始、終了、読んだ text) に入る。trivia (空白、comment、directive) は token でない。補間文字列は、開始、文字列の部分、穴 (穴の開始、式の token、穴の終わりの `End`、書式)、終わりの token の列になる
- 構文木は family の interface (`ExprSyntax`、`StmtSyntax`、`TypeSyntax`、`PatternSyntax`、`MemberSyntax`) と種類ごとの record で、`Syntax.cs` がその定義である。node は位置を token の番号 (`First`、`Last`) で持ち、file を持たない。名前、演算子、literal の値は読んだ text として持つ。束縛の結果は持たない
- parse は source の text だけの関数で、`SyntaxFile` (token、木、宣言の一覧、診断) を作る。file の役割 (--ref、library) は読まない
- 宣言の signature と body は token の hash (`SyntaxFile.SigHash`、`BodyHash`) を持つ。token の種類と書いたままの text の hash で、位置と trivia を入れないので、空白と comment の編集はどの hash も変えない (`>` `>` と `?` `[` が接しているかは parser の読み方を変えるので入れる)。hash は求められたときに作る
- parser は読める形を全部 node にし、誤った text だけを報告する。lexer は自分の表 (directive、literal の値の範囲) だけを断る。サブセットの外の構文 (try / throw、goto、local function、event、indexer、明示的な実装、ref の型など) を断るのは、その node を読む layer の表である: 宣言は Declarer、文と式と pattern は binder、書いた型は型の名前の解決。断った宣言と文と式も、宣言するものを宣言し、中の body と文と式を bind して、そこにある C# の誤りと断る形を報告する (木は持たない)。断った local function の名前は、その block の中で型が error の local である。parser が読めなかった式は `MissingSyntax` で、何も報告しない error である
- C# の構文の誤りがある program は、宣言も束縛もしない。parser は読めなかった所の node を持たないので、名前、型、本体が欠けて、その欠けがまた報告されるためである

### 5.3 宣言と BCL の面

- 型は compile ごとの `TypeTable` (`Compilation.Interner`) だけが作る。同じ形の型は同じ object である。`?` の注釈と tuple の要素名は書いた形として型に残るが、型の同一性は `TypeSym.Canon` (canonical な型) が決め、2 つの型が同じ型であるのは `Canon` が同じ object のときだけである。閉じた instance は generic と型引数の型、tuple は library の `System.ValueTuple` の instance である。`TypeSym.Id` は canonical な型の 128 bit の hash で、compile の間ではこれで型を比べる
- 宣言した entity (型、field、property、method、constructor、enum の member、閉じた instance) は、宣言から `Identity` が決めた `EntityId` を持つ: 種類、持ち主、名前、arity、parameter の型と渡し方。overload の数にも宣言の順にも依らない。`EntityId` は session の中で intern するので、compile の中では参照で比べ、compile の間では `Hash` で比べる。同じ identity の method と constructor を 2 度宣言すると CS0111
- BCL と TinySystem の member は `Builtins.cs` の表で持つ。.NET に有るがサブセットに無い API を TCS1002 と報告するため、BCL の型と member の名前の表 `BclCatalog.cs` を参照アセンブリから生成して持つ (`tests/tcs/BclCatalogTests.cs`、`TCS_UPDATE_BCL=1` で作り直す)。どちらの表にも無い名前は C# の誤り (CS0103 など)
- TinySystem のうち source で配る部分 (`TinySystem/Linq.cs`、`TinySystem/ValueTuple.cs`) は tcs と一緒に配る library として読む。どの compile も library を全部宣言するので、symbol table は body に依らない。library の body を bind して出力するのは、program がその library を使うとき (using で import する、program の書いた名前や tuple が library の宣言を指す) だけである。`--ref` の host の stub は宣言だけを読み、本文は使わない
- collection (List / Queue / HashSet / Dictionary / 配列)、string、`Utf8Bytes` は binder が型の種類として知り、foreach、collection の初期化、添字を種類ごとの規則で束縛する

### 5.4 束縛と検査

- binder は body (method、constructor、accessor、top-level の文、field と property の初期値、parameter の default 値) ごとに、syntax から bound tree を直接作る。syntax の node には何も書かない。bound node は symbol と型を指し、syntax は指さない。位置は body の先頭の token からの token の数 (`int Pos`) で持ち、IL の文も同じ位置を持つ。file、行、列にするのは出力 (VM の行の表と --trace) を作るときで、export が body ごとに、その compile の parse での body の先頭 (`BodyPlace`) を持つ
  - 部品はそれぞれ 1 つの入口を持つ: lookup (`Lookup.cs`。名前が指しうる候補を全部返す)、overload 解決 (`Overloads.cs`。候補から 1 つを選ぶ。最良が 1 つに決まらなければ CS0121)、変換 (`Conversions.cs`)、代入の先 (`Lvalues.cs`)、constant folding (`Constants.cs`)、式の束縛 (`BindExpressions.cs` の `Synthesize` と `Check`)
  - 式は 2 つの向きで bind する。`Synthesize` は式が自分で持つ型を得る。`Check` は場所の型を渡し、その型へ暗黙に変換する (lambda、`null`、`default`、`new()` はその型から型を得る)。結果は bound の式、binder から見た型、定数ならその値である。定数の値は木の横に持ち、木は書かれた形のままである
  - bound node を持たない形 (binder が受理するが、どの backend も動かさない形) を含む body は bound tree を持たない。binder は body の文ごとに最初に断った形を、その位置と文と一緒に覚え、全部を bind した後に報告する。その文にどの出力も止める error (C# の error か、構文、宣言、検査の段が同じ形を断ったもの) があれば、それが理由なので報告しない。値でないもの (型、namespace、method group、型の決まっていない lambda) は binder の中だけの node で、値の位置に置こうとすると断られる
  - bind した body は `Bodies.cs` の表に、それが body である symbol で入る (method、getter と setter、初期値、parameter の default)。binder の後の段は syntax を読まず、symbol table とこの表を読む。宣言が言うこと (modifier、operator、body の有無、property の形) は symbol が持つ
  - local の IL での名前は、全部を bind した後に binder が付ける (`LocalNames.cs`)。C# の名前のままで、同じ site (member、top-level の文) の同じ名前の pattern 変数だけを、その site の token に書いていない名前に分ける
  - body の bind の終わりに、binder は local と lambda について書く (`LocalFacts.cs`): local の番号 (宣言する関数の中で、parameter が先)、宣言する lambda、lambda の番号 (書かれた関数の中で書かれた順)、式の途中で書かれるか (値の位置の代入と out 引数、struct を書きうる method、分解の先、pattern の変数)、宣言しない lambda が書くか、struct の `this` が式の途中で書かれるか。order の pass は木を探さずにこれを読み、読んだ後の operand が値を変えうる local の読みを一時の変数に置く。generic の body は開いたまま 1 度だけ見るので、型引数が struct なら書きうる呼び出し (制約ごしの呼び出し、`T` の値の `ToString()` と文字列) も書くものに数える
- 制御が届くか (C# §13.2) を決めるのは `Reach.cs` だけである。文の終わりに届くかを、文の kind ごとに子の文の終わりと break、continue から決め、全体が定数の条件だけが道を閉じる。lambda の body は別の body で、Reach はその中に入らない。終わりに届く switch の section は呼んだ側に返し、報告はしない
- flow analysis (`Flow.cs`) は、body の bound tree (binder が返す、lowering の前の木) の上で走る。状態は、追っている local (初期値の無い宣言、pattern の変数、`out var`、out parameter) のうちどれが、そこに届くすべての道で代入済みか (§9.4.4) である。return、break、continue の後と、条件が取らない値の側では、どの local も代入済みとする。bound node の kind ごとに、前の状態から後の状態が決まる。条件は true の状態と false の状態を持ち (`&&`、`||`、`!`、`is`、定数)、`?:`、`??`、`?.`、switch の section はそれぞれの道の状態が合流する。loop は body が代入を増やすだけなので繰り返さずに 1 度たどる。lambda の body は、lambda を作る地点の状態から始まる別の body で、中の代入と jump は外に出ない
  - flow analysis は 1 つの bound body の関数 (`Flow.Analyze`) である。木と、binder が local に書いた事実だけを読み、syntax、binder の状態、static な状態を読まず、木と symbol を書かず、見つけたものを `FlowResult` で返す
  - 診断: 代入されていない local の read (CS0165) と out parameter の read (CS0269)、out parameter を代入せずに return する (CS0177)。switch の section の終わりに届くこと (CS0163) と、値を返す lambda の body の終わりに届くこと (CS1643) は、Reach に聞いて報告する。診断は file を持たず、位置は body の先頭からの相対である
  - body の終わりのこと (終わりに届くか、そこで代入されていない out parameter) は事実として返す。bound body は自分がどの member の body かを持たないので、呼んだ側 (binder) がそれを member の位置の CS0161 (値を返す member) と CS0177 にする
  - binder は、C# の error (CSxxxx) なく bind できた body を覚えておき、全部を bind した後でその body を flow に渡し、返った診断を body の file の位置に置く。binder が C# の error を出した body と、binder が断った body は flow に渡らないので、flow の診断はその error を直した後に出る。generic な宣言の body は開いたまま 1 度だけ bind して検査する
  - lambda の戻り値の型の推論 (return の無い block の終わりに届くなら void) は、binder が flow を呼ばずに、その block の bound tree を Reach に聞く。flow も、switch の section が常に走るかと定数の条件の判断を Reach から読む
  - 代入済みかを決めるのは、ここだけである。struct と tuple の local は member ごとに代入できるので追わない (§9.3)
- 準拠検査: 断る規則 (TCS1001、TCS1002) は、その形を読む所 (lexer の literal と directive)、宣言する所 (Declarer)、bind する所 (binder) の表の、行が無いことである。宣言の形 (修飾子、member の種類、parameter の書き方、属性) は Declarer が、式と文の形は binder が決める。準拠の規則はこの compiler の 1 か所にあり、analyzer も同じ compiler を動かす
- 断る規則は `Refusal` (code、message、理由、止める出力) を作る。理由は C# の意味 (実装していない、.NET と動きが違う、C# が断る)、runtime の性質、自己 compile のどれかで、止める出力は VM、C、両方のどれかである。診断は止める出力を持ち、`tcs check` は全部を報告し、`tcs vm` と `tcs c` は自分を止める診断でだけ止まる。C の出力だけが持てない形 (`--ref` の型への型 test と cast、`--ref` の interface の実装、非 ASCII の識別子、entry の外の `GC.Collect()` と、それを書いた `Main` の呼び出し) は `tcs vm` を止めない
  - binder は、構文を束縛した所で、いま決めた型、symbol、operand からその所の表の行を引き、行が無ければ断る: operator は `OperatorBinder`、変換、cast、`as`、text と型の test は `Conversions`、pattern は `PatternBinder`、BCL の member の呼び出しは `CallBinder`、literal は `ExprBinder`、binder が決めた型が double を持つことは `BinderState.RefuseDouble`。型の決まった木を別に歩く pass は無い。型と symbol についての事実は `Subset.cs` の述語である
  - 文脈は束縛する所に渡る: `checked(...)` の中、text として書かれる値への変換、int / enum への cast の operand の uint の literal
  - body の残りに依るものは、その body の束縛が終わったときに決める (`BinderState.EndBody`): `out` 引数 (後ろの lambda が local を capture しうる) と、`string.CompareOrdinal` の値の使い道 (0 との比較の operand だけ)
  - 宣言の全部に依るもの (interface の実装、record の Utf8Bytes、--ref の interface の overload) は、Declare が member を全部宣言した後に決める。GC.Collect() を呼ぶ Main を名指す所は、binder が body に書いた事実から assemble が決める
  - 診断を捨てる束縛 (overload 解決が lambda を試す束縛) では断らない
- 先の error だけが原因の診断は作らない。束縛できなかった式の型は error 型で、error 型について表は何も報告しない (member、呼び出し、変換、値の置き場所、default)。型が error の場所への変換も node を持たないが報告しない。断った型 (多次元配列、要素が 8 以上の tuple) は error 型である。既定の実装を持つ interface の member は実装を求めず、明示的な実装 (`I.M`) は実装に数える
  - 断った宣言も、宣言するものを symbol table に置く。partial な型のどの部分も 1 つの型の member と基底を宣言し (top-level の文は partial な `Program` の部分である)、断った event と indexer は型が error の member を、断った operator、変換の operator、`params` の parameter はその member と parameter を、断った list と tuple の pattern は型が error の変数を宣言する。generic な型の中の型では、外側の type parameter は error 型である
  - 断った部分を通して C# が見つけるものは、表が見つけなくても報告しない error である: 断った基底を持つ型の member、名前、変換、演算子、添字、列挙子、interface の実装、変換の operator を宣言する型との変換、断った operator (interface の operator を含む) を宣言する型の演算、`params` の展開形だけが当てはまる呼び出し、double の定数を受ける relational pattern、明示的な実装の type parameter の変換

### 5.5 IL

- bound tree から IL (`docs/tcs/il-spec.md`) を組み立てる。IL を作る単位は、文の本体 (method、constructor、accessor、top-level の文)、式 1 つの本体 (`=> e`)、本体の外の式 (field と property の初期値、parameter の default 値) の 3 つである。どの単位も、binder が bound tree にし、`Instantiate.cs` が型引数を入れ、`Desugar.cs`、`Order.cs`、`ValueSemantics.cs`、`IlGen.cs` を通す。各 pass が出した木がその stage の kind だけを持つことを生成した検査 (`BoundVerifier`) が、desugar が足した local をそれを宣言する sequence、scope、labeled、loop の中でだけ読むことを `Desugar.Violation` が、order の出口の形を `OrderCheck` が (order の後と value semantics の後に)、value semantics の出口の形を `CopyCheck` が確かめ、合わなければ compiler の内部の誤りにする。これらは compiler 自身の検査で、テストの全部の compile と、環境変数 `TCS_VERIFY=1` を付けた compile で走る。IL の検査 (`IlTypeCheck`、`IlOrderCheck`) は両方の backend を守るので、毎回の compile で走る (同じ symbol table の前の compile が検査して通した IL は、session が読み直したものなので歩き直さない: §7)。binder が断った形を含む単位は IL を持たない (その報告は §5.4)。IL を作るのは C# の error の無い program だけで、断った形はあってもよい (`tcs check` もそうして、instance ごとに断る形、entry、compiler の内部の誤りまで報告する)。generic な宣言の本体は、閉じた instance ごとに IL になる。field と property の初期値は、文の並びと最後の値の return を持つ body のまま export する (parameter の default 値は C# が定数に限るので、式 1 つである)。tcs c と tcs vm への入力は `IlExport.cs` が作る
- generic は instantiate する。generic な型と method は型引数が開いたまま 1 度だけ bind し、program が使う閉じた instance ごとに、bind した結果に型引数を substitute する。syntax は複製せず、binder も呼び直さない。どの instance があるかは lowering の前に assemble (`Assemble.cs`) が決め、substitution (`Instantiate.cs`) はそれを引くだけで、instance を作らず、断らない
  - 閉じた型 (`Box<int>`。tuple は library の `System.ValueTuple` の閉じた型) は、型引数を持たない型の symbol で、member は generic な型の同じ位置の member の型を置き換えたもの。閉じた generic method は、宣言する型の member の symbol。名前は generic の宣言と型引数だけから決まる (`N.Box<int>`、`Id<int>`)。同じ (generic, 型引数) には同じ symbol を返すので、どこから名指しても同じ型になる。型引数の参照型の `?` と tuple の要素名は別の型を作らない
  - assemble は木を読まず、body ごとの要約 (`BodySummary.cs`: body が使う型、generic な member と method、型引数に任せる操作を、substitution が出会う順に並べたもの) だけを読む。generic でない型の signature と、generic でない body を根にし、閉じた body の要約が名指す (entity, 型引数) を、新しい instance が無くなるまで辿る。閉じた型はその member (method、accessor、constructor、初期値、parameter の default 値) を全部持つ。interface の generic method の instance は、その interface を実装する型すべてに同じ名前で作る。body は export が IL にする順に読むので、instance は export が並べる順に作られる
  - 止まることは、instance の型引数の入れ子の深さ (`Instances.Depth`: 型引数を持たない型は 0、持つ型は 1 + 型引数の深さの最大) の上限 `Assemble.DepthLimit` (8) で保証する。上限を超える instance は作らず、その型を名指した所 (body の中の文、または型を書いた member の宣言) で TCS1001 にする (`class A<T> { A<List<T>> next; }` は `next` の宣言で止まる)
  - body は、bound tree の型と symbol を置き換える。binder が開いた body で決めたこと (呼ぶ overload、operator、conversion があること) はそのまま使う。C# が型引数に任せる操作は、型引数についての node として tree に残っていて、substitution が型引数に合う形にする: `default(T)`、`new T()`、`T` の値の文字列、`T` が絡む conversion、制約の interface の member の呼び出し (型引数の型の実装する member にする)、`T` どうしの `==` (object の同一性)、tuple (閉じた ValueTuple の constructor と field)、`T` の入力への型 pattern の変数。ある型引数では形が無いもの (IL が持たない conversion や pattern の変数、文字列を持たない型の text、key になれない型の Dictionary) は、assemble が要約を読んでその instance について binder の表で決め、TCS1001 で断り、generic な body の文の位置に報告する。断った program は lowering しない。値の copy、pattern の test、collection の要素の扱いのように型を見て決まることは、後ろの pass が閉じた tree の型を読んで決める
  - generic を名指さない body は作り直さない (tree のどの部分も、変わらなければそのまま返す)
  - bound tree から後ろ (`Desugar.cs` 以降) と IL には、型引数も generic な型も tuple も現れない。C backend と tcs VM はこの IL を読む

## 6. 外との口と Step の driver

tcs は 4 つの層に分かれ、依存は上から下の一方向である。

| 層 | 場所 | 役目 |
| --- | --- | --- |
| CLI | `Cli/` | 引数を API の呼び出しに直し、結果を file、標準出力、標準エラー、終了 code に直す |
| API | `Api/` | 入力を受け取り、結果 (種類、型のある診断、生成物) を返す。書かない |
| compiler | `Compiler/`、`CBackend/`、`VmBackend/` | 外を呼ばない |
| file | `Api/TcsFiles.cs` の宣言 | 読む、配る file を読む、同じ file か、変更の印、置き換えて書く。実装は tcs を動かす側が渡す |

- file の実装は C に 1 つ (`Native/files.c`)、.NET に 1 つ (`Dotnet/Files.cs`) で、同じ振る舞いをする (テストのランナーの `tcs.native.files` が比べる)
  - C: `files.c` は C の文字列と byte 数で受け渡し、文字列の型に依らない。`files_tcs.c` が、`tcs c` が作る module の文字列 (`TcsString`) との橋渡しをする。CLI の program (`main.c`) と、tcs を組み込む lub (`src/tcs_compiler.c`) が同じ 2 つを使う
  - tcs と一緒に配る file の置き場所は program ごとに違う。C の CLI は環境変数 `TCS_HOME` の dir か実行ファイルの dir から、.NET は `lib/` を埋め込んだ resource から、`runtime/` を実行ファイルの隣から読む
- CLI が process に求めるもの (標準出力、標準エラー、待つ) は `Cli/CliProcess.cs` の宣言で、`Native/main.c` と `Dotnet/Process.cs` が実装する。C の CLI は Windows で標準入出力を binary mode にし、.NET と同じ改行を書く
- program は引数を 1 つずつ `Cli.Arg` に渡し、`Cli.Step` を終了 code が返るまで繰り返し呼ぶ。C の build では entry から戻るたびに GC の frame の境界になるので、compile は Step ごとに 1 段だけ進め、仕事の状態は static field に置いて段をまたぐ
- `tcs c --lib` の entry は string を受け取り、数を返せる。object は返せない (entry から戻る点が境界で、動くか消える)
- API の job は結果を持たず、`Step` が返す (続く間は null)。旧世代にある job が結果を指すと、境界で結果が昇格するためである
- 仕事は継承を使わずに型ごとの field (`CheckRun`、`CRun`、`VmRun`) に持って分ける。どれも API の job を 1 つ持ち、Step ごとに job の `Step` を 1 回呼ぶ

## 7. 増分 session

- `Session` はファイルを足し (`SetSource`、`SetReference`、`SetLibrary`)、差し替え、外し (`Remove`)、compile する。parse は内容の変わったファイルだけをやり直し、parse したままの木を持つ。木は parse の後に書かれない
- 宣言 (symbol table) と定数の表は、ファイルの並びと役割が同じで、どのファイルの signature の token (preprocessor の後の、kind と text と書いた byte) と nullable の文脈も変わらなければ、前の compile のものを読む。symbol table は Declare の後に書かれない値で、型の表 (`TypeTable`) は session が持ち、compile をまたいで同じ型を同じ object にする
- body の束縛は site (member の body、初期値、top-level の文) ごとに、symbol table が同じで、site の token と file の nullable の文脈が前に束縛したときと同じなら、そのときの結果 (bound body、診断、host と library の使用、flow の診断) を読む (`BindMemo`)。束縛は symbol table、定数、site の token、file の nullable の文脈だけを読み、結果は parse も file の中の位置も token の間の byte 数も持たない (位置は宣言か body の先頭の token からの token の数で、診断は表示するときに今の parse の位置になる) ので、読んだ結果は束縛し直した結果と同じである。`#define` と `#if` は token を変えるので束縛し直させ、空白、comment、取らない `#if` の枝だけの編集は、ファイルを parse し直すほかに何もしない
- body の lowering は unit (body を、ある関数の body として、ある型引数で閉じたもの) ごとに、束縛の結果が同じ object (site の token が同じ) で symbol table が同じなら、そのときの IL を、持ち上げた関数と IL が名指す等価の member と一緒に読む (`LowerMemo`)。lowering は bound body、symbol table、閉じた instance (identity と symbol table で決まる)、関数の identity だけを読み、IL は位置を body の先頭の token からの数で持ち、entity を identity で名指すので、読んだ IL は lowering し直した IL と同じである。export が自分で作る関数 (等価の member、interface の property を実装する field の accessor、positional な constructor) も identity ごとに読む。IL が名指す entity の label は symbol table ごとの 1 つの表 (`LowerMemo.Labels`) にある。IL の検査が見つけるものは IL と symbol table で決まるので、検査が通した unit を読んだ IL は検査し直さない (`ExportResult.Checked`)。出力は毎回やり直す
- compile は Step に分かれる: 変わったファイルの parse を 1 つずつ、組み立て (構文で決まる準拠検査を含む)、宣言、束縛と型で決まる準拠検査、出力。`Start` は途中の compile を捨てて始め直すので、host は Step の合間に新しい編集を受け取れる
- 出力は mode で決まる。`ExportOnly` は tcs c と tcs vm への IL、`CheckOnly` は `tcs check` と analyzer の検査 (IL を組み立てて、組み立てられない本文も診断にする)、どちらでもなければ束縛と準拠の診断だけ
- 診断は compile の終わりに session が 1 度だけ並べる (`Diagnostics.Sorted`): file (host が渡した順で、source、`--ref`、使う library)、file の中の位置、code、message の順で、まったく同じものは 1 つにする。並びは program だけで決まり、どの段がどの順に出したかに依らない。file を持たない診断 (generic を閉じられない、entry の class、compiler の内部の誤り) は最後に置く。CLI、analyzer、lub、lider はこの順で受け取る (`tcs check` は error を warning より先に書く)
- 編集をまたいで続く tcs VM の build (`TcsSession`、`Api/TcsSession.cs`) は `Session` の上で、最後に通った build を持ち、編集ごとに reload の batch か restart を返す。診断のある編集は最後の build を変えない。名前で持つ複数の session (`Sessions.Call`) がこれを使い、lub は C にした tcs を組み込んで、1 つの thread から呼ぶ (`docs/tcs/vm-design.md` §13.3)。lub と lider は session を 1 度 open し、その後は変わった file だけを update で渡すので、`Session` が持つ宣言、束縛、lowering の結果は rebuild をまたいで読まれる。tcs が fault した session は開き直し、何も持たない `Session` から始める

## 8. サブセットで compiler を書くことの帰結

compiler はサブセットで書く最大のプログラムで、書きにくさは選定基準を見直す材料になる。

| サブセットの制約 | compiler での書き方 |
|---|---|
| 継承が無い | 構文木は種類の enum を持つ 1 つの `Node` class。IL のノードは interface (`IlExpr` / `IlStat`) とそれを実装する record で、走査は型 switch |
| 例外が無い | parser と binder は診断を積んで続ける。C と VM の backend は最初の誤りを `CFail` に記録して既定の値を返し、出力は誤りが無いときだけ使う (CLI は誤りを出して 1 で終わる)。`CFail` の誤りは 2 種類である: 出力の上限と command が指す入口 (`Limit`。型、関数、register の数、jump の届く範囲、struct の入れ子の深さと、program に無い entry や export。IL についてではなく、この出力についての誤り) と、IL の検査 (`IlTypeCheck`、`IlOrderCheck`、組み込みの呼び出しの決まり) を通った IL では起きないはずのもの (`Internal`。`internal:` で始まる compiler の不具合)。`CFail` は変換ごとに 1 つ作るので、同じ process で同時に走る変換の誤りは混ざらない。compiler 自身の不具合は fault になる |
| string に位置の API が無い | lexer と書式指定子の解析は `Utf8Bytes` の byte を読む。token の文字列は `Slice(...).ToString()` |
| StringBuilder が無い (support-matrix §20) | 出力は `List<string>` に積んで `string.Join` |
| reflection が無い | 構文木、bound tree、IL のノードの子の列挙、書き換え、hash、stage ごとの検査、診断用のテキスト は `gen-syntaxnodes.py`、`gen-boundnodes.py`、`gen-ilnodes.py` が `Syntax.cs`、`Bound.cs`、`Il.cs` の record から生成する |
| C backend の Dictionary の key は int と string と host の class | compiler は int と string を key にする Dictionary だけを使い、symbol に付ける情報は symbol や Node の field に持つ |
| double / long が無い | int の定数式の overflow の検出は手で書く (`checked` は fault するだけで捕まえられない)。uint の 16 進リテラルは 32 bit の 2 の補数で持つ |

## 9. 正しさの担保

### 9.1 bootstrap と host の一致

- テストのランナーの `tcs.native.*` (`tests/lub-test/Tests/TcsNative.cs`。CI の kit の job が Linux、macOS、Windows で走らせる): .NET の tcs で C にした native の tcs (`scripts/build-tcs-native.sh`) を、.NET の tcs と比べる。samples の `tcs check` と `tcs c` と `tcs vm`、誤りのある入力の診断、tcs 自身の `tcs check` と `tcs vm`、digest kernel の `.tcsb`、reload の batch (`tcs vm --reload-from`)、tcs 自身の C (固定点)

### 9.2 検証の正解

- C# として正しいかは Roslyn が決める。C# の仕様の例 (`third_party/csharpstandard`、`TCS_SPEC_CONFORMANCE=1`) は Roslyn で受理を判定し、Roslyn が受理した例を tcs が C# の誤り (CSxxxx) で拒否したら compiler の不具合とする (`SpecConformanceClassifier`)
- 意味の正解は同じソースを .NET で動かした結果。semantic テスト (`TestHelper.CompileAndRunVm` と `TCS_DIFFERENTIAL=1`)、生成した program (`TCS_FUZZ`)、仕様の例の実行は tcs VM と .NET の stdout を比べる。`tests/tcs-backends` は C (通常と GC stress)、tcs VM (通常と GC stress)、.NET の stdout を比べる (`Backends.AssertParity`、`FuzzDifferentialTests`)

### 9.3 Roslyn だけが判定する検査

意味 (IL) に影響しない C# の検査の一部は、tcs の compiler では判定しない。
`tcs check` はこれらを通し、IDE の C# compiler と .NET の build が報告する。

| id | 内容 |
|---|---|
| CS0122 | accessibility (`private` の member を外から読む) |
| CS0050 | accessibility の不整合 (public な method が internal な型を返すなど) |
| CS0454、CS0701 | 型引数の制約の形 (制約の循環、sealed な型を制約に使う) |
| CS1961 | variance (in / out) の妥当性 |
| CS8125 | tuple の要素の名前 (`Item2` を別の位置に使う) |
| CS0165、CS0170、CS0171、CS0177、CS0269 | struct と tuple の変数の確実な代入 (member ごとに代入できる。local、out parameter、constructor の中の field) |
| CS0162 | 制御が届かない code の warning |

## 10. 配布

- CI の native job が Linux (cc)、macOS (clang)、Windows (clang) で `scripts/build-tcs-native.sh` と `tcs.native.*` のテストを走らせ、tcs の実行ファイルと一緒に配るファイル (`runtime/` の C、`lib/`) を成果物 (`tcs-linux-x64` など) にする。生成する C は GNU C の文の式を使うので MSVC の cl では build できず、Windows は clang で build する
- 変換した tcs (C のソースと実行ファイル) は git に入れない (`src/tcs/out/`)

## 11. 採らなかった案

- Roslyn 自体を tcs で変換する: Roslyn は full C# (継承、例外、遅延 LINQ、unsafe) で書かれていて、サブセットに入らない
- Roslyn を部品にした compiler を別に持つ: 2 つの実装の出力 (定数の表記、名前の表、文字列の escape など) を揃え続ける費用がかかり、.NET の無い環境で動かない
- 型を見ずに構文だけで IL にする: struct の copy 地点、整数の除算、`T?`、overload の選択など、出力が型に依存する箇所が多く、成り立たない
- compiler を C や Rust で書く: 速いが、dogfooding の価値と、compiler 自身が tcs VM と C と .NET の一致を示す検査を失う。速さは tcs2c の build で得られる
- Roslyn を使わない: IDE の analyzer と補完、C# として正しいかの判定 (基準 6) を失う

## 12. 関連文書

- `docs/tcs/il-design.md`、`docs/tcs/il-spec.md` — IL が意味論の正本であること
- `docs/tcs/vm-design.md` — tcs VM と VM の増分 session
- `docs/tcs/support-matrix.md` — compiler が扱う範囲
- `tcs2c/README.md` — C backend と GC の frame
