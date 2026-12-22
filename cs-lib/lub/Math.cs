namespace Lub;

using TinySystem;

/// 2 つの float の組。位置、向き、大きさに使う。
/// `a * b` と `a / b` は、部品ごとに掛けて割る。
[Initial]
record struct Vec2(float X, float Y)
{
    public static readonly Vec2 Zero = new Vec2(0, 0);
    public static readonly Vec2 One = new Vec2(1, 1);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);

    public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);

    public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);

    public static Vec2 operator *(Vec2 a, Vec2 b) => new Vec2(a.X * b.X, a.Y * b.Y);

    public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Y * s);

    public static Vec2 operator *(float s, Vec2 a) => new Vec2(a.X * s, a.Y * s);

    public static Vec2 operator /(Vec2 a, Vec2 b) => new Vec2(a.X / b.X, a.Y / b.Y);

    public static Vec2 operator /(Vec2 a, float s) => new Vec2(a.X / s, a.Y / s);

    /// どの部品も v の値。
    public static Vec2 Splat(float v) => new Vec2(v, v);

    public float Dot(Vec2 b) => X * b.X + Y * b.Y;

    public float LengthSq() => X * X + Y * Y;

    public float Length() => Math.Sqrt(LengthSq());

    /// 長さを 1 にしたもの。長さが 0 なら Zero。
    public Vec2 Normalize()
    {
        var length = Length();
        return length > 0 ? new Vec2(X / length, Y / length) : Zero;
    }

    public float DistanceSq(Vec2 b) => (this - b).LengthSq();

    public float Distance(Vec2 b) => Math.Sqrt(DistanceSq(b));

    /// t が 0 なら自分、1 なら b。
    public Vec2 Lerp(Vec2 b, float t) => new Vec2(X + (b.X - X) * t, Y + (b.Y - Y) * t);

    public Vec2 Min(Vec2 b) => new Vec2(Math.Min(X, b.X), Math.Min(Y, b.Y));

    public Vec2 Max(Vec2 b) => new Vec2(Math.Max(X, b.X), Math.Max(Y, b.Y));

    public Vec2 Clamp(Vec2 low, Vec2 high) => Min(high).Max(low);

    /// +X から +Y の向きへ 90 度回したもの。
    public Vec2 Perp() => new Vec2(-Y, X);

    /// +X から測った角度 (ラジアン)。
    public float Angle() => Math.Atan2(Y, X);
}

/// 3 つの float の組。位置、向き、大きさに使う。
/// `a * b` と `a / b` は、部品ごとに掛けて割る。
[Initial]
record struct Vec3(float X, float Y, float Z)
{
    public static readonly Vec3 Zero = new Vec3(0, 0, 0);
    public static readonly Vec3 One = new Vec3(1, 1, 1);
    public static readonly Vec3 Right = new Vec3(1, 0, 0);
    public static readonly Vec3 Up = new Vec3(0, 1, 0);
    /// 左手系の前 (+Z)。
    public static readonly Vec3 Forward = new Vec3(0, 0, 1);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);

    public static Vec3 operator *(Vec3 a, Vec3 b) => new Vec3(a.X * b.X, a.Y * b.Y, a.Z * b.Z);

    public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.X * s, a.Y * s, a.Z * s);

    public static Vec3 operator *(float s, Vec3 a) => new Vec3(a.X * s, a.Y * s, a.Z * s);

    public static Vec3 operator /(Vec3 a, Vec3 b) => new Vec3(a.X / b.X, a.Y / b.Y, a.Z / b.Z);

    public static Vec3 operator /(Vec3 a, float s) => new Vec3(a.X / s, a.Y / s, a.Z / s);

    /// どの部品も v の値。
    public static Vec3 Splat(float v) => new Vec3(v, v, v);

    public float Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;

    public Vec3 Cross(Vec3 b) => new Vec3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    public float LengthSq() => X * X + Y * Y + Z * Z;

    public float Length() => Math.Sqrt(LengthSq());

    /// 長さを 1 にしたもの。長さが 0 なら Zero。
    public Vec3 Normalize()
    {
        var length = Length();
        return length > 0 ? new Vec3(X / length, Y / length, Z / length) : Zero;
    }

    public float DistanceSq(Vec3 b) => (this - b).LengthSq();

    public float Distance(Vec3 b) => Math.Sqrt(DistanceSq(b));

    /// t が 0 なら自分、1 なら b。
    public Vec3 Lerp(Vec3 b, float t) => new Vec3(X + (b.X - X) * t, Y + (b.Y - Y) * t, Z + (b.Z - Z) * t);

    public Vec3 Min(Vec3 b) => new Vec3(Math.Min(X, b.X), Math.Min(Y, b.Y), Math.Min(Z, b.Z));

    public Vec3 Max(Vec3 b) => new Vec3(Math.Max(X, b.X), Math.Max(Y, b.Y), Math.Max(Z, b.Z));

    public Vec3 Clamp(Vec3 low, Vec3 high) => Min(high).Max(low);

    /// normal の面で跳ね返した向き。normal は長さ 1。
    public Vec3 Reflect(Vec3 normal) => this - normal * (2 * Dot(normal));
}

