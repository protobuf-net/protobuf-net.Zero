# protobuf-net.Zero

> **Super early and experimental.** This is research, published so people can try it, not a
> product. Expect every API here to change or vanish, and nothing to be supported. It does work,
> within the narrow limits listed below, and is tested against protobuf-net on every build.

protobuf-net.Zero is Protocol Buffers serialization for C# compiled with **no runtime at all**: no
base class library, no garbage collector, no exceptions, no reflection. It is in the spirit of
[bflat](https://github.com/bflattened/bflat)'s `--stdlib:zero` and
[zerosharp](https://github.com/MichalStrehovsky/zerosharp): a whole program that serializes
protobuf is a native exe of under 20 KB, importing a handful of `kernel32` functions.

It shares protobuf-net's attribute model: you annotate a struct with `[ProtoContract]` and
`[ProtoMember]`, and a source generator writes the serializer at compile time. The bytes match
protobuf-net's exactly.

[![protobuf-net.Zero on NuGet](https://img.shields.io/nuget/vpre/protobuf-net.Zero?label=protobuf-net.Zero)](https://www.nuget.org/packages/protobuf-net.Zero)
[![protobuf-net.Zero.Sdk on NuGet](https://img.shields.io/nuget/vpre/protobuf-net.Zero.Sdk?label=protobuf-net.Zero.Sdk)](https://www.nuget.org/packages/protobuf-net.Zero.Sdk)

## Two ways to use it

- **In a zero app**, with no runtime: use the `protobuf-net.Zero.Sdk` project SDK. This is the point
  of the project.
- **In an ordinary .NET 10 app**: reference `protobuf-net.Zero` like any package. It is the *same
  binary*, and on ordinary .NET it simply runs on the real runtime. Useful for sharing contracts
  between a zero component and everything else, and for testing.

## Pages

- [Getting started](getting-started.md): a complete zero app that writes and reads a message
- [Contracts](contracts.md): what you can annotate, and what the generator supports so far
- [How it works](how-it-works.md): what "no runtime" means, and the trick that lets one library
  binary run in both worlds

## Current limits

These are the important ones. Each is a property of the research so far, not a design decision.

- **Windows x64 only**, built with the .NET 10 SDK and the MSVC build tools.
- **The generator writes the write half only.** You hand-write the read side, a small
  `TryMerge` method; [Getting started](getting-started.md) shows one.
- **A narrow set of types:** `int`, `long` (plain or zigzag), `uint` (varint or fixed32),
  `double`, `string`, nested contract structs, and repeated `int` or contract structs. See
  [Contracts](contracts.md).
- **A zero app is a very small world.** No `new` for classes or arrays, no exceptions, no casts on
  reference types, no `stackalloc`. Any OS call you need, you declare yourself. See
  [How it works](how-it-works.md).

## Source and feedback

[github.com/protobuf-net/protobuf-net.Zero](https://github.com/protobuf-net/protobuf-net.Zero).
The research notes, recording what it took and what went wrong, are in
[`notes/findings.md`](https://github.com/protobuf-net/protobuf-net.Zero/blob/main/notes/findings.md).

For protobuf-net itself, see [docs.protobuf-net.dev](https://docs.protobuf-net.dev).
