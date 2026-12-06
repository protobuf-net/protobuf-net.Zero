using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ProtoBuf.Zero.Generator;

/// <summary>
/// For each <c>[ProtoContract] partial struct</c>, emits the <c>IProtoMessage&lt;T&gt;</c> half:
/// <c>Measure</c> and <c>Write</c>. The read half (views) is not generated yet.
/// </summary>
/// <remarks>
/// A repeated member is anything C# can <c>foreach</c> - matched by the same pattern the compiler
/// uses, so it binds at compile time with no interface dispatch: a span or a struct collection in a
/// zero build, a <c>List&lt;T&gt;</c> or array on normal .NET.
/// </remarks>
/// <remarks>
/// Attributes are matched by full name, never by symbol identity, as protobuf-net's generator does:
/// it keeps the generator independent of which assembly declares them.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class ProtoMessageGenerator : IIncrementalGenerator
{
    private const string ContractAttribute = "ProtoBuf.Zero.ProtoContractAttribute";
    private const string MemberAttribute = "ProtoBuf.Zero.ProtoMemberAttribute";

    private static readonly DiagnosticDescriptor UnsupportedMember = new(
        "PBZ0001", "Unsupported member", "Member '{0}' of type '{1}' is not supported by the zero generator: {2}",
        "ProtoBuf.Zero", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnsupportedDeclaration = new(
        "PBZ0002", "Unsupported declaration", "'{0}' cannot be generated: {1}",
        "ProtoBuf.Zero", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor DroppedByCascade = new(
        "PBZ0003", "Sub-message cannot be generated", "Member '{0}' has type '{1}', which cannot be generated: {2}",
        "ProtoBuf.Zero", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The result is plain strings (and diagnostic data), so the driver can cache it by value:
        // nothing here holds a symbol, syntax node or compilation past the transform.
        var results = context.SyntaxProvider.ForAttributeWithMetadataName(
            ContractAttribute,
            static (node, _) => node is StructDeclarationSyntax,
            static (ctx, ct) => Generate((INamedTypeSymbol)ctx.TargetSymbol, ct));

        context.RegisterSourceOutput(results, static (spc, result) =>
        {
            foreach (var diagnostic in result.Diagnostics)
                spc.ReportDiagnostic(diagnostic.ToDiagnostic());
            if (result.Source is not null)
                spc.AddSource(result.HintName, result.Source);
        });
    }

    private static Result Generate(INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        var diagnostics = new List<DiagnosticInfo>();
        string hintName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "").Replace('<', '_').Replace('>', '_') + ".ProtoZero.g.cs";

        List<Member> members = CollectMembers(type, diagnostics, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default), cancellationToken);

        if (diagnostics.Count != 0) return new Result(hintName, null, diagnostics.ToArray());

        members.Sort(static (x, y) => x.Tag.CompareTo(y.Tag)); // field order on the wire, as protobuf-net writes
        return new Result(hintName, Emit(type, members), diagnostics.ToArray());
    }

    // Why a type cannot be generated at all, or null. Used both for the type itself and for
    // any contract it reaches as a sub-message.
    private static string? DeclarationError(INamedTypeSymbol type)
    {
        if (type.ContainingType is not null) return "nested types are not supported yet";
        if (type.IsGenericType) return "generic types are not supported yet";
        return null;
    }

    // A type can be generated exactly when this adds no diagnostics. Run against a sub-message's
    // type as a probe, it is how a dropped contract cascades to its referrers - instead of
    // emitting a referrer that names an IProtoMessage<T> nobody implemented, which cannot compile.
    private static List<Member> CollectMembers(INamedTypeSymbol type, List<DiagnosticInfo> diagnostics,
        HashSet<ITypeSymbol> visiting, CancellationToken cancellationToken)
    {
        var members = new List<Member>();
        if (DeclarationError(type) is string declarationError)
        {
            diagnostics.Add(DiagnosticInfo.Create(UnsupportedDeclaration, type, type.Name, declarationError));
            return members;
        }
        if (!visiting.Add(type)) return members; // a cycle; struct-by-value cannot actually form one

        foreach (ISymbol symbol in type.GetMembers())
        {
            cancellationToken.ThrowIfCancellationRequested();
            ITypeSymbol? memberType = symbol switch
            {
                IFieldSymbol { IsStatic: false, IsImplicitlyDeclared: false } f => f.Type,
                IPropertySymbol { IsStatic: false, IsIndexer: false } p => p.Type,
                _ => null,
            };
            if (memberType is null) continue;

            AttributeData? attribute = FindAttribute(symbol, MemberAttribute);
            if (attribute is null || attribute.ConstructorArguments.Length != 1 || attribute.ConstructorArguments[0].Value is not int tag)
                continue;

            int dataFormat = 0;
            bool isPacked = false;
            foreach (var named in attribute.NamedArguments)
            {
                if (named.Key == "DataFormat" && named.Value.Value is int df) dataFormat = df;
                else if (named.Key == "IsPacked" && named.Value.Value is bool packed) isPacked = packed;
            }

            // protobuf-net's presence convention: a bool {Name}Specified member, if declared.
            string? specified = null;
            foreach (ISymbol candidate in type.GetMembers(symbol.Name + "Specified"))
            {
                if (candidate is IFieldSymbol { Type.SpecialType: SpecialType.System_Boolean } or IPropertySymbol { Type.SpecialType: SpecialType.System_Boolean })
                    specified = candidate.Name;
            }

            string? error = Classify(memberType, dataFormat, isPacked, out Kind kind, out ITypeSymbol? messageType);
            if (error is null && messageType is not null)
            {
                var nested = (INamedTypeSymbol)messageType;
                var probe = new List<DiagnosticInfo>();
                CollectMembers(nested, probe, visiting, cancellationToken);
                if (probe.Count != 0)
                {
                    diagnostics.Add(DiagnosticInfo.Create(DroppedByCascade, symbol, symbol.Name, messageType.ToDisplayString(),
                        "see the diagnostics reported on it"));
                    continue;
                }
            }
            if (error is not null)
            {
                diagnostics.Add(DiagnosticInfo.Create(UnsupportedMember, symbol, symbol.Name, memberType.ToDisplayString(), error));
                continue;
            }

            members.Add(new Member(EscapeIdentifier(symbol.Name), tag, kind, specified is null ? null : EscapeIdentifier(specified),
                memberType.IsReferenceType));
        }

        visiting.Remove(type);
        return members;
    }

    private enum Kind { Int32, Int64, SInt64, UInt32, Fixed32, Double, String, Message, PackedInt32, RepeatedInt32, RepeatedMessage }

    // messageType: the contract a Message or RepeatedMessage member reaches, which must itself
    // generate (the cascade).
    private static string? Classify(ITypeSymbol type, int dataFormat, bool isPacked, out Kind kind, out ITypeSymbol? messageType)
    {
        const int Default = 0, ZigZag = 1, TwosComplement = 2, FixedSize = 3;
        kind = default;
        messageType = null;
        bool plain = dataFormat is Default or TwosComplement;
        switch (type.SpecialType)
        {
            case SpecialType.System_Int32 when plain: kind = Kind.Int32; return null;
            case SpecialType.System_Int64 when plain: kind = Kind.Int64; return null;
            case SpecialType.System_Int64 when dataFormat == ZigZag: kind = Kind.SInt64; return null;
            case SpecialType.System_UInt32 when plain: kind = Kind.UInt32; return null;
            case SpecialType.System_UInt32 when dataFormat == FixedSize: kind = Kind.Fixed32; return null;
            case SpecialType.System_Double when dataFormat is Default or FixedSize: kind = Kind.Double; return null;
            case SpecialType.System_String when dataFormat == Default: kind = Kind.String; return null;
        }

        if (IsContract(type))
        {
            if (dataFormat != Default) return "a sub-message supports only the default DataFormat";
            kind = Kind.Message;
            messageType = type;
            return null;
        }

        if (ForEachElement(type) is ITypeSymbol element)
        {
            if (element.SpecialType == SpecialType.System_Int32 && plain)
            {
                kind = isPacked ? Kind.PackedInt32 : Kind.RepeatedInt32;
                return null;
            }
            if (IsContract(element))
            {
                if (dataFormat != Default) return "a repeated sub-message supports only the default DataFormat";
                kind = Kind.RepeatedMessage;
                messageType = element;
                return null;
            }
            return "only int32 and [ProtoContract] structs are supported as repeated elements yet";
        }

        return dataFormat == Default ? "this type is not supported yet" : "this DataFormat is not supported for this type yet";
    }

    private static bool IsContract(ITypeSymbol type)
        => type.TypeKind == TypeKind.Struct && FindAttribute(type, ContractAttribute) is not null;

    // The element type `foreach` would produce, by the compiler's pattern: an accessible instance
    // GetEnumerator() whose result has MoveNext() and Current. Strings are scalars, not collections.
    private static ITypeSymbol? ForEachElement(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String) return null;
        if (type is IArrayTypeSymbol { Rank: 1 } array) return array.ElementType;
        foreach (ISymbol candidate in AllMembers(type, "GetEnumerator"))
        {
            if (candidate is not IMethodSymbol { IsStatic: false, Parameters.Length: 0, DeclaredAccessibility: Accessibility.Public } method)
                continue;
            ITypeSymbol enumerator = method.ReturnType;
            bool hasMoveNext = AllMembers(enumerator, "MoveNext").Any(static m => m is IMethodSymbol { Parameters.Length: 0 });
            foreach (ISymbol current in AllMembers(enumerator, "Current"))
                if (hasMoveNext && current is IPropertySymbol property) return property.Type;
        }
        return null;
    }

    private static IEnumerable<ISymbol> AllMembers(ITypeSymbol type, string name)
    {
        for (ITypeSymbol? t = type; t is not null; t = t.BaseType)
            foreach (ISymbol member in t.GetMembers(name)) yield return member;
        foreach (INamedTypeSymbol i in type.AllInterfaces)
            foreach (ISymbol member in i.GetMembers(name)) yield return member;
    }

    private static string Emit(INamedTypeSymbol type, List<Member> members)
    {
        string name = EscapeIdentifier(type.Name);
        string ns = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString();
        string self = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        const string Z = "global::ProtoBuf.Zero.";

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/> by ProtoBuf.Zero.Generator");
        sb.AppendLine("#nullable disable");
        if (ns.Length != 0) sb.Append("namespace ").Append(ns).AppendLine(";");
        sb.AppendLine();
        sb.Append(type.IsRefLikeType ? "ref partial struct " : "partial struct ").Append(name)
          .Append(" : ").Append(Z).Append("IProtoMessage<").Append(self).AppendLine(">");
        sb.AppendLine("{");

        // Measure
        sb.Append("    public static int Measure(in ").Append(self).AppendLine(" value)");
        sb.AppendLine("    {");
        sb.AppendLine("        int size = 0;");
        foreach (var m in members)
        {
            string v = "value." + m.Name;
            string tagSize = Z + "Sizes.Tag(" + m.Tag + ")";
            string body = m.Kind switch
            {
                Kind.Int32 => $"size += {tagSize} + {Z}Sizes.Int32({v});",
                Kind.Int64 => $"size += {tagSize} + {Z}Sizes.Varint((ulong){v});",
                Kind.SInt64 => $"size += {tagSize} + {Z}Sizes.Varint({Z}Sizes.ZigZag({v}));",
                Kind.UInt32 => $"size += {tagSize} + {Z}Sizes.Varint({v});",
                Kind.Fixed32 => $"size += {tagSize} + 4;",
                Kind.Double => $"size += {tagSize} + 8;",
                Kind.String => $"size += {tagSize} + {Z}Sizes.String({v});",
                Kind.Message => $"size += {Z}ProtoSerializer.MeasureMessage({m.Tag}, in {v});",
                Kind.PackedInt32 => $"{{ int n = 0; foreach (var x in {v}) n += {Z}Sizes.Int32(x); if (n != 0) size += {tagSize} + {Z}Sizes.LengthDelimited(n); }}",
                Kind.RepeatedInt32 => $"foreach (var x in {v}) size += {tagSize} + {Z}Sizes.Int32(x);",
                Kind.RepeatedMessage => $"foreach (var x in {v}) size += {Z}ProtoSerializer.MeasureMessage({m.Tag}, in x);",
                _ => throw new InvalidOperationException(),
            };
            sb.Append("        ").Append(Guard(m)).Append(body).AppendLine();
        }
        sb.AppendLine("        return size;");
        sb.AppendLine("    }");
        sb.AppendLine();

        // Write
        sb.Append("    public static void Write(ref ").Append(Z).Append("ProtoWriter writer, in ").Append(self).AppendLine(" value)");
        sb.AppendLine("    {");
        foreach (var m in members)
        {
            string v = "value." + m.Name;
            string tag(string wt) => $"writer.WriteTag({m.Tag}, {Z}WireType.{wt}); ";
            string body = m.Kind switch
            {
                Kind.Int32 => tag("Varint") + $"writer.WriteInt32({v});",
                Kind.Int64 => tag("Varint") + $"writer.WriteVarint((ulong){v});",
                Kind.SInt64 => tag("Varint") + $"writer.WriteSInt64({v});",
                Kind.UInt32 => tag("Varint") + $"writer.WriteVarint({v});",
                Kind.Fixed32 => tag("Fixed32") + $"writer.WriteFixed32({v});",
                Kind.Double => tag("Fixed64") + $"writer.WriteDouble({v});",
                Kind.String => tag("LengthDelimited") + $"writer.WriteString({v});",
                Kind.Message => $"{Z}ProtoSerializer.WriteMessage(ref writer, {m.Tag}, in {v});",
                // measure-then-write, as for a sub-message: the packed length precedes the values
                Kind.PackedInt32 => $"int n = 0; foreach (var x in {v}) n += {Z}Sizes.Int32(x); "
                    + $"if (n != 0) {{ {tag("LengthDelimited")}writer.WriteVarint((uint)n); foreach (var x in {v}) writer.WriteInt32(x); }}",
                Kind.RepeatedInt32 => $"foreach (var x in {v}) {{ {tag("Varint")}writer.WriteInt32(x); }}",
                Kind.RepeatedMessage => $"foreach (var x in {v}) {Z}ProtoSerializer.WriteMessage(ref writer, {m.Tag}, in x);",
                _ => throw new InvalidOperationException(),
            };
            sb.Append("        ").Append(Guard(m)).Append("{ ").Append(body).AppendLine(" }");
        }
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    // When a member is written. {Name}Specified replaces the default-value test, as in protobuf-net;
    // otherwise defaults are skipped, and a sub-message (a struct, never null) is always written.
    // A repeated member writes nothing when empty anyway; a null collection counts as empty.
    private static string Guard(Member m)
    {
        if (m.Specified is not null) return $"if (value.{m.Specified}) ";
        return m.Kind switch
        {
            Kind.String => $"if (value.{m.Name} is not null) ",
            Kind.Message => "",
            Kind.PackedInt32 or Kind.RepeatedInt32 or Kind.RepeatedMessage => m.IsReference ? $"if (value.{m.Name} is not null) " : "",
            _ => $"if (value.{m.Name} != 0) ",
        };
    }

    private static AttributeData? FindAttribute(ISymbol symbol, string fullName)
    {
        foreach (var attribute in symbol.GetAttributes())
            if (attribute.AttributeClass?.ToDisplayString() == fullName) return attribute;
        return null;
    }

    // ISymbol.Name is the metadata name: `@case` comes back as `case` and must be re-escaped.
    private static string EscapeIdentifier(string name)
        => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

    private sealed record Member(string Name, int Tag, Kind Kind, string? Specified, bool IsReference);

    private sealed record Result(string HintName, string? Source, DiagnosticInfo[] Diagnostics)
    {
        // Arrays compare by reference; compare contents so the driver's cache can hit.
        public bool Equals(Result? other) => other is not null && HintName == other.HintName && Source == other.Source
            && Diagnostics.SequenceEqual(other.Diagnostics);
        public override int GetHashCode() => (HintName, Source, Diagnostics.Length).GetHashCode();
    }

    // A diagnostic as plain data: a Location pins the syntax tree (and so the compilation) alive.
    private sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, string Path, Microsoft.CodeAnalysis.Text.TextSpan Span,
        Microsoft.CodeAnalysis.Text.LinePositionSpan LineSpan, string Arg0, string Arg1, string Arg2)
    {
        public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, ISymbol symbol, string arg0, string arg1 = "", string arg2 = "")
        {
            Location location = symbol.Locations.Length != 0 ? symbol.Locations[0] : Location.None;
            return new DiagnosticInfo(descriptor, location.SourceTree?.FilePath ?? "", location.SourceSpan,
                location.GetLineSpan().Span, arg0, arg1, arg2);
        }

        public Diagnostic ToDiagnostic()
            => Diagnostic.Create(Descriptor, Path.Length == 0 ? Location.None : Location.Create(Path, Span, LineSpan), Arg0, Arg1, Arg2);
    }
}
