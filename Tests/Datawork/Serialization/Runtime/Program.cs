using System;
using System.Collections.Generic;
using System.Linq;
using Monsajem_Incs.Serialization.Runtime;

public class RuntimeNode
{
    public int Id;
    public string Name;
    public RuntimeNode Next;
    public object Payload;
    public List<int> Values;
    public byte[] Raw;
}

public class RuntimePayload
{
    public string Text;
    public decimal Amount;
}

public abstract class RuntimeBase
{
    public int BaseValue;
}

public sealed class RuntimeDerived : RuntimeBase
{
    public Guid Token;
}

internal static class Program
{
    private static void Main()
    {
        TestScalarOffset();
        TestCyclicGraph();
        TestDynamicType();

        Console.WriteLine("Runtime serializer tests passed.");
    }

    private static void TestScalarOffset()
    {
        var combined = RuntimeSerializer.Serialize(123)
            .Concat(RuntimeSerializer.Serialize(456))
            .ToArray();

        var offset = 0;
        var first = RuntimeSerializer.Deserialize<int>(combined, ref offset);
        var second = RuntimeSerializer.Deserialize<int>(combined, ref offset);

        Assert(first == 123 && second == 456, "Offset-based scalar read failed.");
        Assert(offset == combined.Length, "Offset was not advanced correctly.");
    }

    private static void TestCyclicGraph()
    {
        var first = new RuntimeNode
        {
            Id = 1,
            Name = "گره اول",
            Values = new List<int> { 2, 3, 5, 7 },
            Raw = new byte[] { 10, 20, 30 },
            Payload = new RuntimePayload { Text = "داده", Amount = 12.5m }
        };

        var second = new RuntimeNode
        {
            Id = 2,
            Name = "گره دوم",
            Values = new List<int> { 11, 13 }
        };

        first.Next = second;
        second.Next = first;

        var bytes = RuntimeSerializer.Serialize(first);
        var copy = RuntimeSerializer.Deserialize<RuntimeNode>(bytes);

        Assert(copy.Id == 1, "Root scalar field was not restored.");
        Assert(copy.Name == "گره اول", "UTF-8 string was not restored.");
        Assert(copy.Next.Id == 2, "Nested object was not restored.");
        Assert(ReferenceEquals(copy, copy.Next.Next), "Cycle/reference identity was not preserved.");
        Assert(copy.Values.SequenceEqual(new[] { 2, 3, 5, 7 }), "List values were not restored.");
        Assert(copy.Raw.SequenceEqual(new byte[] { 10, 20, 30 }), "Byte array was not restored.");

        var payload = (RuntimePayload)copy.Payload;
        Assert(payload.Text == "داده" && payload.Amount == 12.5m, "Runtime object field was not restored.");
    }

    private static void TestDynamicType()
    {
        RuntimeBase original = new RuntimeDerived
        {
            BaseValue = 91,
            Token = Guid.NewGuid()
        };

        var bytes = RuntimeSerializer.Serialize(original);
        var copy = RuntimeSerializer.Deserialize<RuntimeBase>(bytes);

        Assert(copy is RuntimeDerived, "Runtime-derived type was not reconstructed.");
        Assert(copy.BaseValue == 91, "Inherited base field was not restored.");
        Assert(((RuntimeDerived)copy).Token == ((RuntimeDerived)original).Token, "Derived field was not restored.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
