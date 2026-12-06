using System;

// The minimum ILC expects of a System module, beyond the types C# needs. There is no GC, so the
// managed/native transitions are no-ops, and no exceptions, so every throw is a fail-fast.

namespace Internal.Runtime
{
    internal static class RuntimeImports
    {
        [System.Runtime.InteropServices.DllImport("kernel32")]
        public static extern void ExitProcess(uint exitCode);
    }
}

namespace Internal.Runtime.CompilerHelpers
{
    // ILC requires this class to exist.
    internal class StartupCodeHelpers
    {
        [System.Runtime.RuntimeExport("RhpReversePInvoke")]
        private static void RhpReversePInvoke(nint frame) { }
        [System.Runtime.RuntimeExport("RhpReversePInvokeReturn")]
        private static void RhpReversePInvokeReturn(nint frame) { }
        [System.Runtime.RuntimeExport("RhpPInvoke")]
        private static void RhpPInvoke(nint frame) { }
        [System.Runtime.RuntimeExport("RhpPInvokeReturn")]
        private static void RhpPInvokeReturn(nint frame) { }
        [System.Runtime.RuntimeExport("RhpFallbackFailFast")]
        private static void RhpFallbackFailFast() => RuntimeImports.ExitProcess(134);
    }

    // ldtoken. Only the field form is reachable today: it is what a constant collection
    // expression (`ReadOnlySpan<int> x = [1, 2, 3]`) feeds RuntimeHelpers.CreateSpan.
    internal static class LdTokenHelpers
    {
        private static unsafe RuntimeFieldHandle GetRuntimeFieldHandle(nint pHandleSignature)
        {
            RuntimeFieldHandle value;
            *(nint*)&value = pHandleSignature;
            return value;
        }
    }

    // Where the compiler routes implicit throws (bounds, overflow, null, ...).
    internal static class ThrowHelpers
    {
        private static void ThrowOverflowException() => RuntimeImports.ExitProcess(0xE0000001);
        private static void ThrowIndexOutOfRangeException() => RuntimeImports.ExitProcess(0xE0000002);
        private static void ThrowNullReferenceException() => RuntimeImports.ExitProcess(0xE0000003);
        private static void ThrowDivideByZeroException() => RuntimeImports.ExitProcess(0xE0000004);
        private static void ThrowArrayTypeMismatchException() => RuntimeImports.ExitProcess(0xE0000005);
        private static void ThrowPlatformNotSupportedException() => RuntimeImports.ExitProcess(0xE0000006);
        private static void ThrowTypeLoadException(Internal.TypeSystem.ExceptionStringID id, string className, string typeName) => RuntimeImports.ExitProcess(0xE0000007);
        private static void ThrowArgumentException() => RuntimeImports.ExitProcess(0xE0000008);
        private static void ThrowArgumentOutOfRangeException() => RuntimeImports.ExitProcess(0xE0000009);
        // ILC (.NET 9+) roots this for bodies it removed after scanning.
        private static void ThrowFeatureBodyRemoved() => RuntimeImports.ExitProcess(0xE000000B);
        // Bodies ILC substitutes for methods it could not compile (TypeSystemThrowingILEmitter).
        // Reaching one at run time means a build-time type-system failure: each code says which.
        private static void ThrowInvalidProgramExceptionWithArgument(Internal.TypeSystem.ExceptionStringID id, string methodName) => RuntimeImports.ExitProcess(0xE0000010);
        private static void ThrowTypeLoadExceptionWithArgument(Internal.TypeSystem.ExceptionStringID id, string className, string typeName, string messageArg) => RuntimeImports.ExitProcess(0xE0000011);
        private static void ThrowMissingMethodException(Internal.TypeSystem.ExceptionStringID id, string methodName) => RuntimeImports.ExitProcess(0xE0000012);
        private static void ThrowMissingFieldException(Internal.TypeSystem.ExceptionStringID id, string fieldName) => RuntimeImports.ExitProcess(0xE0000013);
        private static void ThrowBadImageFormatException(Internal.TypeSystem.ExceptionStringID id) => RuntimeImports.ExitProcess(0xE0000014);
        private static void ThrowFileNotFoundException(Internal.TypeSystem.ExceptionStringID id, string fileName) => RuntimeImports.ExitProcess(0xE0000015);
        private static void ThrowMarshalDirectiveException(Internal.TypeSystem.ExceptionStringID id) => RuntimeImports.ExitProcess(0xE0000016);
        // ILC roots this unconditionally ("invalid IL insurance").
        private static void ThrowInvalidProgramException(Internal.TypeSystem.ExceptionStringID id) => RuntimeImports.ExitProcess(0xE000000A);
    }
}

namespace System.Runtime
{
    // ILC (.NET 9+) roots every cast helper unconditionally. Casting a reference type needs a
    // walk of the MethodTable hierarchy that is not written yet, so each is a fail-fast for now:
    // `is`/`as`/casts on classes are unsupported. Struct casts and null tests never get here.
    internal static unsafe class TypeCast
    {
        private const uint CastNotSupported = 0xE000000C;

        private static object IsInstanceOfAny(void* toType, object obj) { Fail(); return null; }
        private static object IsInstanceOfInterface(void* toType, object obj) { Fail(); return null; }
        private static object IsInstanceOfClass(void* toType, object obj) { Fail(); return null; }
        private static bool IsInstanceOfException(void* toType, object obj) { Fail(); return false; }
        private static object CheckCastAny(void* toType, object obj) { Fail(); return null; }
        private static object CheckCastInterface(void* toType, object obj) { Fail(); return null; }
        private static object CheckCastClass(void* toType, object obj) { Fail(); return null; }
        private static object CheckCastClassSpecial(void* toType, object obj) { Fail(); return null; }

        private static void Fail() => Internal.Runtime.RuntimeImports.ExitProcess(CastNotSupported);
    }
}

namespace Internal.TypeSystem
{
    internal enum ExceptionStringID { }
}
