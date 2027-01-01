namespace Lub;

using TinySystem;

// The engine, as a game sees it. tools/lub-gen makes the C header, the C glue and the .NET side from this file, and the API reference of the site from the comments.
// The numbers of an enum are the ones of its C side.

// ---------------------------------------------------------------- game

/// ゲームの入口。
/// ゲームは、この interface を持つ class を 1 つ書く。
/// player はその object を 1 つ作り、`Init` を 1 回呼んでから、毎 frame `Frame` を呼ぶ。
interface IGame
{
    /// 始まるときに 1 回呼ばれる。
    /// `App.Config` はここで呼ぶ。
    void Init();
    /// 毎 frame 呼ばれる。
    /// dt は前の frame からの秒。
    /// 最初の frame では 1/60 で、どんなに間が空いても 0.25 まで。
    void Frame(float dt);
}

/// `App.Config` に渡す設定。
class ConfigOptions
{
    /// GPU backend と、描く device の組。
    /// `lub --backend` と同じ `<backend>[:<device>]` の形で書く。
    /// backend は native では "d3d12" (Windows の既定)、"vulkan" (Linux の既定。Windows は Vulkan SDK がある build だけ)、"metal" (macOS と iOS の既定)、"sdlgpu"、"openxr"。
    /// device を省くとその機械の GPU で描く。
    /// 見つからない device や、backend に合わない device は error になる。
    /// "default" は `--backend` の組か、その機械の既定。
    /// 起動に `--backend` が付いていればそちらで描き、この値は使わない (違う組なら、そのことをログに 1 行出す)。
    /// web は webgpu だけで、この値は使わない。
    public string Backend = "default";
    /// PC のウィンドウの幅 (px)。
    /// iPhone と web のウィンドウは画面いっぱいで、`--capture`、`--control`、`--headless` で描く絵の幅にだけ使う。
    public int Width = 1280;
    /// PC のウィンドウの高さ (px)。
    /// iPhone と web のウィンドウは画面いっぱいで、`--capture`、`--control`、`--headless` で描く絵の高さにだけ使う。
    public int Height = 720;
    /// 画素の密度の上限 (1 以上)。
    /// null なら、画面にある画素を全部描く。
    /// iPhone、Mac の Retina、スマホの web では、PC の 1 px にあたる所に、縦にも横にも 2 から 3 px ある。
    /// 2 にすると、3 px ある画面でも 2 px ずつ描き、絵を画面の大きさに引き伸ばす。
    /// `Gfx.Size` とマウスの位置は、描いた絵の px になる。
    public float? MaxPixelDensity = null;
    /// key で宣言する資源の宣言が途切れてから、破棄するまでの frame 数。
    /// 0 なら破棄しない。
    /// `Frame` が途中で止まった frame は数えない。
    public int ResourceSweepAfterFrames = 120;
    /// 1 つの key で、同時に待てる `Gfx.RequestRead` の数。
    public int ReadbackDepth = 8;
    /// true なら、frame N で `Gfx.RequestRead` した画素は、ちょうど frame N+2 の `Gfx.TakeRead` で届く。
    /// 早く終わっても N+2 までは渡さず、N+2 で終わっていなければそこで GPU を待つ (web は終わるまでその frame を始めない)。
    /// false なら GPU が終わり次第届き、GPU を待たない。
    /// テストや capture のように、何 frame 目に何が起きるかを固定したいときに使う。
    /// 起動に `--readback-fixed-latency` が付いていれば、いつも true になる。
    public bool ReadbackFixedLatency = false;
}

/// 開いた app。
/// `App.Self` はこの app 自身。
record struct AppRef(int Id);

/// 開いた app を build したときの error。
/// Path は、その .csproj の directory からの path (cs-lib のソースは "cs-lib/…")。
/// Line と Column は 1 から数え、Column の 1 つは 1 文字。
/// ソースの場所を持たない error では Line と Column は 0 で、.tcsb を読めない error では Path は `App.Use` に渡した module。
record struct BuildError(string Path, int Line, int Column, string Text);

/// 変更した code に値を引き継げなかったこと。
/// Path は値の場所で、同じ理由の値がほかにもあるときは最初の 1 つの場所。More はほかの値の数。
/// Declared は、宣言が変わったために値を引き継げなくなった物の名前で、namespace と型引数を除いて書く。
/// field は "Actor.Hp"、static は "Game.score"、enum や union などの型は "Color"。library の中の物なら ""。
/// Text は、場所と理由と今の値を人に伝える 1 行で、log に出る物と同じ。
record struct ReloadNote(string Path, int More, string Declared, string Text);

/// 開いた app の今の様子。
/// Running は、プログラムがあって動いているか。
/// 最初の build が通らない間と、.tcsb を読めなかったときと、`App.Quit` で終わった後は false。
/// Reloads と Restarts は増えていく数で、前に見た値と比べて、その間に起きたことを知る。
/// Reloads は hot reload を当てた回数、Restarts は `Init` からやり直した回数 (状態を引き継げない変更と `App.Restart`)。
/// BuildErrors は最後の build の error で、build が通ると空に戻る。
/// ReloadNotes は、最後の hot reload かやり直しで値を引き継げなかったこと。
/// 状態を引き継げない変更でやり直したときは、その理由だけが 1 つ入る (Path と Declared は "")。`App.Restart` でやり直したときは空になる。
/// ExitCode は、終わった app が `App.Quit` に渡した code。終わっていなければ null で、`Frame` が途中で止まっても null のまま。
record struct AppStatus(bool Running, int Reloads, int Restarts, List<BuildError> BuildErrors, List<ReloadNote> ReloadNotes, int? ExitCode);

/// 開いた app に見せる XR の片眼。
/// Target は描き先で、`Target = true` で宣言した color の texture。
/// ViewProjection は projection * view で、前方 -Z、深度 0 から 1。
record struct StepEye(TextureRef Target, Mat4 ViewProjection);

/// `App.Step` が開いた app に見せる入力。
/// 初期値のままなら、この app の入力をそのまま見せる (event だけは Events に入れて渡す)。
class StepInput
{
    /// false なら、keyboard は何も押されていない。
    public bool Keyboard = true;
    /// false なら、mouse の button は押されておらず、移動と wheel は 0。
    public bool Mouse = true;
    /// false なら、gamepad はつながっていない。
    public bool Gamepad = true;
    /// 開いた app から見える mouse の位置 (target の左上からの px)。
    /// target を画面のどこにどの大きさで置いたかは開いた側しか知らないので、置いた場所に合わせて渡す。
    /// null なら、この app の位置のまま。
    public Vec2? MouseAt = null;
    /// 開いた app の `Input.Events` が返す event。
    /// この app の `Input.Events` をそのまま渡すか、位置を target に合わせて書き換えてから渡す。
    /// `WindowResizeEvent` は渡しても届かない。開いた app には、`Step` の target の大きさを lub が伝える。
    public List<InputEvent> Events = [];
    /// true なら、XR の間、開いた app は `Xr.View` の眼に直に描ける (この app が眼に描く前に Step すれば、この app は `GfxLoadAction.Load` で描き足せる)。
    /// false なら、開いた app からは XR が動いていないように見える。
    public bool Xr = true;
    /// 開いた app に見せる XR の眼を、この app が用意する。左、右の順に 2 つ。同じ大きさでなくてよい。
    /// 渡すと、この app が XR でなくても、開いた app には XR が動いて見え、`Xr.View` はこの描き先と行列を返す (眼の位置は原点、向きは回転なし)。手は見えない。
    /// `Xr` が false なら効かない。
    public List<StepEye> Eyes = [];
    /// この Step で開いた app に見せた入力を書く控えの番号。
    /// `App.Save` と同じ番号の控えで、状態と入力を 1 つの番号に持てる。
    /// null なら書かない。
    public int? Keep = null;
    /// この app の入力の代わりに見せる入力の、控えの番号。
    /// 上の項目はその後に効くが、event は控えのものを見せ、Events は使わない。入力を書いていない番号は error。
    /// 同じ frame を作り直すための入力なので、この Step の間、開いた app の音は鳴らず、master volume も変わらない。
    /// null なら、この app の入力を見せる。
    public int? Replay = null;
}

/// ゲームの設定と終了、開いた別の app。
static partial class App
{
    /// この app 自身。
    /// 開いた app を渡せる関数 (`Restart`、`Gfx.Pick`、`Sys` の観察) に渡す。
    public static readonly AppRef Self = new AppRef(0);

    /// 設定を決める。
    /// `Init` の中でだけ呼べる。
    public static partial void Config(ConfigOptions options);

    /// 終わるよう求める。
    /// code は process の終了コード (0 が成功)。`App.Use` で開いた app なら、`AppStatus` の ExitCode として開いた側に届く。
    /// `--exit-file` を付けて動かすと、終わるときにその file へ終了コードを書く (終了コードを受け取れない iOS simulator と web 用)。
    public static partial void Quit(int code = 0);

    /// この frame が、終わる前の最後の frame か。
    /// window を閉じたとき、ヘッドセットのメニューから終えたとき、`Quit` を呼んだ次、`Restart` で作り直す前に、true の frame が 1 回来る。
    /// XR のゲームでセッションがもう動いていなければ、その frame で描いたものはどこにも出ない (`Xr.Active` が false)。
    /// まだ 1 frame も動いていないとき (`Init` の中で `Quit` を呼んだときなど) と、OS が先に描けなくしたとき (スマホの app の終了) は、来ないで終わる。
    public static partial bool Quitting();

    /// `lub export` が書き出している frame か。
    /// `lub export` は `Init` の後に、true の `Frame` を 1 回だけ動かして終わる。描かず、使った shader と読んだ file を書き出し先に入れる。
    /// 途中の場面でしか使わない shader と file も、この frame で全部宣言し、読む。
    public static partial bool Exporting();

    /// いまのコードで動く最初の frame か。
    /// 始めの frame と、`Restart` などで作り直した後の最初の frame と、hot reload を当てた後の最初の frame で true。`Init` の中でも true。
    /// コードで作る形や表を `if (App.JustLoaded())` の中で作ると、始めに 1 度作り、コードを直すと作り直す。
    /// 前のコードで書いた状態を `Load` で戻した後も、最初の frame で true。
    public static partial bool JustLoaded();

    /// `Init` か `Frame` が途中で止まったときの、止まった理由と場所。
    /// 前に呼んでから止まっていなければ null。
    /// 止まった frame はそこで終わり、次の frame は普通に始まる。
    public static partial string? TakeError();

    /// この app に渡された引数。コマンドラインの `--` より後ろ (`lub Game.csproj --virtual -- a b` なら a と b)。
    /// lub はこの引数を読まず、そのまま渡す。`--` が無ければ空。
    /// `App.Use` で開いた app はいつも空。
    /// ゲームを動かす process のまわりから届くのはこれだけで、環境変数などを読む関数は無い。
    public static partial List<string> Args();

    /// ゲームを作り直すよう求める。
    /// `Quitting` が true の frame を 1 回動かしてから、`Init` から始める (hot reload が状態を引き継げないときの作り直しと同じ)。
    /// 始める class は起動のときと同じに選び、コードを変えて名前だけでは決まらなくなっていれば、いま動いている class にする。
    /// ゲームが動きながら作ったものは始めに戻る。変数は初期値に、物理の world と `App.Use` で開いた app は無くなり、`App.Config` の設定と `Audio.MasterVolume` も既定に戻る。
    /// 残るのは、shader と、`Io` か `Png` の Version で宣言した GPU の資源と音だけ。ほかの資源と音は、次に宣言したときに中身を渡し直す。
    /// .NET で動かしているときは何もしない。
    /// `App.Use` で開いた app なら、次の `Step` が `Quitting` の frame になり、その後に作り直す。
    /// 開いた app が `App.Quit` で終わっていれば、最後の frame はもう済んでいるので、次の `Step` が `Init` と最初の frame を動かす。
    /// 閉じた app では何もしない。
    public static partial void Restart(AppRef app);

    /// 別の app を key で宣言する。
    /// module は、ゲームの .csproj か、`lub export` などが作る .tcsb の path。
    /// entry は、その中の `IGame` の class の名前。名前空間は、同じ名前の class がほかに無ければ省ける。
    /// 空なら、プログラムに 1 つだけある `IGame` か、いくつかあれば module の file と同じ名前のもの。
    /// .csproj は lub が build し、`lub Game.csproj` と同じに、ソースが変わると次の `Step` の始めに、動いている app に当てる。
    /// build が通らないときは、当てずに前のまま動く (`Status` の BuildErrors)。
    /// 状態を引き継げない変更なら、その `Step` が `Quitting` の frame になり、その後に作り直す。
    /// .tcsb は読んだものがずっと動く。web の player は .tcsb だけを開ける (`lub edit` の page は .csproj も開ける)。
    /// 開かれた app は、変数、key の資源、物理、音を自分だけで持ち、この app とは何も共有しない。
    /// file の path は、開かれた app の .csproj か .tcsb の directory からになる。
    /// 宣言が途切れると、資源と同じ規則で閉じる。閉じる前に、`Quitting` が true の frame を 1 回動かす。
    /// 同じ key で module か entry を変えると、閉じて開き直す。
    /// 最初の build と `Init` は、最初の `Step` で行う。
    /// `tcs c` で作ったゲームは、いっしょにビルドした app だけを開ける。
    /// そのときの module は app を選ぶ名前で、.csproj も .tcsb も読まない (開かれた app の file の path は、同じく module の directory から)。
    /// .NET では error になる。
    public static partial AppRef Use(string key, string module, string entry);

    /// 開いた app の .csproj のソース 1 つを、disk の file の代わりに text にする (エディタの、まだ保存していない文字)。
    /// path は、その .csproj の directory からの .cs の path で、`BuildError` の Path と同じ書き方。
    /// 無い file を渡すと、その file が足されたのと同じになる。
    /// null を渡すと、disk の file に戻る。
    /// 次の `Step` の始めに、file を保存したときと同じに build して当てる。
    /// 保存しても app に入らない file (どの project の directory にも無い file や、bin と obj の中の file) と、lub に入っている cs-lib のソースと、.tcsb で開いた app では何もしない。
    /// `tcs c` で作ったゲームでも何もしない。
    public static partial void Edit(AppRef app, string path, string? text);

    /// 開いた app を 1 frame 進める。
    /// app の `Gfx.MainTex` への描画は target に入り、`Gfx.Size` は target の大きさを返す。
    /// それが app の知っている大きさと違えば、この frame に `WindowResizeEvent` が届く。別の大きさのときに書いた控えを `Load` した後も届く。
    /// target は `Target = true` で宣言した color の texture。
    /// `Frame` の中で、pass の外から呼ぶ。
    /// 進めた frame が最後まで動いたら true。
    /// 動くプログラムが無いか、`Frame` が途中で止まったか、app が `App.Quit` で終わっていれば false。
    /// 終わった app は、`Restart` で作り直すまで動かない。
    /// 開いた app の中では、`Ui` は何もせず、`App.Use` は error になる。
    public static partial bool Step(AppRef app, TextureRef target, float dt, StepInput input);

    /// 開いた app の今の様子。
    /// まだ `Step` していない app では、何も起きていない。
    public static partial AppStatus Status(AppRef app);

    /// 開いた app の状態を、番号 slot の控えに書く (同じ番号の前の控えは置き換える)。
    /// 状態は、app の変数の全部と、そこから届く object。
    /// 控えはこの app (開いた側) が持ち、`Drop` で捨てるか、この app が終わるまで残る (`SavedBytes`)。
    /// 物理の world、音、file、key で宣言した資源の中身は入らない。
    /// まだ `Step` していない app は、build して `Init` を呼んでから書く。
    /// 書けたら null、書けなければ理由。
    public static partial string? Save(AppRef app, int slot);

