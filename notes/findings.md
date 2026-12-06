# Findings

## The MVP

`src/ZeroMvp` is a hand-written reader and writer for one schema (`Person`/`Address`; the
`.proto` is at the top of `Person.cs`), compiled with no runtime. As of the first cut:

- **22 KB** native exe; its only imports are eight `kernel32` functions (file I/O, stdout,
  `VirtualAlloc`/`VirtualFree`, `ExitProcess`).
- **Byte-identical** to protobuf-net's output for the same values (76 bytes), and decodes
  protobuf-net's output carrying unknown fields — a string and a group — by skipping them.
- Rejects a truncated payload rather than reading past the end.
- Covers every wire type: negative `int32` (10-byte varint), `sint64` zigzag, packed repeated,
  nested message, `double`, `fixed32`, and UTF-8 text with 2- and 4-byte sequences.

## Toolchain: bflat vs zerosharp

**bflat `--stdlib:zero`** looks like the better long-term base: one self-contained toolchain
(compiler, bundled lld, import libs), cross-compiles Windows/Linux x64/arm64 plus UEFI, and its
ILC fork switches off GC info, EH info and GS cookies for non-.NET stdlibs, which is most of what
upstream ILC makes you fight. Its zerolib already has `Span<T>`, an allocator (leaking), args and
a lazy P/Invoke resolver. Against it: **zerolib's source is AGPL-3.0** (only the binaries are
MIT), it is single-maintainer, and the .NET 10 build is an RC its own commit calls largely
untested. Not yet tried here.

**zerosharp** is a dormant demo (last code change Dec 2022, .NET 7, no licence file). Useful as
a recipe; not something to depend on.

**What this repo does instead:** zerosharp's *recipe* — `PublishAot` with `NoStdLib` and
`IlcSystemModule` pointing at our own assembly — on the official ILCompiler (8.0.34), with a
clean-room `MinCorlib.cs`. No third-party toolchain at all. The two are not exclusive: bflat
`--stdlib:none` plus a permissively-licensed corlib of our own would get bflat's toolchain
without the AGPL source.

## What upstream ILC 8.0.34 needed beyond zerosharp's type list

Each of these was a hard build failure, in this order:

1. `Internal.Runtime.CompilerHelpers.ThrowHelpers` must exist, and must have
   `ThrowInvalidProgramException` — rooted unconditionally as "invalid IL insurance", looked up
   by name. The others are where implicit throws (bounds, overflow, null) go; here each is a
   fail-fast with a distinct exit code.
2. `System.Type` / `System.RuntimeType` — the JIT asks for them as builtin classes while
   compiling ordinary methods.
3. The SDK links the full runtime unconditionally (bootstrapper, GC, EventPipe, CRT).
   `ZeroLinkInputs` in the csproj replaces every `LinkerArg` with: our object, `kernel32.lib`,
   static `libvcruntime.lib` (for the `memset`/`memcpy` the JIT emits for struct zero/copy),
   `/NODEFAULTLIB`, `/ENTRY:__managed__Main`.
4. `DotNetRuntimeDebugHeader` — ILC's object asks the linker to keep it; any symbol satisfies it.
5. `__security_cookie` — upstream emits GS cookie checks for any method using `stackalloc`, and
   the cookie lives in the CRT. Avoided rather than faked: a plain struct local
   (`Scratch24`) whose address is taken is not treated as an unsafe buffer.

Also: `IlcDehydrate=false`, or string literals come out empty (zerosharp#44); and `vswhere.exe`
must be on `PATH` or the link step fails naming `link.exe`.

## What a zero world gives you

**Available:** primitives, string literals (frozen into the image — no allocator needed),
pointers, structs, generics, `switch` with patterns, and any OS function you declare.
Files, sockets and stdout are just Win32 / libc calls, so I/O is not the constraint.

**Not available:**

- *exceptions* — every operation returns success; the writer has a sticky `Overflow`, the reader
  returns `bool`;
- *freeing* — no GC; the caller owns buffers, decoded strings are `(byte*, length)` views into
  the payload, and a repeated field reads into caller-sized storage (running out is a failure);
- *interfaces*, and **reflection** — not even a question.

`IntPtr` is an empty struct here, so the numeric conversions are not there; use `nint`.

## Implications for a generator

`Person.cs` is deliberately the shape `ProtoModelGenerator` could emit — measure-then-write,
`switch` on field number, skip unknowns. The real difference is the **data model**: without a
GC, generated code wants an *owned* shape to write from and a *view* shape to read into, plus
caller-supplied storage for repeated fields. So a zero target is a different emit shape, not
merely a different compiler switch.

## Open questions

- Linux (`libc` via `DirectPInvoke`, `main` export) — untested.
- bflat itself — untested; worth a comparison of size and of how many of the workarounds above
  disappear.
- `Span<T>`-shaped APIs: needs ref fields (`RuntimeFeature.ByRefFields`) or a pointer-backed
  stand-in; the MVP uses raw pointers throughout.
- An allocator story (arena per message?) for decoded graphs larger than a view can express.
