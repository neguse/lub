namespace Lubx;

using Lub;

/// 2D の world と画面の、位置を直し合う。
/// world は y が上、単位はゲームが決める。
/// 画面は左上が原点で y が下、大きさは LogicalW × LogicalH。window の大きさとは違ってよい。
class Camera2d
{
    /// world の 1 が、画面で何 px か。
    public required float Ppm;
    /// world の原点が映る、画面の位置。
    public required float OriginX;
    public required float OriginY;
    public required float LogicalW;
    public required float LogicalH;

    /// world の x が映る、画面の x。
    public float Sx(float wx) => OriginX + wx * Ppm;

    /// world の y が映る、画面の y。
    public float Sy(float wy) => OriginY - wy * Ppm;

    /// 画面の x に映っている、world の x。
    public float Wx(float sx) => (sx - OriginX) / Ppm;

    /// 画面の y に映っている、world の y。
    public float Wy(float sy) => (OriginY - sy) / Ppm;

    /// mouse が指している、world の位置。
    public Vec2 MouseWorld()
    {
        var (windowW, windowH) = Gfx.Size();
        var mouse = Input.MousePos();
        return new Vec2(Wx(mouse.X * LogicalW / windowW), Wy(mouse.Y * LogicalH / windowH));
    }
}
