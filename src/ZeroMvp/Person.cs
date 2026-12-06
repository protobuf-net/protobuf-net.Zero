using System;
using ProtoBuf.Zero;

// The schema, as protobuf:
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
//     repeated Address history = 9;
//   }
//
// Each message has two shapes: an *owned* one to write from, and a *view* to read into, which
// borrows from the payload. The annotated declarations are what a consumer would write.
//
// Repeated members are anything `foreach` can walk: spans here, so this file compiles for the zero
// exe and for an ordinary .NET app alike. On the read side they are lazy views over the payload,
// so a view needs no storage at all.

[ProtoContract]
internal ref partial struct Person
{
    [ProtoMember(1)] public int Id;
    [ProtoMember(2)] public string Name;
    [ProtoMember(3, IsPacked = true)] public ReadOnlySpan<int> Scores;
    [ProtoMember(4)] public Address Address;
    public bool AddressSpecified;      // protobuf-net's presence convention
    [ProtoMember(5, DataFormat = DataFormat.ZigZag)] public long Delta;
    [ProtoMember(6)] public int Temperature;
    [ProtoMember(7)] public double Balance;
    [ProtoMember(8, DataFormat = DataFormat.FixedSize)] public uint Flags;
    [ProtoMember(9)] public ReadOnlySpan<Address> History;
}

[ProtoContract]
internal partial struct Address
{
    [ProtoMember(1)] public string City;
    [ProtoMember(2)] public int Zip;
}

internal ref partial struct PersonView
{
    public int Id;
    public ReadOnlySpan<byte> Name;     // UTF-8, borrowed from the payload
    public RepeatedInt32 Scores;        // lazy: decoded by foreach, packed or not
    public AddressView Address;
    public bool AddressSpecified;
    public long Delta;
    public int Temperature;
    public double Balance;
    public uint Flags;
    public RepeatedMessages<AddressView> History;
}

internal ref partial struct AddressView
{
    public ReadOnlySpan<byte> City;
    public int Zip;
}

// ---- hand-written: the read half (views), which the generator does not produce yet ----
// The write half - IProtoMessage<T> for Person and Address - is emitted by ProtoBuf.Zero.Generator.

internal ref partial struct PersonView : IProtoView<PersonView>
{
    public static bool TryMerge(ref ProtoReader reader, ref PersonView value)
    {
        ReadOnlySpan<byte> body = reader.Remaining; // what the repeated views read from
        while (reader.TryReadTag(out int field, out WireType wt))
        {
            bool ok;
            switch (field)
            {
                case 1 when wt == WireType.Varint: ok = reader.TryReadInt32(out value.Id); break;
                case 2 when wt == WireType.LengthDelimited: ok = reader.TryReadLengthDelimited(out value.Name); break;
                case 3: ok = RepeatedInt32.TryAccumulate(ref reader, wt, body, 3, ref value.Scores); break; // packed or not
                case 9: ok = RepeatedMessages<AddressView>.TryAccumulate(ref reader, wt, body, 9, ref value.History); break;
                case 4 when wt == WireType.LengthDelimited:
                    ok = ProtoSerializer.TryMergeMessage(ref reader, ref value.Address);
                    value.AddressSpecified = true;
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
}

internal ref partial struct AddressView : IProtoView<AddressView>
{
    public static bool TryMerge(ref ProtoReader reader, ref AddressView value)
    {
        while (reader.TryReadTag(out int field, out WireType wt))
        {
            bool ok = field switch
            {
                1 when wt == WireType.LengthDelimited => reader.TryReadLengthDelimited(out value.City),
                2 when wt == WireType.Varint => reader.TryReadInt32(out value.Zip),
                _ => reader.TrySkip(field, wt),
            };
            if (!ok) return false;
        }
        return reader.AtEnd;
    }
}
