// Protobuf wire primitives for a zero-runtime world:
//  - no exceptions: every operation reports failure (writer: sticky Overflow; reader: bool)
//  - no GC: the caller owns the buffer; nothing here allocates
//  - no strings out: decoded text is a (byte*, length) view into the payload (zero-copy)

internal enum WireType : uint
{
    Varint = 0,
    Fixed64 = 1,
    LengthDelimited = 2,
    StartGroup = 3,
    EndGroup = 4,
    Fixed32 = 5,
}

internal unsafe struct Utf8View
{
    public byte* Ptr;
    public int Length;
}

internal unsafe struct ProtoWriter
{
    private byte* _buf;
    private int _pos, _cap;
    public bool Overflow;

    public ProtoWriter(byte* buffer, int capacity)
    {
        _buf = buffer; _cap = capacity; _pos = 0; Overflow = false;
    }

    public int Length => _pos;
    public byte* Buffer => _buf;

    public void WriteTag(int field, WireType wireType) => WriteVarint(((ulong)(uint)field << 3) | (uint)wireType);

    public void WriteVarint(ulong value)
    {
        if (_cap - _pos < 10 && _cap - _pos < Sizes.Varint(value)) { Overflow = true; return; }
        while (value >= 0x80)
        {
            _buf[_pos++] = (byte)(value | 0x80);
            value >>= 7;
        }
        _buf[_pos++] = (byte)value;
    }

    // int32 is sign-extended to 64 bits on the wire: a negative value always takes 10 bytes.
    public void WriteInt32(int value) => WriteVarint((ulong)(long)value);
    public void WriteSInt64(long value) => WriteVarint(Sizes.ZigZag(value));

    public void WriteFixed32(uint value)
    {
        if (_cap - _pos < 4) { Overflow = true; return; }
        _buf[_pos++] = (byte)value;
        _buf[_pos++] = (byte)(value >> 8);
        _buf[_pos++] = (byte)(value >> 16);
        _buf[_pos++] = (byte)(value >> 24);
    }

    public void WriteFixed64(ulong value)
    {
        if (_cap - _pos < 8) { Overflow = true; return; }
        for (int i = 0; i < 8; i++) { _buf[_pos++] = (byte)value; value >>= 8; }
    }

    public void WriteDouble(double value) => WriteFixed64(*(ulong*)&value);

    // Length prefix + UTF-16 -> UTF-8 transcode straight into the buffer.
    public void WriteString(string value)
    {
        int bytes = Sizes.Utf8(value);
        WriteVarint((uint)bytes);
        if (_cap - _pos < bytes) { Overflow = true; return; }
        fixed (char* chars = value)
        {
            _pos += Utf8.Encode(chars, value.Length, _buf + _pos);
        }
    }

    public void WriteBytes(byte* data, int length)
    {
        WriteVarint((uint)length);
        if (_cap - _pos < length) { Overflow = true; return; }
        for (int i = 0; i < length; i++) _buf[_pos++] = data[i];
    }
}

internal unsafe struct ProtoReader
{
    private byte* _p, _end;

    public ProtoReader(byte* data, int length) { _p = data; _end = data + length; }

    public bool AtEnd => _p >= _end;

    // false at end of input or on a malformed tag; field 0 is never valid.
    public bool TryReadTag(out int field, out WireType wireType)
    {
        field = 0; wireType = 0;
        if (_p >= _end) return false;
        if (!TryReadVarint(out ulong tag)) return false;
        field = (int)(tag >> 3);
        wireType = (WireType)(uint)(tag & 7);
        return field > 0 && tag >> 3 <= 0x1FFFFFFF;
    }