    /// 番号 slot の控えを、開いた app に読み込む。
    /// app の変数は控えの値に置き換わり、次の `Step` はそこから続く。
    /// 控えを書いた後にコードを変えた app にも、同じゲームを開いた別の app にも読み込める。
    /// 型や変数が変わっていれば、hot reload と同じ決まりで値を引き継ぐ。
    /// `tcs c` で作ったゲームでは、型か変数が違えば読み込めない。
    /// 物理の world、音、file は読み込む前のまま。
    /// ゲームが数える version は、控えを書いたときの中身をまた指す。その中身がもう残っていない資源と音と、列で渡す物理の形は、次に宣言したときに中身を渡し直す。
    /// 控えを書いたときに無かった空の資源 (`UseTextureEmpty` など) は、次に宣言したときに中身 0 で作り直す。
    /// 資源の ref は控えを書いた app のもので、別の app に読み込むと、宣言し直すまで使えない。
    /// まだ `Step` していない app は、build して `Init` を呼んでから読み込む。
    /// 読み込めたら null。読み込めなければ理由で、app の状態は変わらない。
    public static partial string? Load(AppRef app, int slot);

    /// 番号 slot の控え (状態と入力) を捨てる。控えが無ければ何もしない。
    public static partial void Drop(int slot);

    /// この app が持つ控えの全部 (状態と入力) が使っているメモリの大きさ (byte)。2^31 - 1 で頭打ち。
    /// 同じ app のすぐ前の控えから変わっていない所は、両方の控えで 1 つの物を使う。だから、毎 frame 控えを書いても、増えるのは変わった所の分だけになる。
    public static partial int SavedBytes();
}

// ---------------------------------------------------------------- xr

/// XR の眼。
enum XrEye { Left = 0, Right = 1 }

/// XR の手。
enum XrHand { Left = 0, Right = 1 }

/// LOCAL 空間の位置 (メートル) と向き。
record struct XrPose(Vec3 Position, Quat Orientation);

/// XR の片眼。
/// Target はこの frame の描き先で、`PassOptions.Target` に渡す。
/// `Gfx.MainTex` と同じく depth は既定のものを使い、他の target とは組み合わせない。
/// Position と Orientation は LOCAL 空間の眼の位置 (メートル) と向き。
/// ViewProjection は projection * view で、右手系、メートル、前方 -Z、深度 0 から 1。
record struct XrView(TextureRef Target, int Width, int Height, Vec3 Position, Quat Orientation, Mat4 ViewProjection);

/// XR の片手の入力。
/// Active は、その手の controller が使えるか。
/// AimPose は指す向き (-Z が指す向き)、GripPose は握った所で、取れない frame (手が見えないなど) は null。
record struct XrInput(bool Active, Vec2 Stick, float Trigger, float Grip, bool Primary, bool Secondary, bool Menu,
    bool StickClick, XrPose? AimPose, XrPose? GripPose);

/// VR と AR。
static partial class Xr
{
    /// XR のセッションが動いているか。
    /// true の間は `Gfx.MainTex` へ描けず、`View` の Target へ描く。
    public static partial bool Active();

    /// 入力のフォーカスを持つ XR のセッションか。
    public static partial bool Focused();

    /// 眼の描き先と行列。
    /// この frame に描けないなら null。
    /// near と far は写る範囲で、メートル。
    public static partial XrView? View(XrEye eye, float near, float far);

    /// 手の入力。
    /// セッションが無ければ null。
    /// フォーカスを失うと Active が false になる。
    public static partial XrInput? Input(XrHand hand);
}

// ---------------------------------------------------------------- gfx

/// `Gfx.UseTexture` で宣言した texture。
/// 宣言した frame の中で使う。
/// 破棄された texture の ref を draw や pass に渡すと error で、同じ key で宣言し直しても古い ref は使えない。
/// Version は、宣言したときの version。`Gfx.UseTextureEmpty` で宣言したものは 0。
record struct TextureRef(int Id, int Version);

/// `Gfx.UseShader` で宣言した shader。
/// 寿命は `TextureRef` と同じ。
record struct ShaderRef(int Id);

/// `Gfx.UseBuffer` で宣言した buffer。
/// 寿命と Version は `TextureRef` と同じ。
record struct BufferRef(int Id, int Version);

/// `Gfx.FrameData` が渡した、この frame だけの buffer の範囲。
/// 次の frame の draw に渡すと error になる。
record struct FrameRange(int Id);

/// texture の画素の形。
enum GfxPixelFormat
{
    Rgba8 = 1, R8 = 2, Rg8 = 3, R16f = 4, Rg16f = 5, R32f = 6, Rgba16f = 7, Rgba32f = 8,
    Depth16 = 9, Depth24Stencil8 = 10, Depth32f = 11,
}

/// pass を始めるときに、target の前の内容をどうするか。
/// Clear は決めた値で塗り、Load は内容を保って描き足す。
enum GfxLoadAction { Clear = 1, Load = 2 }

/// 混ぜるときに掛ける係数。
/// Src は描く値、Dst は target にある値で、Alpha の付くものはその alpha。
/// alpha の係数には Zero と One と、Alpha の付くものだけを使える。
enum GfxBlendFactor
{
    Zero = 1, One = 2, Src = 3, OneMinusSrc = 4, SrcAlpha = 5, OneMinusSrcAlpha = 6,
    Dst = 7, OneMinusDst = 8, DstAlpha = 9, OneMinusDstAlpha = 10,
}

/// 混ぜる演算。
/// Min と Max は係数を使わず、係数は One にする。
enum GfxBlendOp { Add = 1, Subtract = 2, ReverseSubtract = 3, Min = 4, Max = 5 }

/// 描かない三角形の向き。
enum GfxCull { None = 1, Back = 2, Front = 3 }

/// 頂点のつなぎ方。
enum GfxPrimitive { Triangles = 1, TriangleStrip = 2, Lines = 3, LineStrip = 4, Points = 5 }

/// 画素の間の色の決め方。
enum GfxFilter { Linear = 1, Nearest = 2 }

/// 0 から 1 の外の uv の読み方。
enum GfxWrap { Repeat = 1, Clamp = 2 }

/// 描いた値と target の値の混ぜ方。
/// 色 (rgb) は Src × 描く値 (Op) Dst × target の値、alpha は SrcAlpha、DstAlpha、OpAlpha で別に計算する。
/// よく使う組は `Blends` にある。
record struct Blend(GfxBlendFactor Src, GfxBlendFactor Dst, GfxBlendOp Op,
    GfxBlendFactor SrcAlpha, GfxBlendFactor DstAlpha, GfxBlendOp OpAlpha);

/// 2 枚目から後の color の target と、その塗る色。
record struct ColorTarget(TextureRef Texture, Color ClearColor);

/// `Gfx.BeginPass` のオプション。
class PassOptions
{
    /// color の描き先。
    /// 画面は `Gfx.MainTex`、XR の眼は `XrView.Target`。
    /// null なら color には描かない (depth だけの pass)。
    public TextureRef? Target = null;
    /// 塗る色。
    public Color ClearColor = new Color(0, 0, 0, 1);
    /// 同時に描く 2 枚目から後の color の target。
    /// shader は `SV_Target1`、`SV_Target2` … に書く。
    public List<ColorTarget> ExtraTargets = [];
    /// depth の描き先。
    /// null なら depth は無い。`Gfx.MainTex` と XR の眼は、いつも自分の depth を持つ。
    public TextureRef? DepthTarget = null;
    /// 塗る深度 (0 から 1)。
    public float ClearDepth = 1;
    /// Load は、color と depth の全部の前の内容を保つ。
    /// 同じ frame の前の pass が同じ target に描いていることが前提で、frame の最初の pass で使うと内容は決まっていない。
    public GfxLoadAction Load = GfxLoadAction.Clear;
}

/// `Gfx.Draw` のオプション。
class DrawOptions
{
    /// null なら混ぜずに上書きする。
    public Blend? Blend = null;
    /// 描かない三角形の向き。
    public GfxCull Cull = GfxCull.Back;
    /// 頂点のつなぎ方。
    public GfxPrimitive Primitive = GfxPrimitive.Triangles;
    /// 手前にあるものだけを描く。
    /// false なら depth を見ず、書きもしない。
    public bool Depth = true;
    /// 描いた深度を書く。
    public bool DepthWrite = true;
}

/// texture の読み方と使い道。
class TextureOptions
{
    /// 画素の間の色の決め方。
    /// depth の texture はいつも Nearest で読む。
    public GfxFilter Filter = GfxFilter.Linear;
    /// 0 から 1 の外の uv の読み方。
    public GfxWrap Wrap = GfxWrap.Repeat;
    /// pass の描き先として使う。
    public bool Target = false;
    /// compute shader が書く image として使う。
    public bool Storage = false;
}

/// shader に渡す値。
/// 数と行列は同じ名前の uniform に、texture と buffer は同じ名前の資源に入る。
/// `List<float>` は float の配列。
union BindingValue(float, Vec2, Vec3, Vec4, Color, Mat4, List<float>, TextureRef, BufferRef, FrameRange);

/// shader の中の名前と、渡す値。
/// `indices` という名前の buffer は、index の列になる。
record struct Binding(string Name, BindingValue Value);

/// compiler が GPU の関数から作った stage。shader の text と、shader が読む値。
/// Key と Version は text から決まり、text が違えば違う。Version は負の番号。
/// 同じ text の関数は、どこに書いても 1 つの shader になる。
/// Words は数、Bindings は texture と、GPU の list の buffer。
record struct GpuCode(string Key, string Text, int Version, List<float> Words, List<Binding> Bindings);

/// 読み戻した画素。
/// Id は `Gfx.RequestRead` に渡した番号。
/// Pixels は上の行から並び、1 行は Stride byte。
record struct TextureRead(int Id, int Width, int Height, GfxPixelFormat Format, int Stride, Bytes Pixels);

/// draw を呼んだ所の 1 段。
/// Site は "file:line"。
/// Self は、その段の this の個体の Id (`InspectNode` の Id と同じ書き方)。
/// this の無い段と、`Sys` の観察の関数で見ていない app では空。
record struct PickCaller(string Site, string Self);

/// `Gfx.PickResult` の結果。
/// Draw はその frame で何番目の draw か (0 から)。何も描かれていなければ -1。
/// Callers は draw を呼んだ所で、呼んだ行から外側へ順に並ぶ (player が場所を知らなければ空)。
record struct PickHit(int Draw, List<PickCaller> Callers);

/// GPU で描く。
/// 資源は毎 frame key で宣言し、宣言が途切れると破棄される (`ConfigOptions.ResourceSweepAfterFrames`)。
/// buffer と texture の version は中身の番号で、同じ番号は同じ中身という約束。
/// 前と同じ version なら data を読まず、違えば作り直す。
/// ゲームが数える version は、0 から上にする。
/// どの番号がどの中身を指すかは、変数と一緒に戻る。`App.Restart` の後はどの番号も新しい中身を指し、`App.Load` の後は控えを書いたときの中身を指す。その中身が残っていなければ、次の宣言で data を読む。
/// `Io` と `Png` の Version は中身から決まる負の番号で、いつも同じ中身を指す。
/// shader は、ソースが前と違えば作り直す。`UseShaderMade` と `UseComputeShaderMade` で宣言するものには version がある。
/// data を作るのが重いときは、`KeepBuffer` と `KeepTexture` で前のものが残っているかを先に見る。
/// 同じ key の buffer か shader を同じ frame に違う version で、または shader を違うソースで宣言すると error。
static partial class Gfx
{
    /// 画面。
    /// 開いた app の中では、`App.Step` に渡された target。
    public static readonly TextureRef MainTex = new TextureRef(-1, 0);

    /// 描き先を決めて、描き始める。
    public static partial void BeginPass(PassOptions options);

    /// 描き終える。
    public static partial void EndPass();

    /// 描く shader を宣言する (Slang)。
    /// vertex は `vs_main`、fragment は `fs_main` を持つ。
    /// 作り直しで compile できなければ、ログに出して前の shader のまま描く。
    public static partial ShaderRef UseShader(string key, string vertex, string fragment);

    /// ソースの番号がわかっている shader を宣言する。
    /// version は vertex と fragment の 2 つを合わせた番号で、前と同じ version なら 2 つを読まない。
    /// ほかは `UseShader` と同じ。
    public static partial ShaderRef UseShaderMade(string key, string vertex, string fragment, int version);

    /// compute shader を宣言する。
    /// source は `cs_main` を持つ。
    public static partial ShaderRef UseComputeShader(string key, string source);

    /// ソースの番号がわかっている compute shader を宣言する。
    /// 前と同じ version なら source を読まない。
    /// ほかは `UseComputeShader` と同じ。
    public static partial ShaderRef UseComputeShaderMade(string key, string source, int version);

    /// shader が読む buffer を宣言する。
    /// T は数だけでできた型 (`float`、`int`、`Vec4`、自分の `record struct`) で、`bool`、tuple、`T?`、union を含むものは使えない。
    /// data の中身をそのまま詰めて渡し、shader は同じ並びの struct の `StructuredBuffer` で読む。
    /// shader の struct は `float2` を 8 の倍数、`float3` と `float4` を 16 の倍数の byte から置き、全体の大きさもその中の一番大きい倍数に揃えるので、間や終わりの空く所には、T と struct の両方に数の部品を足す。
    /// 空く所の残る struct と、`StructuredBuffer<float3>` は、`UseShader` と `UseComputeShader` で error になる。
    /// 頂点もこれで渡す。
    /// frame ごとに変わるデータは `FrameData` で渡す。
    public static partial BufferRef UseBuffer<T>(string key, List<T> data, int version) where T : struct;

    /// index の列の buffer を宣言する。
    public static partial BufferRef UseIndices(string key, List<int> indices, int version);

    /// compute shader が書く buffer を宣言する。
    /// 作ったときの中身は全部 0 で、大きさが変わると作り直す。
    public static partial BufferRef UseBufferEmpty(string key, int bytes);

    /// 計算で中身が決まる buffer を宣言する。version は中身の番号で、`KeepBuffer` で残っているかを見られる。
    /// 番号が前と違えば、呼んだ後にゲームが中身を全部書く。
    public static partial BufferRef UseBufferMade(string key, int bytes, int version);

    /// key の buffer が version のまま残っていれば、宣言したことにして返す。
    /// 残っていなければ null で、データを作って `UseBuffer` か `UseIndices` で宣言する。
    /// `UseBufferEmpty` で宣言したものは version を持たないので、いつも null。
    public static partial BufferRef? KeepBuffer(string key, int version);

    /// この frame だけ使うデータを渡す。
    /// key が要らず、呼ぶたびに新しい範囲を返すので、draw ごとに違うデータに使う。
    /// T の決まりは `UseBuffer` と同じ。
    /// compute shader が書く buffer には使えない。
    /// 1 回の大きさの上限は 128 MiB。
    /// `Init` の中では呼べない。
    public static partial FrameRange FrameData<T>(List<T> data) where T : struct;

    /// この frame だけ使う index の列を渡す。
    public static partial FrameRange FrameIndices(List<int> indices);

    /// 画素を入れた texture を宣言する。
    /// pixels は上の行から詰めた画素の byte で、`Png.Load` の結果も渡せる。
    public static partial TextureRef UseTexture(string key, int width, int height, GfxPixelFormat format, ByteSource pixels,
        int version, TextureOptions options);

    /// pass や compute shader が描き込む texture を宣言する。
    /// 作ったときの中身は全部 0 で、大きさか format か options が変わると作り直す。
    public static partial TextureRef UseTextureEmpty(string key, int width, int height, GfxPixelFormat format,
        TextureOptions options);

    /// key の texture が version のまま残っていれば、宣言したことにして返す。
    /// 残っていなければ null で、画素を作って `UseTexture` で宣言する。
    /// `UseTextureEmpty` で宣言したものは version を持たないので、いつも null。
    public static partial TextureRef? KeepTexture(string key, int version);

