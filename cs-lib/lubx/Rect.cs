namespace Lubx;

/// 整数の px で測る長方形。X と Y は左上。
/// `SpriteBatch` に渡す画像の範囲と、`Renderer3d.Viewport` に使う。
record struct Rect(int X, int Y, int W, int H);
