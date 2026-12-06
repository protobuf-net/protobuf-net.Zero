using System;

// 1. build a Person, serialize it, dump the bytes and save them to person.bin
// 2. read person.bin back from disk, decode, and check every field
// 3. if golden.bin exists (written by real protobuf-net), decode that too
internal static unsafe class Program
{
    private static int Main()
    {
        int* scores = (int*)Alloc(3 * sizeof(int));
        scores[0] = 1; scores[1] = 150; scores[2] = -2;

        Person person = default;
        person.Id = 42;
        person.Name = "Zoë 🦀"; // two-byte and four-byte UTF-8
        person.Scores = scores;
        person.ScoreCount = 3;
        person.HasAddress = true;
        person.Address.City = "Cambridge";
        person.Address.Zip = 2139;
        person.Delta = -1234567890123;
        person.Temperature = -5;               // negative int32: a 10-byte varint
        person.Balance = 3.25;
        person.Flags = 0xDEADBEEF;

        int size = PersonSerializer.Measure(ref person);
        byte* buffer = Alloc(size);
        ProtoWriter writer = new ProtoWriter(buffer, size);
        PersonSerializer.Write(ref writer, ref person);
        if (writer.Overflow || writer.Length != size) return Fail("serialize: measured size disagrees with written size");

        Out.Str("wrote "); Out.Int(size); Out.Line(" bytes:");
        Out.HexDump(buffer, size); Out.NewLine();

        if (!WriteAllBytes("person.bin", buffer, size)) return Fail("could not write person.bin");

        byte* readBack = Alloc(4096);
        int readLen = ReadAllBytes("person.bin", readBack, 4096);
        if (readLen != size) return Fail("person.bin: unexpected length");

        PersonView view = NewView();
        ProtoReader reader = new ProtoReader(readBack, readLen);
        if (!PersonSerializer.Read(ref reader, ref view)) return Fail("deserialize person.bin failed");
        Out.Line("person.bin decoded:");
        Print(ref view);
        if (!Matches(ref person, ref view)) return Fail("round-trip mismatch");
        Out.Line("round-trip: OK");

        int goldenLen = ReadAllBytes("golden.bin", readBack, 4096);
        if (goldenLen >= 0)
        {
            PersonView golden = NewView();
            ProtoReader goldenReader = new ProtoReader(readBack, goldenLen);
            if (!PersonSerializer.Read(ref goldenReader, ref golden)) return Fail("deserialize golden.bin failed");
            Out.Str("golden.bin ("); Out.Int(goldenLen); Out.Line(" bytes, from protobuf-net) decoded:");
            Print(ref golden);
            if (!Matches(ref person, ref golden)) return Fail("golden.bin disagrees with the expected values");
            Out.Line("golden: OK");
        }
        else
        {
            Out.Line("(no golden.bin; skipping the protobuf-net cross-check)");
        }

        // Deliberately truncated input must fail cleanly rather than read past the end.
        PersonView bad = NewView();
        ProtoReader truncated = new ProtoReader(buffer, size - 3);
        if (PersonSerializer.Read(ref truncated, ref bad)) return Fail("truncated payload was accepted");
        Out.Line("truncated payload rejected: OK");

        return 0;
    }

    private static PersonView NewView()
    {
        PersonView view = default;
        view.Scores = (int*)Alloc(16 * sizeof(int));
        view.ScoreCapacity = 16;
        return view;
    }

    private static bool Matches(ref Person expected, ref PersonView actual)
    {
        if (actual.Id != expected.Id || actual.ScoreCount != expected.ScoreCount
            || actual.HasAddress != expected.HasAddress || actual.Address.Zip != expected.Address.Zip
            || actual.Delta != expected.Delta || actual.Temperature != expected.Temperature
            || actual.Balance != expected.Balance || actual.Flags != expected.Flags)
            return false;
        for (int i = 0; i < expected.ScoreCount; i++)
            if (actual.Scores[i] != expected.Scores[i]) return false;
        return SameText(expected.Name, actual.Name) && SameText(expected.Address.City, actual.Address.City);
    }

    private static bool SameText(string expected, Utf8View actual)
    {
        int len = Sizes.Utf8(expected);
        if (len != actual.Length) return false;
        byte* tmp = Alloc(len);
        fixed (char* c = expected) Utf8.Encode(c, expected.Length, tmp);
        for (int i = 0; i < len; i++) if (tmp[i] != actual.Ptr[i]) return false;
        return true;
    }

    private static void Print(ref PersonView v)
    {
        Out.Str("  id          = "); Out.Int(v.Id); Out.NewLine();
        Out.Str("  name        = "); Out.Bytes(v.Name.Ptr, v.Name.Length); Out.Str("  ("); Out.Int(v.Name.Length); Out.Line(" UTF-8 bytes)");
        Out.Str("  scores      = [");
        for (int i = 0; i < v.ScoreCount; i++) { if (i != 0) Out.Str(", "); Out.Int(v.Scores[i]); }
        Out.Line("]");
        if (v.HasAddress)
        {
            Out.Str("  address     = { city = "); Out.Bytes(v.Address.City.Ptr, v.Address.City.Length);
            Out.Str(", zip = "); Out.Int(v.Address.Zip); Out.Line(" }");
        }
        Out.Str("  delta       = "); Out.Int(v.Delta); Out.NewLine();
        Out.Str("  temperature = "); Out.Int(v.Temperature); Out.NewLine();
        double balance = v.Balance;
        Out.Str("  balance     = 0x"); Out.Hex(*(ulong*)&balance, 16); Out.Line(" (IEEE bits)");
        Out.Str("  flags       = 0x"); Out.Hex(v.Flags, 8); Out.NewLine();
    }

    private static int Fail(string message)
    {
        Out.Str("FAIL: "); Out.Line(message);
        return 1;
    }

    // Leaks by design: the process is short-lived and there is no GC to hand memory back to.
    private static byte* Alloc(int bytes)
        => (byte*)Native.VirtualAlloc(null, (nuint)(bytes == 0 ? 1 : bytes), Native.MEM_COMMIT_RESERVE, Native.PAGE_READWRITE);

    private static char* ToWide(string s)
    {
        char* p = (char*)Alloc((s.Length + 1) * sizeof(char));
        fixed (char* c = s) for (int i = 0; i < s.Length; i++) p[i] = c[i];
        p[s.Length] = '\0';
        return p;
    }

    private static bool WriteAllBytes(string path, byte* data, int length)
    {
        nint h = Native.CreateFileW(ToWide(path), Native.GENERIC_WRITE, 0, null, Native.CREATE_ALWAYS, 0, default);
        if (Native.IsInvalid(h)) return false;
        int written;
        bool ok = Native.WriteFile(h, data, length, &written, null) != 0 && written == length;
        Native.CloseHandle(h);
        return ok;
    }

    // -1 if the file cannot be opened.
    private static int ReadAllBytes(string path, byte* buffer, int capacity)
    {
        nint h = Native.CreateFileW(ToWide(path), Native.GENERIC_READ, 1, null, Native.OPEN_EXISTING, 0, default);
        if (Native.IsInvalid(h)) return -1;
        int total = 0, read;
        while (total < capacity && Native.ReadFile(h, buffer + total, capacity - total, &read, null) != 0 && read > 0)
            total += read;
        Native.CloseHandle(h);
        return total;
    }
}
