using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProtoBuf.Zero;
using Pbn = ProtoBuf;

// arg: the directory holding person.bin (from ZeroMvp) and golden.bin (from protobuf-net)
var dir = args.Length > 0 ? args[0] : ".";
Console.WriteLine($"host: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}; " +
    $"ProtoBuf.Zero's System.Runtime is answered by {typeof(Span<byte>).Assembly.GetName().Name}");
bool ok = true;

// 1. The shared contract, written by the same binary: must match what the zero exe wrote.
Person person = default;
person.Id = 42;
person.Name = "Zoë 🦀";
person.Scores = [1, 150, -2];
person.AddressSpecified = true;
person.Address.City = "Cambridge";
person.Address.Zip = 2139;
person.Delta = -1234567890123;
person.Temperature = -5;
person.Balance = 3.25;
person.Flags = 0xDEADBEEF;
Address[] history = [new() { City = "Oxford", Zip = 1 }, new() { City = "Leeds", Zip = 2 }]; // an ordinary GC array
person.History = history;

byte[] mine = Serialize(in person);
byte[] zero = File.ReadAllBytes(Path.Combine(dir, "person.bin"));
ok &= Check($"same binary, normal host vs zero exe ({mine.Length} vs {zero.Length} bytes)", mine.AsSpan().SequenceEqual(zero));

PersonView view = default;
ok &= Check("decode golden.bin (protobuf-net, with unknown fields)",
    ProtoSerializer.TryDeserialize(File.ReadAllBytes(Path.Combine(dir, "golden.bin")), ref view)
    && view.Id == 42 && System.Text.Encoding.UTF8.GetString(view.Name) == person.Name
    && Ints(view.Scores).SequenceEqual([1, 150, -2])
    && Cities(view.History).SequenceEqual(["Oxford 1", "Leeds 2"]));

// 2. BCL collections: the generator takes anything foreach can walk, so List<T> needs nothing new.
var roster = new Roster
{
    Ids = [7, 300, -1],
    Tags = [5, 6],
    Members = [new() { City = "York", Zip = 3 }, new() { City = "Bath", Zip = 4 }],
};
var reference = new PbnRoster
{
    Ids = [7, 300, -1],
    Tags = [5, 6],
    Members = [new() { City = "York", Zip = 3 }, new() { City = "Bath", Zip = 4 }],
};
byte[] pbn = PbnBytes(reference);
ok &= Check($"List<T> members vs protobuf-net ({Serialize(in roster).Length} vs {pbn.Length} bytes)", Serialize(in roster).AsSpan().SequenceEqual(pbn));
ok &= Check("null List<T> written as empty", Serialize(new Roster()).Length == 0);

// 3. Reading: unpacked occurrences, scattered through the message and interleaved with other fields.
// Two payloads concatenated are one valid message with every repeated field split in two.
var unpacked = new PbnPersonUnpacked { Id = 1, Scores = [10, 20], History = [new() { City = "Ely", Zip = 5 }] };
var more = new PbnPersonUnpacked { Id = 2, Scores = [30], History = [new() { City = "Hull", Zip = 6 }] };
byte[] scattered = [.. PbnBytes(unpacked), .. PbnBytes(more)];
PersonView sv = default;
ok &= Check("decode unpacked + scattered repeated fields",
    ProtoSerializer.TryDeserialize(scattered, ref sv) && sv.Id == 2
    && sv.Scores.Count == 3 && Ints(sv.Scores).SequenceEqual([10, 20, 30])
    && Cities(sv.History).SequenceEqual(["Ely 5", "Hull 6"]));

// ...and merging a second, separate payload into a view that already holds repeated data is refused.
ok &= Check("second payload into a lazy view refused",
    !ProtoSerializer.TryDeserialize(PbnBytes(more), ref sv));

return ok ? 0 : 1;

static byte[] Serialize<T>(in T value) where T : IProtoMessage<T>, allows ref struct
{
    var buffer = new byte[ProtoSerializer.Measure(in value)];
    return ProtoSerializer.TrySerialize(in value, buffer, out int n) && n == buffer.Length ? buffer : [];
}
static byte[] PbnBytes<T>(T value) { var ms = new MemoryStream(); Pbn.Serializer.Serialize(ms, value); return ms.ToArray(); }
static List<int> Ints(RepeatedInt32 values) { var list = new List<int>(); foreach (int v in values) list.Add(v); return list; }
static List<string> Cities(RepeatedMessages<AddressView> values)
{
    var list = new List<string>();
    foreach (AddressView a in values) list.Add($"{System.Text.Encoding.UTF8.GetString(a.City)} {a.Zip}");
    return list;
}
static bool Check(string what, bool passed) { Console.WriteLine($"{what}: {(passed ? "OK" : "FAIL")}"); return passed; }

[ProtoContract]
partial struct Roster
{
    [ProtoMember(1, IsPacked = true)] public List<int> Ids;
    [ProtoMember(2)] public List<int> Tags;              // unpacked
    [ProtoMember(3)] public List<Address> Members;
}

[Pbn.ProtoContract]
class PbnRoster
{
    [Pbn.ProtoMember(1, IsPacked = true)] public List<int> Ids { get; set; } = [];
    [Pbn.ProtoMember(2)] public List<int> Tags { get; set; } = [];
    [Pbn.ProtoMember(3)] public List<PbnAddress> Members { get; set; } = [];
}

[Pbn.ProtoContract]
class PbnAddress
{
    [Pbn.ProtoMember(1)] public string City { get; set; } = "";
    [Pbn.ProtoMember(2)] public int Zip { get; set; }
}

[Pbn.ProtoContract]
class PbnPersonUnpacked
{
    [Pbn.ProtoMember(1)] public int Id { get; set; }
    [Pbn.ProtoMember(3)] public List<int> Scores { get; set; } = [];
    [Pbn.ProtoMember(9)] public List<PbnAddress> History { get; set; } = [];
}
