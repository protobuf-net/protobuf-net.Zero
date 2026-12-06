using System;

namespace ProtoBuf.Zero;

/// <summary>
/// Reads protobuf from a span by slicing it down as it goes. No exceptions: every read returns
/// false on truncated or malformed input. Length-delimited values come back as views into the
/// input - nothing is copied and nothing allocated.
/// </summary>
public ref struct ProtoReader
{
    private ReadOnlySpan<byte> _remaining;

    public ProtoReader(ReadOnlySpan<byte> source) { _remaining = source; }

    public bool AtEnd => _remaining.IsEmpty;

    /// <summary>What is left to read. At the start of <c>TryMerge</c>, that is the whole message body.</summary>
    public readonly ReadOnlySpan<byte> Remaining => _remaining;

    // false at end of input, or on a malformed tag; field 0 is never valid.
    public bool TryReadTag(out int field, out WireType wireType)
    {
        field = 0; wireType = 0;
        if (_remaining.IsEmpty || !TryReadVarint(out ulong tag)) return false;
        if (tag >> 3 is 0 or > 0x1FFFFFFF) return false;
        field = (int)(tag >> 3);
        wireType = (WireType)(uint)(tag & 7);
        return true;
    }

    public bool TryReadVarint(out ulong value)
    {
        value = 0;
        for (int i = 0; i < 10 && i < _remaining.Length; i++)
        {
            byte b = _remaining[i];
            value |= (ulong)(b & 0x7F) << (7 * i);
            if (b < 0x80)
            {
                _remaining = _remaining.Slice(i + 1);
                return true;
            }
        }
        return false; // truncated, or more than 10 bytes
    }

    public bool TryReadInt32(out int value)
    {
        bool ok = TryReadVarint(out ulong raw);
        value = (int)raw; // truncation is the protobuf rule for int32
        return ok;
    }

    public bool TryReadSInt64(out long value)
    {
        bool ok = TryReadVarint(out ulong raw);
        value = (long)(raw >> 1) ^ -(long)(raw & 1);
        return ok;
    }

    public bool TryReadFixed32(out uint value)
    {
        value = 0;
        if (_remaining.Length < 4) return false;
        value = _remaining[0] | (uint)_remaining[1] << 8 | (uint)_remaining[2] << 16 | (uint)_remaining[3] << 24;
        _remaining = _remaining.Slice(4);
        return true;
    }

    public bool TryReadFixed64(out ulong value)
    {
        value = 0;
        if (_remaining.Length < 8) return false;
        for (int i = 7; i >= 0; i--) value = value << 8 | _remaining[i];
        _remaining = _remaining.Slice(8);
        return true;
    }

    public unsafe bool TryReadDouble(out double value)
    {
        bool ok = TryReadFixed64(out ulong raw);
        value = *(double*)&raw;
        return ok;
    }

    // A view into the input. Strings are not validated as UTF-8.
    public bool TryReadLengthDelimited(out ReadOnlySpan<byte> value)
    {
        value = default;
        if (!TryReadVarint(out ulong length)) return false;
        if (length > (ulong)_remaining.Length) return false; // declared length overruns the input
        value = _remaining.Slice(0, (int)length);
        _remaining = _remaining.Slice((int)length);
        return true;
    }

    // Packed int32 into caller storage, appending after `count` (repeated fields merge).
    // No GC means no growable list: running out of storage is a failure, not a resize.
    public bool TryReadPackedInt32(Span<int> storage, ref int count)
    {
        if (!TryReadLengthDelimited(out ReadOnlySpan<byte> payload)) return false;
        var packed = new ProtoReader(payload);
        while (!packed.AtEnd)
        {
            if (!packed.TryReadInt32(out int value) || count >= storage.Length) return false;
            storage[count++] = value;
        }
        return true;
    }

    public bool TrySkip(int field, WireType wireType) => TrySkip(field, wireType, 0);

    private bool TrySkip(int field, WireType wireType, int depth)
    {
        switch (wireType)
        {
            case WireType.Varint: return TryReadVarint(out _);
            case WireType.Fixed64: return TryReadFixed64(out _);
            case WireType.Fixed32: return TryReadFixed32(out _);
            case WireType.LengthDelimited: return TryReadLengthDelimited(out _);
            case WireType.StartGroup:
                if (depth >= 64) return false; // no exceptions, but recursion is still bounded
                while (TryReadTag(out int f, out WireType wt))
                {
                    if (wt == WireType.EndGroup) return f == field;
                    if (!TrySkip(f, wt, depth + 1)) return false;
                }
                return false; // unterminated group
            default: return false; // EndGroup outside a group, or 6/7
        }
    }
}

public static class Sizes
{
    public static int Varint(ulong value)
    {
        int n = 1;
        while (value >= 0x80) { value >>= 7; n++; }
        return n;
    }

    public static ulong ZigZag(long value) => (ulong)((value << 1) ^ (value >> 63));
    public static int Tag(int field) => Varint((ulong)(uint)field << 3);
    public static int Int32(int value) => Varint((ulong)(long)value);
    public static int LengthDelimited(int payload) => Varint((uint)payload) + payload;
    public static int String(ReadOnlySpan<char> value) => LengthDelimited(Utf8.Count(value));

    public static int PackedInt32(ReadOnlySpan<int> values)
    {
        int size = 0;
        foreach (int value in values) size += Int32(value);
        return size;
    }
}

// UTF-16 -> UTF-8 without the BCL. A lone surrogate becomes U+FFFD, as Encoding.UTF8 does.
public static class Utf8
{
    public static int Count(ReadOnlySpan<char> s)
    {
        int bytes = 0;
        for (int i = 0; i < s.Length; i++)
        {
            uint c = s[i];
            if (c < 0x80) bytes += 1;
            else if (c < 0x800) bytes += 2;
            else if (IsHigh(c) && i + 1 < s.Length && IsLow(s[i + 1])) { bytes += 4; i++; }
            else bytes += 3; // BMP, or a lone surrogate replaced by U+FFFD
        }
        return bytes;
    }

    public static int Encode(ReadOnlySpan<char> s, Span<byte> d)
    {
        int o = 0;
        for (int i = 0; i < s.Length; i++)
        {
            uint c = s[i];
            if (c < 0x80)
            {
                d[o++] = (byte)c;
            }
            else if (c < 0x800)
            {
                d[o++] = (byte)(0xC0 | c >> 6);
                d[o++] = (byte)(0x80 | (c & 0x3F));
            }
            else if (IsHigh(c) && i + 1 < s.Length && IsLow(s[i + 1]))
            {
                uint cp = 0x10000 + ((c - 0xD800) << 10) + (s[++i] - 0xDC00u);
                d[o++] = (byte)(0xF0 | cp >> 18);
                d[o++] = (byte)(0x80 | ((cp >> 12) & 0x3F));
                d[o++] = (byte)(0x80 | ((cp >> 6) & 0x3F));
                d[o++] = (byte)(0x80 | (cp & 0x3F));
            }
            else
            {
                if (c >= 0xD800 && c <= 0xDFFF) c = 0xFFFD;
                d[o++] = (byte)(0xE0 | c >> 12);
                d[o++] = (byte)(0x80 | ((c >> 6) & 0x3F));
                d[o++] = (byte)(0x80 | (c & 0x3F));
            }
        }
        return o;
    }

    private static bool IsHigh(uint c) => c >= 0xD800 && c <= 0xDBFF;
    private static bool IsLow(uint c) => c >= 0xDC00 && c <= 0xDFFF;
}
