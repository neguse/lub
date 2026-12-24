namespace Lubx;

using Lub;
using TinySystem;

/// XR で見る人を、ゲームの空間の好きな所に立たせる。
/// `Xr.View` の眼は、頭が始めにあった所を原点とする空間にいる。
/// `Recenter` した時の両眼の真ん中を、ゲームの空間の原点にし、向いていた水平の向きを -Z にする。
/// `Recenter` するまでは、`Xr.View` の空間のまま。
class XrAnchor
{
    bool set = false;
    Mat4 toLocal = Mat4.Identity;

    /// `Recenter` したか。
    public bool IsSet() => set;

    /// いまの眼の位置と向きを、ゲームの空間の原点と前にする。
    public void Recenter(XrView left, XrView right)
    {
        var q = left.Orientation;
        var yaw = Math.Atan2(2 * (q.X * q.Z + q.Y * q.W), 1 - 2 * (q.X * q.X + q.Y * q.Y));
        var center = (left.Position + right.Position) * 0.5f;
        var cos = Math.Cos(yaw);
        var sin = Math.Sin(yaw);
        toLocal = new Mat4(
            cos, 0, sin, center.X,
            0, 1, 0, center.Y,
            -sin, 0, cos, center.Z,
            0, 0, 0, 1);
        set = true;
    }

    /// `Xr.View` の空間に戻す。
    public void Reset()
    {
        toLocal = Mat4.Identity;
        set = false;
    }

    /// ゲームの空間の位置を、`Xr.View` の空間の位置にする行列。
    public Mat4 ToLocal() => toLocal;

    /// ゲームの空間のものを view の眼に描く、view-projection。
    public Mat4 ViewProjection(XrView view) => view.ViewProjection * toLocal;
}
