using System;

namespace ProtoBuf.Zero;

// The annotation surface. Nothing reads these at run time - there is no reflection - so they
// exist purely for a source generator, which matches them by full name in the compilation.

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class ProtoContractAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ProtoMemberAttribute : Attribute
{
    public ProtoMemberAttribute(int tag) { Tag = tag; }
    public int Tag { get; }
    public DataFormat DataFormat { get; set; }
    public bool IsPacked { get; set; }
}

// Same names and values as protobuf-net's, so a contract reads the same in both.
public enum DataFormat
{
    Default = 0,
    ZigZag = 1,
    TwosComplement = 2,
    FixedSize = 3,
    Group = 4,
}
