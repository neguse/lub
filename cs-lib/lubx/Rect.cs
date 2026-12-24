namespace Lubx;

using Lub;

/// 整数の px で測る長方形。X と Y は左上。
/// `SpriteBatch` に渡す画像の範囲と、`Renderer3d.Viewport` に使う。
record struct Rect(int X, int Y, int W, int H)
{
    /// point が中にあるか。左と上の辺は中、右と下の辺は外。
    public bool Contains(Vec2 point) => point.X >= X && point.X < X + W && point.Y >= Y && point.Y < Y + H;
}
