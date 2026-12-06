// Hand-written stand-in for what a generator would emit, for this schema:
//
//   message Address { string city = 1; int32 zip = 2; }
//   message Person {
//     int32 id = 1;
//     string name = 2;
//     repeated int32 scores = 3 [packed = true];
//     Address address = 4;
//     sint64 delta = 5;
//     int32 temperature = 6;
//     double balance = 7;
//     fixed32 flags = 8;
//   }
//
// Two shapes per message: an "owned" one to write from (strings are string literals, the
// repeated field is caller memory), and a "view" one to read into (zero-copy over the input).

internal struct Address
{
    public string City;
    public int Zip;
}

internal unsafe struct Person
{
    public int Id;
    public string Name;
    public int* Scores;
    public int ScoreCount;
    public bool HasAddress;
    public Address Address;
    public long Delta;
    public int Temperature;
    public double Balance;
    public uint Flags;
}

internal struct AddressView
{
    public Utf8View City;
    public int Zip;
}

internal unsafe struct PersonView
{
    public int Id;
    public Utf8View Name;
    public int* Scores;        // caller-supplied storage
    public int ScoreCapacity;
    public int ScoreCount;
    public bool HasAddress;
    public AddressView Address;
    public long Delta;
    public int Temperature;
    public double Balance;
    public uint Flags;
}

internal static unsafe class AddressSerializer
{
    public static int Measure(ref Address value)
    {
        int size = 0;
        if (value.City != null) size += Sizes.Tag(1) + Sizes.LengthDelimited(Sizes.Utf8(value.City));
        if (value.Zip != 0) size += Sizes.Tag(2) + Sizes.Varint((ulong)(long)value.Zip);
        return size;
    }

    public static void Write(ref ProtoWriter writer, ref Address value)
    {
        if (value.City != null) { writer.WriteTag(1, WireType.LengthDelimited); writer.WriteString(value.City); }
        if (value.Zip != 0) { writer.WriteTag(2, WireType.Varint); writer.WriteInt32(value.Zip); }
    }

    public static bool Read(ref ProtoReader reader, ref AddressView value)
    {
        while (reader.TryReadTag(out int field, out WireType wt))
        {
            bool ok;
            switch (field)
            {
                case 1 when wt == WireType.LengthDelimited: ok = reader.TryReadString(out value.City); break;
                case 2 when wt == WireType.Varint: ok = reader.TryReadInt32(out value.Zip); break;
                default: ok = reader.TrySkip(field, wt); break;
            }
            if (!ok) return false;
        }
        return reader.AtEnd;
    }
}

internal static unsafe class PersonSerializer
{
    public static int Measure(ref Person value)
    {
        int size = 0;
        if (value.Id != 0) size += Sizes.Tag(1) + Sizes.Varint((ulong)(long)value.Id);
        if (value.Name != null) size += Sizes.Tag(2) + Sizes.LengthDelimited(Sizes.Utf8(value.Name));
        if (value.ScoreCount != 0) size += Sizes.Tag(3) + Sizes.LengthDelimited(PackedScoresSize(ref value));
        if (value.HasAddress) size += Sizes.Tag(4) + Sizes.LengthDelimited(AddressSerializer.Measure(ref value.Address));
        if (value.Delta != 0) size += Sizes.Tag(5) + Sizes.Varint(Sizes.ZigZag(value.Delta));
        if (value.Temperature != 0) size += Sizes.Tag(6) + Sizes.Varint((ulong)(long)value.Temperature);
        if (value.Balance != 0) size += Sizes.Tag(7) + 8;
        if (value.Flags != 0) size += Sizes.Tag(8) + 4;
        return size;
    }

    private static int PackedScoresSize(ref Person value)
    {
        int size = 0;
        for (int i = 0; i < value.ScoreCount; i++) size += Sizes.Varint((ulong)(long)value.Scores[i]);
        return size;
    }

    public static void Write(ref ProtoWriter writer, ref Person value)
    {
        if (value.Id != 0) { writer.WriteTag(1, WireType.Varint); writer.WriteInt32(value.Id); }
        if (value.Name != null) { writer.WriteTag(2, WireType.LengthDelimited); writer.WriteString(value.Name); }
        if (value.ScoreCount != 0)
        {
            writer.WriteTag(3, WireType.LengthDelimited);
            writer.WriteVarint((uint)PackedScoresSize(ref value));
            for (int i = 0; i < value.ScoreCount; i++) writer.WriteInt32(value.Scores[i]);
        }
        if (value.HasAddress)
        {
            // Measure-then-write, as protobuf-net does: no back-patching, no scratch buffer.
            writer.WriteTag(4, WireType.LengthDelimited);
            writer.WriteVarint((uint)AddressSerializer.Measure(ref value.Address));
            AddressSerializer.Write(ref writer, ref value.Address);
        }
        if (value.Delta != 0) { writer.WriteTag(5, WireType.Varint); writer.WriteSInt64(value.Delta); }
        if (value.Temperature != 0) { writer.WriteTag(6, WireType.Varint); writer.WriteInt32(value.Temperature); }
        if (value.Balance != 0) { writer.WriteTag(7, WireType.Fixed64); writer.WriteDouble(value.Balance); }
        if (value.Flags != 0) { writer.WriteTag(8, WireType.Fixed32); writer.WriteFixed32(value.Flags); }
    }

    public static bool Read(ref ProtoReader reader, ref PersonView value)
    {
        while (reader.TryReadTag(out int field, out WireType wt))
        {
            bool ok;
            switch (field)
            {
                case 1 when wt == WireType.Varint: ok = reader.TryReadInt32(out value.Id); break;
                case 2 when wt == WireType.LengthDelimited: ok = reader.TryReadString(out value.Name); break;
                case 3 when wt == WireType.LengthDelimited: ok = ReadPackedScores(ref reader, ref value); break;
                case 3 when wt == WireType.Varint: // parsers must accept unpacked too
                    ok = reader.TryReadInt32(out int one) && AddScore(ref value, one);
                    break;
                case 4 when wt == WireType.LengthDelimited:
                    // Repeated occurrences of a sub-message merge, so read into the existing view.
                    ok = reader.TryReadSubMessage(out ProtoReader sub) && AddressSerializer.Read(ref sub, ref value.Address);
                    value.HasAddress = true;
                    break;
                case 5 when wt == WireType.Varint: ok = reader.TryReadSInt64(out value.Delta); break;
                case 6 when wt == WireType.Varint: ok = reader.TryReadInt32(out value.Temperature); break;
                case 7 when wt == WireType.Fixed64: ok = reader.TryReadDouble(out value.Balance); break;
                case 8 when wt == WireType.Fixed32: ok = reader.TryReadFixed32(out value.Flags); break;
                default: ok = reader.TrySkip(field, wt); break;
            }
            if (!ok) return false;
        }
        return reader.AtEnd;
    }

    private static bool ReadPackedScores(ref ProtoReader reader, ref PersonView value)
    {
        if (!reader.TryReadSubMessage(out ProtoReader packed)) return false;
        while (!packed.AtEnd)
        {
            if (!packed.TryReadInt32(out int score) || !AddScore(ref value, score)) return false;
        }
        return true;
    }

    // No GC, no growable list: the caller sized the storage, and running out is a failure.
    private static bool AddScore(ref PersonView value, int score)
    {
        if (value.ScoreCount >= value.ScoreCapacity) return false;
        value.Scores[value.ScoreCount++] = score;
        return true;
    }
}
