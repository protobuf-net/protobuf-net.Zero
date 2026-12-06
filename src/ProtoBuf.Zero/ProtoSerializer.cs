using System;

namespace ProtoBuf.Zero;

// Serialization is resolved at compile time: a contract implements these with static members,
// and the generic entry points below bind to them per instantiation. No virtual dispatch, no
// interface casts, no type lookups - which is what lets them work with no runtime at all.
//
// `allows ref struct` matters: a contract or view holding spans must be a ref struct, and
// without it a ref struct cannot be a generic argument.

/// <summary>A type that can be written: an "owned" shape, holding the values to serialize.</summary>
public interface IProtoMessage<TSelf> where TSelf : IProtoMessage<TSelf>, allows ref struct
{
    static abstract int Measure(in TSelf value);
    static abstract void Write(ref ProtoWriter writer, in TSelf value);
}

/// <summary>A type that can be read into: usually a zero-copy "view" over the payload.</summary>
public interface IProtoView<TSelf> where TSelf : IProtoView<TSelf>, allows ref struct
{
    // Merge semantics, as protobuf requires: fields already set stay set unless overwritten.
    static abstract bool TryMerge(ref ProtoReader reader, ref TSelf value);
}

public static class ProtoSerializer
{
    public static int Measure<T>(in T value) where T : IProtoMessage<T>, allows ref struct
        => T.Measure(in value);

    public static bool TrySerialize<T>(in T value, Span<byte> destination, out int bytesWritten)
        where T : IProtoMessage<T>, allows ref struct
    {
        var writer = new ProtoWriter(destination);
        T.Write(ref writer, in value);
        bytesWritten = writer.Overflow ? 0 : writer.Length;
        return !writer.Overflow;
    }

    public static bool TryDeserialize<T>(ReadOnlySpan<byte> source, ref T value)
        where T : IProtoView<T>, allows ref struct
    {
        var reader = new ProtoReader(source);
        return T.TryMerge(ref reader, ref value) && reader.AtEnd;
    }

    // ---- helpers for generated code: nested messages ----

    public static int MeasureMessage<T>(int field, in T value) where T : IProtoMessage<T>, allows ref struct
        => Sizes.Tag(field) + Sizes.LengthDelimited(T.Measure(in value));

    // Measure-then-write, as protobuf-net does: no back-patching, no scratch buffer.
    public static void WriteMessage<T>(ref ProtoWriter writer, int field, in T value) where T : IProtoMessage<T>, allows ref struct
    {
        writer.WriteTag(field, WireType.LengthDelimited);
        writer.WriteVarint((uint)T.Measure(in value));
        T.Write(ref writer, in value);
    }

    public static bool TryMergeMessage<T>(ref ProtoReader reader, ref T value) where T : IProtoView<T>, allows ref struct
    {
        if (!reader.TryReadLengthDelimited(out ReadOnlySpan<byte> payload)) return false;
        var sub = new ProtoReader(payload);
        return T.TryMerge(ref sub, ref value) && sub.AtEnd;
    }
}