    public bool TryReadVarint(out ulong value)
    {
        value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (_p >= _end) return false;
            byte b = *_p++;
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return true;
        }
        return false; // more than 10 bytes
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
        if (_end - _p < 4) return false;
        value = (uint)_p[0] | (uint)_p[1] << 8 | (uint)_p[2] << 16 | (uint)_p[3] << 24;
        _p += 4;
        return true;
    }

    public bool TryReadFixed64(out ulong value)
    {
        value = 0;
        if (_end - _p < 8) return false;
        for (int i = 7; i >= 0; i--) value = value << 8 | _p[i];
        _p += 8;
        return true;
    }

    public bool TryReadDouble(out double value)
    {
        bool ok = TryReadFixed64(out ulong raw);
        value = *(double*)&raw;
        return ok;
    }

    // A length-delimited payload, as a view into the input. Strings are not validated as UTF-8.
    public bool TryReadLengthDelimited(out byte* data, out int length)
    {
        data = null; length = 0;
        if (!TryReadVarint(out ulong len)) return false;
        if (len > (ulong)(_end - _p)) return false; // overrun: the declared length exceeds the input
        data = _p; length = (int)len;
        _p += length;
        return true;
    }

    public bool TryReadString(out Utf8View value)
    {
        bool ok = TryReadLengthDelimited(out byte* data, out int length);
        value.Ptr = data; value.Length = length;
        return ok;
    }

    // A nested message reader over exactly the sub-message's bytes.
    public bool TryReadSubMessage(out ProtoReader sub)
    {
        bool ok = TryReadLengthDelimited(out byte* data, out int length);
        sub = new ProtoReader(data, length);
        return ok;
    }

    public bool TrySkip(int field, WireType wireType) => TrySkip(field, wireType, 0);

    private bool TrySkip(int field, WireType wireType, int depth)
    {
        switch (wireType)
        {
            case WireType.Varint: return TryReadVarint(out _);
            case WireType.Fixed64: return TryReadFixed64(out _);
            case WireType.Fixed32: return TryReadFixed32(out _);
            case WireType.LengthDelimited: return TryReadLengthDelimited(out _, out _);
            case WireType.StartGroup:
                if (depth >= 64) return false; // no exceptions, but recursion is still finite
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

internal static unsafe class Sizes
{
    public static int Varint(ulong value)
    {
        int n = 1;
        while (value >= 0x80) { value >>= 7; n++; }
        return n;
    }

    public static ulong ZigZag(long value) => (ulong)((value << 1) ^ (value >> 63));

    public static int Tag(int field) => Varint((ulong)(uint)field << 3);

    public static int Utf8(string value)
    {
        fixed (char* chars = value) return global::Utf8.Count(chars, value.Length);
    }

    public static int LengthDelimited(int payload) => Varint((uint)payload) + payload;
}

// UTF-16 -> UTF-8 without the BCL. A lone surrogate becomes U+FFFD, as Encoding.UTF8 does.
internal static unsafe class Utf8
{
    public static int Count(char* s, int length)
    {
        int bytes = 0;
        for (int i = 0; i < length; i++)
        {
            uint c = s[i];
            if (c < 0x80) bytes += 1;
            else if (c < 0x800) bytes += 2;
            else if (IsHigh(c) && i + 1 < length && IsLow(s[i + 1])) { bytes += 4; i++; }
            else bytes += 3; // BMP, or a lone surrogate replaced by U+FFFD
        }
        return bytes;
    }

    public static int Encode(char* s, int length, byte* dest)
    {
        byte* d = dest;
        for (int i = 0; i < length; i++)
        {
            uint c = s[i];
            if (c < 0x80)
            {
                *d++ = (byte)c;
            }
            else if (c < 0x800)
            {
                *d++ = (byte)(0xC0 | c >> 6);
                *d++ = (byte)(0x80 | (c & 0x3F));
            }
            else if (IsHigh(c) && i + 1 < length && IsLow(s[i + 1]))
            {
                uint cp = 0x10000 + ((c - 0xD800) << 10) + (s[++i] - 0xDC00u);
                *d++ = (byte)(0xF0 | cp >> 18);
                *d++ = (byte)(0x80 | ((cp >> 12) & 0x3F));
                *d++ = (byte)(0x80 | ((cp >> 6) & 0x3F));
                *d++ = (byte)(0x80 | (cp & 0x3F));
            }
            else
            {
                if (c >= 0xD800 && c <= 0xDFFF) c = 0xFFFD;
                *d++ = (byte)(0xE0 | c >> 12);
                *d++ = (byte)(0x80 | ((c >> 6) & 0x3F));
                *d++ = (byte)(0x80 | (c & 0x3F));
            }
        }
        return (int)(d - dest);
    }

    private static bool IsHigh(uint c) => c >= 0xD800 && c <= 0xDBFF;
    private static bool IsLow(uint c) => c >= 0xDC00 && c <= 0xDFFF;
}
