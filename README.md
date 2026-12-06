# protobuf-net.Zero

An exploration: can protobuf serialization work in C# compiled with **no runtime at all** —
no BCL, no GC, no exceptions, no reflection — in the style of
[bflat](https://github.com/bflattened/bflat)'s `--stdlib:zero` and
[zerosharp](https://github.com/MichalStrehovsky/zerosharp)?

This is research, not a product. Nothing here is supported, packaged, or stable.
