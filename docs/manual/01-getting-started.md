# はじめる

lub は、コードでゲームを作るためのゲームエンジンである。
ゲームは C# の一部である TinyC# で書く。ゲームを動かしたままコードを保存すると、プレイヤーの位置も敵の数もそのままで、動きだけが新しいコードに替わる (ホットリロード)。

## ブラウザで試す

[lub.neguse.net](https://lub.neguse.net) を開くと、専用エディタ (lider) の中でコードを書いて動かせる。サンプルもメニューから開ける。

## 手元で動かす

GitHub Releases から、自分の環境のアーカイブを取って展開する。

- Windows: ほかに入れるものは無い。
- Linux: Vulkan loader (`libvulkan1` など) を入れる。
- macOS: ブラウザで取ったときは、展開した後に `xattr -dr com.apple.quarantine lub` を実行する。

ゲームは 1 つのディレクトリである。入っている雛形 (`templates/game`) を写して始める。

Linux と macOS:

```sh
cp -r lub/templates/game mygame
cd mygame
../lub/bin/lub Game.csproj         # 動かす。保存するとホットリロードする
../lub/bin/lub check Game.csproj   # コードの間違いだけを調べる
../lub/bin/lub edit Game.csproj    # 専用エディタ (lider) で開く
```

Windows (PowerShell):

```powershell
Copy-Item -Recurse lub\templates\game mygame
cd mygame
..\lub\bin\lub.exe Game.csproj         # 動かす。保存するとホットリロードする
..\lub\bin\lub.exe check Game.csproj   # コードの間違いだけを調べる
..\lub\bin\lub.exe edit Game.csproj    # 専用エディタ (lider) で開く
```

`lub Game.csproj` で動かしたまま、好きなエディタで `Game.cs` を開き、`Gravity` の値を変えて保存してみるとよい。
lider で `.cs` を保存すると、空白とインデントも揃う ([整形](02-csharp.md#整形))。

## ゲームのディレクトリ

| ファイル | 役割 |
| --- | --- |
| `Game.csproj` | ここがゲームのディレクトリであることを示す |
| `Game.cs` | ゲームのコード。`.cs` はいくつに分けてもよい |
| `data/` | 画像や音など、ゲームが読むファイル。雛形には無いので、要るときに作る。コードからは `data/player.png` のように、ゲームのディレクトリからのパスで呼ぶ |

lub は、`.csproj` のあるディレクトリとその下の `.cs` を全部で 1 つのプログラムとして読む。`bin`、`obj` と、`.` で始まる名前のものは読まない。
`.csproj` は C# の IDE でも開ける。IDE の補完と `dotnet run` を使うときは、`Game.csproj` の `LubRoot` に、展開した `lub` のディレクトリを書く。

## 最小のゲーム

画面を 1 色で塗るだけのゲームである。

```csharp
using Lub;

class Game : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.15f, 0.25f) });
        Gfx.EndPass();
    }
}
```

- `Init` は始めに 1 回呼ばれる。ウィンドウの大きさなどの設定は、ここで `App.Config` に渡す。
- `Frame` は毎フレーム呼ばれる。動かすことも描くことも、ここに書く。
- `using Lub;` で、描画、入力、音、物理など、エンジンの機能が使える。スプライト、文字、カメラのように、よく使う形にまとめたものは、`using Lubx;` を足して使う ([Lub API と Lubx API](10-lub-and-lubx.md))。
