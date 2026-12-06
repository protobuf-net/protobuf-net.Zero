using System;
using System.Runtime.CompilerServices;

namespace ProtoBuf.Zero;

// Repeated fields on the read side, with no storage at all.
//
// A repeated field's occurrences may be scattered anywhere in the message, interleaved with other
// fields, and (for scalars) either packed or not - parsers must accept both. Copying them out needs
// somewhere to put them, which without a GC means caller-sized storage. Instead, a repeated field
// is a *view*: the message body plus a field number. TryMerge validates every occurrence once (so
// enumerating later cannot fail), and `foreach` decodes them in place, zero-copy.
//
// The cost: each enumeration re-scans the message body. The limit: a view describes one payload,
// so merging a *second* payload into the same view is refused rather than silently dropping the
// first one's elements.

/// <summary>A repeated <c>int32</c> field, packed or not, read lazily from the message.</summary>
public readonly ref struct RepeatedInt32
{
    private readonly ReadOnlySpan<byte> _message;
    private readonly int _field;

    private RepeatedInt32(ReadOnlySpan<byte> message, int field, int count) { _message = message; _field = field; Count = count; }

    public int Count { get; }
    public bool IsEmpty => Count == 0;

    /// <summary>For TryMerge: consume one occurrence of the field, whose tag has just been read.
    /// <paramref name="message"/> is the enclosing message's body, as <see cref="ProtoReader.Remaining"/>
    /// returned it on entry.</summary>
    public static bool TryAccumulate(ref ProtoReader reader, WireType wireType, ReadOnlySpan<byte> message, int field, ref RepeatedInt32 value)
    {
        if (!Repeated.TryContinue(value._message, value._field, message, field)) return false;
        int count = value.Count;
        switch (wireType)
        {
            case WireType.Varint:
                if (!reader.TryReadInt32(out _)) return false;
                count++;
                break;
            case WireType.LengthDelimited:
                if (!reader.TryReadLengthDelimited(out ReadOnlySpan<byte> payload)) return false;
                var packed = new ProtoReader(payload);
                while (!packed.AtEnd)
                {
                    if (!packed.TryReadInt32(out _)) return false;
                    count++;
                }
                break;
            default:
                return false;
        }
        value = new RepeatedInt32(message, field, count);
        return true;
    }

    public Enumerator GetEnumerator() => new(_message, _field);

    public ref struct Enumerator
    {
        private ProtoReader _reader, _packed;
        private readonly int _field;
        private int _current;

        internal Enumerator(ReadOnlySpan<byte> message, int field) { _reader = new ProtoReader(message); _packed = default; _field = field; _current = 0; }

        public readonly int Current => _current;

        public bool MoveNext()
        {
            while (true)
            {
                if (!_packed.AtEnd) return _packed.TryReadInt32(out _current);
                if (!_reader.TryReadTag(out int f, out WireType wt)) return false;
                if (f == _field && wt == WireType.Varint) return _reader.TryReadInt32(out _current);
                if (f == _field && wt == WireType.LengthDelimited)
                {
                    if (!_reader.TryReadLengthDelimited(out ReadOnlySpan<byte> payload)) return false;
                    _packed = new ProtoReader(payload); // an empty packed run is legal; loop round
                    continue;
                }
                if (!_reader.TrySkip(f, wt)) return false;
            }
        }
    }
}

/// <summary>A repeated message field, read lazily: each element is itself a view.</summary>
public readonly ref struct RepeatedMessages<T> where T : IProtoView<T>, allows ref struct
{
    private readonly ReadOnlySpan<byte> _message;
    private readonly int _field;

    private RepeatedMessages(ReadOnlySpan<byte> message, int field, int count) { _message = message; _field = field; Count = count; }

    public int Count { get; }
    public bool IsEmpty => Count == 0;

    /// <summary>For TryMerge: consume (and validate) one occurrence of the field, whose tag has just been read.</summary>
    public static bool TryAccumulate(ref ProtoReader reader, WireType wireType, ReadOnlySpan<byte> message, int field, ref RepeatedMessages<T> value)
    {
        if (wireType != WireType.LengthDelimited || !Repeated.TryContinue(value._message, value._field, message, field)) return false;
        T probe = default!;
        if (!ProtoSerializer.TryMergeMessage(ref reader, ref probe)) return false;
        value = new RepeatedMessages<T>(message, field, value.Count + 1);
        return true;
    }

    public Enumerator GetEnumerator() => new(_message, _field);

    public ref struct Enumerator
    {
        private ProtoReader _reader;
        private readonly int _field;
        private T _current;

        internal Enumerator(ReadOnlySpan<byte> message, int field) { _reader = new ProtoReader(message); _field = field; _current = default!; }

        public readonly T Current => _current;

        public bool MoveNext()
        {
            while (_reader.TryReadTag(out int f, out WireType wt))
            {
                if (f == _field && wt == WireType.LengthDelimited)
                {
                    _current = default!; // each occurrence is a new element, not a merge into the last
                    return ProtoSerializer.TryMergeMessage(ref _reader, ref _current);
                }
                if (!_reader.TrySkip(f, wt)) return false;
            }
            return false;
        }
    }
}

internal static class Repeated
{
    // A view is either unset, or already over this very message (another occurrence in the same
    // payload). Anything else is a second payload being merged in, which a view cannot represent.
    public static bool TryContinue(ReadOnlySpan<byte> existing, int existingField, ReadOnlySpan<byte> message, int field)
    {
        if (existingField == 0) return true;
        return existingField == field && existing.Length == message.Length
            && Unsafe.AreSame(ref Unsafe.AsRef(in existing.GetPinnableReference()), ref Unsafe.AsRef(in message.GetPinnableReference()));
    }
}
