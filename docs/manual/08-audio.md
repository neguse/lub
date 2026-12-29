# 音

音は `Audio` で鳴らす。描くものと同じように、使う音を毎フレーム名前 (`key`) で宣言し、返ってきた `SoundRef` を鳴らす。
鳴らし方は 2 つある。効果音のように一度鳴らして終わるものは `Audio.Play`、BGM のように続くものは `Audio.Voice` である。

```csharp members
bool inGame = true;

void Sounds()
{
    // 読めるまでは null
    var jump = Assets.Wav("jump", "data/jump.wav");
    var stage = Assets.Ogg("stage", "data/stage.ogg");

    if (Input.KeyPressed(Key.Space) && jump is { } hop) Audio.Play(hop, volume: 0.8f);
    if (inGame && stage is { } music) Audio.Voice("bgm", music, volume: 0.5f, loop: true);
}
```

## 音を用意する

| 元になるもの | 宣言 |
| --- | --- |
| wav、mp3、flac のファイル | `Assets.Wav` |
| Ogg Vorbis のファイル | `Assets.Ogg` |
| 式 | `Sfx.Blip`、`Sfx.Noise`、`Sfx.Synth` |
| 自分で作った波形 | `Audio.UseSound` |

ファイルの音は、鳴らすときだけでなく毎フレーム宣言する。宣言しないフレームが 120 続くと捨てられ、次に鳴らすときに読み直しになる。
ファイルを書き換えると、次に鳴らすときから新しい音になる。

長い曲も、Ogg Vorbis にして `Assets.Ogg` で宣言すれば、ゲームを止めずに、宣言したフレームから鳴らせる。
波形は、宣言した後のフレームごとに、曲の始めから少しずつ作られる。作る速さは鳴る速さよりずっと速い。
`pitch` を負の数にして曲の終わりから鳴らすと、全部の波形ができるまで待ってから鳴り始める。

## 効果音 (`Audio.Play`)

- `volume` は音量、`pan` は左右で、-1 が左、1 が右である。
- `pitch` は速さで、2 なら 1 オクターブ上がり、負の数なら後ろから鳴る。同じ音が続くときに少しずつ変えると、耳につきにくい。
- 鳴らした後は変えられない。

一度に鳴らせる音は、`Voice` と合わせて 64 個までである。超えた分は鳴らない。

## 鳴らし続ける音 (`Audio.Voice`)

鳴っていてほしい間、毎フレーム同じ `key` で呼ぶ。呼ぶのをやめると、小さくなって止まる。止める関数は無い。

- 音量、速さ、左右は、呼ぶたびに変えられる。エンジンの回転数に `pitch` を合わせるような音に使う。`pitch` を 0 にすると、その場で止まって待つ。
- 同じ `key` で違う音を渡すと、前の音が小さくなり、新しい音が始まる。曲の切り替えは、渡す音を変えるだけでよい。
- `loop: true` で繰り返す。書かなければ、終わりまで鳴って止まる。まだ鳴っているかは `Audio.VoicePlaying("bgm")` で尋ねられる。

全部の音量は `Audio.MasterVolume` で変える。

## 聞こえ始めるまで

音を出すデバイスは、ゲームが最初の音を宣言したときに開き始める。
ゲームは、開くのを待たずに動き続ける。
その間に鳴らした音は、聞こえないまま進み、デバイスが開くと、そのとき進んでいた所から聞こえる。
起動してすぐの短い音は、聞こえないまま終わることがある。
開いているかは `Audio.Info().Device` で分かる。
Web では、最初に鳴らしたときに、その場で開く。

## 式で作る (`Sfx`)

ファイルが無くても、試しに音を付けられる。`Sfx.Blip` は高さが動く「ピッ」、`Sfx.Noise` は「ザッ」である。

```csharp statements
if (Input.KeyPressed(Key.C)) Audio.Play(Sfx.Blip(880, 1320, 0.08f, 0.4f));
```

自分の式で作るときは `Sfx.Synth` に渡す。`t` は始めからの秒、`u` は全体のどこかを 0 から 1 で表し、-1 から 1 の値を返す。

```csharp members
// 220 Hz の音が、0.12 秒で消えていく
SoundRef Hit() => Sfx.Synth("hit", 0.12f, 1, (t, u) => Math.Sin(t * 220 * 2 * Math.PI) * (1 - u) * (1 - u));
```

3 つ目の引数は波形の番号で、式を直したら変える。番号が同じ間は、前に作った波形が鳴る。