    /// 描く。
    /// count は頂点の数で、bindings に `indices` があれば index の数。0 なら描かない。
    /// 同じものを instances 個描き、shader は `SV_InstanceID` で見分ける。
    /// instances が 0 以下なら描かない。
    /// 値はこの呼び出しの時点のものが使われる。
    public static partial void Draw(ShaderRef shader, int count, List<Binding> bindings, DrawOptions options,
        int instances = 1);

    /// compiler が作った角の stage と pixel の stage で描く。`Gpu.Draw` が呼ぶ。
    /// 2 つの stage の組が 1 つの shader で、同じ組の text は読まない。
    /// Words の始めの数は、stage の uniform block として渡る。list を送る stage には、Words の全体が、この frame だけのデータとしても渡る。
    /// Bindings の中の無い texture (Id が 0) の所には、空の texture が入る。
    /// more は、ほかに渡す値 (`indices`)。
    /// ほかは `Draw` と同じ。
    public static partial void DrawMade(GpuCode corner, GpuCode pixel, int count, List<Binding> more, DrawOptions options,
        int instances);

    /// compute shader を x × y × z 組動かす。
    /// どれも 0 から 65535 で、0 があれば動かさない。
    /// pass の外で呼ぶ。
    public static partial void Dispatch(ShaderRef shader, int x, int y, int z, List<Binding> bindings);

    /// 画面の大きさ (px)。
    /// 開いた app の中では、`App.Step` に渡された target の大きさ。
    public static partial (int Width, int Height) Size();

    /// texture の画素を CPU に読み戻すよう求める。
    /// 結果は、同じ key の `TakeRead` に求めた順で届く。
    /// id は結果に付いて戻る番号。
    /// pass の外で呼ぶ。
    /// key で待っている数が `ConfigOptions.ReadbackDepth` に達していれば、何もしない。
    public static partial void RequestRead(string key, TextureRef texture, int id);

    /// 読み戻しが終わった画素を 1 つ受け取る。
    /// まだなら null。
    /// 届く frame は `ConfigOptions.ReadbackFixedLatency` で決まる。
    /// key の待ちは資源と同じで、毎 frame 呼び、途切れると破棄される。
    public static partial TextureRead? TakeRead(string key);

    /// target (`MainTex` か XR の眼の Target) の画素 (x, y) に、一番手前で描いた draw を調べるよう求める。
    /// 次の frame の draw を記録し、その frame の終わりに、同じ vertex shader と depth の設定で、その 1 画素だけを流し直す。
    /// 結果は `PickResult` で受け取る (届くのは早くて次の frame。`ConfigOptions.ReadbackFixedLatency` が true なら、draw を記録した frame のちょうど 2 つ後の frame で届き、GPU が終わっていなければそこで待つ)。
    /// 新しい要求は前の結果を捨てる (記録している frame の中で出した要求は、その frame ではなく後の frame から引く)。
    /// x, y は target の左上からの px で、外を指すと Draw は -1。
    /// target が描かれなかった frame は飛ばして、次に描かれた frame を記録する。
    /// 記録した draw が使う buffer と texture をその frame の中で書き換えても、描いた時の中身で引く (同じ frame の後の compute が書いた buffer は、書いた後の中身)。
    /// fragment shader の discard と透明は見ないので、透明な部分の後ろの draw は拾えない。
    /// slang を持たない player (web) では、結果の Draw が -1 になる。
    /// app が `App.Use` で開いた app なら、その app の main を引く (target は `MainTex` で、x, y は `App.Step` に渡した target の px)。記録するのは、その app の次の `Step` の draw。
    public static partial void Pick(AppRef app, TextureRef target, int x, int y);

    /// `Pick` の結果。
    /// まだ届いていなければ null。
    public static partial PickHit? PickResult(AppRef app);
}

// ---------------------------------------------------------------- input

/// 押されている修飾 key。
/// 足し合わせた数で表し、`(e.Mods & KeyMods.Ctrl) != 0` のように見る。
static class KeyMods
{
    public const long Shift = 1;
    public const long Ctrl = 2;
    public const long Alt = 4;
}

/// keyboard の key。
/// 印字ではなく物理の位置で、名前は US 配列での呼び方。
/// ここに名前の無い key は、どの名前とも違う数で届く。
enum Key
{
    /// 位置のわからない key。
    Unknown = 0,
    A = 4, B = 5, C = 6, D = 7, E = 8, F = 9, G = 10, H = 11, I = 12, J = 13, K = 14, L = 15, M = 16,
    N = 17, O = 18, P = 19, Q = 20, R = 21, S = 22, T = 23, U = 24, V = 25, W = 26, X = 27, Y = 28, Z = 29,
    Digit1 = 30, Digit2 = 31, Digit3 = 32, Digit4 = 33, Digit5 = 34, Digit6 = 35, Digit7 = 36, Digit8 = 37,
    Digit9 = 38, Digit0 = 39,
    Enter = 40, Escape = 41, Backspace = 42, Tab = 43, Space = 44,
    Minus = 45, Equals = 46, LeftBracket = 47, RightBracket = 48, Backslash = 49,
    Semicolon = 51, Apostrophe = 52, Grave = 53, Comma = 54, Period = 55, Slash = 56, CapsLock = 57,
    F1 = 58, F2 = 59, F3 = 60, F4 = 61, F5 = 62, F6 = 63, F7 = 64, F8 = 65, F9 = 66, F10 = 67, F11 = 68, F12 = 69,
    PrintScreen = 70, ScrollLock = 71, Pause = 72, Insert = 73, Home = 74, PageUp = 75, Delete = 76, End = 77,
    PageDown = 78, Right = 79, Left = 80, Down = 81, Up = 82,
    NumLock = 83, KeypadDivide = 84, KeypadMultiply = 85, KeypadMinus = 86, KeypadPlus = 87, KeypadEnter = 88,
    Keypad1 = 89, Keypad2 = 90, Keypad3 = 91, Keypad4 = 92, Keypad5 = 93, Keypad6 = 94, Keypad7 = 95, Keypad8 = 96,
    Keypad9 = 97, Keypad0 = 98, KeypadPeriod = 99,
    /// ISO 配列の、左 Shift の右の key。
    IsoBackslash = 100,
    Menu = 101,
    /// JIS 配列の、右 Shift の左の key。
    JisRo = 135,
    /// JIS 配列の、かな key。
    JisKana = 136,
    /// JIS 配列の、¥ の key。
    JisYen = 137,
    /// JIS 配列の、変換 key。
    JisHenkan = 138,
    /// JIS 配列の、無変換 key。
    JisMuhenkan = 139,
    LeftCtrl = 224, LeftShift = 225, LeftAlt = 226, LeftSuper = 227,
    RightCtrl = 228, RightShift = 229, RightAlt = 230, RightSuper = 231,
}

/// mouse の button。
enum MouseButton { Left = 1, Middle = 2, Right = 3, X1 = 4, X2 = 5 }

/// gamepad の軸。
/// stick は -1 から 1 (右と下が +)、trigger は 0 から 1。
enum InputPadAxis { LeftX = 0, LeftY = 1, RightX = 2, RightY = 3, LeftTrigger = 4, RightTrigger = 5 }

/// gamepad の button。
/// 印字 (A、B など) ではなく位置で呼ぶ (South は下の button)。
enum InputPadButton
{
    South = 0, East = 1, West = 2, North = 3, Back = 4, Guide = 5, Start = 6,
    LeftStick = 7, RightStick = 8, LeftShoulder = 9, RightShoulder = 10,
    DpadUp = 11, DpadDown = 12, DpadLeft = 13, DpadRight = 14,
}

/// key を押した。押し続けている間の繰り返しも届く。
/// Mods は、その変化の後の `KeyMods` の和で、どの物理の key を修飾 key にしているかによらない。
/// Typed は、今の配列と修飾 key で打つ文字の code point (Ctrl を押していても入る)。文字を打たない key は 0。
/// Plain は、修飾 key なしで打つ文字の code point。Key が物理の位置なのに対して、ショートカットの名前に使える。
record struct KeyDownEvent(Key Key, long Mods, int Typed, int Plain);

/// key を離した。
/// field は `KeyDownEvent` と同じ。
record struct KeyUpEvent(Key Key, long Mods, int Typed, int Plain);

/// mouse の button を押した。Position は window の左上からの px。
record struct MouseDownEvent(MouseButton Button, Vec2 Position);

/// mouse の button を離した。
record struct MouseUpEvent(MouseButton Button, Vec2 Position);

/// mouse が動いた。Delta は動いた量。
/// `CaptureMouse` で cursor を隠している間、Position は隠した所のまま変わらない。
record struct MouseMoveEvent(Vec2 Position, Vec2 Delta);

/// wheel を回した。
record struct MouseWheelEvent(Vec2 Delta);

/// `Gfx.Size` が、この大きさに変わった。
record struct WindowResizeEvent(int Width, int Height);

/// 入力の event。
union InputEvent(KeyDownEvent, KeyUpEvent, MouseDownEvent, MouseUpEvent, MouseMoveEvent, MouseWheelEvent,
    WindowResizeEvent);

/// 入力。
/// 値は frame の始まりに決まり、frame の中で何度読んでも同じ。
/// Down は押されている間、Pressed は押した frame だけ、Released は離した frame だけ true。
/// タッチ画面 (スマホの web、iOS) の指は、1 本目が mouse の Left として届く。
static partial class Input
{
    /// key が押されているか。
    public static partial bool KeyDown(Key key);

    /// この frame に key を押したか。
    public static partial bool KeyPressed(Key key);

    /// この frame に key を離したか。
    public static partial bool KeyReleased(Key key);

    /// button が押されているか。
    public static partial bool MouseDown(MouseButton button = MouseButton.Left);

    /// この frame に button を押したか。
    public static partial bool MousePressed(MouseButton button = MouseButton.Left);

    /// この frame に button を離したか。
    public static partial bool MouseReleased(MouseButton button = MouseButton.Left);

    /// cursor の位置 (window の左上からの px)。
    /// `CaptureMouse` で隠している間は、隠した所のまま変わらない。
    public static partial Vec2 MousePos();

    /// この frame に cursor が動いた量 (px)。
    public static partial Vec2 MouseDelta();

    /// この frame に届いた event を、起きた順に返す。
    /// 1 frame に何度も起きる入力を落とさずに読むときと、打った文字と wheel を読むときに使う。
    public static partial List<InputEvent> Events();

    /// window が入力のフォーカスを持っているか。
    /// window の無い --headless では常に true。
    public static partial bool Focused();

    /// mouse を window に閉じ込めて動いた量だけを読む (`MouseDelta`) か、解除するか。
    /// 閉じ込めている間は cursor が見えない。
    /// 解除すると、cursor は隠した所に出る。
    /// web は Pointer Lock を要求する。
    /// click か key のすぐ後でなければ、次の click か key のときに有効になる。
    /// window が無ければ何もしない。
    public static partial void CaptureMouse(bool captured);

    /// `CaptureMouse` で mouse を閉じ込めているか。
    public static partial bool MouseCaptured();

    /// slot (0 から 3) に gamepad がつながっているか。
    /// 挿した pad は空いている最初の slot に入り、抜いても他の slot は動かない。
    /// web のブラウザは、pad の button を一度押すまで pad を見せない。
    public static partial bool GamepadConnected(int slot);

    /// 軸の値。つながっていない slot は 0。
    public static partial float GamepadAxis(int slot, InputPadAxis axis);

    /// button が押されているか。
    public static partial bool GamepadDown(int slot, InputPadButton button);

    /// この frame に button を押したか。
    public static partial bool GamepadPressed(int slot, InputPadButton button);

    /// この frame に button を離したか。
    /// 抜いたときに押していた button も、その frame で離したことになる。
    public static partial bool GamepadReleased(int slot, InputPadButton button);
}

// ---------------------------------------------------------------- bytes

/// runtime が持つ byte の並び。
/// 返された frame の終わりまで使え、その後に使うと error になる。
/// frame をまたいで持ちたい中身は `Bytes.ToList` で写す。
partial record struct Bytes(int Id, int Count)
{
    /// index 番目 (0 から) の byte。
    public partial byte At(int index);

    /// 全部を写した List。
    public partial List<byte> ToList();
}

/// byte の並びを受ける引数。
union ByteSource(List<byte>, Bytes);

// ---------------------------------------------------------------- io

/// 読み込みの状態。
enum IoStatus { Pending = 0, Ready = 1, Error = 2 }

/// path の先にあるものの種類。
enum IoKind { Missing = 0, File = 1, Directory = 2 }

/// `Io.LoadText` の結果。
/// Text は、まだ読めていなければ null。
/// Version は中身から決まる負の番号 (Text が null なら 0) で、この Text から作る buffer などの version に使える。
/// Error は Status が Error のときの理由で、ほかは null。
/// 読み直しに失敗したときは、Status が Error のまま、前の Text が残る。
record struct LoadedText(string? Text, int Version, IoStatus Status, string? Error);

/// `Io.LoadBytes` の結果。
/// Data 以外は `LoadedText` と同じ。
record struct LoadedBytes(Bytes? Data, int Version, IoStatus Status, string? Error);

/// `Io.LoadGltf` の結果。
/// Primitives は、まだ読めていなければ空。
/// ほかは `LoadedText` と同じ。
record struct LoadedGltf(List<GltfPrimitive> Primitives, int Version, IoStatus Status, string? Error);

/// `Png.Load` の結果。
/// Pixels は、まだ読めていなければ null。
/// 1 行は Stride byte。
/// ほかは `LoadedText` と同じ。
record struct LoadedImage(Bytes? Pixels, int Width, int Height, GfxPixelFormat Format, int Stride, int Version,
    IoStatus Status, string? Error);

/// path の先にあるもの。
/// Size は file の byte 数 (2^31 - 1 で頭打ち)。
/// Version は中身が変わったかもしれないときに変わる番号で、前に見た値と比べるためだけに使う (machine の file は更新時刻と大きさから、lub に埋めた cs-lib は中身から作る)。
/// Kind が Missing なら、Size と Version は 0。
record struct FileStat(IoKind Kind, int Size, int Version);

/// directory の中の 1 つ。
record struct IoEntry(string Name, IoKind Kind);

/// glTF の alpha の扱い。
/// Mask は AlphaCutoff より薄い画素を捨て、Blend は混ぜる。
enum GltfAlphaMode { Opaque = 0, Mask = 1, Blend = 2 }

/// glTF の material。
/// path はゲームの path で、texture が無ければ null。
record struct GltfMaterial(string? Name, Color BaseColor, float Metallic, float Roughness, float NormalScale,
    GltfAlphaMode AlphaMode, float AlphaCutoff, bool DoubleSided,
    string? BaseColorPath, string? MetallicRoughnessPath, string? NormalPath);

/// glTF の primitive 1 つ。
/// Material は、material の無い primitive では null。
record struct GltfPrimitive(MeshData Mesh, int MaterialIndex, GltfMaterial? Material);

/// file。
/// `Load` で始まる関数は毎 frame 呼べて、file が書き換わると、次の frame から新しい中身を返す。
/// 1 つの frame の中では、何度呼んでも同じ結果になる (ゲームが自分で書いた file は、すぐ新しくなる)。
/// 読めるまで Status が Pending の結果を返し、待たない。
/// path は project の directory から (空の path は project の directory)。
static partial class Io
{
    /// text の file を読む (shader のソースなど)。
    /// web の `save/<名前>/<ファイル>` は IndexedDB から読み終わるまで Pending。
    public static partial LoadedText LoadText(string path);

    /// file を byte の並びとして読む。
    /// font や音のような binary に使う。
    public static partial LoadedBytes LoadBytes(string path);

    /// glTF (.gltf、.glb) を読む。
    /// 読むのは三角形の POSITION、NORMAL、TEXCOORD_0、TANGENT と index で、圧縮した頂点 (Draco、meshopt) は error になる。
    /// 呼ぶたびに全部の頂点を写すので、GPU に載せた後は `Stat` の Version と `Gfx.KeepBuffer` で、変わったときだけ呼ぶ。
    /// 読み直しと Version は .gltf と .glb の本体の file だけで決まり、.gltf が参照する外部の .bin だけを書き換えても読み直さない (書き出すツールはふつう .gltf と .bin を一緒に書く)。
    public static partial LoadedGltf LoadGltf(string path);