/// 4 つの float の組。shader に渡す値と、行列を掛ける前後の位置に使う。
[Initial]
record struct Vec4(float X, float Y, float Z, float W)
{
    public static readonly Vec4 Zero = new Vec4(0, 0, 0, 0);
    public static readonly Vec4 One = new Vec4(1, 1, 1, 1);

    public static Vec4 operator +(Vec4 a, Vec4 b) => new Vec4(a.X + b.X, a.Y + b.Y, a.Z + b.Z, a.W + b.W);

    public static Vec4 operator -(Vec4 a, Vec4 b) => new Vec4(a.X - b.X, a.Y - b.Y, a.Z - b.Z, a.W - b.W);

    public static Vec4 operator -(Vec4 a) => new Vec4(-a.X, -a.Y, -a.Z, -a.W);

    public static Vec4 operator *(Vec4 a, float s) => new Vec4(a.X * s, a.Y * s, a.Z * s, a.W * s);

    public static Vec4 operator *(float s, Vec4 a) => new Vec4(a.X * s, a.Y * s, a.Z * s, a.W * s);

    public static Vec4 operator /(Vec4 a, float s) => new Vec4(a.X / s, a.Y / s, a.Z / s, a.W / s);

    public static Vec4 FromVec3(Vec3 v, float w) => new Vec4(v.X, v.Y, v.Z, w);

    public float Dot(Vec4 b) => X * b.X + Y * b.Y + Z * b.Z + W * b.W;

    public float LengthSq() => X * X + Y * Y + Z * Z + W * W;

    public float Length() => Math.Sqrt(LengthSq());

    /// 長さを 1 にしたもの。長さが 0 なら Zero。
    public Vec4 Normalize()
    {
        var length = Length();
        return length > 0 ? new Vec4(X / length, Y / length, Z / length, W / length) : Zero;
    }

    /// t が 0 なら自分、1 なら b。
    public Vec4 Lerp(Vec4 b, float t) =>
        new Vec4(X + (b.X - X) * t, Y + (b.Y - Y) * t, Z + (b.Z - Z) * t, W + (b.W - W) * t);

    public Vec3 Xyz() => new Vec3(X, Y, Z);
}

/// 3D の回転。
/// `a * b` は b で回してから a で回す回転、`q * v` は v を回したもの。
[Initial]
record struct Quat(float X, float Y, float Z, float W)
{
    /// 回さない。
    public static readonly Quat Identity = new Quat(0, 0, 0, 1);

