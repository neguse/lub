using System.Collections.Generic;
using TcsC;
using TinySystem.Text;

namespace TcsVm;

/// <summary>Helpers for .tcsb byte sequences. Bytes are a List of int from 0 to 255 (little-endian writes are the same as TcsC.TypeTable).
/// Passed to the host as a string with one character per byte (ToByteString).</summary>
public static class VBytes
{
    public static void U8(List<int> w, int v)
    {
        w.Add(v & 255);
    }

    public static void U16(List<int> w, int v)
    {
        w.Add(v & 255);
        w.Add(v >> 8 & 255);
    }

    public static void I32(List<int> w, int v)
    {
        w.Add(v & 255);
        w.Add(v >> 8 & 255);
        w.Add(v >> 16 & 255);
        w.Add(v >> 24 & 255);
    }

    public static void Bytes(List<int> w, List<int> bytes)
    {
        foreach (var b in bytes) w.Add(b);
    }

    /// <summary>UTF-8 bytes of a string.</summary>
    public static List<int> Utf8(string s)
    {
        var u = new Utf8Bytes(s);
        var r = new List<int>();
        for (int i = 0; i < u.Length; i++) r.Add(u[i]);
        return r;
    }

    /// <summary>A string with one character per byte (the form passed to the host's WriteBinaryAtomic and to standard output).</summary>
    public static string ToByteString(List<int> bytes)
    {
        // The string of one character of each byte, made once for the call: a byte takes its string rather than a new one.
        // It is not kept after the call, so it adds nothing to the heap a compile leaves
        var chars = new List<string>();
        for (int c = 0; c < 256; c++) chars.Add(((char)c).ToString());
        var parts = new List<string>();
        var chunk = new List<string>();
        foreach (var b in bytes)
        {
            chunk.Add(chars[b]);
            if (chunk.Count == 4096)
            {
                parts.Add(string.Join("", chunk));
                chunk = new List<string>();
            }
        }
        parts.Add(string.Join("", chunk));
        return string.Join("", parts);
    }

    private static string Base64Chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

    private static string B64(int i) => new Utf8Bytes(Base64Chars).Slice(i, 1).ToString();

    /// <summary>base64 (RFC 4648, with = padding; same as .NET's Convert.ToBase64String).</summary>
    // Two characters per 12 bits (4096 entries; built on the first call).
    // The table is set once it is whole, so a conversion that runs at the same time sees no table or a whole one
    private static List<string>? _base64Pairs;

    private static List<string> Base64Pairs()
    {
        if (_base64Pairs != null) return _base64Pairs;
        var pairs = new List<string>();
        for (int k = 0; k < 4096; k++) pairs.Add(B64(k >> 6) + B64(k & 63));
        _base64Pairs = pairs;
        return pairs;
    }

    public static string Base64(List<int> bytes)
    {
        var pairs = Base64Pairs();
        var parts = new List<string>();
        int n = bytes.Count;
        int i = 0;
        while (i + 2 < n)
        {
            int v = bytes[i] << 16 | bytes[i + 1] << 8 | bytes[i + 2];
            parts.Add(pairs[v >> 12]);
            parts.Add(pairs[v & 4095]);
            i += 3;
        }
        if (n - i == 1)
        {
            int v = bytes[i] << 16;
            parts.Add(B64(v >> 18 & 63) + B64(v >> 12 & 63) + "==");
        }
        else if (n - i == 2)
        {
            int v = bytes[i] << 16 | bytes[i + 1] << 8;
            parts.Add(B64(v >> 18 & 63) + B64(v >> 12 & 63) + B64(v >> 6 & 63) + "=");
        }
        return string.Join("", parts);
    }

    private static string HexDigits = "0123456789abcdef";

    /// <summary>Hex of a 32-bit pattern (8 digits, lowercase).</summary>
    public static string Hex8(int v)
    {
        var parts = new List<string>();
        for (int k = 7; k >= 0; k--) parts.Add(new Utf8Bytes(HexDigits).Slice(v >> (k * 4) & 15, 1).ToString());
        return string.Join("", parts);
    }
}
