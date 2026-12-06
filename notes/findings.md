# Findings

## Where it stands

A contract-first, annotation-driven protobuf library works with no runtime at all:

- `ZeroCorlib` is the System module, as an ordinary class library;
- `ProtoBuf.Zero` is an ordinary class library compiled against it: `[ProtoContract]` /
  `[ProtoMember]`, a `Span<byte>` writer and reader, and serializer interfaces with
  `static abstract` members;
- `ProtoBuf.Zero.Generator` is an ordinary Roslyn source generator that reads the attributes and
  emits the write half;
- `ZeroMvp` consumes all three: **29 KB** native exe, imports only seven `kernel32` functions,
  **byte-identical** to protobuf-net for the same values (76 bytes), decodes protobuf-net's output
  while skipping unknown fields (a string and a group), and rejects truncated input and undersized
  output buffers.

The schema (`Person`/`Address`) covers every wire type: negative `int32` (10-byte varint),
`sint64` zigzag, packed repeated, nested message, `double`, `fixed32`, UTF-8 with 2- and 4-byte
sequences.

## Libraries

**A zero world has libraries in exactly the normal sense.** Any number of assemblies compile
against `ZeroCorlib` with `NoStdLib` (`src/Zero.props`), reference each other with ordinary
`ProjectReference`s, and ILC compiles the whole program into one image. Only the executable needs
the AOT plumbing (`src/ZeroApp.targets`). What makes an assembly "zero" is solely which corlib it
compiles against — so the libraries are not portable to normal .NET, and normal libraries are not
usable here, but within the world it is unremarkable.

Two things were needed once the corlib stopped being the app itself:

- `ZeroRemoveFrameworkReferences` drops only the *framework* reference assemblies (by
  `FrameworkReferenceName`), keeping project references; zerosharp's version dropped everything.
- ILC roots `[RuntimeExport]`s only in *input* modules. The SDK lists
  `System.Private.CoreLib,HIDDEN` as an `UnmanagedEntryPointsAssembly` for exactly this reason;
  `ZeroIlcInputs` swaps that for ZeroCorlib, or the transition stubs (`RhpPInvoke` and friends)
  are silently not emitted and the link fails.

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
  caller storage for repeated); generating it is the next step.
- **Repeated fields on read** need caller storage today. Packed fields could instead be exposed
  lazily as a view over the packed bytes, with an enumerator — zero-copy, no storage — but
  unpacked occurrences are scattered through the message and still need somewhere to go.
- Linux (`libc` via `DirectPInvoke`, `main` export) — untested.
- bflat itself — untested; worth a size comparison, and a count of which workarounds vanish.
- An allocator (arena per message?) for decoded graphs larger than a view can express.
