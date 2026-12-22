namespace Lubx;

using Lub;

/// `Camera3d.Vp` に渡す camera。
class Camera3dOptions
{
    /// camera の位置。
    public required Vec3 Eye;
    /// camera が見る位置。
    public required Vec3 Target;
    /// 画面の上になる向き。
    public Vec3 Up = new Vec3(0, 1, 0);
    /// 縦に見える角度 (ラジアン)。初めは 60 度。
    public float Fov = MathUtil.Radians(60);
    /// 映る一番近い距離。
    public float Near = 0.1f;
    /// 映る一番遠い距離。
    public float Far = 100;
    /// 横 ÷ 縦。null なら `Gfx.Size` の比。
    public float? Aspect = null;
}

/// 3D の camera の行列と、world と画面の位置の直し合い。
static class Camera3d
{
    /// view-projection。world の位置に掛けると clip の位置になる。
    public static Mat4 Vp(Camera3dOptions options)
    {
        var (w, h) = Gfx.Size();
        var aspect = options.Aspect ?? (float)w / h;
        return Mat4.PerspectiveLh(options.Fov, aspect, options.Near, options.Far)
            * Mat4.LookAtLh(options.Eye, options.Target, options.Up);
    }

    /// world の位置 (x, y, z) が映る、画面の位置。
    /// X と Y は左上からの px で、右下が (viewportW, viewportH)。Z は深度で 0 から 1。
    /// vp は `Vp` の結果。
    /// camera の後ろにあれば null。
    public static Vec3? Project(Mat4 vp, float x, float y, float z, float viewportW, float viewportH)
    {
        var clip = vp * new Vec4(x, y, z, 1);
        if (clip.W <= 0.01f) return null;
        return new Vec3(
            (clip.X / clip.W * 0.5f + 0.5f) * viewportW,
            (0.5f - clip.Y / clip.W * 0.5f) * viewportH,
            clip.Z / clip.W);
    }

    /// 画面の (x, y) から奥へ向かう ray。
    /// 始まりは、映る一番近い面の上。
    /// vp は `Vp` の結果。
    /// 床のどこを指しているかは、`ViewportRay(...)` の `IntersectPlane` で求める。
    public static Ray ViewportRay(Mat4 vp, float x, float y, float viewportW, float viewportH)
    {
        var inverse = vp.Inverse();
        var clipX = x / viewportW * 2 - 1;
        var clipY = 1 - y / viewportH * 2;
        var near = Unproject(inverse, new Vec4(clipX, clipY, 0, 1));
        var far = Unproject(inverse, new Vec4(clipX, clipY, 1, 1));
        return Ray.Toward(near, far - near);
    }

    static Vec3 Unproject(Mat4 inverse, Vec4 clip)
    {
        var p = inverse * clip;
        return new Vec3(p.X / p.W, p.Y / p.W, p.Z / p.W);
    }
}
