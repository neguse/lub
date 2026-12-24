namespace Pack;

// The plain values as bytes, by the table in chapter 7 of docs/tcs/design.md.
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
        WriteBits(Bits.OfFloat(value), 4);
    }

    public void WriteDouble(double value)
    {
        WriteBits(Bits.OfDouble(value), 8);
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
}
