using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ProtoBuf.Zero;

// Serialize a contract into a stack buffer, print it as hex, and check it against the bytes
// protobuf-net writes for the same values. No GC, no exceptions, no runtime.
internal static unsafe class Program
{
    private static int Main()
    {
        Greeting greeting = default;
        greeting.Id = 150;
        greeting.Text = "hi";
        greeting.Values = [1, 2];

        Buffer64 storage = default;            // a stack buffer, without stackalloc (see Buffer64)
        Span<byte> buffer = storage;
        if (!ProtoSerializer.TrySerialize(in greeting, buffer, out int written)) return 2;
        ReadOnlySpan<byte> bytes = buffer.Slice(0, written);

        Hex(bytes);
        bool ok = bytes.SequenceEqual([0x08, 0x96, 0x01, 0x12, 0x02, 0x68, 0x69, 0x1A, 0x02, 0x01, 0x02]);
        Write(ok ? " : OK\n"u8 : " : MISMATCH\n"u8);
        return ok ? 0 : 1;
    }

    private static void Hex(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> digits = "0123456789ABCDEF"u8;
        foreach (byte b in data)
        {
            Buffer64 pair = default;
            Span<byte> s = pair;
            s[0] = digits[b >> 4]; s[1] = digits[b & 0xF]; s[2] = (byte)' ';
            Write(s.Slice(0, 3));
        }
    }

    private static void Write(ReadOnlySpan<byte> data)
    {
        int written;
        fixed (byte* p = data) WriteFile(GetStdHandle(-11), p, data.Length, &written, null);
    }

    [DllImport("kernel32")] private static extern nint GetStdHandle(int handle);
    [DllImport("kernel32")] private static extern int WriteFile(nint h, byte* buffer, int count, int* written, void* overlapped);
}

[ProtoContract]
internal ref partial struct Greeting
{
    [ProtoMember(1)] public int Id;
    [ProtoMember(2)] public string Text;
    [ProtoMember(3, IsPacked = true)] public ReadOnlySpan<int> Values;
}

// stackalloc would make ILC emit GS cookie checks, and the cookie lives in the CRT a zero app
// does not link; an inline array is an ordinary struct local.
[InlineArray(64)]
internal struct Buffer64 { private byte _element; }
