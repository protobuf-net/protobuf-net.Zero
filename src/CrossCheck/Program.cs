using ProtoBuf;

// Cross-checks the zero build against real protobuf-net, in both directions.
// arg: the directory holding person.bin; golden.bin is written there.
var dir = args.Length > 0 ? args[0] : ".";
var zeroBytes = File.ReadAllBytes(Path.Combine(dir, "person.bin"));

var decoded = Serializer.Deserialize<Person>(zeroBytes.AsSpan());
Console.WriteLine($"protobuf-net read person.bin: id={decoded.Id} name={decoded.Name} scores=[{string.Join(", ", decoded.Scores)}] " +
    $"city={decoded.Address?.City} zip={decoded.Address?.Zip} delta={decoded.Delta} temperature={decoded.Temperature} " +
    $"balance={decoded.Balance} flags=0x{decoded.Flags:X8} history=[{string.Join(", ", decoded.History.Select(a => $"{a.City} {a.Zip}"))}]");

var expected = Expected();
var ms = new MemoryStream();
Serializer.Serialize(ms, expected);
var pbnBytes = ms.ToArray();
bool identical = pbnBytes.AsSpan().SequenceEqual(zeroBytes);
Console.WriteLine($"protobuf-net bytes ({pbnBytes.Length}) vs zero bytes ({zeroBytes.Length}): {(identical ? "IDENTICAL" : "DIFFERENT")}");
if (!identical)
{
    Console.WriteLine("pbn : " + Convert.ToHexString(pbnBytes));
    Console.WriteLine("zero: " + Convert.ToHexString(zeroBytes));
}

// golden.bin: same values plus fields the zero schema does not know, which it must skip.
var v2 = new PersonV2
{
    Id = expected.Id, Name = expected.Name, Scores = expected.Scores, Address = expected.Address,
    Delta = expected.Delta, Temperature = expected.Temperature, Balance = expected.Balance, Flags = expected.Flags,
    History = expected.History,
    Unknown = "not in the zero schema",
    Grouped = new Address { City = "inside a group", Zip = 1 },
};
ms.SetLength(0);
Serializer.Serialize(ms, v2);
File.WriteAllBytes(Path.Combine(dir, "golden.bin"), ms.ToArray());
Console.WriteLine($"wrote golden.bin ({ms.Length} bytes, with unknown fields 99 and 100/group)");
return identical ? 0 : 1;

static Person Expected() => new()
{
    Id = 42, Name = "Zoë 🦀", Scores = [1, 150, -2],
    Address = new Address { City = "Cambridge", Zip = 2139 },
    Delta = -1234567890123, Temperature = -5, Balance = 3.25, Flags = 0xDEADBEEF,
    History = [new Address { City = "Oxford", Zip = 1 }, new Address { City = "Leeds", Zip = 2 }],
};

[ProtoContract]
public class Address
{
    [ProtoMember(1)] public string? City { get; set; }
    [ProtoMember(2)] public int Zip { get; set; }
}

[ProtoContract]
public class Person
{
    [ProtoMember(1)] public int Id { get; set; }
    [ProtoMember(2)] public string? Name { get; set; }
    [ProtoMember(3, IsPacked = true)] public List<int> Scores { get; set; } = [];
    [ProtoMember(4)] public Address? Address { get; set; }
    [ProtoMember(5, DataFormat = DataFormat.ZigZag)] public long Delta { get; set; }
    [ProtoMember(6)] public int Temperature { get; set; }
    [ProtoMember(7)] public double Balance { get; set; }
    [ProtoMember(8, DataFormat = DataFormat.FixedSize)] public uint Flags { get; set; }
    [ProtoMember(9)] public List<Address> History { get; set; } = [];
}

// Standalone, not derived: without [ProtoInclude] a derived contract ignores inherited members.
[ProtoContract]
public class PersonV2
{
    [ProtoMember(1)] public int Id { get; set; }
    [ProtoMember(2)] public string? Name { get; set; }
    [ProtoMember(3, IsPacked = true)] public List<int> Scores { get; set; } = [];
    [ProtoMember(4)] public Address? Address { get; set; }
    [ProtoMember(5, DataFormat = DataFormat.ZigZag)] public long Delta { get; set; }
    [ProtoMember(6)] public int Temperature { get; set; }
    [ProtoMember(7)] public double Balance { get; set; }
    [ProtoMember(8, DataFormat = DataFormat.FixedSize)] public uint Flags { get; set; }
    [ProtoMember(9)] public List<Address> History { get; set; } = [];
    [ProtoMember(99)] public string? Unknown { get; set; }
    [ProtoMember(100, DataFormat = DataFormat.Group)] public Address? Grouped { get; set; }
}
