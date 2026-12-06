using System;

namespace ProtoBuf.Zero;

public enum WireType : uint
{
    Varint = 0,
    Fixed64 = 1,
    LengthDelimited = 2,
    StartGroup = 3,
    EndGroup = 4,
    Fixed32 = 5,
}

/// <summary>
/// Writes protobuf into a caller-supplied span. No exceptions: running out of space sets the
/// sticky <see cref="Overflow"/> flag and every later write is a no-op.
/// </summary>
public ref struct ProtoWriter
{
    private readonly Span<byte> _buffer;
    private int _pos;

    public ProtoWriter(Span<byte> buffer)
    {
        _buffer = buffer;
        _pos = 0;
        Overflow = false;
    }

    public bool Overflow { get; private set; }
    public int Length => _pos;
    public ReadOnlySpan<byte> Written => _buffer.Slice(0, _pos);

    private Span<byte> Reserve(int bytes)
    {
        if (Overflow || _buffer.Length - _pos < bytes)
        {
            Overflow = true;
            return default;
        }
        Span<byte> span = _buffer.Slice(_pos, bytes);
        _pos += bytes;
        return span;
    }

    public void WriteTag(int field, WireType wireType) => WriteVarint(((ulong)(uint)field << 3) | (uint)wireType);

    public void WriteVarint(ulong value)
    {
        Span<byte> span = Reserve(Sizes.Varint(value));
        if (span.IsEmpty) return;
        int i = 0;
        while (value >= 0x80)
        {
            span[i++] = (byte)(value | 0x80);
            value >>= 7;
        }
        span[i] = (byte)value;
    }

    // int32 is sign-extended to 64 bits on the wire: a negative value always takes 10 bytes.
    public void WriteInt32(int value) => WriteVarint((ulong)(long)value);
    public void WriteSInt64(long value) => WriteVarint(Sizes.ZigZag(value));

    public void WriteFixed32(uint value)
    {
        Span<byte> span = Reserve(4);
        if (span.IsEmpty) return;
        span[0] = (byte)value;
        span[1] = (byte)(value >> 8);
        span[2] = (byte)(value >> 16);
        span[3] = (byte)(value >> 24);
    }

    public void WriteFixed64(ulong value)
    {
        Span<byte> span = Reserve(8);
        if (span.IsEmpty) return;
        for (int i = 0; i < 8; i++) { span[i] = (byte)value; value >>= 8; }
    }

    public unsafe void WriteDouble(double value) => WriteFixed64(*(ulong*)&value);

    // Length prefix, then UTF-16 transcoded straight into the buffer.
    public void WriteString(ReadOnlySpan<char> value)
    {
        int bytes = Utf8.Count(value);
        WriteVarint((uint)bytes);
        Span<byte> span = Reserve(bytes);
        if (!span.IsEmpty) Utf8.Encode(value, span);
    }

    public void WriteBytes(ReadOnlySpan<byte> value)
    {
        WriteVarint((uint)value.Length);
        Span<byte> span = Reserve(value.Length);
        if (!span.IsEmpty) value.TryCopyTo(span);
    }

    public void WritePackedInt32(int field, ReadOnlySpan<int> values)
    {
        if (values.IsEmpty) return;
        WriteTag(field, WireType.LengthDelimited);
        WriteVarint((uint)Sizes.PackedInt32(values));
        foreach (int value in values) WriteInt32(value);
    }
}
