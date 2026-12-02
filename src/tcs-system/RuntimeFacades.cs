namespace TinySystem;

// The dotnet-side facade delegates to types in the System namespace, except where tcs defines the result itself (Random, TcsMath).
// Users can verify game logic with dotnet unit tests, and the tcs dotnet differential can verify facade parity.

/// <summary>Same shape as System.Random (instance + `Random.Shared`). The same steps as the C of
/// runtime/random (xoshiro256**, il-spec §13), so with the same seed, `new Random(seed)` and `Shared` after
/// `Random.Seed(seed)` give the same sequence here, in the C tcs generates and on the tcs VM, bit for bit.
/// Unlike System.Random.Shared, `Shared` is not safe to use from several threads.</summary>
public sealed class Random
{
    private ulong _s0, _s1, _s2, _s3;
    private static uint s_autoCounter;

    /// <summary>A seed that differs per startup and per instance. It comes from the time and can be predicted.</summary>
    public Random() : this(unchecked((int)AutoSeed())) { }

    public Random(int seed)
    {
        // The state is { seed, 0xff, 0, 0 }, and the first 16 values are discarded
        _s0 = unchecked((uint)seed);
        _s1 = 0xff;
        _s2 = 0;
        _s3 = 0;
        for (int i = 0; i < 16; i++) Step();
    }

    /// <summary>Shared instance (the counterpart of System.Random.Shared).</summary>
    public static Random Shared { get; private set; } = new();

    /// <summary>Fixes the sequence of the shared instance with a seed.</summary>
    public static void Seed(int seed) => Shared = new Random(seed);

    /// <summary>Integer in [0, int.MaxValue).</summary>
    public int Next() => Next(0, int.MaxValue);
    /// <summary>Integer in [0, max). max &lt; 0 throws.</summary>
    public int Next(int max) => Next(0, max);
    /// <summary>Integer in [min, max), the upper end excluded. max == min gives min, and max &lt; min throws.
    /// For max &lt; min, max goes as the upper end unchanged, which is empty (max - 1 overflows when max is int.MinValue).</summary>
    public int Next(int min, int max) => Range(min, max > min ? max - 1 : max);
    public float NextFloat() => (float)(Step() >> 40) * (0.5f / (1 << 23));
    public float NextSingle() => NextFloat();

    /// <summary>Integer in [min, max] (both ends inclusive). An empty range (max &lt; min) throws.</summary>
    public int Range(int min, int max)
    {
        if (min > max) throw new global::System.ArgumentOutOfRangeException(nameof(max), "interval is empty");
        uint n = unchecked((uint)max - (uint)min);
        // Masks to the smallest 2^k - 1 that covers n and draws again until the value fits (no bias)
        uint lim = n;
        for (int sh = 1; (lim & (lim + 1)) != 0; sh *= 2) lim |= lim >> sh;
        uint ran = unchecked((uint)Step());
        while ((ran &= lim) > n) ran = unchecked((uint)Step());
        return unchecked((int)(ran + (uint)min));
    }

    private ulong Step()
    {
        unchecked
        {
            ulong s0 = _s0, s1 = _s1, s2 = _s2 ^ s0, s3 = _s3 ^ s1;
            ulong result = global::System.Numerics.BitOperations.RotateLeft(s1 * 5, 7) * 9;
            _s0 = s0 ^ s3;
            _s1 = s1 ^ s2;
            _s2 = s2 ^ (s1 << 17);
            _s3 = global::System.Numerics.BitOperations.RotateLeft(s3, 45);
            return result;
        }
    }

    private static uint AutoSeed()
    {
        unchecked
        {
            s_autoCounter++;
            return (uint)global::System.Environment.TickCount64 ^ (s_autoCounter * 0x9E3779B1u);
        }
    }
}

public static class Math
{
    public const float PI = global::System.MathF.PI;

