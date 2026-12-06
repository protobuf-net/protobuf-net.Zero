# Findings

## Where it stands

A contract-first, annotation-driven protobuf library works with no runtime at all:

- `ZeroCorlib` is the System module, as an ordinary class library — built as **`System.Runtime`**,
  with the real assembly identity, so libraries compiled against it run on ordinary .NET too;
- `ProtoBuf.Zero` is an ordinary class library compiled against it: `[ProtoContract]` /
  `[ProtoMember]`, a `Span<byte>` writer and reader, and serializer interfaces with
  `static abstract` members;
- `ProtoBuf.Zero.Generator` is an ordinary Roslyn source generator that reads the attributes and
  emits the write half;
- `ZeroMvp` consumes all three: **31 KB** native exe, imports only seven `kernel32` functions,
  **byte-identical** to protobuf-net for the same values (99 bytes), decodes protobuf-net's output
  while skipping unknown fields (a string and a group), and rejects truncated input and undersized
  output buffers;
- `NormalHost` is an ordinary .NET 10 app consuming the **same `ProtoBuf.Zero.dll` binary** and the
  same contract source, and agrees with both; it also covers `List<T>` members against protobuf-net.

The schema (`Person`/`Address`) covers every wire type: negative `int32` (10-byte varint),
`sint64` zigzag, packed repeated, nested message, repeated message, `double`, `fixed32`, UTF-8
with 2- and 4-byte sequences.

## Libraries

**A zero world has libraries in exactly the normal sense.** Any number of assemblies compile
against `ZeroCorlib` with `NoStdLib` (`src/Zero.props`), reference each other with ordinary
`ProjectReference`s, and ILC compiles the whole program into one image. Only the executable needs
the AOT plumbing (`src/ZeroApp.targets`).

## The shared surface is `System.Runtime`

The obvious worry is that zero libraries need a shared micro-BCL to agree on, or each one is welded
to one corlib. .NET already solved that problem: libraries reference **`System.Runtime`**, which is a
*contract* — on .NET it forwards to CoreLib. So the corlib here *is* an assembly named
`System.Runtime`, with the real identity (public key token `b03f5f7f11d50a3a`, via public signing
with Microsoft's public key, exactly as dotnet/runtime builds; version 9.0, the floor for
`allows ref struct`), whose surface is a strict subset of the real one with identical signatures.

The consequence was tested rather than argued: **`ProtoBuf.Zero.dll` is one binary that runs in both
worlds.** The zero exe compiles it with no runtime; `NormalHost` references the same file from an
ordinary .NET 10 app, where the real `System.Runtime` answers every reference, and the bytes agree.
Its metadata names one assembly, `System.Runtime`, and fourteen types in it: the spans, `Unsafe`,
`Object`/`ValueType`/`Enum`/`Attribute`, and compiler attributes.

So "the shared micro-BCL" needs no new agreement: it is *whatever subset of `System.Runtime` a
library uses*. Any zero corlib exposing that subset under that identity can host it — bflat's
zerolib could, if it adopted the name. Rules for a library that wants to stay portable:

- reference only types the real `System.Runtime` exposes, with matching signatures (the corlib's
  ILC-only types — `RuntimeExport`, `ThrowHelpers`, `TypeCast` — are internal or in `Internal.*`);
- allocate nothing and throw nothing — the zero host has neither, and a library that does will
  link-fail there (`RhpNewFast`), not misbehave at run time.

The build cost of naming it `System.Runtime`: zero projects drop the framework reference entirely
(`DisableImplicitFrameworkReferences`), since the real one would collide; NuGet must not prune our
project reference as a framework assembly (`RestoreEnablePackagePruning=false`); and the exe says
where the AOT compiler package is, which the SDK otherwise learns from the framework reference.

Two things were needed once the corlib stopped being the app itself:

- the framework's assemblies must not reach ILC at all; `ZeroFrameworkAssemblies` makes our
  System module the whole "framework".
