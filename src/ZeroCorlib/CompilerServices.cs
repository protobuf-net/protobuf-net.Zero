// Types the C# compiler looks for by name to enable language features, and the intrinsics
// Span<T> is built on. None of these have behaviour of their own.

namespace System.Runtime.CompilerServices
{
    // Each constant switches on a language feature: the compiler checks they exist, not their value.
    public static class RuntimeFeature
    {
        public const string ByRefFields = nameof(ByRefFields);                       // ref fields (Span<T>)
        public const string VirtualStaticsInInterfaces = nameof(VirtualStaticsInInterfaces); // static abstract
        public const string ByRefLikeGenerics = nameof(ByRefLikeGenerics);           // allows ref struct
        public const string NumericIntPtr = nameof(NumericIntPtr);                   // IntPtr == nint
        public const string DefaultImplementationsOfInterfaces = nameof(DefaultImplementationsOfInterfaces);
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class IsByRefLikeAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.All, Inherited = false)]
    public sealed class IsReadOnlyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.All, Inherited = false)]
    public sealed class IsUnmanagedAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
    public sealed class ScopedRefAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Module, Inherited = false)]
    public sealed class RefSafetyRulesAttribute : Attribute
    {
        public RefSafetyRulesAttribute(int version) { Version = version; }
        public int Version { get; }
    }

    [AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
    public sealed class RequiresLocationAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Assembly)]
    public sealed class ExtensionAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.All, Inherited = true)]
    public sealed class CompilerGeneratedAttribute : Attribute { }

    // Marks a method whose body the compiler (ILC/JIT) supplies.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Field, Inherited = false)]
    internal sealed class IntrinsicAttribute : Attribute { }

    public static class RuntimeHelpers
    {
        // object header + length; what `fixed (char* p = str)` adds to the reference
        public static unsafe int OffsetToStringData => sizeof(IntPtr) + sizeof(int);

        // Lets `ReadOnlySpan<int> x = [1, 2, 3]` point at constant data instead of allocating an array.
        [Intrinsic]
        public static extern ReadOnlySpan<T> CreateSpan<T>(RuntimeFieldHandle fldHandle);

        // Array layout is a compiler contract: MethodTable*, then a 32-bit length (padded to
        // pointer size on 64-bit), then the elements. CoreLib reads it the same way.
        internal static ref T GetArrayDataReference<T>(T[] array)
            => ref Unsafe.As<byte, T>(ref Unsafe.As<RawArrayData>(array).Data);

        internal static int GetArrayLength(Array array) => (int)Unsafe.As<RawArrayData>(array).Length;
    }

    #pragma warning disable CS0649 // written by the runtime's array layout, never by C#
    internal sealed class RawArrayData
    {
        public uint Length;
        public uint Padding;
        public byte Data;
    }
    #pragma warning restore CS0649

    // ILC supplies the IL for these by name, as it does for CoreLib's.
    public static unsafe class Unsafe
    {
        [Intrinsic] public static extern ref T AsRef<T>(void* source) where T : allows ref struct;
        [Intrinsic] public static extern ref T AsRef<T>(scoped ref readonly T source) where T : allows ref struct;
        [Intrinsic] public static extern void* AsPointer<T>(ref readonly T value) where T : allows ref struct;
        [Intrinsic] public static extern ref T Add<T>(ref T source, nint elementOffset) where T : allows ref struct;
        [Intrinsic] public static extern ref T Add<T>(ref T source, int elementOffset) where T : allows ref struct;
        [Intrinsic] public static extern ref T NullRef<T>() where T : allows ref struct;
        [Intrinsic] public static extern bool IsNullRef<T>(ref readonly T source) where T : allows ref struct;
        [Intrinsic] public static extern int SizeOf<T>() where T : allows ref struct;
        [Intrinsic] public static extern T As<T>(object o) where T : class;
        [Intrinsic] public static extern bool AreSame<T>(ref readonly T left, ref readonly T right) where T : allows ref struct;
        [Intrinsic] public static extern bool IsAddressLessThan<T>(ref readonly T left, ref readonly T right) where T : allows ref struct;
        [Intrinsic] public static extern ref TTo As<TFrom, TTo>(ref TFrom source) where TFrom : allows ref struct where TTo : allows ref struct;
    }
}

namespace System.Runtime.CompilerServices
{
    // Without this, a collection expression targeting a span of non-constant elements falls back
    // to `new T[]` - which, with no allocator, is an unresolved RhpNewArrayFast at link time.
    // With it, the compiler synthesizes a fixed-size buffer on the stack instead.
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = false)]
    public sealed class InlineArrayAttribute(int length) : Attribute
    {
        public int Length { get; } = length;
    }
}

namespace System.Runtime.InteropServices
{
    // ...and these are what the compiler lowers that buffer to a span with.
    public static class MemoryMarshal
    {
        public static Span<T> CreateSpan<T>(ref T reference, int length) => new Span<T>(ref reference, length);
        public static ReadOnlySpan<T> CreateReadOnlySpan<T>(ref readonly T reference, int length)
            => new ReadOnlySpan<T>(ref System.Runtime.CompilerServices.Unsafe.AsRef(in reference), length);
    }
}

namespace System.Runtime.InteropServices
{
    // Named in the modreq the compiler emits for an `unmanaged` constraint.
    public enum UnmanagedType { }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class DllImportAttribute : Attribute
    {
        public DllImportAttribute(string dllName) { }
    }
}

namespace System.Runtime
{
    // Exports a managed method under a native symbol name (ILC).
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class RuntimeExportAttribute : Attribute
    {
        public RuntimeExportAttribute(string entry) { }
    }
}

namespace System.Runtime.InteropServices
{
    // modreq on `ref readonly` returns
    [AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
    public sealed class InAttribute : Attribute { }
}

namespace System.Reflection
{
    // emitted on any type with an indexer
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface)]
    public sealed class DefaultMemberAttribute : Attribute
    {
        public DefaultMemberAttribute(string memberName) { MemberName = memberName; }
        public string MemberName { get; }
    }
}

namespace System.Runtime.InteropServices
{
    // ILC checks interface maps against this; nothing here implements it.
    public unsafe interface IDynamicInterfaceCastable
    {
        // ILC binds dynamic interface dispatch to this by name; unreachable, since nothing implements it.
        internal static nint GetDynamicInterfaceImplementation(IDynamicInterfaceCastable instance, void* interfaceType, ushort slot)
        {
            Environment.FailFast(0xE000000C);
            return 0;
        }
    }
}
