namespace Pack;

// The plain values as bytes, by the table in chapter 6 of docs/tcs/design.md.
class ByteWriter
{
    public List<byte> Bytes = [];

    public void WriteByte(byte value)
    {
        Bytes.Add(value);
    }

    public void WriteBool(bool value)
    {
        Bytes.Add((byte)(value ? 1 : 0));
    }

    public void WriteInt(int value)
    {
        WriteLong(value);
    }

    // The sign becomes the lowest bit, so that numbers near zero are short on both sides of it.
    public void WriteLong(long value)
    {
        var rest = (value << 1) ^ (value >> 63);
        while (rest < 0 || rest > 127)
        {
            Bytes.Add((byte)((rest & 127) | 128));
            rest >>>= 7;
        }
        Bytes.Add((byte)rest);
    }

    public void WriteFloat(float value)
    {
        WriteBits(BitsOf(value, 23, 127), 4);
    }

    public void WriteDouble(double value)
    {
        WriteBits(BitsOf(value, 52, 1023), 8);
    }

    public void WriteString(string value)
    {
        var bytes = value.Utf8();
        WriteInt(bytes.Count);
        foreach (var one in bytes) Bytes.Add(one);
    }

    public void WriteOptionalInt(int? value)
    {
        WriteBool(value != null);
        if (value is { } number) WriteInt(number);
    }

    public void WriteInts(List<int> values)
    {
        WriteInt(values.Count);
        foreach (var value in values) WriteInt(value);
    }

    void WriteBits(long bits, int count)
    {
        for (var i = 0; i < count; i++) Bytes.Add((byte)(bits >>> (i * 8)));
    }

    // The bits of a number in IEEE 754, whose fraction has `fractionBits` bits and whose exponent is stored with `bias` added.
    static long BitsOf(double value, int fractionBits, int bias)
    {
        var one = 1L << fractionBits;
        var special = (bias * 2 + 1) * one;
        if (double.IsNaN(value)) return special | (one >> 1);
        // -0 is not below 0, but 1 / -0 is.
        var sign = value < 0 || 1 / value < 0 ? (bias + 1) * 2 * one : 0;
        var size = Math.Abs(value);
        if (size == double.PositiveInfinity) return sign | special;
        var exponent = 0;
        while (size >= 2)
        {
            size /= 2;
            exponent++;
        }
        while (size < 1 && exponent > 1 - bias)
        {
            size *= 2;
            exponent--;
        }
        // The smallest numbers have no 1 before the fraction, and 0 as their stored exponent.
        if (size < 1) return sign | (long)(size * one);
        return sign | ((exponent + bias) * one) | (long)((size - 1) * one);
    }
}