    /// text を保存する。
    /// 親の directory を作り、同じ directory の一時 file から置き換える。
    /// `save/<名前>/<ファイル>` はユーザーのデータの置き場所 (native は SDL_GetPrefPath、web は IndexedDB) で、それ以外の path は web では仮想の file への保存。
    /// web の `save/` は、起動後に IndexedDB から読み終わるまで (`LoadText` が Pending の間) 書けない。
    /// 書けたら null、書けなければ理由。
    public static partial string? SaveText(string path, string text);

    /// path の先にあるものを見る。
    public static partial FileStat Stat(string path);

    /// directory の中にあるものを、名前の昇順に返す。
    /// `.` と `..` は入らない。
    /// directory でないか、読めないときは null。
    public static partial List<IoEntry>? ListDirectory(string path);

    /// file か、空の directory を消す。
    /// 消せたら null、消せなければ理由 (無い、空でない directory、lub に埋めた cs-lib のように書けない所)。
    public static partial string? Remove(string path);

    /// path が machine の file system のどこにあるかを、絶対 path で返す。
    /// 相対 path は project の directory から、mount の prefix で始まる path はその mount の directory から引いた所。
    /// machine の上に無いもの (lub に埋めた cs-lib) は null。
    /// 返した絶対 path はゲームの path ではなく、`Io` に渡しても何も指さない (表示のための値)。
    /// その所に何かがあるかは見ない (`Stat` で見る)。
    public static partial string? RealPath(string path);
}

/// PNG の画像。
static partial class Png
{
    /// 画像を読む。
    /// 画素はいつも Rgba8 になる。
    public static partial LoadedImage Load(string path);

    /// 画素を PNG の file に書く。
    /// pixels は上の行から並ぶ Rgba8 で、1 行は stride byte (詰めた画素なら width * 4)。
    /// 書けたら null、書けなければ理由。
    public static partial string? Save(string path, ByteSource pixels, int width, int height, int stride);
}

// ---------------------------------------------------------------- mesh

/// 三角形の mesh。
/// 頂点ごとの列は Positions と同じ順で、同じ長さか、その値が無ければ空。
class MeshData
{
    public List<Vec3> Positions = [];
    public List<Vec3> Normals = [];
    /// 3 つで 1 つの三角形。空なら、頂点を並んだ順に使う。
    public List<int> Indices = [];
    public List<Vec2> Uvs = [];
    /// W は従法線の向き (1 か -1)。
    public List<Vec4> Tangents = [];
    /// 頂点の色 (rgb)。
    public List<Vec3> Colors = [];
    /// X が metallic、Y が roughness。
    public List<Vec2> MetalRough = [];
    /// 1 頂点に 2 つの、Bones の番号。
    public List<int> Joints = [];
    /// 1 頂点に 2 つの、Joints と同じ順の重み。
    public List<float> Weights = [];
    public List<SdfBone> Bones = [];
    /// 全部の頂点が入る箱の、小さいほうの角。
    /// `Mesh.SdfMesh` と `Io.LoadGltf` が入れる。
    public Vec3 BoundsMin = new Vec3(0, 0, 0);
    /// 全部の頂点が入る箱の、大きいほうの角。
    public Vec3 BoundsMax = new Vec3(0, 0, 0);
    /// `Mesh.SdfMesh` が使った格子の 1 目の大きさ。ほかでは 0。
    public float Cell = 0;
}

/// `Mesh.SdfMesh` の bone。
/// Pivot は回す中心。
record struct SdfBone(string Name, Vec3 Pivot);

/// sdf の演算。
enum MeshSdfOp
{
    Sphere = 1, Box = 2, Capsule = 3, Torus = 4, Move = 5, Rotate = 6, Scale = 7, MirrorX = 8, Paint = 9, Bone = 10,
    Union = 11, Smin = 12, Subtract = 13, Ssub = 14, Intersect = 15, RoundCone = 16, RoundBox = 17, BoxFrame = 18,
    Ellipsoid = 19, CappedCylinder = 20, CappedCone = 21, RoundedCylinder = 22, CappedTorus = 23, Link = 24,
    HexPrism = 25, TriPrism = 26, Octahedron = 27, Pyramid = 28, CutSphere = 29, SolidAngle = 30, Rhombus = 31,
    Vesica = 32, MirrorY = 33, MirrorZ = 34, Elongate = 35, Twist = 36, Bend = 37, Repeat = 38, Round = 39, Onion = 40,
    Smax = 41, Xor = 42, PolarRepeat = 43, Revolve = 44, Extrude = 45, Displace = 46, UnionChamfer = 47,
    IntersectChamfer = 48, SubtractChamfer = 49, UnionStairs = 50, Groove = 51, Tongue = 52, Pipe = 53, Engrave = 54,
}

/// sdf の木の節 (平らな List の要素)。
/// A と B は子の番号 (0 から)、無ければ -1。
/// Params は演算ごとの数で、最大 8 個。並びは Lubx の `Sdf` の引数と同じ。
/// 形: Sphere は r、Box は hx hy hz、Capsule は ax ay az bx by bz r、Torus は rmajor rminor、RoundCone は ax ay az bx by bz ra rb、RoundBox と BoxFrame は hx hy hz e、Ellipsoid は rx ry rz、CappedCylinder は ax ay az bx by bz r、CappedCone は ax ay az bx by bz ra rb、RoundedCylinder は r h e、CappedTorus は angle rmajor rminor、Link は le rmajor rminor、HexPrism と TriPrism は h depth、Octahedron は s、Pyramid は w h、CutSphere は r h、SolidAngle は angle r、Rhombus は la lb h r、Vesica は ax ay az bx by bz w。
/// 演算: Move は x y z、Rotate は qx qy qz qw、Scale は s、Elongate は hx hy hz、Twist と Bend は k、Repeat は sx sy sz nx ny nz、PolarRepeat は n、Revolve は o、Extrude は h、Displace は amp freq octaves seed、Round は r、Onion は t、Paint は r g b metallic roughness、Bone は px py pz、Smin と Ssub と Smax は k、UnionChamfer と IntersectChamfer と SubtractChamfer と Pipe と Engrave は r、UnionStairs は r n、Groove と Tongue は ra rb。ほかは無し。
/// Name は Bone の名前で、ほかは空。
record struct SdfNode(MeshSdfOp Op, int A, int B, List<float> Params, string Name);

/// mesh の部品の形。
enum MeshPartKind { Triangle = 1, Quad = 2, Box = 3, Sphere = 4, Cylinder = 5 }

/// mesh の部品 1 つ (平らな List の要素)。
/// Triangle は角 A、B、C と法線 Normal。Quad は縁に沿った順の角 A、B、C、D と法線 Normal。Box は中心 A と、中心から面までの B。Sphere は中心 A と半径 B.X で、縦に Rings、まわりに Segs に分ける。Cylinder は軸が y で、中心 A、半径 B.X、高さ B.Y で、まわりを Segs に分ける。
/// 使わない値は 0 で、Color の A はどれも使わない。
record struct MeshPart(MeshPartKind Kind, Vec3 A, Vec3 B, Vec3 C, Vec3 D, Vec3 Normal, int Rings, int Segs, Color Color, float Metallic, float Roughness);

/// 頂点の列の並び。
/// どれも 4 float ごとに区切れ、shader の struct とそのまま合う。
enum MeshLayout
{
    /// 8 float: `float3 pos; float pad; float3 normal; float pad;`
    PositionNormal = 1,
    /// 12 float: PositionNormal の後に `float2 uv; float2 pad;`
    PositionNormalUv = 2,
    /// 16 float: PositionNormalUv の後に `float4 tangent;`
    PositionNormalUvTangent = 3,
    /// 16 float: PositionNormal の後に `float3 color; float pad; float2 metalRough; float2 pad;`
    PositionNormalColor = 4,
    /// 20 float: PositionNormalColor の後に、bone の番号と重みの `float4 skin;` (番号、重み、番号、重み)
    PositionNormalColorSkin = 5,
}

/// mesh を CPU で作る。
static partial class Mesh
{
    /// 格子の値が 0 になる面を mesh にする。
    /// grid は nx × ny × nz 個の値で、x、y、z の順に速く進み、負が内側。
    /// cell は格子の 1 目の大きさ、origin は最初の値の位置。
    public static partial MeshData SurfaceNets(List<float> grid, int nx, int ny, int nz, float cell, Vec3 origin);

    /// sdf の木を mesh にする。
    /// nodes は木の節、root は根の番号。
    /// n は、一番長い辺に並べる格子点の数で、4 から 512 まで。
    /// skinK は bone の境目を混ぜる幅で、0 なら混ぜない。
    /// 木は Lubx の `Sdf` で組み立てる。
    public static partial MeshData SdfMesh(List<SdfNode> nodes, int root, int n, float skinK);

    /// 部品を集めて、1 つの mesh にする。
    /// 部品は Lubx の `Shapes` で作る。
    public static partial MeshData PartsMesh(List<MeshPart> parts);

    /// 頂点を 1 本の float の列に並べる。
    /// mesh に無い値は、法線は (0, 0, 1)、tangent は (1, 0, 0, 0)、色は 0.8 の灰色、metallic は 0、roughness は 0.8、uv は 0、skin は最初の bone だけで埋める。
    public static partial List<float> Interleave(MeshData mesh, MeshLayout layout);
}

// ---------------------------------------------------------------- font

/// font の縦の寸法 (em 単位)。Descent は負。
record struct FontMetrics(float Ascent, float Descent, float LineGap);

/// 文字 1 つの画像。
/// OffsetX と OffsetY は、文字を書く位置 (baseline の上) から画像の左上までの px で、y は下向き。
/// Advance は次の文字までの px。
/// Coverage は Width × Height の、画素ごとの濃さ (0 から 255)。空白では大きさが 0 で空。
record struct GlyphBitmap(int Width, int Height, int OffsetX, int OffsetY, float Advance, List<byte> Coverage);

/// 文字 1 つの mesh (em 単位、y は上向き)。
/// 空白では空の mesh。
record struct GlyphMesh(MeshData Mesh, float Advance);

/// TrueType の font。
/// 中身 (`Io.LoadBytes` の結果) を毎回渡す。
static partial class Font
{
    /// 縦の寸法。
    /// font として読めない中身なら null。
    public static partial FontMetrics? Metrics(ByteSource font);

    /// 文字を px の大きさで画像にする。
    /// font に無い codepoint は null。
    public static partial GlyphBitmap? Glyph(ByteSource font, int codepoint, float px);

    /// 文字の輪郭を三角形にする。
    /// tolerance は曲線を折れ線にするときの、いちばん大きいずれ (em 単位)。
    /// font に無い codepoint は null。
    public static partial GlyphMesh? GlyphMesh(ByteSource font, int codepoint, float tolerance = 0.002f);

    /// 2 つの文字の間を詰める量 (em 単位)。無ければ 0。
    public static partial float Kern(ByteSource font, int left, int right);
}

// ---------------------------------------------------------------- ui

/// 開発用の UI (Dear ImGui)。
/// 位置と大きさは `Gfx.Size` の px ではなく、PC の 1 px にあたる長さを 1 として数える。画素の細かい画面でも、文字と部品は PC と同じ大きさに見える。
/// 毎 frame、`Render` を pass の中で 1 回呼ぶ。
/// 値を変える部品は、いまの値を受けて新しい値を返す。
static partial class Ui
{
    /// 画面の大きさ。`SetNextWindow` に渡す値と同じ単位で数える。
    /// window を画面の右端や下端に合わせて置くのに使う。
    /// `Gfx.Size` の幅をこの幅で割ると、1 が何 px かがわかる。
    public static partial (float Width, float Height) Size();

    /// その frame に置いた部品を描く。
    /// `Gfx.BeginPass` と `Gfx.EndPass` の間で呼ぶ。
    public static partial void Render();

    /// window を始める。
    /// 畳まれていれば false で、そのときも `EndWindow` は呼ぶ。
    public static partial bool BeginWindow(string title);

    public static partial void EndWindow();

    public static partial void Text(string text);

    /// 押した frame に true。
    public static partial bool Button(string label);

    public static partial bool Checkbox(string label, bool value);

    public static partial float SliderFloat(string label, float value, float min, float max);

    public static partial int SliderInt(string label, int value, int min, int max);

    /// mouse で引いて変える数。
    /// speed は、mouse が 1 動くと変わる量。
    /// min と max が同じなら、範囲を決めない。
    public static partial float DragFloat(string label, float value, float speed = 1, float min = 0, float max = 0);

    /// 色を選ぶ。A はそのまま返る。
    public static partial Color ColorEdit(string label, Color value);

    public static partial void Separator();

    /// 次の部品を同じ行に置く。
    public static partial void SameLine();

    /// 開け閉めできる節。
    /// true なら、中身を置いてから `TreePop` を呼ぶ。
    public static partial bool TreeNode(string label, bool defaultOpen = false);

    public static partial void TreePop();

    /// 次の window の最初の位置と大きさ。
    /// 効くのは最初の 1 回だけで、ユーザーが動かした後は変えない。
    public static partial void SetNextWindow(float x, float y, float width, float height);

    /// UI が mouse を使っているか。
    /// true の間は、ゲームは mouse を読まない。
    public static partial bool WantCaptureMouse();
}

// ---------------------------------------------------------------- host page

/// ホストのページから届いた文。
record struct HostMessage(string Topic, string Payload);

/// ゲームを載せたページとのやり取り (web だけ)。
static partial class Host
{
    /// やり取りできるページがあるか。
    public static partial bool Available();

    /// ページに送る。
    public static partial void Send(string topic, string payload);

    /// 届いた文を 1 つ取り出す。
    /// 無ければ null。
    public static partial HostMessage? Poll();
}

// ---------------------------------------------------------------- audio

/// `Audio.UseSound` で宣言した音。
/// 同じ中身の音は同じ Id になる。
record struct SoundRef(int Id);

/// `Audio.Decode` の結果。
/// Samples は f32 で、channel を交互に並べる。
record struct DecodedAudio(Bytes Samples, int Channels, int Rate);

/// 音の様子。
/// Device は音を出す device が開いているか、Rate は混ぜる sample rate、Voices は鳴っている数、Sounds は宣言した音の数。
/// device は最初の音を宣言したときに開き始め、ゲームはそれを待たない。
/// 開くまでは Device が false で、音は聞こえないまま進む。
/// headless か `--fixed-dt` で動くか、device を開けなければ、Device は false のまま。
record struct AudioInfo(bool Device, int Rate, int Voices, int Sounds);

/// 音の sample を受ける引数。
/// `List<float>` は -1 から 1 の値、`Bytes` は f32 の並び。どちらも channel を交互に並べる。
union SampleSource(List<float>, Bytes);

/// 音。
/// 音も key で宣言し、宣言が途切れると破棄される (鳴っている音は最後まで鳴る)。
/// version の決まりは `Gfx` と同じ。
static partial class Audio
{
    /// 音を宣言する。
    /// rate は 1 秒の frame 数。
    public static partial SoundRef UseSound(string key, SampleSource samples, int channels, int rate, int version);

    /// key の音が version のまま残っていれば、宣言したことにして返す。
    /// 残っていなければ null で、sample を作って `UseSound` で宣言する。
    public static partial SoundRef? KeepSound(string key, int version);

    /// file の中身 (wav、mp3、flac) を sample に戻す。
    /// 読めない形なら null。
    public static partial DecodedAudio? Decode(ByteSource file);

    /// 1 回鳴らす。
    /// pitch は速さで、2 なら 1 オクターブ上。
    /// pan は -1 が左、1 が右。
    /// device が無いか、同時に鳴る数を超えたら、鳴らない。
    public static partial void Play(SoundRef sound, float volume = 1, float pitch = 1, float pan = 0);

