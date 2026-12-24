# 物理

物理は 2D の `Phys2d` ([Box2D](https://box2d.org/)) と 3D の `Phys3d` ([Box3D](https://github.com/erincatto/box3d)) の 2 つで、使い方は同じである。
描くときと同じように、いまある物を毎回名前 (`key`) で宣言し、`Step` で時間を進める。初めての名前なら作られ、宣言しなかった物は消える。宣言に書くのは始めの位置で、そのあとどこにいるかは物理が決める。

## 床で弾むボール

```csharp
using Lub;
using Lubx;

class Game : IGame
{
    const float Radius = 0.5f;
    static readonly Vec2 Floor = new Vec2(6, 0.2f);

    SpriteBatch batch = new SpriteBatch { Key = "game", LogicalW = 1280, LogicalH = 720 };
    Camera2d camera = new Camera2d { LogicalW = 1280, LogicalH = 720, Ppm = 80, OriginX = 640, OriginY = 600 };

    public void Init() { }

    public void Frame(float dt)
    {
        var world = Phys2d.World("main", new WorldOptions2d { });
        Phys2d.Begin(world);

        var floor = Phys2d.Body(world, "floor", new BodyOptions2d { });
        Phys2d.Shape(floor, "box", new BoxShape2d { HalfSize = Floor }, new ShapeOptions { });

        var ball = Phys2d.Body(world, "ball", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 5) });
        Phys2d.Shape(ball, "circle", new CircleShape2d { Radius = Radius }, new ShapeOptions { Restitution = 0.7f });
        if (Input.KeyPressed(Key.Space)) Phys2d.AddImpulse(ball, new Vec2(0, 5));

        Phys2d.Step(world, dt);

        var at = Phys2d.BodyState(ball).Position;
        batch.Begin();
        batch.Rect(camera.Sx(-Floor.X), camera.Sy(Floor.Y), Floor.X * 2 * camera.Ppm, Floor.Y * 2 * camera.Ppm);
        batch.Disc(camera.Sx(at.X), camera.Sy(at.Y), Radius * camera.Ppm);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        batch.Flush();
        Gfx.EndPass();
    }
}
```

- ワールドは、物が動く場所の全体である。長さはメートル、Y は上向きで、何も書かなければ 1 秒に 9.8 m/s ずつ下へ引かれる。
- ボディは、位置と速さを持つ物である。`Static` は動かず、`Dynamic` は力で動き、`Kinematic` は決めた速さで動いて押されない。
- シェイプは、ボディに付ける形である。摩擦、反発、密度は `ShapeOptions` に書く。1 つのボディにいくつ付けてもよい。
- `World` と `Body` が返す値は、そのフレームの中だけで使う。フィールドには名前や番号を覚えておき、後で読むときは `Phys2d.FindBody(world, "ball")` で探す。シェイプとジョイントも、`FindShape` と `FindJoint` で探せる。

## 作り直す値と、その場で変わる値

毎回宣言するので、値を変えればすぐに効く。変えたときに何が起きるかは、値によって 2 つに分かれる。

| 変えた値 | 起きること |
| --- | --- |
| ボディの `Position`、`Angle` (3D では `Rotation`)、`Velocity`、`AngularVelocity` | その状態で作り直す |
| シェイプの形、`Sensor`、`Filter` | 作り直す |
| どれかの `Version` | 作り直す。同じ始めの状態からやり直すときに、番号を 1 つ増やす |
| ボディの `Type`、`GravityScale`、`LinearDamping` など、シェイプの摩擦、反発、密度 | いまの物にそのまま効く |

`Position` にいまの位置を渡し続けると、毎回作り直されて物理が進まない。動いている物を好きな場所へ移すには `Teleport`、突くには `AddImpulse`、押し続けるには毎フレーム `AddForce`、速さを決めるには `SetVelocity` を呼ぶ。
3D の `HullShape3d` や `MeshShape3d` のように列を渡す形は、列の中身を毎回は比べない。中身を変えたら `Version` を変える。

## 当たったことを知る

触れ始め、離れ、強くぶつかったことは、`Step` の後に読む。知りたいシェイプの `ShapeOptions` に `ContactEvents = true` (強くぶつかったことは `HitEvents = true`) を付けておく。

```csharp members
int score = 0;

void CountHits(WorldRef2d world)
{
    foreach (var contact in Phys2d.Contacts(world, Phys2dEventKind.Begin))
        if (contact.A.Tag == "target" || contact.B.Tag == "target") score++;
}
```

ぶつからずに、重なったことだけを知るシェイプは `Sensor = true` にする。入った物は `Sensors` で読む。ゴールやアイテムに使う。センサーと入ってくる側の両方に `SensorEvents = true` が要る。

何と何が当たるかは、`Filter` で決める。`CollisionFilter` の 1 つ目は自分の種類、2 つ目は当たる相手の種類で、どちらも 1 ビットが 1 種類を表す。

```csharp members
const long Player = 1;
const long Enemy = 2;
const long Wall = 4;

// 敵どうしは当たらない
static readonly CollisionFilter EnemyFilter = new CollisionFilter(Enemy, Player | Wall);
```

## ワールドに尋ねる

どこに何があるかは、いつでも尋ねられる。`Raycast` は線を飛ばして最初に当たる所を、`ShapeCast` は形を動かして最初に当たる所を、`OverlapBounds` は範囲に重なるシェイプを返す。

```csharp members
bool OnGround(WorldRef2d world, Vec2 feet) =>
    Phys2d.Raycast(world, feet, new Vec2(0, -0.1f), CollisionFilter.Default) != null;
```

画面をクリックして 3D の物を選ぶには、`Camera3d.ViewportRay` で作った線を `Phys3d.Raycast` に渡す。

## ジョイント

2 つのボディは `Joint` でつなぐ。蝶番の `RevoluteJoint2d`、滑る `PrismaticJoint2d`、車輪の `WheelJoint2d`、棒とばねの `DistanceJoint2d`、固定する `WeldJoint2d` などがあり、`Kind` に渡す。

```csharp members
// ランプの 2 m 上を、天井に留める
void Hang(WorldRef2d world, BodyRef2d ceiling, BodyRef2d lamp) =>
    Phys2d.Joint(world, "chain", new JointOptions2d
    {
        BodyA = ceiling,
        BodyB = lamp,
        AnchorB = new Vec2(0, 2),
        Kind = new RevoluteJoint2d { Limit = new JointLimit(-1, 1) },
    });
```

取り付ける位置は、それぞれのボディから見た位置で書く。

## 時間の進め方

`Step` は、渡した時間を貯めておき、中では 1/60 秒ずつ進む。だから、画面の速さが違っても、物の動き方は同じである。

ゲームの規則も同じ刻みで進めるときは、[`FixedStep`](03-lifecycle.md) の `Tick` の中で `Begin` から `Step` までを行い、ワールドの刻みを 1 回に揃える。

```csharp members
FixedStep step = new FixedStep { };

public void Frame(float dt)
{
    var world = Phys2d.World("main", new WorldOptions2d { FixedDt = step.TickDt(), MaxSteps = 1 });
    step.Add(dt);
    while (step.Next())
    {
        Phys2d.Begin(world);
        DeclareBodies(world);
        Phys2d.Step(world, step.TickDt());
    }
}

void DeclareBodies(WorldRef2d world)
{
    _ = Phys2d.Body(world, "floor", new BodyOptions2d { });
}
```

`Begin` から `Step` までは、1 つの `Tick` に収める。力を加える関数もその中で呼ぶ。`Tick` のないフレームで宣言すると、次の `Begin` で始めからになる。