    /// b で回してから a で回す回転。
    public static Quat operator *(Quat a, Quat b) =>
        new Quat(a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    /// v を回したもの。
    public static Vec3 operator *(Quat q, Vec3 v)
    {
        var axis = new Vec3(q.X, q.Y, q.Z);
        var once = axis.Cross(v);
        var twice = axis.Cross(once);
        return v + (once * (2 * q.W) + twice * 2);
    }

    /// axis のまわりに angle ラジアン回す。axis の長さは 1 でなくてよい。
    public static Quat FromAxisAngle(Vec3 axis, float angle)
    {
        var half = angle * 0.5f;
        var s = Math.Sin(half);
        var n = axis.Normalize();
        return new Quat(n.X * s, n.Y * s, n.Z * s, Math.Cos(half));
    }

    /// roll (X)、pitch (Y)、yaw (Z) の順に回す。どれもラジアン。
    public static Quat FromEuler(float yaw, float pitch, float roll)
    {
        var cy = Math.Cos(yaw * 0.5f);
        var sy = Math.Sin(yaw * 0.5f);
        var cp = Math.Cos(pitch * 0.5f);
        var sp = Math.Sin(pitch * 0.5f);
        var cr = Math.Cos(roll * 0.5f);
        var sr = Math.Sin(roll * 0.5f);
        return new Quat(sr * cp * cy - cr * sp * sy, cr * sp * cy + sr * cp * sy, cr * cp * sy - sr * sp * cy,
            cr * cp * cy + sr * sp * sy);
    }

    /// 回転の行列から。ToMat4 の逆。
    public static Quat FromMat4(Mat4 m)
    {
        var trace = m.M00 + m.M11 + m.M22;
        if (trace > 0)
        {
            var s = 0.5f / Math.Sqrt(trace + 1);
            return new Quat((m.M21 - m.M12) * s, (m.M02 - m.M20) * s, (m.M10 - m.M01) * s, 0.25f / s);
        }
        if (m.M00 > m.M11 && m.M00 > m.M22)
        {
            var s = 2 * Math.Sqrt(1 + m.M00 - m.M11 - m.M22);
            return new Quat(0.25f * s, (m.M01 + m.M10) / s, (m.M20 + m.M02) / s, (m.M21 - m.M12) / s);
        }
        if (m.M11 > m.M22)
        {
            var s = 2 * Math.Sqrt(1 + m.M11 - m.M00 - m.M22);
            return new Quat((m.M01 + m.M10) / s, 0.25f * s, (m.M12 + m.M21) / s, (m.M02 - m.M20) / s);
        }
        var last = 2 * Math.Sqrt(1 + m.M22 - m.M00 - m.M11);
        return new Quat((m.M20 + m.M02) / last, (m.M12 + m.M21) / last, 0.25f * last, (m.M10 - m.M01) / last);
    }

    public float Dot(Quat b) => X * b.X + Y * b.Y + Z * b.Z + W * b.W;

    public float LengthSq() => X * X + Y * Y + Z * Z + W * W;

    public float Length() => Math.Sqrt(LengthSq());

    /// 長さを 1 にしたもの。長さが 0 なら Identity。
    public Quat Normalize()
    {
        var length = Length();
        return length > 0 ? new Quat(X / length, Y / length, Z / length, W / length) : Identity;
    }

    public Quat Conjugate() => new Quat(-X, -Y, -Z, W);

    /// 逆の回転。長さが 0 なら Identity。
    public Quat Inverse()
    {
        var squared = LengthSq();
        if (squared <= 0) return Identity;
        var inverse = 1 / squared;
        return new Quat(-X * inverse, -Y * inverse, -Z * inverse, W * inverse);
    }

    /// 部品ごとに混ぜる。長さは 1 に直さない。
    public Quat Lerp(Quat b, float t) =>
        new Quat(X + (b.X - X) * t, Y + (b.Y - Y) * t, Z + (b.Z - Z) * t, W + (b.W - W) * t);

    /// 同じ速さで回るように混ぜる。t が 0 なら自分、1 なら b。
    public Quat Slerp(Quat b, float t)
    {
        var cosine = Dot(b);
        var near = cosine < 0 ? new Quat(-b.X, -b.Y, -b.Z, -b.W) : b;
        if (cosine < 0) cosine = -cosine;
        if (cosine > 0.9995f) return Lerp(near, t).Normalize();
        var angle = Math.Atan2(Math.Sqrt(1 - cosine * cosine), cosine);
        var sine = Math.Sin(angle);
        var here = Math.Sin((1 - t) * angle) / sine;
        var there = Math.Sin(t * angle) / sine;
        return new Quat(X * here + near.X * there, Y * here + near.Y * there, Z * here + near.Z * there,
            W * here + near.W * there);
    }

    /// 同じ回転の行列。長さ 1 の Quat に使う。
    public Mat4 ToMat4()
    {
        var x2 = X + X;
        var y2 = Y + Y;
        var z2 = Z + Z;
        var xx = X * x2;
        var xy = X * y2;
        var xz = X * z2;
        var yy = Y * y2;
        var yz = Y * z2;
        var zz = Z * z2;
        var wx = W * x2;
        var wy = W * y2;
        var wz = W * z2;
        return new Mat4(
            1 - (yy + zz), xy - wz, xz + wy, 0,
            xy + wz, 1 - (xx + zz), yz - wx, 0,
            xz - wy, yz + wx, 1 - (xx + yy), 0,
            0, 0, 0, 1);
    }
}

/// 4 行 4 列の行列。`M12` は 1 行目 2 列目 (0 から数える) で、行ごとに並ぶ。
/// `a * b` は行列の積、`m * v` は Vec4 に掛けたもの。
/// 頂点に掛ける行列は `projection * view * model` の順に作る。
[Initial]
record struct Mat4(
    float M00, float M01, float M02, float M03,
    float M10, float M11, float M12, float M13,
    float M20, float M21, float M22, float M23,
    float M30, float M31, float M32, float M33)
{
    public static readonly Mat4 Identity = new Mat4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
    public static readonly Mat4 Zero = new Mat4(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    public static Mat4 operator *(Mat4 a, Mat4 b) => new Mat4(
        a.M00 * b.M00 + a.M01 * b.M10 + a.M02 * b.M20 + a.M03 * b.M30,
        a.M00 * b.M01 + a.M01 * b.M11 + a.M02 * b.M21 + a.M03 * b.M31,
        a.M00 * b.M02 + a.M01 * b.M12 + a.M02 * b.M22 + a.M03 * b.M32,
        a.M00 * b.M03 + a.M01 * b.M13 + a.M02 * b.M23 + a.M03 * b.M33,
        a.M10 * b.M00 + a.M11 * b.M10 + a.M12 * b.M20 + a.M13 * b.M30,
        a.M10 * b.M01 + a.M11 * b.M11 + a.M12 * b.M21 + a.M13 * b.M31,
        a.M10 * b.M02 + a.M11 * b.M12 + a.M12 * b.M22 + a.M13 * b.M32,
        a.M10 * b.M03 + a.M11 * b.M13 + a.M12 * b.M23 + a.M13 * b.M33,
        a.M20 * b.M00 + a.M21 * b.M10 + a.M22 * b.M20 + a.M23 * b.M30,
        a.M20 * b.M01 + a.M21 * b.M11 + a.M22 * b.M21 + a.M23 * b.M31,
        a.M20 * b.M02 + a.M21 * b.M12 + a.M22 * b.M22 + a.M23 * b.M32,
        a.M20 * b.M03 + a.M21 * b.M13 + a.M22 * b.M23 + a.M23 * b.M33,
        a.M30 * b.M00 + a.M31 * b.M10 + a.M32 * b.M20 + a.M33 * b.M30,
        a.M30 * b.M01 + a.M31 * b.M11 + a.M32 * b.M21 + a.M33 * b.M31,
        a.M30 * b.M02 + a.M31 * b.M12 + a.M32 * b.M22 + a.M33 * b.M32,
        a.M30 * b.M03 + a.M31 * b.M13 + a.M32 * b.M23 + a.M33 * b.M33);

    public static Vec4 operator *(Mat4 m, Vec4 v) => new Vec4(
        m.M00 * v.X + m.M01 * v.Y + m.M02 * v.Z + m.M03 * v.W,
        m.M10 * v.X + m.M11 * v.Y + m.M12 * v.Z + m.M13 * v.W,
        m.M20 * v.X + m.M21 * v.Y + m.M22 * v.Z + m.M23 * v.W,
        m.M30 * v.X + m.M31 * v.Y + m.M32 * v.Z + m.M33 * v.W);

    /// 位置として掛ける (w は 1 で、平行移動が効く)。
    public Vec3 MulPoint(Vec3 v) => new Vec3(
        M00 * v.X + M01 * v.Y + M02 * v.Z + M03,
        M10 * v.X + M11 * v.Y + M12 * v.Z + M13,
        M20 * v.X + M21 * v.Y + M22 * v.Z + M23);

    /// 向きとして掛ける (w は 0 で、平行移動は効かない)。
    public Vec3 MulDir(Vec3 v) => new Vec3(
        M00 * v.X + M01 * v.Y + M02 * v.Z,
        M10 * v.X + M11 * v.Y + M12 * v.Z,
        M20 * v.X + M21 * v.Y + M22 * v.Z);

    public Mat4 Transpose() =>
        new Mat4(M00, M10, M20, M30, M01, M11, M21, M31, M02, M12, M22, M32, M03, M13, M23, M33);

    public float Determinant() =>
        M00 * (M11 * (M22 * M33 - M23 * M32) - M12 * (M21 * M33 - M23 * M31) + M13 * (M21 * M32 - M22 * M31))
        - M01 * (M10 * (M22 * M33 - M23 * M32) - M12 * (M20 * M33 - M23 * M30) + M13 * (M20 * M32 - M22 * M30))
        + M02 * (M10 * (M21 * M33 - M23 * M31) - M11 * (M20 * M33 - M23 * M30) + M13 * (M20 * M31 - M21 * M30))
        - M03 * (M10 * (M21 * M32 - M22 * M31) - M11 * (M20 * M32 - M22 * M30) + M12 * (M20 * M31 - M21 * M30));

    /// 逆行列。逆行列がなければ Identity。
    public Mat4 Inverse()
    {
        var b00 = M00 * M11 - M01 * M10;
        var b01 = M00 * M12 - M02 * M10;
        var b02 = M00 * M13 - M03 * M10;
        var b03 = M01 * M12 - M02 * M11;
        var b04 = M01 * M13 - M03 * M11;
        var b05 = M02 * M13 - M03 * M12;
        var b06 = M20 * M31 - M21 * M30;
        var b07 = M20 * M32 - M22 * M30;
        var b08 = M20 * M33 - M23 * M30;
        var b09 = M21 * M32 - M22 * M31;
        var b10 = M21 * M33 - M23 * M31;
        var b11 = M22 * M33 - M23 * M32;
        var determinant = b00 * b11 - b01 * b10 + b02 * b09 + b03 * b08 - b04 * b07 + b05 * b06;
        if (determinant == 0) return Identity;
        var inverse = 1 / determinant;
        return new Mat4(
            (M11 * b11 - M12 * b10 + M13 * b09) * inverse,
            (-M01 * b11 + M02 * b10 - M03 * b09) * inverse,
            (M31 * b05 - M32 * b04 + M33 * b03) * inverse,
            (-M21 * b05 + M22 * b04 - M23 * b03) * inverse,
            (-M10 * b11 + M12 * b08 - M13 * b07) * inverse,
            (M00 * b11 - M02 * b08 + M03 * b07) * inverse,
            (-M30 * b05 + M32 * b02 - M33 * b01) * inverse,
            (M20 * b05 - M22 * b02 + M23 * b01) * inverse,
            (M10 * b10 - M11 * b08 + M13 * b06) * inverse,
            (-M00 * b10 + M01 * b08 - M03 * b06) * inverse,
            (M30 * b04 - M31 * b02 + M33 * b00) * inverse,
            (-M20 * b04 + M21 * b02 - M23 * b00) * inverse,
            (-M10 * b09 + M11 * b07 - M12 * b06) * inverse,
            (M00 * b09 - M01 * b07 + M02 * b06) * inverse,
            (-M30 * b03 + M31 * b01 - M32 * b00) * inverse,
            (M20 * b03 - M21 * b01 + M22 * b00) * inverse);
    }

    /// 眼が eye にあり、回転と平行移動だけでできた view 行列の逆行列。
    public Mat4 RigidInverse(Vec3 eye) =>
        new Mat4(M00, M10, M20, eye.X, M01, M11, M21, eye.Y, M02, M12, M22, eye.Z, 0, 0, 0, 1);

    /// offset から 16 個を、行ごとに並んだ行列として読む。
    public static Mat4 FromList(List<float> values, int offset) => new Mat4(
        values[offset], values[offset + 1], values[offset + 2], values[offset + 3],
        values[offset + 4], values[offset + 5], values[offset + 6], values[offset + 7],
        values[offset + 8], values[offset + 9], values[offset + 10], values[offset + 11],
        values[offset + 12], values[offset + 13], values[offset + 14], values[offset + 15]);

    /// 行ごとに並べた 16 個。
    public List<float> ToList() =>
        [M00, M01, M02, M03, M10, M11, M12, M13, M20, M21, M22, M23, M30, M31, M32, M33];

    public static Mat4 Translate(Vec3 v) => new Mat4(1, 0, 0, v.X, 0, 1, 0, v.Y, 0, 0, 1, v.Z, 0, 0, 0, 1);

    public static Mat4 Scale(Vec3 v) => new Mat4(v.X, 0, 0, 0, 0, v.Y, 0, 0, 0, 0, v.Z, 0, 0, 0, 0, 1);

    /// どの向きにも s 倍してから t だけ動かす。
    public static Mat4 ScaleTrans(float s, Vec3 t) => new Mat4(s, 0, 0, t.X, 0, s, 0, t.Y, 0, 0, s, t.Z, 0, 0, 0, 1);

    /// X 軸のまわりに angle ラジアン回す。90 度で +Y が +Z になる。
    public static Mat4 RotateX(float angle)
    {
        var c = Math.Cos(angle);
        var s = Math.Sin(angle);
        return new Mat4(1, 0, 0, 0, 0, c, -s, 0, 0, s, c, 0, 0, 0, 0, 1);
    }

    /// Y 軸のまわりに angle ラジアン回す。90 度で +Z が +X になる。
    public static Mat4 RotateY(float angle)
    {
        var c = Math.Cos(angle);
        var s = Math.Sin(angle);
        return new Mat4(c, 0, s, 0, 0, 1, 0, 0, -s, 0, c, 0, 0, 0, 0, 1);
    }

    /// Z 軸のまわりに angle ラジアン回す。90 度で +X が +Y になる。
    public static Mat4 RotateZ(float angle)
    {
        var c = Math.Cos(angle);
        var s = Math.Sin(angle);
        return new Mat4(c, -s, 0, 0, s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
    }

    /// 左手系の view 行列。
    public static Mat4 LookAtLh(Vec3 eye, Vec3 target, Vec3 up)
    {
        var z = (target - eye).Normalize();
        var x = up.Cross(z).Normalize();
        var y = z.Cross(x);
        return new Mat4(
            x.X, x.Y, x.Z, -x.Dot(eye),
            y.X, y.Y, y.Z, -y.Dot(eye),
            z.X, z.Y, z.Z, -z.Dot(eye),
            0, 0, 0, 1);
    }

    /// 左手系の透視投影。fovDeg は縦の視野角 (度)、深度は 0 から 1。
    public static Mat4 PerspectiveLh(float fovDeg, float aspect, float near, float far)
    {
        var f = 1 / Math.Tan(fovDeg * Math.PI / 360);
        return new Mat4(f / aspect, 0, 0, 0, 0, f, 0, 0, 0, 0, far / (far - near), -far * near / (far - near), 0, 0, 1, 0);
    }

    /// 左手系の平行投影。width と height は写る範囲の大きさ、深度は 0 から 1。
    public static Mat4 OrthoLh(float width, float height, float near, float far) =>
        new Mat4(2 / width, 0, 0, 0, 0, 2 / height, 0, 0, 0, 0, 1 / (far - near), -near / (far - near), 0, 0, 0, 1);
}

/// Origin から Dir へ伸びる半直線。Dir は長さ 1 で、`Ray.Toward` が長さをそろえる。
[Initial]
record struct Ray(Vec3 Origin, Vec3 Dir)
{
    public static Ray Toward(Vec3 origin, Vec3 direction) => new Ray(origin, direction.Normalize());

    /// Origin から t だけ進んだ所。
    public Vec3 At(float t) => Origin + Dir * t;

    /// point を通り normal を向く面までの距離。
    /// 面と平行か、面が後ろにあれば null。
    public float? IntersectPlane(Vec3 point, Vec3 normal)
    {
        var slope = Dir.Dot(normal);
        if (Math.Abs(slope) < 1e-6f) return null;
        var t = (point - Origin).Dot(normal) / slope;
        return t < 0 ? null : t;
    }
}

/// float の計算。
[Initial]
static class MathUtil
{
    /// 度をラジアンに。
    public static float Radians(float degrees) => degrees * (Math.PI / 180);

    /// ラジアンを度に。
    public static float Degrees(float radians) => radians * (180 / Math.PI);

    /// 0 から 1 に収める。
    public static float Saturate(float x) => Math.Clamp(x, 0, 1);

    /// t が 0 なら a、1 なら b。
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// from から to までを、始めと終わりがなめらかな 0 から 1 にする。
    public static float Smoothstep(float from, float to, float x)
    {
        var t = Saturate((x - from) / (to - from));
        return t * t * (3 - 2 * t);
    }

    /// x が edge より小さければ 0、それ以外は 1。
    public static float Step(float edge, float x) => x < edge ? 0 : 1;
}