    /// key の付いた音を鳴らし続ける。
    /// 毎 frame 呼び、呼ぶのをやめると止まる。
    /// volume などは、鳴っている間も変えられる。
    /// loop が false なら、終わりまで鳴って止まる。
    /// device が無いか、同時に鳴る数を超えたら、鳴らない。
    public static partial void Voice(string key, SoundRef sound, float volume = 1, float pitch = 1, float pan = 0,
        bool loop = false);

    /// `Voice` の key の音が、まだ鳴っているか。
    /// 終わりまで鳴って止まった音は false。
    public static partial bool VoicePlaying(string key);

    /// 全部の音にかける音量。
    public static partial void MasterVolume(float volume);

    /// 音の様子。
    public static partial AudioInfo Info();
}

// ---------------------------------------------------------------- sys

/// `Sys.TakeValues` の 1 件。
/// Site は "file:line:col:代入先"。col は文の始まり、代入先は変数か field の名前で、`xs[i]`、`map[key]`、`grid[x, y]` への代入なら `[]`。
/// Text は値を短い文字にしたもので、`InspectNode` と同じ。
record struct TraceValue(string Site, string Text);

/// `Sys.Inspect` の 1 件。
/// Path は C# の書き方で、そのまま `Sys.Inspect` に渡せる。ゲームの object は `game(<class>)` で、その中は `game(Game).score` のように書く。Name は親から見た名前 (At、[2]、["key"])。
/// Text は値を短い文字にしたもの (12、"abc"、Color.Red、要素が 3 つの List は [3])、Type は型の名前。
/// record struct は `Pos { X = 6, Y = 0 }` で、部品が 4 つより多いか、数と真偽と enum のほかの部品があれば名前だけ。
/// class の object は `Enemy { Hp = 3, Name = "bat", … }` で、数、真偽、文字列、enum、中まで書ける record struct の field を上から 4 つまで書き、ほかにも field があれば … で終わる。
/// Count は子の数。Cycle は、path の途中にもある object。
/// Id は object に振った番号の文字列で、object が生きている間は変わらず、別の object とは違う (object でなければ空)。hot reload と、`App.Save` と `App.Load` を通っても同じ。
record struct InspectNode(string Path, string Name, string Text, string Type, string Id, int Count, bool Cycle);

/// `Sys.InspectInstances` の 1 件。
/// Type は class の名前、Path と Id は `InspectNode` と同じ。
record struct InspectInstance(string Type, string Path, string Id);

/// `Sys.TakeProfile` の 1 件 (前に取り出してからの和)。
/// Site は "file:line"。Seconds はその行を実行していた秒の見積もり (0.25 ms ごとに、いま実行している行に足したもの) で、行が呼んだ API と cs-lib の時間を含み、ゲームの関数の時間は含まない。
/// Bytes と Allocs はその行が作った物の byte と数で、呼んだ先の数え方は時間と同じ。
record struct ProfileLine(string Site, float Seconds, int Bytes, int Allocs);

/// `Sys.TakeGcPauses` の 1 件。
/// Seconds は GC が止めた秒 (行の時間には入らない)、LiveBytes は回収の後に生きている byte (2^31 - 1 で頭打ち)。
record struct GcPause(float Seconds, int LiveBytes);

/// `Sys.TakeKept` の 1 件。
/// Site は作った行 ("file:line")、Holder はそれを持つ field ("型.field"。static は "class.field")。
/// 新しく作った物の中の物では、一番外の新しい物を持つ field になる。
/// Count は物の数 (List と中身の並びは別に数える)、Bytes はその byte。
record struct KeptObject(string Site, string Holder, int Count, int Bytes);

/// `Sys.TakeGpuPasses` の 1 件 (1 frame の 1 つの pass)。
/// Site は pass を始めた行 ("file:line"。負荷を数えていない間は空)、Target は描き先 (texture の key、MainTex は "main"、XR の眼は "xr0" と "xr1"、depth だけの pass は depth の key)。
/// Seconds は pass の GPU の秒で、測れない backend (metal、sdlgpu、`timestamp-query` の無いブラウザの webgpu) と測れなかった pass では null。Draws はその pass の draw の数。
record struct GpuPass(string Site, string Target, float? Seconds, int Draws);

/// 時計と、動いている app の観察。
/// 観察の関数は、`App.Self` か、`App.Use` で開いた app を受ける。閉じた app では、何も無いときと同じ結果になる。
/// lub が .csproj か .tcsb を動かすときだけ使え、`tcs c` で作ったゲームと .NET では、いつも何も無い。
/// 行と値は、最初に尋ねた次の frame から記録する。記録している間、app は遅くなる。
/// 記録するのはゲームのソースで、cs-lib と標準ライブラリの行は入らない (.tcsb で開いた app では入る)。
/// ソースの file は、その app の .csproj の directory からの path で書く。
static partial class Sys
{
    /// web で動いているか。
    public static partial bool IsWeb();

    /// 測った FPS (約 1 秒ごとの平均)。
    /// `--fixed-dt` の間は壁時計によらず、fixed dt の逆数 (小数第 3 位に丸め) を 1 秒分の frame を重ねてから返す。
    public static partial float ActualFps();

    /// lub が起動してからの秒。
    /// 呼ぶたびに整数の時計から作るので、足し合わせの誤差はたまらない (float の精度は、1 時間で 0.24 ms、1 日で 7.8 ms)。
    /// `--fixed-dt` の間は壁時計によらず、それまでに始まった frame の数 × fixed dt を返す (`Frame` に渡した dt の和。最初の frame の前は 0、frame の中はその frame を数える)。
    public static partial float Seconds();

    /// 前に呼んでから実行した行 ("file:line") を返し、記録を空にする。
    /// 順番は決まっていない。
    public static partial List<string> TakeTrace(AppRef app);

    /// `TakeTrace` と同じに、前に呼んでから実行した行を返し、記録を空にする。
    /// ただし、`InspectPin` で key に覚えた個体と同じ class の別の個体を this にして通っただけの行は返さない (別の class と static のメソッドの行は返す)。
    /// 覚える個体が替わった後は、替わってから実行した行だけを返す。
    /// key に覚えた個体が無ければ `TakeTrace` と同じ。
    public static partial List<string> TakeTraceFor(AppRef app, string key);

    /// 前に呼んでから代入した値を返し、記録を空にする。
    /// 1 frame に何度も通る代入は最後の値になる。
    /// 最後の `TakeTraceFor` が個体で選んでいる間は、代入も同じに選ぶ。
    /// 順番は決まっていない。
    public static partial List<TraceValue> TakeValues(AppRef app);

    /// 今の値の木の、path の節の子を返す。
    /// path は節の C# の書き方 (`game(Game).items[2]`、`Score.Best`、Dictionary の項目は ["key"])。空なら根で、子はゲームの object、続いてゲームのファイルにある、static を持つ class。
    /// 子のうち offset 番目から count 個を返す (子の数は親の節の Count)。path が辿れなければ空。
    public static partial List<InspectNode> Inspect(AppRef app, string path, int offset, int count);

    /// static から届く class の object を、一番短い path で 1 度ずつ返す。
    /// 深さは static field を 1 として maxDepth まで、List などの子は先頭の maxChildren 個まで辿る。
    public static partial List<InspectInstance> InspectInstances(AppRef app, int maxDepth, int maxChildren);

    /// path の節の object を key で弱く覚える (object の寿命は延ばさない)。
    /// path が辿れないか object でなければ、key の記憶を消す。
    public static partial void InspectPin(AppRef app, string key, string path);

    /// key で覚えた object がまだ回収されておらず、その Id が id か。
    public static partial bool InspectPinned(AppRef app, string key, string id);

    /// path の節の値を、text の値に書き換える (path は `Inspect` の Path)。
    /// 書けるのは、数、bool (true と false)、enum の名前、string (" で囲む。\\ と \" と \n が使える)、null。
    /// record struct、object、List、Dictionary そのものは書けない (その中の値を書く)。
    /// 書くのは呼んだ時で、app の次の frame はその値から動く。
    /// 書けたら null、書けなければ理由 (path が辿れない、書けない種類、text が値として読めない)。
    public static partial string? InspectSet(AppRef app, string path, string text);

    /// 行ごとの負荷 (`TakeProfile`)、GC の止まり (`TakeGcPauses`)、持ち越し (`TakeKept`)、pass ごとの GPU の時間 (`TakeGpuPasses`) を数え始める (true) か止める (false)。
    /// GPU の pass は、`tcs c` で作ったゲームと .NET でも数える。
    /// web では、行ごとの時間を数えない (0 のまま)。
    public static partial void ProfileLines(AppRef app, bool on);

    /// 前に呼んでから、行ごとに足した負荷を返し、0 に戻す。
    /// 順番は決まっていない。
    public static partial List<ProfileLine> TakeProfile(AppRef app);

    /// 前に呼んでから GC が止めた回を、古い順に返す (直近 64 回まで)。
    public static partial List<GcPause> TakeGcPauses(AppRef app);

    /// frame の境目をまたいで持ち越す物を、作った行と、それを持つ field ごとに返す。
    /// 数えるのは、前に呼んでからの frame で作られ、その frame が終わったときにゲームの状態から辿れた物。
    /// 順番は決まっていない。
    public static partial List<KeptObject> TakeKept(AppRef app);

    /// 前に呼んでから GPU が終えた frame の pass を、古い順に返す。
    /// GPU の時間は、その frame を GPU が終えた後 (多くの backend で 2 frame 後) に届く。
    /// `Gfx.BeginPass` で始めた pass を数え、frame の途中で数え始めたら、次の frame の pass から数える。
    public static partial List<GpuPass> TakeGpuPasses(AppRef app);
}

/// CPU の時間を区切りごとに測る (`--profile N` を付けたときに動く)。
/// 結果は N frame ごとと、終わるときにログに出る。
static partial class Profiler
{
    /// 区切りを始める。
    public static partial void BeginScope(string name);

    /// 区切りを終える。
    /// name は `BeginScope` に渡したもの。
    public static partial void EndScope(string name);
}

// ---------------------------------------------------------------- physics

// What the 2D and the 3D side share.

/// 物理の、当たる相手の選び方。
/// Category は自分の種類の bit、Mask は当たる相手の種類の bit。
/// 2 つの shape は、互いの Category が相手の Mask に入っていれば当たる。
/// Group が同じ 2 つは、正ならいつも当たり、負なら決して当たらない。0 なら Category と Mask で決まる。
/// 問い合わせ (`Raycast` など) に渡すときも、互いの Category が相手の Mask に入っている shape だけが返り、Group は使わない。
record struct CollisionFilter(long Category, long Mask, int Group = 0)
{
    /// 全部の種類。
    public const long All = -1;
    /// 種類 1 で、全部に当たる。
    public static readonly CollisionFilter Default = new CollisionFilter(1, -1);
}

/// 面の材質。
/// Friction は摩擦、Restitution は反発、MaterialId は event と混ぜ方の関数に届く番号。
record struct SurfaceMaterial(float Friction, float Restitution, int MaterialId);

/// 材質の値を混ぜる関数が受ける、片方の材質。
/// Value は、混ぜる値 (摩擦か反発)。
record struct MaterialValue(float Value, int MaterialId);

/// ばね。
/// Hertz は 1 秒に揺れる回数、DampingRatio は揺れの止まりやすさ (1 なら揺れずに止まる)。
record struct JointSpring(float Hertz, float DampingRatio);

/// joint が動ける範囲。
record struct JointLimit(float Lower, float Upper);

/// joint を動かす motor。
/// Speed は保つ速さ、MaxStrength は出せる力の上限 (滑る joint では力、回る joint では torque)。
record struct JointMotor(float Speed, float MaxStrength);

/// shape の、形のほかの性質。2D と 3D で同じ。
/// 形、Sensor、Filter、Version のどれかが変わると shape を作り直し、ほかは今の shape に当てる。
/// compound と、Materials のある mesh の面には、Friction、Restitution、MaterialId は使われない。
class ShapeOptions
{
    /// 変えると作り直す番号。
    public int Version = 0;
    /// 密度。
    public float Density = 1;
    /// 摩擦。
    public float Friction = 0.6f;
    /// 反発。
    public float Restitution = 0;
    /// event と問い合わせの結果に載る名前。
    public string Tag = "";
    /// 材質の名前。
    public string MaterialName = "";
    /// 材質の番号。
    public int MaterialId = 0;
    /// 当たる相手。
    public CollisionFilter Filter = new CollisionFilter(1, -1);
    /// ぶつからず、重なりだけを知る shape にする。
    public bool Sensor = false;
    /// 触れ始めと離れた event を出す。
    public bool ContactEvents = false;
    /// 強くぶつかった event を出す (強さの境は world の HitEventThreshold)。
    public bool HitEvents = false;
    /// sensor との重なりの event を出す。
    /// sensor と、入ってくる shape の両方に要る。
    public bool SensorEvents = false;
    /// `Step` の preSolve に渡す。
    public bool PreSolve = false;
}

/// `StepInfo` の結果で、前の `Step` がしたこと。
/// Steps は進めた固定刻みの数。
/// Alpha は次の刻みまでの割合で、前と今の姿勢を混ぜて描くときに使う。
/// Dropped は、MaxSteps を超えて捨てた時間があるか。
/// 残りは、その event の数。JointEvents は 3D だけ。
record struct StepInfo(int Steps, float Alpha, bool Dropped, int ContactBegins, int ContactEnds, int ContactHits,
    int SensorBegins, int SensorEnds, int BodyEvents, int JointEvents);

/// `Step` の中の時間 (秒)。
record struct PhysicsProfile(float Step, float Pairs, float Collide, float Solve, float SolverSetup, float Constraints,
    float PrepareConstraints, float IntegrateVelocities, float WarmStart, float SolveImpulses, float IntegratePositions,
    float RelaxImpulses, float Restitution, float StoreImpulses, float SplitIslands, float Transforms, float SensorHits,
    float JointEvents, float HitEvents, float Refit, float Bullets, float SleepIslands, float Sensors);

/// world の中の物の数。
record struct PhysicsCounters(int Bodies, int Shapes, int Contacts, int Joints, int Islands, int StackUsed,
    int StaticTreeHeight, int TreeHeight, int Bytes, int Tasks);

// ---------------------------------------------------------------- physics 2d

/// `Phys2d.World` で宣言した world。
/// どの ref も、宣言した frame の中で使う。
record struct WorldRef2d(int Id);

/// `Phys2d.Body` で宣言した body。
record struct BodyRef2d(int Id);

/// `Phys2d.Shape` で宣言した shape。
record struct ShapeRef2d(int Id);

/// `Phys2d.Chain` で宣言した chain。
record struct ChainRef2d(int Id);

/// `Phys2d.Joint` で宣言した joint。
record struct JointRef2d(int Id);

/// body の動き方。
/// Static は動かず、Kinematic は決めた速さで動いて押されず、Dynamic は力で動く。
enum Phys2dBodyType { Static = 0, Kinematic = 1, Dynamic = 2 }

/// shape の種類。
enum Phys2dShapeKind { Box = 1, Circle = 2, Capsule = 3, Segment = 4, Polygon = 5, ChainSegment = 6 }

/// joint の種類。
enum Phys2dJointType { Distance = 1, Filter = 2, Motor = 3, Prismatic = 4, Revolute = 5, Weld = 6, Wheel = 7 }

/// 接触と sensor の event の種類。
/// Hit は接触だけで、強くぶつかったとき。
enum Phys2dEventKind { Begin = 0, End = 1, Hit = 2 }