    public static int Min(int a, int b) => System.Math.Min(a, b);
    public static float Min(float a, float b) => global::System.MathF.Min(a, b);
    public static int Max(int a, int b) => System.Math.Max(a, b);
    public static float Max(float a, float b) => global::System.MathF.Max(a, b);
    public static int Clamp(int value, int min, int max) =>
        System.Math.Clamp(value, min, max);
    public static float Clamp(float value, float min, float max) =>
        global::System.Math.Clamp(value, min, max);
    public static int Abs(int x) => System.Math.Abs(x);
    public static float Abs(float x) => global::System.MathF.Abs(x);
    public static float Floor(float x) => global::System.MathF.Floor(x);
    public static float Ceil(float x) => global::System.MathF.Ceiling(x);
    // Same name as System.Math.Ceiling (even when the tcs-system.props alias makes Math
    // TinySystem.Math, Math.Ceiling still works as is)
    public static float Ceiling(float x) => global::System.MathF.Ceiling(x);
    public static float Sqrt(float x) => global::System.MathF.Sqrt(x);
    // Transcendental functions use TcsMath (the same implementation as runtime/math) and return the same results as the tcs C and VM paths,
    // bit for bit
    public static float Sin(float x) => TcsMath.Sin(x);
    public static float Cos(float x) => TcsMath.Cos(x);
    public static float Atan2(float y, float x) => TcsMath.Atan2(y, x);
    // As in tcs C and VM, an exponent of 2 is a multiplication
    public static float Pow(float x, float y) => y == 2.0f ? x * x : TcsMath.Pow(x, y);
    public static float Round(float x) => global::System.MathF.Round(x);
    public static float Round(float x, int digits) =>
        global::System.MathF.Round(x, digits);
    public static int Sign(int x) => System.Math.Sign(x);
    public static int Sign(float x) => global::System.MathF.Sign(x);
    public static float Tan(float x) => TcsMath.Tan(x);
    public static float Log(float x) => TcsMath.Log(x);
    // Special values of MathF.Log(x, newBase), and dedicated functions for bases 2 / 10 (same as tcs2c)
    public static float Log(float x, float newBase)
    {
        if (newBase == 1.0f || (x != 1.0f && (newBase == 0.0f || newBase == float.PositiveInfinity)))
            return float.NaN;
        if (newBase == 2.0f) return TcsMath.Log2(x);
        if (newBase == 10.0f) return TcsMath.Log10(x);
        return TcsMath.Log(x) / TcsMath.Log(newBase);
    }
    public static float Exp(float x) => TcsMath.Exp(x);
}

public static class String
{
    public static bool Contains(string str, string substr) =>
        str.Contains(substr, global::System.StringComparison.Ordinal);
    public static bool IsNullOrEmpty(string? str) =>
        global::System.String.IsNullOrEmpty(str);
    public static int IndexOf(string str, string value) =>
        str.IndexOf(value, global::System.StringComparison.Ordinal);
    public static int IndexOf(string str, string value, int startIndex) =>
        str.IndexOf(value, startIndex, global::System.StringComparison.Ordinal);
    public static string Join(string sep,
        global::System.Collections.Generic.List<string> values) =>
        global::System.String.Join(sep, values);
    public static string Join(string sep, params string[] values) =>
        global::System.String.Join(sep, values);
    public static string Replace(string str, string old, string replacement) =>
        str.Replace(old, replacement, global::System.StringComparison.Ordinal);
    public static bool StartsWith(string str, string prefix) =>
        str.StartsWith(prefix, global::System.StringComparison.Ordinal);
    public static bool EndsWith(string str, string suffix) =>
        str.EndsWith(suffix, global::System.StringComparison.Ordinal);
    public static string Trim(string str) => str.Trim();
    public static string Substring(string str, int start) =>
        str.Substring(start);
    public static string Substring(string str, int start, int length) =>
        str.Substring(start, length);
    public static global::System.Collections.Generic.List<string> Split(
        string str, string sep) =>
        [.. str.Split(sep)];
}

public static class List
{
    public static void Add<T>(
        global::System.Collections.Generic.List<T> list, T item) =>
        list.Add(item);
    public static bool Remove<T>(
        global::System.Collections.Generic.List<T> list, T item) =>
        list.Remove(item);
    public static void RemoveAt<T>(
        global::System.Collections.Generic.List<T> list, int index) =>
        list.RemoveAt(index);
    public static int Count<T>(
        global::System.Collections.Generic.List<T> list) => list.Count;
    public static bool Contains<T>(
        global::System.Collections.Generic.List<T> list, T item) =>
        list.Contains(item);
    public static int IndexOf<T>(
        global::System.Collections.Generic.List<T> list, T item) =>
        list.IndexOf(item);
    public static void Sort<T>(
        global::System.Collections.Generic.List<T> list) => list.Sort();
    public static void Sort<T>(
        global::System.Collections.Generic.List<T> list,
        global::System.Comparison<T> comparison) => list.Sort(comparison);
}

public static class Dict
{
    // tcs Add is an assignment (a duplicate key is overwritten).
    // For parity, delegates to indexer assignment rather than the throwing Dictionary.Add
    public static void Add<TKey, TValue>(
        global::System.Collections.Generic.Dictionary<TKey, TValue> dict,
        TKey key, TValue value)
        where TKey : notnull => dict[key] = value;
    public static bool Remove<TKey, TValue>(
        global::System.Collections.Generic.Dictionary<TKey, TValue> dict,
        TKey key)
        where TKey : notnull => dict.Remove(key);
    public static bool ContainsKey<TKey, TValue>(
        global::System.Collections.Generic.Dictionary<TKey, TValue> dict,
        TKey key)
        where TKey : notnull => dict.ContainsKey(key);
    public static int Count<TKey, TValue>(
        global::System.Collections.Generic.Dictionary<TKey, TValue> dict)
        where TKey : notnull => dict.Count;
    public static global::System.Collections.Generic.List<TKey>
        Keys<TKey, TValue>(
            global::System.Collections.Generic.Dictionary<TKey, TValue> dict)
        where TKey : notnull => [.. dict.Keys];
    public static global::System.Collections.Generic.List<TValue>
        Values<TKey, TValue>(
            global::System.Collections.Generic.Dictionary<TKey, TValue> dict)
        where TKey : notnull => [.. dict.Values];
}
