# 入力

キーボード、マウス、ゲームパッドは `Input` で読む。値はフレームの始まりに決まり、そのフレームの間は何度読んでも同じである。

どの入力にも、3 つの読み方がある。

| 読み方 | `true` になるとき | 使う所 |
| --- | --- | --- |
| `…Down` | 押している間ずっと | 移動、溜め |
| `…Pressed` | 押したフレームだけ | ジャンプ、決定 |
| `…Released` | 離したフレームだけ | 引いて放つ、溜めて撃つ |

```csharp members
Vec2 player = Vec2.Zero;
float jump = 0;

void Move(float dt)
{
    var direction = Vec2.Zero;
    if (Input.KeyDown(Key.Left)) direction += new Vec2(-1, 0);
    if (Input.KeyDown(Key.Right)) direction += new Vec2(1, 0);
    if (Input.GamepadConnected(0)) direction += new Vec2(Input.GamepadAxis(0, InputPadAxis.LeftX), 0);
    player += direction * 5 * dt;

    if (Input.KeyPressed(Key.Space) || Input.MousePressed() || Input.GamepadPressed(0, InputPadButton.South)) jump = 8;
}
```

[`FixedStep`](03-lifecycle.md) の `Tick` の中では、キーとマウスの `Pressed` と `Released` を、`Input` ではなく `step.KeyPressed` のように `FixedStep` から読む。

## キーボード

キーは `Key.A`、`Key.Digit1`、`Key.Left`、`Key.Space` のように書く。キーの位置を表し、名前は US 配列のものである。`Key.Q` は、フランス語の配列でも、左上の同じ位置のキーになる。

打った文字を受け取るときは、後の「起きた順に読む」の `KeyDownEvent` を使う。

## マウスとタッチ

`Input.MousePos()` はウィンドウの左上からのピクセル、`Input.MouseDelta()` はそのフレームに動いた量である。2D の画面やワールドの位置に直すには、[座標系](04-coordinates.md) の `Camera2d` を使う。
ボタンは、書かなければ左である。右は `Input.MousePressed(MouseButton.Right)` のように書く。

スマホの画面に触れた指は、1 本目がマウスの左ボタンとして届く。だから、クリックで遊べるゲームは、そのままタッチでも遊べる。

一人称視点のように、向きを変えるだけにマウスを使うときは、`Input.CaptureMouse(true)` でカーソルを隠し、`Input.MouseDelta()` を読む。Web では、頼んだ後に次のクリックかキーで始まる。

```csharp members
float yaw = 0;
float pitch = 0;

void Look()
{
    if (Input.MousePressed()) _ = Input.CaptureMouse(true);
    if (Input.KeyPressed(Key.Escape)) _ = Input.CaptureMouse(false);
    var moved = Input.MouseDelta();
    yaw += moved.X * 0.003f;
    pitch = Math.Clamp(pitch + moved.Y * 0.003f, -1.5f, 1.5f);
}
```

`Input.Focused()` は、ウィンドウが入力を受けているかを返す。ほかのウィンドウに移ったときに止めるのに使う。

## ゲームパッド

つないだ順に 0 から 3 の番号が付く。抜いても、ほかのゲームパッドの番号は変わらない。

- `GamepadAxis` は、スティックなら -1 から 1 で、右と下が正である。トリガーは 0 から 1 である。
- ボタンの名前は、書いてある文字ではなく位置を表す。`South` は 4 つのボタンの下、`East` は右である。
- つながっていない番号では、軸は 0、ボタンは `false` になる。
- Web では、どれかのボタンを押すまで、つながっていないように見える。

`FixedStep` はゲームパッドを数えない。`Tick` の中で押した瞬間を使うときは、`Frame` でフィールドに覚えておき、`Tick` で使ったら消す。

```csharp members
FixedStep step = new FixedStep { };
bool jumpPressed = false;

public void Frame(float dt)
{
    if (Input.GamepadPressed(0, InputPadButton.South)) jumpPressed = true;
    step.Add(dt);
    while (step.Next())
    {
        if (jumpPressed) Console.WriteLine("jump");
        jumpPressed = false;
    }
}
```

## 起きた順に読む

`Input.Events()` は、そのフレームに起きたことを順に並べて返す。文字を打つ欄、ホイール、1 フレームの間に何度も起きる入力は、こちらで読む。

```csharp members
string name = "";
float zoom = 1;

void ReadEvents()
{
    foreach (var e in Input.Events())
    {
        if (e is KeyDownEvent key) Type(key);
        if (e is MouseWheelEvent wheel) zoom *= 1 + wheel.Delta.Y * 0.1f;
    }
}

void Type(KeyDownEvent key)
{
    if (key.Key == Key.Backspace && name != "") name = name.Slice(0, name.PreviousAt(name.ByteCount()));
    // Ctrl と一緒に押した文字は、打った文字ではない
    if (key.Typed != 0 && (key.Mods & KeyMods.Ctrl) == 0) name = $"{name}{Texts.CharOf(key.Typed)}";
}
```

- `KeyDownEvent` は、押し続けている間の繰り返しでも届く。
- `Typed` は、いまの配列で打つ文字の番号で、文字を打たないキーなら 0 である。`Texts.CharOf` で文字列になる。
- かな漢字変換で入れた文字は届かない。