/// `Phys2d.World` のオプション。
/// Version を変えると、中の物ごと作り直す。
class WorldOptions2d
{
    public int Version = 0;
    public Vec2 Gravity = new Vec2(0, -9.8f);
    /// 1 刻みの秒。
    public float FixedDt = 1 / 60.0f;
    /// 1 刻みをさらに分ける数。
    public int Substeps = 4;
    /// 1 回の `Step` で進める刻みの上限。
    public int MaxSteps = 4;
    /// 止まった body を休ませる。
    public bool Sleep = true;
    /// 速い body が薄い static の shape をすり抜けないようにする。
    public bool Continuous = true;
    /// Hit の event を出す、ぶつかる速さ (m/s、0 以上)。
    public float HitEventThreshold = 1;
}

/// `Phys2d.Body` のオプション。
/// Position、Angle、Velocity、AngularVelocity、Awake は作るときの状態で、これか Version が変わると、その状態で作り直す。
/// ほかは今の body に当てる。
class BodyOptions2d
{
    /// 変えると作り直す番号 (やり直しに使う)。
    public int Version = 0;
    public Phys2dBodyType Type = Phys2dBodyType.Static;
    public Vec2 Position = new Vec2(0, 0);
    /// ラジアン。
    public float Angle = 0;
    public Vec2 Velocity = new Vec2(0, 0);
    /// rad/s。
    public float AngularVelocity = 0;
    /// false なら、休んだ状態で始まる。
    public bool Awake = true;
    /// 回らない。
    public bool FixedRotation = false;
    /// 速く動き、動く body もすり抜けない。
    public bool Bullet = false;
    /// false なら、world に無いのと同じになる。
    public bool Enabled = true;
    /// 止まったら休む。
    public bool Sleep = true;
    /// 休む速さ (m/s)。
    public float SleepThreshold = 0.05f;
    /// 重力に掛ける数。
    public float GravityScale = 1;
    /// 速度の減り方。
    public float LinearDamping = 0;
    /// 回る速さの減り方。
    public float AngularDamping = 0;
}

/// 箱。HalfSize は中心から辺まで。
class BoxShape2d
{
    public required Vec2 HalfSize;
    public Vec2 Center = new Vec2(0, 0);
    /// ラジアン。
    public float Angle = 0;
}

/// 円。
class CircleShape2d
{
    public required float Radius;
    public Vec2 Center = new Vec2(0, 0);
}

/// A から B までの線に太さを付けた形。
record struct CapsuleShape2d(Vec2 A, Vec2 B, float Radius);

/// A から B までの線。
record struct SegmentShape2d(Vec2 A, Vec2 B);

/// 凸多角形。
/// Points は 3 点から 8 点で、凸でない分は埋まる。
/// Radius は角の丸み。
record struct PolygonShape2d(List<Vec2> Points, float Radius);

/// 2D の shape の形。
/// 位置は body から見た座標で、問い合わせでは world の座標。
union Shape2d(BoxShape2d, CircleShape2d, CapsuleShape2d, SegmentShape2d, PolygonShape2d);

/// `Phys2d.Chain` のオプション。
/// Version、Loop、Filter が変わると作り直す。
/// 点の列と Materials は、作るときだけ読む。
class ChainOptions2d
{
    public int Version = 0;
    /// 最後の点と最初の点をつなぐ。
    public bool Loop = false;
    public float Friction = 0.6f;
    public float Restitution = 0;
    public int MaterialId = 0;
    /// 点ごとの材質。
    /// 空なら、全部が上の 3 つになる。
    public List<SurfaceMaterial> Materials = [];
    public string Tag = "";
    public string MaterialName = "";
    public CollisionFilter Filter = new CollisionFilter(1, -1);
    public bool SensorEvents = false;
}

/// 2 つの取り付け位置の間の長さを決める。
/// Spring は Length に寄せるばね、Limit は長さの範囲 (0 以上)、Motor は伸び縮みの速さ。
/// どれも無ければ、Length のままの棒になる。
class DistanceJoint2d
{
    public float Length = 1;
    public JointSpring? Spring = null;
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
}

/// つないだ 2 つの body を、互いに当たらなくするだけ。
record struct FilterJoint2d();

/// B を A に対して寄せる。
/// Velocity と AngularVelocity は B の A に対する保つ速さで、MaxForce と MaxTorque が出せる力の上限。
/// LinearSpring は B の取り付け位置を A の取り付け位置へ、AngularSpring は B の向きを RestAngle へ寄せるばねで、MaxSpringForce と MaxSpringTorque が上限。
/// 上限が 0 の分は効かない。
/// 点を掴んで引くには、kinematic の body を引く先へ動かし、その body とつなぐ。
class MotorJoint2d
{
    public Vec2 Velocity = new Vec2(0, 0);
    public float AngularVelocity = 0;
    public float MaxForce = 0;
    public float MaxTorque = 0;
    public JointSpring LinearSpring = new JointSpring(0, 0);
    public JointSpring AngularSpring = new JointSpring(0, 0);
    public float MaxSpringForce = 0;
    public float MaxSpringTorque = 0;
}

/// Axis に沿って滑る。
/// Axis は A から見た向き。
/// Spring は Target へ寄せるばね、Limit は動ける範囲。
class PrismaticJoint2d
{
    public Vec2 Axis = new Vec2(1, 0);
    public JointSpring? Spring = null;
    public float Target = 0;
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
}

/// 取り付け位置のまわりに回る。
/// 角度は RestAngle からのラジアン。
/// Spring は TargetAngle へ寄せるばね、Limit は回れる範囲。どの角度も -π から π。
class RevoluteJoint2d
{
    public JointSpring? Spring = null;
    public float TargetAngle = 0;
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
}

/// くっつける。
/// ばねを渡すと、その分だけ柔らかくなる。
class WeldJoint2d
{
    public JointSpring? LinearSpring = null;
    public JointSpring? AngularSpring = null;
}

/// 車輪。
/// B は Axis に沿って上下し、自由に回る。
/// Axis は A から見た、車輪が動く向き。
/// Spring はサスペンション、Limit は動ける範囲、Motor は車輪を回す。
class WheelJoint2d
{
    public Vec2 Axis = new Vec2(0, 1);
    public JointSpring? Spring = new JointSpring(1, 0.7f);
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
}

/// joint の種類と、種類ごとの値。
union JointKind2d(DistanceJoint2d, FilterJoint2d, MotorJoint2d, PrismaticJoint2d, RevoluteJoint2d, WeldJoint2d,
    WheelJoint2d);

/// `Phys2d.Joint` のオプション。
/// Kind の種類、2 つの body、取り付け位置、Axis、RestAngle、CollideConnected、Version のどれかが変わると作り直し、ほかは今の joint に当てる。
class JointOptions2d
{
    /// 変えると作り直す番号。
    public int Version = 0;
    public required BodyRef2d BodyA;
    public required BodyRef2d BodyB;
    /// A から見た取り付け位置。
    public Vec2 AnchorA = new Vec2(0, 0);
    /// B から見た取り付け位置。
    public Vec2 AnchorB = new Vec2(0, 0);
    /// 揃ったときの、A から見た B の角度 (ラジアン)。
    public float RestAngle = 0;
    /// つないだ 2 つの body も互いに当たる。
    public bool CollideConnected = false;
    public required JointKind2d Kind;
}

/// 四角の範囲。
record struct Bounds2d(Vec2 Min, Vec2 Max);

/// event と問い合わせが返す shape。
/// Body と Shape は宣言の key。Chain は、chain の区間ならその chain の key で、ほかは空。
/// 壊した shape の End の event でも key は入り、Valid が false になる。
record struct ShapeView2d(string Body, string Shape, string Chain, string Tag, string MaterialName, int MaterialId,
    bool Valid);

/// `Phys2d.ShapeInfo` の結果。
/// Bounds は、形より少し広い。
record struct ShapeInfo2d(ShapeView2d View, Phys2dShapeKind Kind, float Density, float Friction, float Restitution,
    CollisionFilter Filter, bool Sensor, bool ContactEvents, bool HitEvents, bool SensorEvents, bool PreSolve,
    Bounds2d Bounds);

/// `Phys2d.WorldInfo` の結果。
/// Accumulator は、まだ進めていない秒。
/// AwakeBodies は、休んでいない body の数。
record struct WorldInfo2d(Vec2 Gravity, float FixedDt, int Substeps, int MaxSteps, float Accumulator, int AwakeBodies);

/// body の今の状態。
record struct BodyState2d(Vec2 Position, float Angle, Vec2 Velocity, float AngularVelocity, bool Awake);

/// body の重さ。
/// Center は world の、LocalCenter は body から見た重心。
record struct MassData2d(float Mass, float Inertia, Vec2 Center, Vec2 LocalCenter);

/// 名前で見た joint。
/// A と B は body の key。
record struct JointView2d(string Joint, Phys2dJointType Type, string A, string B);

/// `Phys2d.JointInfo` の結果。
/// Force と Torque は joint が今出している力、LinearSeparation と AngularSeparation は joint のずれ。
/// 残りは、その種類の joint に無い値なら null。
record struct JointInfo2d(JointView2d View, Vec2 Force, float Torque, float LinearSeparation, float AngularSeparation,
    float? Angle, float? Translation, float? Speed, float? Length, float? MotorForce, float? MotorTorque);

/// 2 つの shape の接触。
/// Normal は A から B への向き。
/// Point と Separation は 1 つ目の点の値で、PointCount が 0 なら 0。
record struct Contact2d(ShapeView2d A, ShapeView2d B, Vec2 Normal, int PointCount, Vec2 Point, float Separation);

/// 接触の event。
/// Normal は A から B への向き。
/// ApproachSpeed は Hit のときのぶつかる速さで、ほかでは 0。
/// End では Point と Normal も 0。
record struct ContactEvent2d(ShapeView2d A, ShapeView2d B, Vec2 Point, Vec2 Normal, float ApproachSpeed);

/// sensor の event。
/// Visitor が、入ってきた shape。
record struct SensorEvent2d(ShapeView2d Sensor, ShapeView2d Visitor);

/// 動いた body。
/// FellAsleep は、この `Step` で休んだか。
record struct BodyEvent2d(string Body, Vec2 Position, float Angle, bool FellAsleep);

/// 線か形が当たった所。
/// Fraction は、動く向きのどこで当たったか (0 から 1)。
record struct RayHit2d(ShapeView2d Shape, Vec2 Point, Vec2 Normal, float Fraction);

/// `Phys2d.CollideMover` が触れた面。
/// Point は面の上の点、Normal は面の外の向き。
/// Depth は、capsule が面にどれだけ入っているか。Normal の向きにこれだけ動けば離れる。
record struct MoverPlane2d(ShapeView2d Shape, Vec2 Point, Vec2 Normal, float Depth);

/// `Phys2d.Debug` に出すもの。
class DebugOptions2d
{
    public bool Shapes = true;
    public bool Joints = false;
    public bool JointExtras = false;
    public bool Bounds = false;
    public bool Mass = false;
    public bool Contacts = false;
    public bool GraphColors = false;
    public bool ContactNormals = false;
    public bool ContactForces = false;
    public bool FrictionForces = false;
    public bool Islands = false;
    /// 出す範囲。
    /// null なら全部。
    public Bounds2d? Area = null;
}

record struct DebugSegment2d(Vec2 A, Vec2 B, Color Color);
record struct DebugCircle2d(Vec2 Center, float Radius, Color Color);
record struct DebugCapsule2d(Vec2 A, Vec2 B, float Radius, Color Color);
record struct DebugPolygon2d(List<Vec2> Points, bool Solid, Color Color);
/// Size は px。
record struct DebugPoint2d(Vec2 Position, float Size, Color Color);

/// `Phys2d.Debug` の結果。
record struct DebugShapes2d(List<DebugSegment2d> Segments, List<DebugCircle2d> Circles, List<DebugCapsule2d> Capsules,
    List<DebugPolygon2d> Polygons, List<DebugPoint2d> Points);

/// 2D の物理 (Box2D)。
/// 長さはメートル、角度はラジアン、y は上向き。
/// 毎 frame、`World`、`Begin`、`Body`、`Shape`、`Joint` の順に宣言し、`Step` で進める。
/// 宣言の値には、変わると物を作り直すものと、今の物に当てるものがあり、それぞれのオプションに書いてある。
/// 作り直すと接触や休みの状態は引き継がれない。
/// 宣言されなかった物は、次の `Step` で消える。
/// 力や速度を変える関数は、次の `Step` の始めに効く。
static partial class Phys2d
{
    /// world を宣言する。
    public static partial WorldRef2d World(string key, WorldOptions2d options);

    /// その frame の宣言を始める。
    /// prune が false なら、この frame に宣言しなかった物を消さない。
    /// 残る body には、宣言し直さなくても shape や joint を付けられる。
    public static partial void Begin(WorldRef2d world, bool prune = true);

    /// body を宣言する。
    public static partial BodyRef2d Body(WorldRef2d world, string key, BodyOptions2d options);

    /// body に shape を付ける。毎 frame、body の後に宣言する。
    public static partial void Shape(BodyRef2d body, string key, Shape2d form, ShapeOptions options);

    /// body に、点をつないだ片面の線を付ける。毎 frame、body の後に宣言する。
    /// 点は 4 つ以上で、進む向きの右側が表になる。
    public static partial void Chain(BodyRef2d body, string key, List<Vec2> points, ChainOptions2d options);

    /// 2 つの body をつなぐ。
    /// body を作り直すとその joint も消えるので、毎 frame、両方の body の後に宣言する。
    public static partial void Joint(WorldRef2d world, string key, JointOptions2d options);

    /// 時間を dt 秒進める。
    /// 溜まった時間が FixedDt を超えた回数だけ刻みを進める。
    /// filter は、当たりそうな 2 つの shape を当てるか。
    /// preSolve は、PreSolve を付けた shape の接触を、この刻みで効かせるか。
    /// friction と restitution は、2 つの材質の値を混ぜる。渡さなければ、摩擦は積の平方根、反発は大きいほう。
    /// どちらかを渡すと、動いていない物の接触も刻みごとに求め直すので、遅くなる。
    /// どの関数も `Step` の間だけ呼ばれ、中で `Phys2d` は呼べない。
    public static partial void Step(WorldRef2d world, float dt,
        Func<ShapeView2d, ShapeView2d, bool>? filter = null,
        Func<Contact2d, bool>? preSolve = null,
        Func<MaterialValue, MaterialValue, float>? friction = null,
        Func<MaterialValue, MaterialValue, float>? restitution = null);

    /// key の body。無ければ null。
    public static partial BodyRef2d? FindBody(WorldRef2d world, string key);

    /// key の shape。無ければ null。
    public static partial ShapeRef2d? FindShape(BodyRef2d body, string key);

    /// key の chain。無ければ null。
    public static partial ChainRef2d? FindChain(BodyRef2d body, string key);

    /// key の joint。無ければ null。
    public static partial JointRef2d? FindJoint(WorldRef2d world, string key);

    /// body の今の状態。
    public static partial BodyState2d BodyState(BodyRef2d body);

    /// body の重さ。
    public static partial MassData2d Mass(BodyRef2d body);

    /// body から見た点の、world の位置。
    public static partial Vec2 WorldPoint(BodyRef2d body, Vec2 point);

    /// world の点の、body から見た位置。
    public static partial Vec2 LocalPoint(BodyRef2d body, Vec2 point);

    /// body に付いた world の点の速度。
    public static partial Vec2 VelocityAt(BodyRef2d body, Vec2 point);

    /// body の shape。
    public static partial List<ShapeView2d> BodyShapes(BodyRef2d body);

    /// body の joint。
    public static partial List<JointView2d> BodyJoints(BodyRef2d body);

    /// body が今触れている接触。
    public static partial List<Contact2d> BodyContacts(BodyRef2d body);

    /// chain の区間。
    public static partial List<ShapeView2d> ChainSegments(ChainRef2d chain);

    /// joint の今の値。
    public static partial JointInfo2d JointInfo(JointRef2d joint);

    /// shape の今の値。
    public static partial ShapeInfo2d ShapeInfo(ShapeRef2d shape);

    /// 点が shape の中にあるか。
    public static partial bool ShapeTestPoint(ShapeRef2d shape, Vec2 point);

