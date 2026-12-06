# protobuf-net.Zero

An exploration: can protobuf serialization work in C# compiled with **no runtime at all** —
no BCL, no GC, no exceptions, no reflection — in the style of
[bflat](https://github.com/bflattened/bflat)'s `--stdlib:zero` and
[zerosharp](https://github.com/MichalStrehovsky/zerosharp)?

This is research, not a product. Nothing here is supported, packaged, or stable.

## What is here

| path | |
| --- | --- |
| `src/ZeroMvp` | a no-runtime Native AOT exe with a hand-written protobuf reader/writer for one schema |
| `src/CrossCheck` | an ordinary .NET console using protobuf-net, to check the two agree on the wire |
| `notes/findings.md` | what it took, and what a zero world does and does not give you |
| `build.ps1` | builds everything and runs the round-trip in both directions |

## Running it

Windows x64, a .NET SDK able to target net8.0, and the MSVC C++ build tools (Native AOT links
with `link.exe`). Then:

```
pwsh ./build.ps1
```

It fails loudly if any of these break: the zero build's own round-trip, byte-identity with
protobuf-net's output, decoding protobuf-net's output (with unknown fields to skip), or rejection
of a truncated payload.

The zero build uses the SDK's own Native AOT compiler, not bflat, and supplies its own minimal
`System` types (`src/ZeroMvp/MinCorlib.cs`), so it needs nothing beyond the SDK and MSVC.
