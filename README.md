# protobuf-net.Zero

An exploration: can protobuf serialization work in C# compiled with **no runtime at all** —
no BCL, no GC, no exceptions, no reflection — in the style of
[bflat](https://github.com/bflattened/bflat)'s `--stdlib:zero` and
[zerosharp](https://github.com/MichalStrehovsky/zerosharp)?

This is research, not a product: super early, experimental, and unsupported.

**Docs: [zero.protobuf-net.dev](https://zero.protobuf-net.dev)** (source in `docs/`).

## What is here

| path | |
| --- | --- |
| `src/ZeroCorlib` | the System module, built as `System.Runtime` with its real identity: a strict subset of the real surface, plus what ILC needs; no GC, no exceptions |
| `src/ProtoBuf.Zero` | the library: `[ProtoContract]`/`[ProtoMember]`, span-based reader/writer, static-abstract serializer interfaces |
| `src/ProtoBuf.Zero.Generator` | a Roslyn source generator emitting the write half from the attributes |
| `src/ZeroMvp` | a no-runtime Native AOT exe using all of the above |
| `src/CrossCheck` | an ordinary .NET console using protobuf-net, to check the two agree on the wire |
| `src/NormalHost` | an ordinary .NET app using the *same* `ProtoBuf.Zero.dll` binary, plus BCL collections |
| `src/ProtoBuf.Zero.Sdk` | packs the corlib and the plumbing below as an MSBuild SDK |
| `src/Zero.props`, `src/ZeroApp.targets` | the build plumbing for zero libraries and zero executables |
| `samples/HelloZero` | a complete zero app, built by `build.ps1` from the packed packages alone |
| `docs/` | the published docs site (GitHub Pages, Jekyll) |
| `notes/findings.md` | what it took, and what a zero world does and does not give you |
| `build.ps1` | builds everything and runs the round-trip in both directions |

## Packages (0.1-alpha)

Two packages, versioned by Nerdbank.GitVersioning (`0.1.N-alpha`), packed by `build.ps1` into
`artifacts/packages` and uploaded by CI. Running the CI workflow by hand on `main` publishes them
to NuGet, through trusted publishing.

- **`protobuf-net.Zero`** — the library, with the generator inside as an analyzer. No dependencies:
  it was compiled against a subset of `System.Runtime`, so it works on ordinary .NET 10 as is.
- **`protobuf-net.Zero.Sdk`** — an MSBuild SDK for zero apps. A complete one is:

  ```xml
  <Project Sdk="protobuf-net.Zero.Sdk/0.1.N-alpha">
    <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
    <ItemGroup><PackageReference Include="protobuf-net.Zero" Version="0.1.N-alpha" /></ItemGroup>
  </Project>
  ```

  then `dotnet publish -c Release`. Windows x64 only, and it needs the MSVC build tools.

## Running it

Windows x64, the .NET 10 SDK, and the MSVC C++ build tools (Native AOT links
with `link.exe`). Then:

```
pwsh ./build.ps1
```

It fails loudly if any of these break: the zero build's own round-trip, byte-identity with
protobuf-net's output, decoding protobuf-net's output (with unknown fields to skip), rejection
of a truncated payload, or the same library binary agreeing when hosted on ordinary .NET.

The zero build uses the SDK's own Native AOT compiler, not bflat, and supplies its own minimal
`System` module (`src/ZeroCorlib`), so it needs nothing beyond the SDK and MSVC.
