using System;
using System.Runtime.InteropServices;

// Everything the process does to the outside world: Win32, statically bound (DirectPInvoke).
internal static unsafe class Native
{
    public const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
    public const uint CREATE_ALWAYS = 2, OPEN_EXISTING = 3;
    public const uint MEM_COMMIT_RESERVE = 0x3000, PAGE_READWRITE = 4;

    [DllImport("kernel32")] public static extern nint GetStdHandle(int nStdHandle);
    [DllImport("kernel32")] public static extern int WriteFile(nint h, byte* buffer, int count, int* written, void* overlapped);
    [DllImport("kernel32")] public static extern int ReadFile(nint h, byte* buffer, int count, int* read, void* overlapped);
    [DllImport("kernel32")] public static extern nint CreateFileW(char* name, uint access, uint share, void* security, uint disposition, uint flags, nint template);
    [DllImport("kernel32")] public static extern int CloseHandle(nint h);
    [DllImport("kernel32")] public static extern void* VirtualAlloc(void* address, nuint size, uint type, uint protect);

    // Leaks by design: short-lived process, and no GC to hand memory back to.
    public static Span<T> Alloc<T>(int count) where T : unmanaged
        => new Span<T>(VirtualAlloc(null, (nuint)(count * sizeof(T) + 1), MEM_COMMIT_RESERVE, PAGE_READWRITE), count);

    public static bool WriteAllBytes(string path, ReadOnlySpan<byte> data)
    {
        nint h = Open(path, GENERIC_WRITE, 0, CREATE_ALWAYS);
        if (h == -1) return false;
        int written;
        bool ok;
        fixed (byte* p = data) ok = WriteFile(h, p, data.Length, &written, null) != 0 && written == data.Length;
        CloseHandle(h);
        return ok;
    }

    // -1 if the file cannot be opened.
    public static int ReadAllBytes(string path, Span<byte> buffer)
    {
        nint h = Open(path, GENERIC_READ, 1, OPEN_EXISTING);
        if (h == -1) return -1;
        int total = 0, read;
        fixed (byte* p = buffer)
        {
            while (total < buffer.Length && ReadFile(h, p + total, buffer.Length - total, &read, null) != 0 && read > 0)
                total += read;
        }
        CloseHandle(h);
        return total;
    }

    private static nint Open(string path, uint access, uint share, uint disposition)
    {
        // CreateFileW wants a NUL-terminated path; copy rather than trust the literal's layout.
        Span<char> z = Alloc<char>(path.Length + 1);
        ((ReadOnlySpan<char>)path).TryCopyTo(z);
        z[path.Length] = '\0';
        fixed (char* p = z) return CreateFileW(p, access, share, null, disposition, 0, 0);
    }
}

// Minimal stdout: WriteFile, so it survives redirection (WriteConsoleW does not).
internal static unsafe class Out
{
    public static void Bytes(ReadOnlySpan<byte> data)
    {
        int written;
        fixed (byte* p = data) Native.WriteFile(Native.GetStdHandle(-11), p, data.Length, &written, null);
    }

    public static void Str(ReadOnlySpan<char> s)
    {
        foreach (char c in s) { byte b = (byte)c; Bytes(new ReadOnlySpan<byte>(&b, 1)); }
    }

    public static void Line(ReadOnlySpan<char> s) { Str(s); NewLine(); }
    public static void NewLine() => Bytes("\n"u8);

    public static void Int(long value)
    {
        Scratch24 scratch;
        var buf = new Span<byte>(&scratch, 24);
        int pos = 24;
        ulong v = value < 0 ? (ulong)(-value) : (ulong)value;
        do { buf[--pos] = (byte)('0' + (int)(v % 10)); v /= 10; } while (v != 0);
        if (value < 0) buf[--pos] = (byte)'-';
        Bytes(buf.Slice(pos));
    }

    public static void Hex(ulong value, int digits)
    {
        Scratch24 scratch;
        var buf = new Span<byte>(&scratch, digits);
        for (int i = digits - 1; i >= 0; i--) { int n = (int)(value & 0xF); buf[i] = (byte)(n < 10 ? '0' + n : 'A' + n - 10); value >>= 4; }
        Bytes(buf);
    }

    public static void HexDump(ReadOnlySpan<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            if (i != 0) Bytes(" "u8);
            Hex(data[i], 2);
        }
    }
}

// A stack buffer without stackalloc: stackalloc makes upstream ILC emit GS cookie checks, and
// __security_cookie lives in the CRT we do not link. A plain struct local is not an "unsafe buffer".
internal struct Scratch24
{
    private ulong _a, _b, _c;
}
