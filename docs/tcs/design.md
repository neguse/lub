# tcs の設計

tcs は [TinyC#](language.md) の処理系である。同じプログラムを 3 つの方法で動かし、どれでも同じ結果にする。

- tcs VM: 作っている間に使う。保存すると、状態を残したまま新しい code に入れ替わる。
- C: `tcs c` が C を 1 ファイル書き、C のコンパイラが配布用の実行ファイルにする。
- .NET: C# のコンパイラがそのまま読む。IDE と、C# の道具を使うための道である。

tcs 自身も TinyC# で書いてある。.NET で動く tcs が自分を C にし、lub はその C を組み込む。

## 1. 全体

```mermaid
flowchart LR
    text[ソース] -->|Parse| ast[AST]
    ast -->|Bind| il[IL]
    ast -->|Bind| error[error]
    text -->|Parse| error
    il -->|Emit| module[Module]
    module -->|Pack| vm[VM]
    module -->|WriteC| c[C のソース]
    module -->|Plan| plan[reload の計画]
    vm --> runtime[runtime]
    c --> runtime
    plan --> vm
    runtime --> engine[engine]
```

| layer | 受け取るもの | 渡すもの | 仕事 |
| --- | --- | --- | --- |
| Parse | 1 ファイルのソース | AST、error | 文法どおりに読む。名前の意味は知らない |
| Bind | 全部のファイルの AST | IL か、error | 意味を決める。名前、型、全部書いた `switch`、どの道も `return` で終わること |
| Emit | IL | Module | 式を、レジスタに対する命令の並びにする |
| Pack | Module | byte の並び | VM が読む形にする |
| WriteC | Module | C のソース | 命令ごとに C を書く |
| Plan | 動いている Module と新しい Module | reload の計画 | 状態のどれを残し、どれを初期値に戻すかを決める |

- layer の間を渡るのは、AST (`src/tcs/Contract/Syntax.cs`)、IL (`Il.cs`)、Module (`Code.cs`)、計画 (`Plan.cs`) だけである。型のデータ (`Shapes.cs`) は IL と Module が共有する。
- error にできるのは Parse と Bind だけである。Bind を通ったプログラムは、その先のどこでも止まらない。IL がいつも守っていることは `Sound.cs` に code で書いてあり、テストは Bind のたびに調べる。
- 型引数は Bind が消す。IL に `T` はなく、使った型ごとに別の関数がある。
- それぞれの layer は、呼ばれてから返るまでの間に何も残さない。
- VM も C も、同じ Module から作る。2 つが違ってよいのは、1 つの命令をどう実行するかだけである。

## 2. 場所

| 場所 | 中身 |
| --- | --- |
| `src/tcs/Contract` | layer の間を渡るデータの型 |
| `src/tcs/Parse`、`Bind`、`Emit`、`Pack`、`WriteC`、`Reload` | それぞれの layer。名前空間は folder と同じ |
| `src/tcs/Cli` | 命令 (`tcs check`、`tcs c`、`tcs vm`) と、lub の中での受け答え |
| `src/tcs-system` | 標準ライブラリ。TinyC# で書いたものと、C で書いた関数の宣言 (`*.ref.cs`) |
| `src/tcs-system/dotnet` | .NET で動かすときだけ使う C# |
| `src/tcs-runtime` | C の runtime。VM と、`tcs c` の書いた C が使う |
| `src/tcs-vm` | tcs VM |
| `cs-lib/Lub.ref.cs` | engine の宣言 |
| `tests/tcs` | テスト |

## 3. Bind が書くもの

ソースには書いていないが、Bind が IL の関数として書くものがある。先の layer はそれをほかの関数と区別しない。

- クラスごとの初期値を入れる関数 (`Maker`)、`static` フィールドの初期値の関数、部品の既定値の関数。
- 型ごとの、等しいか、ハッシュ、順序、文字列にする関数。標準ライブラリは `Keys.Same` `Keys.Hash` `Keys.Order` と書いて使う。
- `IGame` を実装したクラスごとの、始める関数とフレームの関数。オブジェクトは、Bind が足した `static` フィールドに入る。

名前は、型も関数も `static` フィールドも、名前空間から全部書いたものである。reload はその名前で対応を取る。

## 4. メモリと runtime

値の形は VM でも C でも同じで、`src/tcs-runtime/tcs.h` の先頭に書いてある。だから engine に渡すときに変換は要らず、値を指すポインターを渡せばよい。

- レジスタは、値を C の struct の形のまま丸ごと持つ。
- `union` は、どのケースかの番号と、いちばん大きいケースの広さを持つ。自分自身を含むケースだけは、別に置いた値を指す。
- 文字列、オブジェクト、`List` は heap に置く。heap はプログラムごとに 1 つある。
- 片付けるのは、host の呼び出し (`Init` や `Frame`) が返った後だけである。動いている間は何も動かず、何も消えない。VM も C も、レジスタのどれがポインターかを片付ける側に教えなくてよい。
- 新しいものは 1 列に並べて置き、呼び出しが返ったときに生きているものだけを写す。長く生きたものは、増えた量を見て、たどって片付ける。
- 型の記述子 (`TcsType`) は 1 種類で、片付けること、動いているプログラムの中を見ること、状態を保存すること、reload で写すことに使う。
- bug で止まると、いちばん外の呼び出しまで一度に戻る。engine の C を飛び越えて戻ることはない。engine が呼んだラムダ式の中で止まったときは、engine の関数が返ってから戻る。

## 5. C とのつなぎ

C の関数は、ライブラリのファイルに `partial` のメソッドとして宣言する。C の側の名前は、名前空間、型、メソッドを `_` でつないだもので、同じ名前で数の種類だけ違うメソッドは、後ろに最初の引数の種類を付ける (`TinySystem_Math_Abs_float`)。

| どこの関数か | C の形 |
| --- | --- |
| runtime (名前空間 `TinySystem`) | ふつうの C の関数。先頭に `TcsHeap *` を取り、引数と戻り値は値の形のまま。メモリが足りないときのほかに止まることはない |
| engine と拡張 | どれも同じ形 `TcsNative`。引数を指すポインターの並びを受け取る |

- runtime の関数は `src/tcs-runtime/tcs_library.h` にある。戻り値が `List` のものは、`TcsHeap *` の次に、その `List` の型 `const TcsType *` を取る。戻り値が struct の形のもの (`int?` など) は、値を返す代わりに、`TcsHeap *` の次に、結果を置く場所 `void *` を取る。型引数 `T` の値は、オブジェクトを指すポインターである。
- 使い方を間違えると bug で止まるメソッドは、調べる所を TinyC# で書き、その先だけを `internal` の `partial` のメソッドにする。だから、止まった場所はいつも TinyC# の中にある。
- engine の関数は、`tools/lub-gen` が宣言を読んで、`TcsNative` から `include/lub/lub_api.h` の関数を呼ぶ C を書く。VM も C も同じものを使う。
- `Console.WriteLine` の行は、host が `tcs_on_write` で受け取る。受け取り手を決めなければ標準出力に出る。
- 途中で値を聞くために渡したラムダ式は、`tcs_call_func` で呼ぶ。関数が返った後は使えない。

## 6. Module の byte の並び

`Packer` は `Module` をそのままの順に書く。決まりは型だけから分かるので、項目ごとの表はない。

| 型 | 書き方 |
| --- | --- |
| `int` `long`、`enum` の番号 | 符号を下のビットに移し (`(x << 1) ^ (x >> 63)`)、7 ビットずつ、下から。続きがある byte は最上位のビットが 1 |
| `byte` `bool` | 1 byte |
| `float` `double` | 4 byte、8 byte。小さい桁から |
| `string` | byte の数と、UTF-8 |
| `List<T>` | 個数と、並び |
| `T?` | 0 か、1 と値 |
| `union` | ケースの番号と、値 |
| `record struct`、`class` | 部品やフィールドを順に |

個数、byte の数、ケースの番号、版の番号も `int` の書き方で書く。ケースの番号は、`union` の宣言に並ぶ順に 0 から数える。

先頭には `tcsb` の 4 文字と、形の版の番号を置く。reload の計画も同じ決まりで書く。

## 7. reload

1. 保存したファイルを、組み込んだ tcs が Module にする。error なら、動いているゲームはそのまま続く。
2. `Planner` が、動いている Module と新しい Module だけを見て計画を作る。状態は見ない。
3. VM は、フレームの間に、生きているものを計画どおりに新しい型の形に写す。もとの状態には、写し終わるまで触らない。
4. 名前やケースが消えて行き先のなくなった値は、計画が言う値か初期値になる。どこの何がどう変わったかを log に出す。
5. 続けようのないものに当たれば、写したものを捨てる。もとの状態はそのまま残り、理由を出して再起動する。
6. 全部写せたら、新しい code に入れ替える。

決まりは [言語仕様の 16 章](language.md#16-hot-reload-で残るもの) にある。

## 8. .NET で動かすこと

- 標準ライブラリと engine の宣言は、ゲームと同じ assembly にソースのまま入れる。型の宣言に `public` が要らないのはこのためである。
- `List` などの、C の runtime が持っている型は、`src/tcs-system/dotnet` の C# が代わりをする。`Sin` などの計算も、C と 1 ビットも違わない実装をそこに持つ。
- C# のコンパイラは TinyC# より多くの形を受け入れる。TinyC# かどうかを決めるのは `tcs check` である。

## 9. テスト

| 場所 | 中身 |
| --- | --- |
| `tests/tcs/accept` | 受け入れるプログラム。C# のコンパイラも tcs も通し、同じ木に読む。`parse-*.cs` は、トークンを 1 つ抜く、2 度書く、次と入れ替えることも全部試し、抜いたときの error が 3 つまでであることを確かめる |
| `tests/tcs/refuse` | error にするプログラム。`//---- 題` で 1 つずつ分け、error の出る行の終わりに `//! 文の一部` と書く。1 行に 2 つ出るなら 2 つ並べる。`//!` だけの行は、次の行のことを言う |
| `tests/tcs/run` | 動かすプログラムと、その出力。VM、C、.NET の 3 つで比べる。`tests/tcs/run/run.sh` が動かす |
| `tests/tcs/library` | 標準ライブラリの試験。C で書いた関数を .NET と C の両方で呼び、結果が 1 ビットも違わないことを確かめる。言語仕様の 19 章の名前が宣言と同じことも調べる。`scripts/tcs-lib-test.sh` が動かす |
| `scripts/tcs-spec.sh` | 言語仕様の対応の文書に抜けがなく、例と合っていることを調べる |
| `scripts/tcs-test.sh` | `accept` と `refuse` を試し、リポジトリにある TinyC# の全部について、tcs の読んだ木を C# のコンパイラの木と比べる。名前の一部を渡すと、それを含むものだけを試す |

名前が `.ref.cs` で終わるファイルは、ライブラリのファイルとして読む。
