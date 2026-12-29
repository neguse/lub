# TinyC# で書く

ゲームは TinyC# で書く。
TinyC# は C# の一部で、書いたものは C# でも同じ意味になる。だから、わからないことは C# の本で調べられ、IDE の補完も効く。
C# には同じことを書く方法がいくつもあるが、TinyC# には 1 つずつしかない。ほかの書き方をすると、代わりに何を書くかを error が教える。

## プログラムの形

2 つの石が落ちていくプログラムである。

```csharp
using Lub;
using Lubx;

class Stone
{
    public required Vec2 At;
    public float Speed = 40;
}

class Game : IGame
{
    SpriteBatch batch = new SpriteBatch { Key = "stones", LogicalW = 320, LogicalH = 180 };
    List<Stone> stones = [new Stone { At = new Vec2(80, 0) }, new Stone { At = new Vec2(200, 0), Speed = 70 }];

    public void Init() { }

    public void Frame(float dt)
    {
        foreach (var stone in stones) stone.At += new Vec2(0, stone.Speed * dt);

        batch.Begin();
        foreach (var stone in stones) batch.Disc(stone.At.X, stone.At.Y, 6);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        batch.Flush();
        Gfx.EndPass();
    }
}
```

- ゲームは `: IGame` を付けたクラスである。lub はそのオブジェクトを 1 つ作り、始めに `Init` を 1 回、そのあと毎フレーム `Frame` を呼ぶ。`dt` は前のフレームからの秒である。
- 次のフレームまで覚えておくものは、フィールドに置く。ゲームを動かしたままコードを直しても、フィールドの値は残る。
- フィールドには初期値を書く。初期値の代わりに `required` を付けると、`new Stone { At = … }` で入れ忘れたときに error になる。
- `public` は、ほかの型から使うものにだけ付ける。

## 型を選ぶ

| 型 | 何を表すか | 例 |
| --- | --- | --- |
| `class` | 動いている間に変わるもの。渡した先でフィールドを変えれば、元のものが変わる | 敵、プレイヤー、上の `Stone` |
| `record struct` | 変わらない値。部品が全部同じなら等しい | `record struct Cell(int X, int Y);`、`Vec2`、`Color` |
| `enum` | 決まった名前のどれか | `enum Weapon { Sword, Bow }` |
| `union` | 決まった型のどれか。型ごとに違うデータを持てる | `union Scene(Title, Playing, Result);` |
| `interface` | メソッドの名前だけを決め、中身は `class` に任せる。相手がどのクラスかを知らずに呼ぶときに使う | `interface IStage { void Step(float dt); }` |

`record struct` の部品は変えられない。`with` で一部だけ違う値を作り、入れ直す。

```csharp statements
var stone = new Stone { At = new Vec2(80, 0) };
stone.Speed += 10;
stone.At = stone.At with { X = 100 };
stone.At.X = 100; // error: a part of a record struct never changes; write v = v with { X = ... }
```

## `union` と `switch`

ゲームの場面のように、どれか 1 つで、それぞれ違うデータを持つものは `union` にする。
`switch` で分け、`case` の型の後ろに名前を書くと、中身を使える。

```csharp
union Scene(Title, Playing, Result);
record struct Title();
class Playing { public int Score = 0; public float Left = 30; }
record struct Result(int Score);
```

```csharp members
Scene scene = new Title();

public void Frame(float dt)
{
    switch (scene)
    {
        case Title or Result:
            if (Input.KeyPressed(Key.Space)) scene = new Playing { };
            break;
        case Playing playing:
            playing.Left -= dt;
            if (playing.Left < 0) scene = new Result(playing.Score);
            break;
    }
}
```

`union` と `enum` の `switch` には、全部の場合を書く。後で場面を足せば、直していない `switch` が全部 error になる。
値を選ぶときは、`var damage = weapon switch { Weapon.Sword => 3, Weapon.Bow => 2 };` と書く。

## 無いかもしれない値

`Stone` と書いた所には、必ず `Stone` が入っている。無いこともある所は `Stone?` と書き、無いときの値は `null` である。
`Stone?` は、有るかを確かめて取り出してから使う。

```csharp members
List<Stone> stones = [];

void Push(float power)
{
    var lowest = stones.MaxByOrNull(stone => stone.At.Y);
    lowest.Speed += power; // error: this may be null; take the Stone out with `is { } x` or ??
    if (lowest is not { } stone) return;
    stone.Speed += power;
}
```

