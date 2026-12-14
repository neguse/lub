using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

/// <summary>128 bit の hash。4 つの int で持ち、値で比べる。Dictionary の key にはしない。</summary>
public readonly record struct Hash128(int A, int B, int C, int D)
{
    /// <summary>32 桁の小文字の 16 進。A、B、C、D の順に、それぞれ符号なし 32 bit の値を 8 桁で書く。memo の表と直列化した image が使う形。</summary>
    public string Key()
    {
        var digits = new Utf8Bytes("0123456789abcdef");
        var parts = new List<string>();
        foreach (int v in new List<int> { A, B, C, D })
        {
            for (int shift = 28; shift >= 0; shift -= 4) parts.Add(digits.Slice(v >> shift & 15, 1).ToString());
        }
        return string.Join("", parts);
    }
}

/// <summary>
/// MurmurHash3 x86_128 を、入れた byte の列にかける。int は 4 byte の little endian として入る。
/// 32 bit で wrap する int の演算だけで書くので、.NET、tcs c、tcs vm で同じ値になる。
/// Bytes は長さを入れないので、続けて入れる可変長の値を区切るのは呼ぶ側が決める。
/// </summary>
public sealed class Hasher
{
    // Constants of MurmurHash3 x86_128, written as the signed int of the same 32 bits (the subset has no uint literal above int.MaxValue)
    private const int C1 = 597399067; // 0x239b961b
    private const int C2 = -1425107063; // 0xab0e9789
    private const int C3 = 951274213; // 0x38b34ae5
    private const int C4 = -1578923117; // 0xa1e38b93

    private int _h1;
    private int _h2;
    private int _h3;
    private int _h4;
    // The complete words of the current 16-byte block, and the word being filled (the bytes so far, little endian)
    private int _k1;
    private int _k2;
    private int _k3;
    private int _word;
    private int _length;

    /// <summary>seed は hash を作る layer の形式の版。形式を変えたら変え、前の形式の hash と一致しないようにする。</summary>
    public Hasher(int seed)
    {
        _h1 = seed;
        _h2 = seed;
        _h3 = seed;
        _h4 = seed;
    }

    /// <summary>下位 8 bit を 1 byte として入れる。</summary>
    public void Byte(int b)
    {
        _word |= (b & 255) << ((_length & 3) << 3);
        _length++;
        if ((_length & 3) == 0) Word();
    }

    /// <summary>4 byte の little endian として入れる。</summary>
    public void Int(int v)
    {
        if ((_length & 3) != 0)
        {
            Byte(v);
            Byte(v >> 8);
            Byte(v >> 16);
            Byte(v >> 24);
            return;
        }
        _word = v;
        _length += 4;
        Word();
    }

    /// <summary>byte の列をそのまま入れる (長さは入れない)。</summary>
    public void Bytes(Utf8Bytes b)
    {
        for (int i = 0; i < b.Length; i++) Byte(b[i]);
    }

    /// <summary>binary32 の bit の並び (Floats.Bits) を Int で入れる。</summary>
    public void Float(float v) => Int(Floats.Bits(v));

    /// <summary>A、B、C、D の順に Int で入れる。</summary>
    public void Hash(Hash128 h)
    {
        Int(h.A);
        Int(h.B);
        Int(h.C);
        Int(h.D);
    }

    /// <summary>ここまでに入れた byte の列の hash。Hasher の状態は変えないので、続けて入れてもよい。</summary>
    public Hash128 Finish()
    {
        int h1 = _h1;
        int h2 = _h2;
        int h3 = _h3;
        int h4 = _h4;
        // The tail: the bytes of the last, incomplete block, as up to four words whose missing high bytes are zero
        int n = _length & 15;
        int words = n >> 2;
        int t1 = words > 0 ? _k1 : 0;
        int t2 = words > 1 ? _k2 : 0;
        int t3 = words > 2 ? _k3 : 0;
        int t4 = 0;
        if ((n & 3) != 0)
        {
            if (words == 0) t1 = _word;
            else if (words == 1) t2 = _word;
            else if (words == 2) t3 = _word;
            else t4 = _word;
        }
        if (n > 12) h4 ^= Mix(t4, C4, 18, C1);
        if (n > 8) h3 ^= Mix(t3, C3, 17, C4);
        if (n > 4) h2 ^= Mix(t2, C2, 16, C3);
        if (n > 0) h1 ^= Mix(t1, C1, 15, C2);

        h1 ^= _length;
        h2 ^= _length;
        h3 ^= _length;
        h4 ^= _length;
        h1 += h2 + h3 + h4;
        h2 += h1;
        h3 += h1;
        h4 += h1;
        h1 = Fmix(h1);
        h2 = Fmix(h2);
        h3 = Fmix(h3);
        h4 = Fmix(h4);
        h1 += h2 + h3 + h4;
        h2 += h1;
        h3 += h1;
        h4 += h1;
        return new Hash128(h1, h2, h3, h4);
    }