- ILC roots `[RuntimeExport]`s only in *input* modules. The SDK lists
  `System.Private.CoreLib,HIDDEN` as an `UnmanagedEntryPointsAssembly` for exactly this reason;
  `ZeroIlcInputs` swaps that for ZeroCorlib, or the transition stubs (`RhpPInvoke` and friends)
  are silently not emitted and the link fails.

## Packaging (0.1-alpha)

**A zero app's entry point has to be an MSBuild SDK, not a package reference.** The framework
reference must be gone *before* restore, because restore is what would pull in the real
`System.Runtime`; a package's `build/` props only exist after restore. So `protobuf-net.Zero.Sdk` is a
project SDK (`<Project Sdk="protobuf-net.Zero.Sdk/…">`) carrying `Zero.props`, `ZeroApp.targets` and
the corlib. The corlib sits outside `lib/` deliberately, so nothing references it by accident; the
SDK adds the reference itself. `protobuf-net.Zero` is an ordinary package with the generator inside,
and **no dependencies**: the corlib is compile-time only, and every host already has a
`System.Runtime`.

`build.ps1` builds `samples/HelloZero` **from the packed packages alone** — no project references —
so the packages are proven by a consumer, not by inspecting their contents. 13.8 KB exe. One thing
it has to handle: an uncommitted change re-packs the *same* version, so it evicts that version
from the global packages folder first, or restore quietly uses the previous build.

The package ids take the family's `protobuf-net.*` prefix; the projects, assemblies and namespace
stay `ProtoBuf.Zero`, just as protobuf-net's own package id is not its namespace.

**Nerdbank.GitVersioning works in zero projects**, with two adjustments:

- its `ThisAssembly` class names `System.DateTime` and `System.CodeDom`, so it is switched off
  (`NBGV_EmitThisAssemblyClass=false`); the version *attributes* are fine once the corlib defines
  `AssemblyFileVersionAttribute`/`AssemblyInformationalVersionAttribute`;
- the corlib's **assembly** version is identity, not version — it must stay 9.0.0.0 whatever the
  package version is. A nested `version.json` `assemblyVersion` was ignored (its `version` was
  honoured, oddly), so the corlib pins `AssemblyVersion` in a target after `GetBuildVersion`.

## Attributes and codegen

