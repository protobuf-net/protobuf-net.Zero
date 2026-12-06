using System;
using System.Runtime.InteropServices;

// Everything the process does to the outside world: Win32, statically bound (DirectPInvoke).
internal static unsafe class Native
{
    public const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
    public const uint CREATE_ALWAYS = 2, OPEN_EXISTING = 3;
    public const uint MEM_COMMIT_RESERVE = 0x3000, MEM_RELEASE = 0x8000, PAGE_READWRITE = 4;

    [DllImport("kernel32")] public static extern nint GetStdHandle(int nStdHandle);
    [DllImport("kernel32")] public static extern int WriteFile(nint h, byte* buffer, int count, int* written, void* overlapped);
    [DllImport("kernel32")] public static extern int ReadFile(nint h, byte* buffer, int count, int* read, void* overlapped);
    [DllImport("kernel32")] public static extern nint CreateFileW(char* name, uint access, uint share, void* security, uint disposition, uint flags, nint template);
    [DllImport("kernel32")] public static extern int CloseHandle(nint h);
    [DllImport("kernel32")] public static extern void* VirtualAlloc(void* address, nuint size, uint type, uint protect);
    [DllImport("kernel32")] public static extern int VirtualFree(void* address, nuint size, uint type);
    [DllImport("kernel32")] public static extern void ExitProcess(uint code);

    public static bool IsInvalid(nint h) => h == -1 || h == 0;
}

// Minimal stdout: WriteFile, so it survives redirection (WriteConsoleW does not).
internal static unsafe class Out
{
    public static void Bytes(byte* p, int len)
    {
        int written;
        Native.WriteFile(Native.GetStdHandle(-11), p, len, &written, null);
    }

    public static void Str(string s)
    {
        // ASCII-only diagnostics; non-ASCII text is printed through Utf8.
        byte* tmp = (byte*)Native.VirtualAlloc(null, (nuint)(s.Length + 1), Native.MEM_COMMIT_RESERVE, Native.PAGE_READWRITE);
        fixed (char* c = s)
        {
            for (int i = 0; i < s.Length; i++) tmp[i] = (byte)c[i];
        }
        Bytes(tmp, s.Length);
        Native.VirtualFree(tmp, 0, Native.MEM_RELEASE);
    }

    public static void Line(string s) { Str(s); NewLine(); }

    public static void NewLine() { byte nl = (byte)'\n'; Bytes(&nl, 1); }

    public static void Int(long value)
    {
        Scratch24 scratch;
        byte* buf = (byte*)&scratch;
        int pos = 24;
        ulong v = value < 0 ? (ulong)(-value) : (ulong)value;
        do { buf[--pos] = (byte)('0' + (int)(v % 10)); v /= 10; } while (v != 0);
        if (value < 0) buf[--pos] = (byte)'-';
        Bytes(buf + pos, 24 - pos);
    }

    public static void Hex(ulong value, int digits)
    {
        Scratch24 scratch;
        byte* buf = (byte*)&scratch;
        for (int i = digits - 1; i >= 0; i--) { buf[i] = HexDigit((int)(value & 0xF)); value >>= 4; }
        Bytes(buf, digits);
    }

    public static void HexDump(byte* p, int len)
    {
        for (int i = 0; i < len; i++)
        {
            if (i != 0) { byte sp = (byte)' '; Bytes(&sp, 1); }
            Hex(p[i], 2);
        }
    }

    private static byte HexDigit(int n) => (byte)(n < 10 ? '0' + n : 'A' + n - 10);
}

// A stack buffer without stackalloc: stackalloc makes upstream ILC emit GS cookie checks, and
// __security_cookie lives in the CRT we do not link. A plain struct local is not an "unsafe buffer".
internal struct Scratch24
{
    private ulong _a, _b, _c;
}