`x is { } y` は、`x` が有るかを調べ、有れば中身を `y` に入れる。`is not` と書いて先に抜ければ、その後ろで `y` を使える。
代わりの値があるなら `x ?? 0` と書く。

## `List` と `Dictionary`

```csharp statements
List<int> scores = [30, 10, 20];
scores.Add(50);
var best = scores.OrderByDescending(score => score).Take(3);

Dictionary<string, int> coins = [];
coins["red"] = 3;
var blue = coins.GetOrNull("blue") ?? 0;
foreach (var (color, count) in coins.Pairs()) Console.WriteLine($"{color}: {count}");
```

- `Where`、`Select`、`OrderBy` などは、その場で新しい `List` を作って返す。
- 見つからないかもしれないメソッドは、名前が `OrNull` で終わり、`?` の付いた型を返す。
- `foreach` で回している `List` には、足すことも消すこともできない。消すときは `stones = stones.Where(stone => stone.At.Y < 180);` のように、残すものだけの `List` に替える。
- 範囲の外の `scores[9]` や、無いキーの `coins["blue"]` を読むと、プログラムの間違いとして、そのフレームが途中で止まる。
- 縦と横に並ぶものは `Grid<T>` に入れる。`Grid<int>.Make(8, 6, 0)` で作り、`grid[x, y]` で読み書きする。

## 数と文字列

個数は `int`、位置や時間は `float` で持つ。`float` の数には `1.5f` のように `f` を付ける。
`int` は自動で `float` になる。`float` を `int` にするには `(int)x` と書き、小数点以下は捨てられる。`int` どうしの割り算も小数点以下を捨てるので、割合は `(float)hp / maxHp` と求める。

文字列は、`$"SCORE {score:D5}"` のように `{ }` に値を入れて作る。`:D5` は 5 桁になるまで 0 で埋め、`:F1` は小数点以下を 1 桁にする。
文字列の中身は UTF-8 である。`text.Chars()` で 1 文字ずつの `List` になり、文字の数は `text.Chars().Count` である。

## 整形

lider で `.cs` を保存すると、空白とインデントが揃う。
揃え方は C# の標準の整形 (`dotnet format whitespace`) と同じで、変える設定は無い。

- `{ }` の中を、空白 4 つだけ右に寄せる。
- `{` と `}` は、それだけで 1 行にする。始めから 1 行に書いてある `{ … }` は、1 行のままにする。
- 演算子の前後と `,` の後ろに、空白を 1 つ置く。
- 行の終わりの空白を消す。空の行は残す。
- 長い行を折り返すことも、分けて書いた行をつなぐことも無い。

`;` が足りないなど、文法の間違いがあるファイルは、書いたまま保存する。

## C# にあって TinyC# に無いもの

左の書き方をすると、`Game.cs(9,16): error: there are no properties; write a field or a method` のように、場所と、代わりに書くものが出る。

| C# | TinyC# |
| --- | --- |
| 継承、`abstract`、`virtual` | 種類が決まっていれば `union` か `enum` と `switch`。決まっていなければ `interface` |
| `struct`、`record class` | `record struct`、`class` |
| コンストラクター | `new Stone { Speed = 70 }`。手順が要るなら、作って返す `static` のメソッド |
| プロパティ `int Hp { get; set; }` | フィールドか、メソッド |
| 配列 `int[]` | `List<int>`、`Grid<int>` |
| `ref`、`out` | `T?`、タプル `(int Low, int High)`、`record struct` を返す |
| `if (x != null) x.F();`、`x?.F()` | `if (x is { } y) y.F();` |
| `try`、`catch` | 失敗することがあるメソッドは、`T?` か `union` を返す |
| `event`、`Action` | 起きたことを `List` に入れておき、使う側が読む。ラムダ式は引数にだけ書ける |
| メソッドの中のメソッド、`x => { … }` | 型の中のメソッド |
| `yield`、`async`、`await` | どこまで進んだかをフィールドに持ち、毎フレーム少しずつ進める |
| `"hp " + hp`、`hp.ToString()` | `$"hp {hp}"` |
| `xs.Length`、`xs[^1]`、`xs.First()` | `xs.Count`、`xs[xs.Count - 1]`、`xs[0]` |
| `private`、型の前の `public` | 書かない |

`FirstOrDefault` や `TryGetValue` のような .NET の名前を書いたときも、同じように代わりが出る。

書けるものと標準ライブラリの全部と、.NET の名前の代わりの表は、[TinyC# の言語仕様](https://github.com/neguse/lub/blob/master/docs/tcs/language.md) にある。リリースには、その版の仕様が `manual/tinycs.md` として入っている。