    /// shape の上で、点に一番近い所。
    public static partial Vec2 ShapeClosestPoint(ShapeRef2d shape, Vec2 point);

    /// 1 つの shape だけに線を飛ばす。
    /// 当たらなければ null。
    public static partial RayHit2d? ShapeRaycast(ShapeRef2d shape, Vec2 from, Vec2 translation);

    /// world の今の値。
    public static partial WorldInfo2d WorldInfo(WorldRef2d world);

    /// 前の `Step` がしたこと。
    /// まだ `Step` していなければ、どの値も 0。
    public static partial StepInfo StepInfo(WorldRef2d world);

    /// 前の `Step` で起きた接触の event。
    /// Begin と End は ContactEvents、Hit は HitEvents を付けた shape だけ。
    public static partial List<ContactEvent2d> Contacts(WorldRef2d world, Phys2dEventKind kind);

    /// 前の `Step` で起きた sensor の event。
    /// kind は Begin か End。
    public static partial List<SensorEvent2d> Sensors(WorldRef2d world, Phys2dEventKind kind);

    /// 前の `Step` で動いた body。
    public static partial List<BodyEvent2d> BodyEvents(WorldRef2d world);

    /// from から translation だけ線を飛ばし、一番近い所を返す。
    /// 当たらなければ null。
    public static partial RayHit2d? Raycast(WorldRef2d world, Vec2 from, Vec2 translation, CollisionFilter filter);

    /// 線が当たる所を全部、近い順に返す。
    public static partial List<RayHit2d> RaycastAll(WorldRef2d world, Vec2 from, Vec2 translation,
        CollisionFilter filter);

    /// form を translation だけ動かし、最初に当たる所を返す。
    /// 当たらなければ null。
    public static partial RayHit2d? ShapeCast(WorldRef2d world, Shape2d form, Vec2 translation, CollisionFilter filter);

    /// form を動かして当たる所を全部、近い順に返す。
    public static partial List<RayHit2d> ShapeCastAll(WorldRef2d world, Shape2d form, Vec2 translation,
        CollisionFilter filter);

    /// 範囲に重なる shape。
    /// shape を囲む四角で調べるので、少し広く返る。
    public static partial List<ShapeView2d> OverlapBounds(WorldRef2d world, Bounds2d bounds, CollisionFilter filter);

    /// 歩く人のような capsule を translation だけ動かし、進める割合を返す (1 なら全部)。
    /// Radius は 0.011 より大きくする。
    public static partial float CastMover(WorldRef2d world, CapsuleShape2d mover, Vec2 translation,
        CollisionFilter filter);

    /// capsule が触れている面。
    /// Radius は 0.011 より大きくする。
    public static partial List<MoverPlane2d> CollideMover(WorldRef2d world, CapsuleShape2d mover,
        CollisionFilter filter);

    /// まわりの body を吹き飛ばす。
    /// radius の中は全部の、そこから falloff までは弱くなる力を受ける。
    /// mask は受ける種類の bit。
    public static partial void Explode(WorldRef2d world, Vec2 position, float radius, float falloff,
        float impulsePerLength, long mask = CollisionFilter.All);

    /// world の様子を描くための線と形。
    public static partial DebugShapes2d Debug(WorldRef2d world, DebugOptions2d options);

    /// 前の `Step` の中の時間。
    public static partial PhysicsProfile Profile(WorldRef2d world);

    /// world の中の物の数。
    public static partial PhysicsCounters Counters(WorldRef2d world);

    /// 次の `Step` に渡す dt の間、重心に力をかける。
    /// かけ続けるには毎 frame 呼ぶ。
    /// wake が false なら、休んでいる body は起こさず、力もかからない。
    public static partial void AddForce(BodyRef2d body, Vec2 force, bool wake = true);

    /// 次の `Step` に渡す dt の間、world の点に力をかける。
    public static partial void AddForceAt(BodyRef2d body, Vec2 force, Vec2 point, bool wake = true);

    /// 重心を突く。速度がすぐに変わる。
    public static partial void AddImpulse(BodyRef2d body, Vec2 impulse, bool wake = true);

    /// world の点を突く。
    public static partial void AddImpulseAt(BodyRef2d body, Vec2 impulse, Vec2 point, bool wake = true);

    /// 次の `Step` に渡す dt の間、回す力をかける。
    public static partial void AddTorque(BodyRef2d body, float torque, bool wake = true);

    /// 回る速さをすぐに変える。
    public static partial void AddAngularImpulse(BodyRef2d body, float impulse, bool wake = true);

    /// 速度を決める。
    /// wake が false なら、休んでいる body には何もしない。
    public static partial void SetVelocity(BodyRef2d body, Vec2 velocity, float angularVelocity, bool wake = true);

    /// 途中を通らずに動かす。
    public static partial void Teleport(BodyRef2d body, Vec2 position, float angle, bool wake = true);

    /// kinematic の body を、seconds 秒後に着く速さにする。
    public static partial void SetTarget(BodyRef2d body, Vec2 position, float angle, float seconds, bool wake = true);

    /// 重さを決める。
    /// center は body から見た重心。
    /// shape が変わると、shape から求めた値に戻る。
    public static partial void SetMass(BodyRef2d body, float mass, float inertia, Vec2 center, bool wake = true);
}

// ---------------------------------------------------------------- physics 3d

/// `Phys3d.World` で宣言した world。
/// どの ref も、宣言した frame の中で使う。
record struct WorldRef3d(int Id);

/// `Phys3d.Body` で宣言した body。
record struct BodyRef3d(int Id);

/// `Phys3d.Shape` で宣言した shape。
record struct ShapeRef3d(int Id);

/// `Phys3d.Joint` で宣言した joint。
record struct JointRef3d(int Id);

/// body の動き方。
/// Static は動かず、Kinematic は決めた速さで動いて押されず、Dynamic は力で動く。
enum Phys3dBodyType { Static = 0, Kinematic = 1, Dynamic = 2 }

/// shape の種類。
enum Phys3dShapeKind
{
    Sphere = 1, Box = 2, Capsule = 3, Cylinder = 4, Cone = 5, Hull = 6, Mesh = 7, HeightField = 8, Compound = 9,
}

/// joint の種類。
enum Phys3dJointType
{
    Distance = 1, Filter = 2, Motor = 3, Parallel = 4, Prismatic = 5, Revolute = 6, Spherical = 7, Weld = 8, Wheel = 9,
    MotionLock = 10,
}

/// 接触と sensor の event の種類。
/// Hit は接触だけで、強くぶつかったとき。
enum Phys3dEventKind { Begin = 0, End = 1, Hit = 2 }

/// `Phys3d.World` のオプション。
/// Version を変えると、中の物ごと作り直す。
class WorldOptions3d
{
    public int Version = 0;
    public Vec3 Gravity = new Vec3(0, -9.8f, 0);
    /// 1 刻みの秒。
    public float FixedDt = 1 / 60.0f;
    /// 1 刻みをさらに分ける数。
    public int Substeps = 4;
    /// 1 回の `Step` で進める刻みの上限。
    public int MaxSteps = 4;
    /// 止まった body を休ませる。
    public bool Sleep = true;
    /// 速い body が薄い static の shape をすり抜けないようにする。
    public bool Continuous = true;
    /// Hit の event を出す、ぶつかる速さ (m/s、0 以上)。
    public float HitEventThreshold = 1;
}

/// `Phys3d.Body` のオプション。
/// Position、Rotation、Velocity、AngularVelocity、Awake は作るときの状態で、これか Version が変わると、その状態で作り直す。
/// ほかは今の body に当てる。
class BodyOptions3d
{
    /// 変えると作り直す番号 (やり直しに使う)。
    public int Version = 0;
    public Phys3dBodyType Type = Phys3dBodyType.Static;
    public Vec3 Position = new Vec3(0, 0, 0);
    public Quat Rotation = new Quat(0, 0, 0, 1);
    public Vec3 Velocity = new Vec3(0, 0, 0);
    /// 軸の向きに、rad/s の長さ。
    public Vec3 AngularVelocity = new Vec3(0, 0, 0);
    /// false なら、休んだ状態で始まる。
    public bool Awake = true;
    /// 回らない。
    /// 動く向きを止める、1 つの軸のまわりだけ回す、には `MotionLockJoint3d` を使う。
    public bool FixedRotation = false;
    /// 速く動き、動く body もすり抜けない。
    public bool Bullet = false;
    /// false なら、world に無いのと同じになる。
    public bool Enabled = true;
    /// 止まったら休む。
    public bool Sleep = true;
    /// 休む速さ (m/s)。
    public float SleepThreshold = 0.05f;
    /// 重力に掛ける数。
    public float GravityScale = 1;
    /// 速度の減り方。
    public float LinearDamping = 0;
    /// 回る速さの減り方。
    public float AngularDamping = 0;
}

/// 球。
class SphereShape3d
{
    public required float Radius;
    public Vec3 Center = new Vec3(0, 0, 0);
}

/// 箱。HalfSize は中心から面まで。
class BoxShape3d
{
    public required Vec3 HalfSize;
    public Vec3 Center = new Vec3(0, 0, 0);
    public Quat Rotation = new Quat(0, 0, 0, 1);
}

/// A から B までの線に太さを付けた形。
record struct CapsuleShape3d(Vec3 A, Vec3 B, float Radius);

/// 円柱。軸は y。
class CylinderShape3d
{
    public required float Height;
    public required float Radius;
    /// 中心の高さ。
    public float CenterY = 0;
    /// まわりの面の数 (4 から 32)。
    public int Sides = 16;
}

/// 円錐か、上を切った円錐。軸は y で、底が y = 0 にある。
class ConeShape3d
{
    public required float Height;
    public required float BottomRadius;
    public float TopRadius = 0;
    /// まわりの面の数 (4 から 32)。
    public int Sides = 16;
}

/// 点を包む凸の形。
/// 点は 4 つ以上で、`ShapeOptions` の Version が変わったときだけ読む。
class HullShape3d
{
    public required List<Vec3> Points;
    /// 形の頂点の数の上限 (4 から 128)。点が多ければ、これに収まる近い形にする。
    public int MaxVertices = 128;
}

/// 三角形の mesh。
/// Indices は 3 つで 1 つの三角形。
/// 列は `ShapeOptions` の Version が変わったときだけ読む。
class MeshShape3d
{
    public required List<Vec3> Positions;
    public required List<int> Indices;
    public Vec3 Scale = new Vec3(1, 1, 1);
    /// WeldTolerance より近い頂点を 1 つにする。
    public bool WeldVertices = false;
    public float WeldTolerance = 0;
    /// 木を中央で分けて、早く作る。
    public bool MedianSplit = false;
    /// 三角形の境目に引っ掛からないように、つながる辺を探す。
    public bool IdentifyEdges = true;
    /// 三角形の材質。
    /// 空なら、全部が `ShapeOptions` の材質になる。
    public List<SurfaceMaterial> Materials = [];
    /// 三角形ごとの、Materials の番号。
    public List<int> MaterialIndices = [];
}

/// 高さの格子の地面。
/// Heights は XCount × ZCount 個で、x の向きに先に並ぶ。
/// Scale は 1 目の幅、高さに掛ける数、1 目の奥行き。
/// 列は `ShapeOptions` の Version が変わったときだけ読む。
/// static の body だけに付けられる。
class HeightFieldShape3d
{
    public required List<float> Heights;
    public required int XCount;
    public required int ZCount;
    public Vec3 Scale = new Vec3(1, 1, 1);
    /// 面を下に向ける。天井に使う。
    public bool ClockwiseWinding = false;
}

/// 凸で、向きと位置を持てる形。
/// 問い合わせでは、位置は world の座標。
union SolidShape3d(SphereShape3d, BoxShape3d, CapsuleShape3d);

/// `CompoundShape3d` の 1 つ。
record struct CompoundPart3d(SolidShape3d Form, SurfaceMaterial Material);

/// たくさんの形を 1 つにしたもの。
/// static の body だけに付けられる。
/// Parts は `ShapeOptions` の Version が変わったときだけ読む。
record struct CompoundShape3d(List<CompoundPart3d> Parts);

/// 3D の shape の形。
/// 位置は body から見た座標。
union Shape3d(SphereShape3d, BoxShape3d, CapsuleShape3d, CylinderShape3d, ConeShape3d, HullShape3d, MeshShape3d,
    HeightFieldShape3d, CompoundShape3d);

/// 2 つの取り付け位置の間の長さを決める。
/// Spring は Length に寄せるばね、Limit は長さの範囲 (0 以上)、Motor は伸び縮みの速さ。
/// どれも無ければ、Length のままの棒になる。
class DistanceJoint3d
{
    public float Length = 1;
    public JointSpring? Spring = null;
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
}

/// つないだ 2 つの body を、互いに当たらなくするだけ。
record struct FilterJoint3d();

/// B を A に対して寄せる。
/// Velocity と AngularVelocity は B の A に対する保つ速さで、MaxForce と MaxTorque が出せる力の上限。
/// LinearSpring は B の取り付け位置を A の取り付け位置へ、AngularSpring は B の向きを RestRotation へ寄せるばねで、MaxSpringForce と MaxSpringTorque が上限。
/// 2 つの速さは world の軸での値。
/// 上限が 0 の分は効かない。
class MotorJoint3d
{
    public Vec3 Velocity = new Vec3(0, 0, 0);
    public Vec3 AngularVelocity = new Vec3(0, 0, 0);
    public float MaxForce = 0;
    public float MaxTorque = 0;
    public JointSpring LinearSpring = new JointSpring(0, 0);
    public JointSpring AngularSpring = new JointSpring(0, 0);
    public float MaxSpringForce = 0;
    public float MaxSpringTorque = 0;
}

/// B の Axis を A の Axis と平行に保つばね。
class ParallelJoint3d
{
    /// A から見た向き。
    public Vec3 Axis = new Vec3(0, 0, 1);
    public JointSpring Spring = new JointSpring(1, 1);
    public float MaxTorque = float.MaxValue;
}

/// Axis に沿って滑る。
/// Spring は Target へ寄せるばね、Limit は動ける範囲。
class PrismaticJoint3d
{
    /// A から見た向き。
    public Vec3 Axis = new Vec3(1, 0, 0);
    public JointSpring? Spring = null;
    public float Target = 0;
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
}

/// Axis のまわりに回る。
/// 角度は RestRotation からのラジアン。
/// Spring は TargetAngle へ寄せるばね、Limit は回れる範囲。どの角度も -π から π。
class RevoluteJoint3d
{
    /// A から見た向き。
    public Vec3 Axis = new Vec3(0, 0, 1);
    public JointSpring? Spring = null;
    public float TargetAngle = 0;
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
}

/// 取り付け位置のまわりに、どの向きにも回る。
/// Spring は TargetRotation へ寄せるばね。
class SphericalJoint3d
{
    /// 円錐とねじりの範囲を決める軸。A から見た向き。
    public Vec3 Axis = new Vec3(0, 0, 1);
    public JointSpring? Spring = null;
    /// A から見た B の向き。
    public Quat TargetRotation = new Quat(0, 0, 0, 1);
    /// 軸が傾ける角度の上限 (ラジアン)。
    /// null なら、いくらでも傾く。
    public float? ConeLimit = null;
    /// 軸のまわりにねじれる範囲 (ラジアン、-π から π)。
    public JointLimit? TwistLimit = null;
    /// 保つ回る速さ。A から見た軸での値。
    public Vec3 MotorVelocity = new Vec3(0, 0, 0);
    /// motor が出せる torque の上限。0 なら motor は無い。
    public float MotorMaxTorque = 0;
}

/// くっつける。
/// ばねを渡すと、その分だけ柔らかくなる。
class WeldJoint3d
{
    public JointSpring? LinearSpring = null;
    public JointSpring? AngularSpring = null;
}

/// 車輪のハンドル。
/// Angle へ Spring で向け、MaxTorque が上限。
record struct WheelSteering(float Angle, JointSpring Spring, float MaxTorque);

