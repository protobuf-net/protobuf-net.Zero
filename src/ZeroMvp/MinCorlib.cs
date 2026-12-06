// The smallest System module that csc + ILC accept. Nothing here allocates, throws or
// reflects; there is no GC, so object layout is the only contract that matters.
#pragma warning disable CS0169, CS0649

namespace System
{
    public class Object
    {
        // Layout is a compiler contract: every object starts with its MethodTable pointer.
        private IntPtr m_pMethodTable;
    }

    public struct Void { }

    // Primitive layout is special-cased by the compiler; no fields required.
    public struct Boolean { }
    public struct Char { }
    public struct SByte { }
    public struct Byte { }
    public struct Int16 { }
    public struct UInt16 { }
    public struct Int32 { }
    public struct UInt32 { }
    public struct Int64 { }
    public struct UInt64 { }
    public struct IntPtr { }
    public struct UIntPtr { }
    public struct Single { }
    public struct Double { }

    public abstract class ValueType { }
    public abstract class Enum : ValueType { }
    public struct Nullable<T> where T : struct { }

    // String literals are frozen into the image, so they need no allocator.
    public sealed class String
    {
        private readonly int _length;
        public int Length => _length;
    }

    public abstract class Array { }
    public abstract class Delegate { }
    public abstract class MulticastDelegate : Delegate { }

    public struct RuntimeTypeHandle { }
    public struct RuntimeMethodHandle { }
    public struct RuntimeFieldHandle { }

    public class Attribute { }
    public enum AttributeTargets { }

    public sealed class AttributeUsageAttribute : Attribute
    {
        public AttributeUsageAttribute(AttributeTargets validOn) { }
        public bool AllowMultiple { get; set; }
        public bool Inherited { get; set; }
    }

    public class AppContext
    {
        public static void SetData(string s, object o) { }
    }

    internal class Array<T> : Array { }

    namespace Runtime
    {
        internal sealed class RuntimeExportAttribute : Attribute
        {
            public RuntimeExportAttribute(string entry) { }
        }
    }

    namespace Runtime.CompilerServices
    {
        public class RuntimeHelpers
        {
            // object header + length; what `fixed (char* p = str)` adds to the reference
            public static unsafe int OffsetToStringData => sizeof(IntPtr) + sizeof(int);
        }
    }

    namespace Runtime.InteropServices
    {
        public sealed class DllImportAttribute : Attribute
        {
            public DllImportAttribute(string dllName) { }
        }
    }
}

namespace Internal.Runtime.CompilerHelpers
{
    // ILC requires this class to exist. With no GC the managed/native transitions are no-ops.
    internal class StartupCodeHelpers
    {
        [System.Runtime.RuntimeExport("RhpReversePInvoke")]
        private static void RhpReversePInvoke(System.IntPtr frame) { }
        [System.Runtime.RuntimeExport("RhpReversePInvokeReturn")]
        private static void RhpReversePInvokeReturn(System.IntPtr frame) { }
        [System.Runtime.RuntimeExport("RhpPInvoke")]
        private static void RhpPInvoke(System.IntPtr frame) { }
        [System.Runtime.RuntimeExport("RhpPInvokeReturn")]
        private static void RhpPInvokeReturn(System.IntPtr frame) { }
        [System.Runtime.RuntimeExport("RhpFallbackFailFast")]
        private static void RhpFallbackFailFast() { Native.ExitProcess(134); }

        // ILC's object asks the linker to keep this (it is the runtime's debugger header);
        // there is no runtime, so any symbol will do.
        [System.Runtime.RuntimeExport("DotNetRuntimeDebugHeader")]
        private static void DotNetRuntimeDebugHeader() { }
    }

    // Where the compiler routes implicit throws (bounds, overflow, null, ...). There are no
    // exceptions, so each is a fail-fast with a distinguishable exit code.
    internal static class ThrowHelpers
    {
        private static void ThrowOverflowException() => Native.ExitProcess(0xE0000001);
        private static void ThrowIndexOutOfRangeException() => Native.ExitProcess(0xE0000002);
        private static void ThrowNullReferenceException() => Native.ExitProcess(0xE0000003);
        private static void ThrowDivideByZeroException() => Native.ExitProcess(0xE0000004);
        private static void ThrowArrayTypeMismatchException() => Native.ExitProcess(0xE0000005);
        private static void ThrowPlatformNotSupportedException() => Native.ExitProcess(0xE0000006);
        private static void ThrowTypeLoadException() => Native.ExitProcess(0xE0000007);
        private static void ThrowArgumentException() => Native.ExitProcess(0xE0000008);
        private static void ThrowArgumentOutOfRangeException() => Native.ExitProcess(0xE0000009);
        // ILC roots this unconditionally ("invalid IL insurance").
        private static void ThrowInvalidProgramException(Internal.TypeSystem.ExceptionStringID id) => Native.ExitProcess(0xE000000A);
    }
}

namespace Internal.TypeSystem
{
    internal enum ExceptionStringID { }
}

namespace System
{
    // The JIT asks for these as "builtin classes" while compiling ordinary methods.
    public abstract class Type { }
    internal sealed class RuntimeType : Type { }
}
