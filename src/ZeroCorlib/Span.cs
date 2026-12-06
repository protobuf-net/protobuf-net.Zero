// Span<T> and ReadOnlySpan<T> with the same shape as CoreLib's: a ref field plus a length.
// With no GC nothing moves, but a ref field (rather than a pointer) keeps T unconstrained and
// lets the compiler enforce lifetimes exactly as it does on .NET.

namespace System
{
    public readonly ref struct Span<T>
    {
        internal readonly ref T _reference;
        private readonly int _length;

        internal Span(ref T reference, int length)
        {
            _reference = ref reference;
            _length = length;
        }


        public Span(ref T reference)
        {
            _reference = ref reference;
            _length = 1;
        }

        // Arrays cannot be allocated here (no GC), but the compiler binds "..."u8 and
        // collection expressions to this constructor even where it then emits constant data.
        public Span(T[] array)
        {
            if (array is null) { this = default; return; }
            _reference = ref Runtime.CompilerServices.RuntimeHelpers.GetArrayDataReference(array);
            _length = Runtime.CompilerServices.RuntimeHelpers.GetArrayLength(array);
        }

        // What "..."u8 literals lower to, before the emitter turns them into constant data.
        public Span(T[] array, int start, int length)
        {
            this = new Span<T>(array).Slice(start, length);
        }

        public unsafe Span(void* pointer, int length)
        {
            if (length < 0) Environment.FailFast(SpanHelpers.ArgumentOutOfRange);
            _reference = ref Runtime.CompilerServices.Unsafe.AsRef<T>(pointer);
            _length = length;
        }

        public int Length => _length;
        public bool IsEmpty => _length == 0;
        public static Span<T> Empty => default;

        public ref T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_length) Environment.FailFast(SpanHelpers.IndexOutOfRange);
                return ref Runtime.CompilerServices.Unsafe.Add(ref _reference, (nint)(uint)index);
            }
        }

        public Span<T> Slice(int start)
        {
            if ((uint)start > (uint)_length) Environment.FailFast(SpanHelpers.ArgumentOutOfRange);
            return new Span<T>(ref Runtime.CompilerServices.Unsafe.Add(ref _reference, (nint)(uint)start), _length - start);
        }

        public Span<T> Slice(int start, int length)
        {
            if ((ulong)(uint)start + (uint)length > (uint)_length) Environment.FailFast(SpanHelpers.ArgumentOutOfRange);
            return new Span<T>(ref Runtime.CompilerServices.Unsafe.Add(ref _reference, (nint)(uint)start), length);
        }

        public ref T GetPinnableReference()
            => ref _length != 0 ? ref _reference : ref Runtime.CompilerServices.Unsafe.NullRef<T>();

        public void Clear()
        {
            for (int i = 0; i < _length; i++) Runtime.CompilerServices.Unsafe.Add(ref _reference, i) = default;
        }

        public void Fill(T value)
        {
            for (int i = 0; i < _length; i++) Runtime.CompilerServices.Unsafe.Add(ref _reference, i) = value;
        }

        public bool TryCopyTo(Span<T> destination)
        {
            if ((uint)_length > (uint)destination.Length) return false;
            for (int i = 0; i < _length; i++)
                Runtime.CompilerServices.Unsafe.Add(ref destination._reference, i) = Runtime.CompilerServices.Unsafe.Add(ref _reference, i);
            return true;
        }

        public Enumerator GetEnumerator() => new Enumerator(this);

        public static implicit operator ReadOnlySpan<T>(Span<T> span) => new ReadOnlySpan<T>(ref span._reference, span._length);

        public ref struct Enumerator
        {
            private readonly Span<T> _span;
            private int _index;

            internal Enumerator(Span<T> span) { _span = span; _index = -1; }

            public bool MoveNext() => ++_index < _span.Length;
            public ref T Current => ref _span[_index];
        }
    }

    public readonly ref struct ReadOnlySpan<T>
    {
        internal readonly ref T _reference;
        private readonly int _length;

        internal ReadOnlySpan(ref T reference, int length)
        {
            _reference = ref reference;
            _length = length;
        }

        // Also what the compiler uses for "..."u8 literals and constant collection expressions.

        // A one-element span; also what the compiler uses for a one-byte "..."u8 literal.
        public ReadOnlySpan(ref readonly T reference)
        {
            _reference = ref Runtime.CompilerServices.Unsafe.AsRef(in reference);
            _length = 1;
        }

        // Arrays cannot be allocated here (no GC), but the compiler binds "..."u8 and
        // collection expressions to this constructor even where it then emits constant data.
        public ReadOnlySpan(T[] array)
        {
            if (array is null) { this = default; return; }
            _reference = ref Runtime.CompilerServices.RuntimeHelpers.GetArrayDataReference(array);
            _length = Runtime.CompilerServices.RuntimeHelpers.GetArrayLength(array);
        }

        // What "..."u8 literals lower to, before the emitter turns them into constant data.
        public ReadOnlySpan(T[] array, int start, int length)
        {
            this = new ReadOnlySpan<T>(array).Slice(start, length);
        }

        public unsafe ReadOnlySpan(void* pointer, int length)
        {
            if (length < 0) Environment.FailFast(SpanHelpers.ArgumentOutOfRange);
            _reference = ref Runtime.CompilerServices.Unsafe.AsRef<T>(pointer);
            _length = length;
        }

        public int Length => _length;
        public bool IsEmpty => _length == 0;
        public static ReadOnlySpan<T> Empty => default;

        public ref readonly T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_length) Environment.FailFast(SpanHelpers.IndexOutOfRange);
                return ref Runtime.CompilerServices.Unsafe.Add(ref _reference, (nint)(uint)index);
            }
        }

        public ReadOnlySpan<T> Slice(int start)
        {
            if ((uint)start > (uint)_length) Environment.FailFast(SpanHelpers.ArgumentOutOfRange);
            return new ReadOnlySpan<T>(ref Runtime.CompilerServices.Unsafe.Add(ref _reference, (nint)(uint)start), _length - start);
        }

        public ReadOnlySpan<T> Slice(int start, int length)
        {
            if ((ulong)(uint)start + (uint)length > (uint)_length) Environment.FailFast(SpanHelpers.ArgumentOutOfRange);
            return new ReadOnlySpan<T>(ref Runtime.CompilerServices.Unsafe.Add(ref _reference, (nint)(uint)start), length);
        }

        public ref readonly T GetPinnableReference()
            => ref _length != 0 ? ref _reference : ref Runtime.CompilerServices.Unsafe.NullRef<T>();

        public bool TryCopyTo(Span<T> destination)
        {
            if ((uint)_length > (uint)destination.Length) return false;
            for (int i = 0; i < _length; i++)
                Runtime.CompilerServices.Unsafe.Add(ref destination._reference, i) = Runtime.CompilerServices.Unsafe.Add(ref _reference, i);
            return true;
        }

        public Enumerator GetEnumerator() => new Enumerator(this);

        public ref struct Enumerator
        {
            private readonly ReadOnlySpan<T> _span;
            private int _index;

            internal Enumerator(ReadOnlySpan<T> span) { _span = span; _index = -1; }

            public bool MoveNext() => ++_index < _span.Length;
            public ref readonly T Current => ref _span[_index];
        }
    }

    public static class MemoryExtensions
    {
        // C# 14 binds string -> ReadOnlySpan<char> through this, ahead of the implicit operator.
        public static ReadOnlySpan<char> AsSpan(this string text) => string.AsSpanCore(text);

        public static bool SequenceEqual(this ReadOnlySpan<byte> span, ReadOnlySpan<byte> other)
        {
            if (span.Length != other.Length) return false;
            for (int i = 0; i < span.Length; i++) if (span[i] != other[i]) return false;
            return true;
        }

        public static bool SequenceEqual(this Span<byte> span, ReadOnlySpan<byte> other)
            => SequenceEqual((ReadOnlySpan<byte>)span, other);
    }

    internal static class SpanHelpers
    {
        // exit codes for the fail-fasts above
        public const uint IndexOutOfRange = 0xE0000002, ArgumentOutOfRange = 0xE0000009;

        // ILC (.NET 9+) binds the JIT's memcpy/memset/memzero helpers to these, by name. Plain
        // byte loops: RyuJIT does not recognise loop idioms, so they cannot recurse into themselves.
        internal static void Memmove(ref byte destination, ref byte source, nuint length)
        {
            if (length == 0 || Runtime.CompilerServices.Unsafe.AreSame(ref destination, ref source)) return;
            if (Runtime.CompilerServices.Unsafe.IsAddressLessThan(ref destination, ref source))
            {
                for (nuint i = 0; i < length; i++)
                    Runtime.CompilerServices.Unsafe.Add(ref destination, (nint)i) = Runtime.CompilerServices.Unsafe.Add(ref source, (nint)i);
            }
            else
            {
                for (nuint i = length; i > 0; i--)
                    Runtime.CompilerServices.Unsafe.Add(ref destination, (nint)(i - 1)) = Runtime.CompilerServices.Unsafe.Add(ref source, (nint)(i - 1));
            }
        }

        internal static void Fill(ref byte destination, byte value, nuint length)
        {
            for (nuint i = 0; i < length; i++) Runtime.CompilerServices.Unsafe.Add(ref destination, (nint)i) = value;
        }

        internal static void ClearWithoutReferences(ref byte destination, nuint length)
            => Fill(ref destination, 0, length);
    }

    internal static class Buffer
    {
        // Copying a struct that contains references. With no GC there is no barrier to apply.
        internal static void BulkMoveWithWriteBarrier(ref byte destination, ref byte source, nuint byteCount)
            => SpanHelpers.Memmove(ref destination, ref source, byteCount);
    }
}