`System.Attribute` is just a class in the corlib, so any library can declare attributes. Nothing
reads them at run time — there is no reflection — and nothing needs to: a **source generator runs
inside the compiler**, on the full framework, whatever the compilation it is generating for
references. It matches the attributes by full name (as protobuf-net's generator does), and its
output is ordinary C# compiled against ZeroCorlib like everything else.

The generator is the write half today (`IProtoMessage<T>`: `Measure` + `Write`), and replaced the
hand-written version byte-for-byte. Lessons carried over from protobuf-net's generator, each of
which applied here immediately:

- **a dropped contract must cascade.** The first cut refused an unsupported member on `Address`
  and still emitted `Person`, which referenced it — compiler errors in generated code. A
  sub-message is now accepted only if its own type generates (`PBZ0003`);
- the transform returns plain strings and diagnostic *data*, never a `Location` or symbol, so the
  driver can cache by value and does not pin the compilation;
- presence uses protobuf-net's `{Name}Specified` convention, so the same contract reads the same;
- release tracking (`AnalyzerReleases.*.md`) and `EnforceExtendedAnalyzerRules` are on.

## Span, generics, interfaces

**`Span<T>` is the real thing**, not `byte*`: a `ref struct` with a `ref T` field and a length,
the same shape as CoreLib's. Slicing, indexers with bounds checks (fail-fast), `foreach`, `fixed`,
implicit `string` -> `ReadOnlySpan<char>`, `"..."u8` literals, and constant collection expressions
(`ReadOnlySpan<int> x = [1, 2, 3]`, via `RuntimeHelpers.CreateSpan` — constant data, no array) all
work. `Unsafe.*` are declared `extern [Intrinsic]` and ILC supplies their bodies.

**Generic dispatch works where it is resolved at compile time.** `IProtoMessage<T>` /
`IProtoView<T>` have `static abstract` members, and `ProtoSerializer.TrySerialize<T>` binds to
them per instantiation — no virtual calls, no casts, no lookups. `allows ref struct` (C# 13) lets
span-holding contracts and views be generic arguments, which is what makes an owned/view design
expressible through a generic API at all.

What does **not** work: anything needing run-time type information. Casts and `is`/`as` on
reference types (`TypeCast` is fail-fast stubs), virtual dispatch through an interface on a class,
and reflection. In practice that is fine: with no allocator, contracts are structs anyway.

## Collections

**Not everything has to be pointers and lengths.** Two halves, solved differently:

**Writing: anything `foreach` can walk.** The generator matches the compiler's own enumerable
pattern (`GetEnumerator()` → `MoveNext()`/`Current`), so a repeated member binds at compile time
with no interface: a `ReadOnlySpan<T>` or a struct collection in a zero build, `List<T>` or an array
on ordinary .NET — the same generator, no special cases. Packed scalars are measure-then-write, as
for sub-messages. `List<T>` was checked byte-for-byte against protobuf-net.

Building a span of *non-constant* structs in a zero build (`person.History = [new Address {…}, …]`)
lands on the stack, through a compiler-synthesized inline array — but only if the corlib defines
`InlineArrayAttribute` (plus `MemoryMarshal.Create*Span`, `Unsafe.Add(ref T, int)` and,
oddly, `System.Exception`). Without it the compiler silently falls back to `new T[]`, which surfaces
as an unresolved `RhpNewArrayFast` at **link** time. A ref-struct element (one holding spans) cannot
be a span element at all, so repeated messages are plain structs.

**Reading: a repeated field is a view, not a copy.** `RepeatedInt32` and `RepeatedMessages<T>`
hold the enclosing message's body and the field number; `foreach` decodes the occurrences in place,
and each message element is itself a view. That handles what makes repeated fields awkward —
occurrences scattered through the message, interleaved with other fields, scalars packed or not —
and needs **no storage at all**: the caller-supplied `Span<int>` the views used to need is gone.
`TryMerge` validates every occurrence once, so enumerating later cannot fail.

The costs, both deliberate:

- each enumeration re-scans the message body (fine for the usual read-once pattern);
- a view describes *one payload*, so protobuf's "merge a second payload in" cannot extend it — that
  is **refused** (`TryMerge` returns false) rather than silently dropping the first payload's
  elements. Merging is rare; a materialising reader with caller storage remains possible for it.

## Toolchain: bflat vs zerosharp

**bflat `--stdlib:zero`** looks like the better long-term base: one self-contained toolchain
(compiler, bundled lld, import libs), cross-compiles Windows/Linux x64/arm64 plus UEFI, and its
ILC fork switches off GC info, EH info and GS cookies for non-.NET stdlibs. Against it:
**zerolib's source is AGPL-3.0** (only the binaries are MIT), it is single-maintainer, and its
.NET 10 build is an RC its own commit calls largely untested. Not yet tried here.

**zerosharp** is a dormant demo (last code change Dec 2022, .NET 7, no licence file). Useful as a
recipe; not something to depend on.

**What this repo does instead:** zerosharp's recipe on the official ILCompiler — now **10.0.15**
— with a clean-room corlib. No third-party toolchain. bflat `--stdlib:none` plus this corlib
would get bflat's toolchain without the AGPL source, if that ever matters.

## What upstream ILC needs beyond zerosharp's type list

Each was a hard build failure. The 8.0 list first (from the original MVP), then what 10.0 added.

**ILC 8.0:**

1. `ThrowHelpers` with `ThrowInvalidProgramException` — rooted unconditionally ("invalid IL
   insurance"), looked up by name. The others are where implicit throws go; each is a fail-fast
   with a distinct exit code.
2. `System.Type` / `System.RuntimeType` — the JIT asks for them as builtin classes.
3. The SDK links the full runtime unconditionally. `ZeroLinkInputs` replaces every `LinkerArg`
   with: our object, `kernel32.lib`, static `libvcruntime.lib`, `/NODEFAULTLIB`,
   `/ENTRY:__managed__Main`.
4. `DotNetRuntimeDebugHeader` — on 8.0 a fake export; on 10.0, `DebuggerSupport=false` stops ILC
   asking for it, which is cleaner.
5. `__security_cookie` — `stackalloc` makes upstream emit GS cookie checks, and the cookie lives in
   the CRT. Avoided rather than faked: a plain struct local (`Scratch24`) is not an unsafe buffer.

**ILC 10.0 additionally** (several rooted unconditionally, "not tracked by scanner"):

6. `System.Buffer.BulkMoveWithWriteBarrier` and `SpanHelpers.Memmove` / `Fill` /
   `ClearWithoutReferences` — .NET 9+ routes the JIT's memcpy/memset helpers to managed code, by
   name. Byte loops; with no GC a write barrier is a plain copy.
7. `System.Runtime.TypeCast` with all eight cast helpers — stubs; see above.
8. `ThrowHelpers.ThrowFeatureBodyRemoved`, plus the type-system throwers
   (`ThrowInvalidProgramExceptionWithArgument`, `ThrowTypeLoadExceptionWithArgument`, …) that
   `TypeSystemThrowingILEmitter` substitutes for methods it cannot compile. Each has its own exit
   code, so a substituted body reached at run time is identifiable.
9. `LdTokenHelpers.GetRuntimeFieldHandle` — for constant collection expressions.
10. `IDynamicInterfaceCastable` with `GetDynamicInterfaceImplementation` — demanded as soon as any
    type implements an interface.

**C# 14 needed** in the corlib: `RuntimeFeature.{ByRefFields, VirtualStaticsInInterfaces,
ByRefLikeGenerics, NumericIntPtr}`, `IsByRefLike`/`IsReadOnly`/`ScopedRef`/`RefSafetyRules`/
`InAttribute`/`DefaultMemberAttribute`, `MemoryExtensions.AsSpan(string)` (first-class spans bind
through it), and span constructors from `T[]`, `(T[], start, length)` (what `u8` literals lower to
before becoming constant data) and `ref readonly T`.

**One trap worth recording:** under C# 14 a `string` -> `ReadOnlySpan<char>` *conversion* binds to
`MemoryExtensions.AsSpan`, so `AsSpan(this string s) => s;` calls itself. With no stack-overflow
handling and a tail call, the symptom is a silent hang, not a crash. Both the operator and
`AsSpan` construct the span directly now.

Also: `IlcDehydrate=false`, or string literals come out empty (zerosharp#44); and `vswhere.exe`
must be on `PATH` or the link step fails naming `link.exe`.

## What a zero world gives you

**Available:** primitives, string literals (frozen into the image), structs and ref structs,
`Span<T>`, generics including `allows ref struct`, `static abstract` interface members, patterns,
`foreach`, and any OS function you declare. Files, sockets and stdout are Win32 / libc calls.

**Not available:** exceptions (every operation returns success; the writer has a sticky
`Overflow`, the reader returns `bool`), freeing (no GC: the caller owns buffers, decoded strings
are `ReadOnlySpan<byte>` views into the payload, repeated fields read into caller-sized storage),
run-time casts on reference types, and reflection.

## Open questions

- **The read half of the generator** — views. The shape is settled (ref struct, borrowed spans,
  lazy repeated views); generating it is the next step.
- Other repeated element types (strings, the other scalars) — mechanical, on the same two shapes.
- Linux (`libc` via `DirectPInvoke`, `main` export) — untested.
- bflat itself — untested; worth a size comparison, and a count of which workarounds vanish.
- An allocator (arena per message?) for decoded graphs larger than a view can express.