    // The word that just became complete goes to its place in the block; the fourth word completes the block, which is mixed in
    private void Word()
    {
        int index = (_length - 1) >> 2 & 3;
        if (index == 0) _k1 = _word;
        else if (index == 1) _k2 = _word;
        else if (index == 2) _k3 = _word;
        else
        {
            _h1 ^= Mix(_k1, C1, 15, C2);
            _h1 = Rotl(_h1, 19) + _h2;
            _h1 = _h1 * 5 + 1444728091; // 0x561ccd1b
            _h2 ^= Mix(_k2, C2, 16, C3);
            _h2 = Rotl(_h2, 17) + _h3;
            _h2 = _h2 * 5 + 197830471; // 0x0bcaa747
            _h3 ^= Mix(_k3, C3, 17, C4);
            _h3 = Rotl(_h3, 15) + _h4;
            _h3 = _h3 * 5 - 1764942795; // 0x96cd1c35
            _h4 ^= Mix(_word, C4, 18, C1);
            _h4 = Rotl(_h4, 13) + _h1;
            _h4 = _h4 * 5 + 850148119; // 0x32ac3b17
        }
        _word = 0;
    }

    private static int Mix(int k, int first, int r, int second) => Rotl(k * first, r) * second;

    // Rotate left; the right shift is arithmetic, so the bits it brings in from the sign are masked off
    private static int Rotl(int x, int r) => x << r | (x >> (32 - r) & ((1 << r) - 1));

    private static int Fmix(int h)
    {
        h ^= h >> 16 & 65535;
        h *= -2048144789; // 0x85ebca6b
        h ^= h >> 13 & 524287;
        h *= -1028477387; // 0xc2b2ae35
        return h ^ (h >> 16 & 65535);
    }
}

/// <summary>float の binary32 の bit の並び。hash は float をこれで入れ、C と VM の出力は float の定数をこれで書く。</summary>
public static class Floats
{
    // binary32 bit pattern (32 bits in an int; negative numbers have the top bit set). Doubling and halving do not round, so the exponent and mantissa can be extracted exactly.
    // If anything remains beyond the 23 bits, round to nearest even (on .NET, C, and wasm, where float is binary32, the remainder is 0)
    public static int Bits(float value)
    {
        // Only NaN is not equal to itself (TinyC# has no float.IsNaN)
#pragma warning disable CS1718
        if (value != value) return 0x7fc00000;
#pragma warning restore CS1718
        int sign = 0;
        if (value < 0f || value == 0f && 1f / value < 0f)
        {
            sign = int.MinValue;
            value = -value;
        }
        if (value == 0f) return sign;
        if (value > float.MaxValue) return sign | 0x7f800000;
        int exp = 0;
        float m = value;
        while (m >= 2f)
        {
            m = m / 2f;
            exp++;
        }
        while (m < 1f && exp > -126)
        {
            m = m * 2f;
            exp--;
        }
        bool subnormal = m < 1f;
        if (!subnormal) m = m - 1f;
        // The 23 mantissa bits (for subnormals, the integer part of m * 2^23)
        int mantissa = 0;
        for (int i = 0; i < 23; i++)
        {
            m = m * 2f;
            mantissa = mantissa * 2;
            if (m >= 1f)
            {
                mantissa = mantissa + 1;
                m = m - 1f;
            }
        }
        // Round by the remainder m (0 <= m < 1): round up if it is greater than 0.5, or exactly 0.5 and odd
        if (m > 0.5f || m == 0.5f && (mantissa & 1) == 1)
        {
            mantissa = mantissa + 1;
            if (mantissa == 0x800000)
            {
                mantissa = 0;
                if (subnormal) subnormal = false;
                else exp++;
                if (exp > 127) return sign | 0x7f800000;
            }
        }
        if (subnormal) return sign | mantissa;
        return sign | (exp + 127) << 23 | mantissa;
    }
}
