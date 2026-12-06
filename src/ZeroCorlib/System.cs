// The core System types. With no GC, object layout is the only contract that matters.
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
        // Field names and order match CoreLib: the length, then the first char inline.
        private readonly int _stringLength;
        private char _firstChar;

        public int Length => _stringLength;

        public ref readonly char GetPinnableReference() => ref _firstChar;

        // Constructed directly in both: under C# 14 a string -> span *conversion* binds to
        // MemoryExtensions.AsSpan, so `=> value` in either would call itself forever.
        public static implicit operator ReadOnlySpan<char>(string value) => AsSpanCore(value);

        internal static ReadOnlySpan<char> AsSpanCore(string value)
            => value is null ? default : new ReadOnlySpan<char>(ref value._firstChar, value._stringLength);
    }

    public abstract class Array { }
    internal class Array<T> : Array { }
    public abstract class Delegate { }
    public abstract class MulticastDelegate : Delegate { }

    public struct RuntimeTypeHandle { }
    public struct RuntimeMethodHandle { }
    public struct RuntimeFieldHandle { private nint _value; }

    // The JIT asks for these as "builtin classes" while compiling ordinary methods.
    public abstract class Type { }
    internal sealed class RuntimeType : Type { }

    public class Attribute { }

    // Never thrown - there is no unwinder. It exists because the compiler insists the type be
    // defined before it will synthesize the inline-array buffer behind a span collection expression.
    public class Exception { }

    [Flags]
    public enum AttributeTargets
    {
        Assembly = 0x0001, Module = 0x0002, Class = 0x0004, Struct = 0x0008, Enum = 0x0010,
        Constructor = 0x0020, Method = 0x0040, Property = 0x0080, Field = 0x0100, Event = 0x0200,
        Interface = 0x0400, Parameter = 0x0800, Delegate = 0x1000, ReturnValue = 0x2000,
        GenericParameter = 0x4000, All = 0x7FFF,
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class AttributeUsageAttribute : Attribute
    {
        public AttributeUsageAttribute(AttributeTargets validOn) { ValidOn = validOn; }
        public AttributeTargets ValidOn { get; }
        public bool AllowMultiple { get; set; }
        public bool Inherited { get; set; }
    }

    [AttributeUsage(AttributeTargets.Enum)]
    public sealed class FlagsAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class ParamArrayAttribute : Attribute { }

    public class AppContext
    {
        public static void SetData(string s, object o) { }
    }

    public static class Environment
    {
        // No exceptions: anything unrecoverable ends the process with a distinguishable code.
        public static void FailFast(uint exitCode) => Internal.Runtime.RuntimeImports.ExitProcess(exitCode);
    }
}