/// 車輪。
/// B は Axis に沿って上下し、SpinAxis のまわりに回る。
/// Spring はサスペンション、Limit は動ける範囲、Motor は車輪を回す。
class WheelJoint3d
{
    /// 車輪が上下する向き。A から見た向き。
    public Vec3 Axis = new Vec3(0, 1, 0);
    /// 車軸。A から見た向き。
    public Vec3 SpinAxis = new Vec3(0, 0, 1);
    public JointSpring? Spring = new JointSpring(1, 0.7f);
    public JointLimit? Limit = null;
    public JointMotor? Motor = null;
    /// null なら、ハンドルは切れない。
    public WheelSteering? Steering = null;
    /// ハンドルが切れる範囲 (ラジアン)。
    public JointLimit? SteeringLimit = null;
}

/// B の動きを、Rotation の軸に沿って止める。
/// LinearX、LinearY、LinearZ は、B の取り付け位置がその軸の向きに動くのを止める (1 つで面の上、2 つで線の上、3 つで点)。
/// AngularXY は、B の z 軸を A の z 軸と平行に保つ (z 軸のまわりには回れる)。
/// LinearZ と AngularXY で、xy 平面の上の 2D の動きになる。
/// world に対して止めるには、A を static の body にする。
class MotionLockJoint3d
{
    /// 軸の向き。A から見た回転。
    public Quat Rotation = new Quat(0, 0, 0, 1);
    public bool LinearX = false;
    public bool LinearY = false;
    public bool LinearZ = false;
    public bool AngularXY = false;
}

/// joint の種類と、種類ごとの値。
union JointKind3d(DistanceJoint3d, FilterJoint3d, MotorJoint3d, ParallelJoint3d, PrismaticJoint3d, RevoluteJoint3d,
    SphericalJoint3d, WeldJoint3d, WheelJoint3d, MotionLockJoint3d);

/// `Phys3d.Joint` のオプション。
/// Kind の種類、2 つの body、取り付け位置、軸、RestRotation、CollideConnected、Version のどれかが変わると作り直し、ほかは今の joint に当てる。
class JointOptions3d
{
    /// 変えると作り直す番号。
    public int Version = 0;
    public required BodyRef3d BodyA;
    public required BodyRef3d BodyB;
    /// A から見た取り付け位置。
    public Vec3 AnchorA = new Vec3(0, 0, 0);
    /// B から見た取り付け位置。
    public Vec3 AnchorB = new Vec3(0, 0, 0);
    /// 揃ったときの、A から見た B の回転。
    public Quat RestRotation = new Quat(0, 0, 0, 1);
    /// つないだ 2 つの body も互いに当たる。
    public bool CollideConnected = false;
    /// joint を保つ硬さ。
    public JointSpring Constraint = new JointSpring(60, 2);
    /// 力がこれを超えたら `JointEvents` に出る。
    public float ForceThreshold = float.MaxValue;
    /// torque がこれを超えたら `JointEvents` に出る。
    public float TorqueThreshold = float.MaxValue;
    public required JointKind3d Kind;
}

/// 箱の範囲。
record struct Bounds3d(Vec3 Min, Vec3 Max);

/// event と問い合わせが返す shape。
/// Body と Shape は宣言の key。
/// 壊した shape の End の event でも key は入り、Valid が false になる。
record struct ShapeView3d(string Body, string Shape, string Tag, string MaterialName, int MaterialId, bool Valid);

/// `Phys3d.ShapeInfo` の結果。
/// Bounds は、形より少し広い。
record struct ShapeInfo3d(ShapeView3d View, Phys3dShapeKind Kind, float Density, float Friction, float Restitution,
    CollisionFilter Filter, bool Sensor, bool ContactEvents, bool HitEvents, bool SensorEvents, bool PreSolve,
    Bounds3d Bounds);

/// `Phys3d.WorldInfo` の結果。
/// Accumulator は、まだ進めていない秒。
/// AwakeBodies は、休んでいない body の数。
record struct WorldInfo3d(Vec3 Gravity, float FixedDt, int Substeps, int MaxSteps, float Accumulator, int AwakeBodies);

/// body の今の状態。
record struct BodyState3d(Vec3 Position, Quat Rotation, Vec3 Velocity, Vec3 AngularVelocity, bool Awake);

/// 回りにくさ。対称な行列の 6 つの値。
record struct Inertia3d(float Xx, float Yy, float Zz, float Xy, float Xz, float Yz);

/// body の重さ。
/// Center は world の、LocalCenter は body から見た重心。
record struct MassData3d(float Mass, Inertia3d Inertia, Vec3 Center, Vec3 LocalCenter);

/// 名前で見た joint。
/// A と B は body の key。
record struct JointView3d(string Joint, Phys3dJointType Type, string A, string B);

/// `Phys3d.JointInfo` の結果。
/// Force と Torque は joint が今出している力、LinearSeparation と AngularSeparation は joint のずれ。
/// 残りは、その種類の joint に無い値なら null。
/// MotorTorqueVector は spherical の motor の torque。
record struct JointInfo3d(JointView3d View, Vec3 Force, Vec3 Torque, float LinearSeparation, float AngularSeparation,
    float? Angle, float? Translation, float? Speed, float? Length, float? MotorForce, float? MotorTorque,
    Vec3? MotorTorqueVector);

/// 2 つの shape の接触。
/// Normal は A から B への向き。
/// Point と Separation は 1 つ目の点の値で、PointCount が 0 なら 0。
record struct Contact3d(ShapeView3d A, ShapeView3d B, Vec3 Normal, int PointCount, Vec3 Point, float Separation);

/// 接触の event。
/// Normal は A から B への向き。
/// ApproachSpeed は Hit のときのぶつかる速さで、ほかでは 0。
/// End では Point と Normal も 0。
record struct ContactEvent3d(ShapeView3d A, ShapeView3d B, Vec3 Point, Vec3 Normal, float ApproachSpeed);

/// sensor の event。
/// Visitor が、入ってきた shape。
record struct SensorEvent3d(ShapeView3d Sensor, ShapeView3d Visitor);

/// 動いた body。
/// FellAsleep は、この `Step` で休んだか。
record struct BodyEvent3d(string Body, Vec3 Position, Quat Rotation, bool FellAsleep);

/// 線か形が当たった所。
/// Fraction は、動く向きのどこで当たったか (0 から 1)。
/// MaterialId は当たった面の材質。
/// Triangle は mesh と height field の三角形の番号、Child は compound の何番目かで、ほかでは 0。
/// height field では 2 * (z の番目 * (XCount - 1) + x の番目) と、その次の番号が、1 つの目の 2 枚の三角形になる。
record struct RayHit3d(ShapeView3d Shape, Vec3 Point, Vec3 Normal, float Fraction, int MaterialId, int Triangle,
    int Child);

/// `Phys3d.CollideMover` が触れた面。
/// Point は面の上の点、Normal は面の外の向き。
/// Depth は、capsule が面にどれだけ入っているか。Normal の向きにこれだけ動けば離れる。
record struct MoverPlane3d(ShapeView3d Shape, Vec3 Point, Vec3 Normal, float Depth);

/// 3D の物理 (Box3D)。
/// 長さはメートル、角度はラジアン。
/// 毎 frame、`World`、`Begin`、`Body`、`Shape`、`Joint` の順に宣言し、`Step` で進める。
/// 宣言の値には、変わると物を作り直すものと、今の物に当てるものがあり、それぞれのオプションに書いてある。
/// 作り直すと接触や休みの状態は引き継がれない。
/// 宣言されなかった物は、次の `Step` で消える。
/// 力や速度を変える関数は、次の `Step` の始めに効く。
static partial class Phys3d
{
    /// world を宣言する。
    public static partial WorldRef3d World(string key, WorldOptions3d options);

    /// その frame の宣言を始める。
    /// prune が false なら、この frame に宣言しなかった物を消さない。
    /// 残る body には、宣言し直さなくても shape や joint を付けられる。
    public static partial void Begin(WorldRef3d world, bool prune = true);

    /// body を宣言する。
    public static partial BodyRef3d Body(WorldRef3d world, string key, BodyOptions3d options);

    /// body に shape を付ける。毎 frame、body の後に宣言する。
    public static partial void Shape(BodyRef3d body, string key, Shape3d form, ShapeOptions options);

    /// 2 つの body をつなぐ。
    /// body を作り直すとその joint も消えるので、毎 frame、両方の body の後に宣言する。
    public static partial void Joint(WorldRef3d world, string key, JointOptions3d options);

    /// 時間を dt 秒進める。
    /// 溜まった時間が FixedDt を超えた回数だけ刻みを進める。
    /// filter は、当たりそうな 2 つの shape を当てるか。
    /// preSolve は、PreSolve を付けた shape の接触を、この刻みで効かせるか。
    /// 片方が三角形の mesh、地形、複合の shape なら聞かれず、いつも効く。
    /// friction と restitution は、2 つの材質の値を混ぜる。渡さなければ、摩擦は積の平方根、反発は大きいほう。
    /// preSolve、friction、restitution のどれかを渡すと、動いていない物の接触も刻みごとに求め直すので、遅くなる。
    /// どの関数も `Step` の間だけ呼ばれ、中で `Phys3d` は呼べない。
    public static partial void Step(WorldRef3d world, float dt,
        Func<ShapeView3d, ShapeView3d, bool>? filter = null,
        Func<Contact3d, bool>? preSolve = null,
        Func<MaterialValue, MaterialValue, float>? friction = null,
        Func<MaterialValue, MaterialValue, float>? restitution = null);

    /// key の body。無ければ null。
    public static partial BodyRef3d? FindBody(WorldRef3d world, string key);

    /// key の shape。無ければ null。
    public static partial ShapeRef3d? FindShape(BodyRef3d body, string key);

    /// key の joint。無ければ null。
    public static partial JointRef3d? FindJoint(WorldRef3d world, string key);

    /// body の今の状態。
    public static partial BodyState3d BodyState(BodyRef3d body);

    /// body の重さ。
    public static partial MassData3d Mass(BodyRef3d body);

    /// body から見た点の、world の位置。
    public static partial Vec3 WorldPoint(BodyRef3d body, Vec3 point);

    /// world の点の、body から見た位置。
    public static partial Vec3 LocalPoint(BodyRef3d body, Vec3 point);

    /// body に付いた world の点の速度。
    public static partial Vec3 VelocityAt(BodyRef3d body, Vec3 point);

    /// body の shape。
    public static partial List<ShapeView3d> BodyShapes(BodyRef3d body);

    /// body の joint。
    public static partial List<JointView3d> BodyJoints(BodyRef3d body);

    /// body が今触れている接触。
    public static partial List<Contact3d> BodyContacts(BodyRef3d body);

    /// joint の今の値。
    public static partial JointInfo3d JointInfo(JointRef3d joint);

    /// shape の今の値。
    public static partial ShapeInfo3d ShapeInfo(ShapeRef3d shape);

    /// shape の上で、点に一番近い所。
    /// 凸の形だけで、mesh、height field、compound では error。
    public static partial Vec3 ShapeClosestPoint(ShapeRef3d shape, Vec3 point);

    /// 1 つの shape だけに線を飛ばす。
    /// 当たらなければ null。
    public static partial RayHit3d? ShapeRaycast(ShapeRef3d shape, Vec3 from, Vec3 translation);

    /// world の今の値。
    public static partial WorldInfo3d WorldInfo(WorldRef3d world);

    /// 前の `Step` がしたこと。
    /// まだ `Step` していなければ、どの値も 0。
    public static partial StepInfo StepInfo(WorldRef3d world);

    /// 前の `Step` で起きた接触の event。
    /// Begin と End は ContactEvents、Hit は HitEvents を付けた shape だけ。
    public static partial List<ContactEvent3d> Contacts(WorldRef3d world, Phys3dEventKind kind);

    /// 前の `Step` で起きた sensor の event。
    /// kind は Begin か End。
    public static partial List<SensorEvent3d> Sensors(WorldRef3d world, Phys3dEventKind kind);

    /// 前の `Step` で動いた body。
    public static partial List<BodyEvent3d> BodyEvents(WorldRef3d world);

    /// 前の `Step` で、力か torque が境を超えた joint。
    public static partial List<JointView3d> JointEvents(WorldRef3d world);

    /// from から translation だけ線を飛ばし、一番近い所を返す。
    /// 当たらなければ null。
    public static partial RayHit3d? Raycast(WorldRef3d world, Vec3 from, Vec3 translation, CollisionFilter filter);

    /// 線が当たる所を全部、近い順に返す。
    public static partial List<RayHit3d> RaycastAll(WorldRef3d world, Vec3 from, Vec3 translation,
        CollisionFilter filter);

    /// form を translation だけ動かし、最初に当たる所を返す。
    /// 当たらなければ null。
    public static partial RayHit3d? ShapeCast(WorldRef3d world, SolidShape3d form, Vec3 translation,
        CollisionFilter filter);

    /// form を動かして当たる所を全部、近い順に返す。
    public static partial List<RayHit3d> ShapeCastAll(WorldRef3d world, SolidShape3d form, Vec3 translation,
        CollisionFilter filter);

    /// 範囲に重なる shape。
    /// shape を囲む箱で調べるので、少し広く返る。
    public static partial List<ShapeView3d> OverlapBounds(WorldRef3d world, Bounds3d bounds, CollisionFilter filter);

    /// form に重なる shape。
    public static partial List<ShapeView3d> OverlapShape(WorldRef3d world, SolidShape3d form, CollisionFilter filter);

    /// 歩く人のような capsule を translation だけ動かし、進める割合を返す (1 なら全部)。
    /// Radius は 0.011 より大きくする。
    public static partial float CastMover(WorldRef3d world, CapsuleShape3d mover, Vec3 translation,
        CollisionFilter filter);

    /// capsule が触れている面。
    /// Radius は 0.011 より大きくする。
    /// capsule の芯まで箱、hull、mesh の中に入ると、その面は返らない。
    public static partial List<MoverPlane3d> CollideMover(WorldRef3d world, CapsuleShape3d mover,
        CollisionFilter filter);

    /// 前の `Step` の中の時間。
    public static partial PhysicsProfile Profile(WorldRef3d world);

    /// world の中の物の数。
    public static partial PhysicsCounters Counters(WorldRef3d world);

    /// 次の `Step` に渡す dt の間、重心に力をかける。
    /// かけ続けるには毎 frame 呼ぶ。
    /// wake が false なら、休んでいる body は起こさず、力もかからない。
    public static partial void AddForce(BodyRef3d body, Vec3 force, bool wake = true);

    /// 次の `Step` に渡す dt の間、world の点に力をかける。
    public static partial void AddForceAt(BodyRef3d body, Vec3 force, Vec3 point, bool wake = true);

    /// 重心を突く。速度がすぐに変わる。
    public static partial void AddImpulse(BodyRef3d body, Vec3 impulse, bool wake = true);

    /// world の点を突く。
    public static partial void AddImpulseAt(BodyRef3d body, Vec3 impulse, Vec3 point, bool wake = true);

    /// 次の `Step` に渡す dt の間、回す力をかける。
    public static partial void AddTorque(BodyRef3d body, Vec3 torque, bool wake = true);

    /// 回る速さをすぐに変える。
    public static partial void AddAngularImpulse(BodyRef3d body, Vec3 impulse, bool wake = true);

    /// 速度を決める。
    /// wake が false なら、休んでいる body には何もしない。
    public static partial void SetVelocity(BodyRef3d body, Vec3 velocity, Vec3 angularVelocity, bool wake = true);

    /// 途中を通らずに動かす。
    public static partial void Teleport(BodyRef3d body, Vec3 position, Quat rotation, bool wake = true);

    /// kinematic の body を、seconds 秒後に着く速さにする。
    public static partial void SetTarget(BodyRef3d body, Vec3 position, Quat rotation, float seconds, bool wake = true);
}
