# protobuf-net.Zero

An exploration: can protobuf serialization work in C# compiled with **no runtime at all** —
no BCL, no GC, no exceptions, no reflection — in the style of
[bflat](https://github.com/bflattened/bflat)'s `--stdlib:zero` and
[zerosharp](https://github.com/MichalStrehovsky/zerosharp)?

This is research, not a product. Nothing here is supported, packaged, or stable.

## What is here

| path | |
| --- | --- |
| `src/ZeroCorlib` | the System module: the types C# and ILC need, including a real `Span<T>`; no GC, no exceptions |
| `src/ProtoBuf.Zero` | the library: `[ProtoContract]`/`[ProtoMember]`, span-based reader/writer, static-abstract serializer interfaces |
| `src/ProtoBuf.Zero.Generator` | a Roslyn source generator emitting the write half from the attributes |
| `src/ZeroMvp` | a no-runtime Native AOT exe using all of the above |
| `src/CrossCheck` | an ordinary .NET console using protobuf-net, to check the two agree on the wire |
| `src/Zero.props`, `src/ZeroApp.targets` | the build plumbing for zero libraries and zero executables |
| `notes/findings.md` | what it took, and what a zero world does and does not give you |
| `build.ps1` | builds everything and runs the round-trip in both directions |

## Running it

Windows x64, the .NET 10 SDK, and the MSVC C++ build tools (Native AOT links
with `link.exe`). Then:

```
pwsh ./build.ps1
```

It fails loudly if any of these break: the zero build's own round-trip, byte-identity with
protobuf-net's output, decoding protobuf-net's output (with unknown fields to skip), or rejection
of a truncated payload.

The zero build uses the SDK's own Native AOT compiler, not bflat, and supplies its own minimal
`System` module (`src/ZeroCorlib`), so it needs nothing beyond the SDK and MSVC.
