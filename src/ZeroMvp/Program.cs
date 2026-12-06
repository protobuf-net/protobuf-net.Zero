using System;
using ProtoBuf.Zero;

// 1. build a Person, serialize it through the generic API, dump it, save it to person.bin
// 2. read person.bin back from disk, decode into a view, and check every field
// 3. if golden.bin exists (written by real protobuf-net), decode that too
internal static class Program
{
    private static int Main()
    {
        // `scoped`: History below points at stack storage, so person must not outlive this method
        scoped Person person = default;
        person.Id = 42;
        person.Name = "Zoë 🦀"; // two-byte and four-byte UTF-8
        person.Scores = [1, 150, -2];          // constant data: no array, no allocation
        person.AddressSpecified = true;
        person.Address.City = "Cambridge";
        person.Address.Zip = 2139;
        person.Delta = -1234567890123;
        person.Temperature = -5;               // negative int32: a 10-byte varint
        person.Balance = 3.25;
        person.Flags = 0xDEADBEEF;
        person.History = [new Address { City = "Oxford", Zip = 1 }, new Address { City = "Leeds", Zip = 2 }]; // on the stack

        int size = ProtoSerializer.Measure(in person);
        Span<byte> buffer = Native.Alloc<byte>(size);
        if (!ProtoSerializer.TrySerialize(in person, buffer, out int written) || written != size)
            return Fail("serialize: measured size disagrees with written size");

        Out.Str("wrote "); Out.Int(size); Out.Line(" bytes:");
        Out.HexDump(buffer); Out.NewLine();

        if (!Native.WriteAllBytes("person.bin", buffer)) return Fail("could not write person.bin");

        Span<byte> readBack = Native.Alloc<byte>(4096);
        int readLen = Native.ReadAllBytes("person.bin", readBack);
        if (readLen != size) return Fail("person.bin: unexpected length");

        PersonView view = default;
        if (!ProtoSerializer.TryDeserialize(readBack.Slice(0, readLen), ref view)) return Fail("deserialize person.bin failed");
        Out.Line("person.bin decoded:");
        Print(in view);
        if (!Matches(in person, in view)) return Fail("round-trip mismatch");
        Out.Line("round-trip: OK");

        int goldenLen = Native.ReadAllBytes("golden.bin", readBack);
        if (goldenLen >= 0)
        {
            PersonView golden = default;
            if (!ProtoSerializer.TryDeserialize(readBack.Slice(0, goldenLen), ref golden)) return Fail("deserialize golden.bin failed");
            Out.Str("golden.bin ("); Out.Int(goldenLen); Out.Line(" bytes, from protobuf-net) decoded:");
            Print(in golden);
            if (!Matches(in person, in golden)) return Fail("golden.bin disagrees with the expected values");
            Out.Line("golden: OK");
        }
        else
        {
            Out.Line("(no golden.bin; skipping the protobuf-net cross-check)");
        }

        // Deliberately truncated input must fail cleanly rather than read past the end.
        PersonView bad = default;
        if (ProtoSerializer.TryDeserialize(buffer.Slice(0, size - 3), ref bad)) return Fail("truncated payload was accepted");
        Out.Line("truncated payload rejected: OK");

        // Too small a destination must report failure, not write past it.
        if (ProtoSerializer.TrySerialize(in person, buffer.Slice(0, size - 1), out _)) return Fail("undersized buffer was accepted");
        Out.Line("undersized buffer rejected: OK");

        return 0;
    }

    private static bool Matches(in Person expected, in PersonView actual)
    {
        if (actual.Id != expected.Id || actual.AddressSpecified != expected.AddressSpecified
            || actual.Address.Zip != expected.Address.Zip || actual.Delta != expected.Delta
            || actual.Temperature != expected.Temperature || actual.Balance != expected.Balance
            || actual.Flags != expected.Flags || actual.Scores.Count != expected.Scores.Length
            || actual.History.Count != expected.History.Length)
            return false;
        int i = 0;
        foreach (int score in actual.Scores)
            if (score != expected.Scores[i++]) return false;
        i = 0;
        foreach (AddressView address in actual.History)
        {
            ref readonly Address e = ref expected.History[i++];
            if (address.Zip != e.Zip || !SameText(e.City, address.City)) return false;
        }
        return SameText(expected.Name, actual.Name) && SameText(expected.Address.City, actual.Address.City);
    }

    private static bool SameText(ReadOnlySpan<char> expected, ReadOnlySpan<byte> actual)
    {
        Span<byte> utf8 = Native.Alloc<byte>(Utf8.Count(expected));
        Utf8.Encode(expected, utf8);
        return utf8.SequenceEqual(actual);
    }

    private static unsafe void Print(in PersonView v)
    {
        Out.Str("  id          = "); Out.Int(v.Id); Out.NewLine();
        Out.Str("  name        = "); Out.Bytes(v.Name); Out.Str("  ("); Out.Int(v.Name.Length); Out.Line(" UTF-8 bytes)");
        Out.Str("  scores      = [");
        bool first = true;
        foreach (int score in v.Scores) { if (!first) Out.Str(", "); first = false; Out.Int(score); }
        Out.Line("]");
        if (v.AddressSpecified)
        {
            Out.Str("  address     = { city = "); Out.Bytes(v.Address.City);
            Out.Str(", zip = "); Out.Int(v.Address.Zip); Out.Line(" }");
        }
        Out.Str("  history     = [");
        first = true;
        foreach (AddressView a in v.History) { if (!first) Out.Str(", "); first = false; Out.Bytes(a.City); Out.Str(" "); Out.Int(a.Zip); }
        Out.Line("]");
        Out.Str("  delta       = "); Out.Int(v.Delta); Out.NewLine();
        Out.Str("  temperature = "); Out.Int(v.Temperature); Out.NewLine();
        double balance = v.Balance;
        Out.Str("  balance     = 0x"); Out.Hex(*(ulong*)&balance, 16); Out.Line(" (IEEE bits)");
        Out.Str("  flags       = 0x"); Out.Hex(v.Flags, 8); Out.NewLine();
    }

    private static int Fail(ReadOnlySpan<char> message)
    {
        Out.Str("FAIL: "); Out.Line(message);
        return 1;
    }
}
