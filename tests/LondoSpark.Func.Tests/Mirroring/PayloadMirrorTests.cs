using System;
using System.Threading.Tasks;

using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;
using TUnit.FsCheck;

using Domain = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Tests.Mirroring.Payloads;

public readonly record struct Nothing;

public readonly record struct Text(string Item);

public readonly record struct Count(int Item);

public readonly record struct Both(string name, int count);

/// <summary>A mirror with nullary, positional, and named fields, to prove each shape converts.</summary>
[MirrorFSharpUnion(typeof(Domain.Payload))]
public union Payload(Nothing, Text, Count, Both);

/// <summary>Round trips payloads through a real union declaration.</summary>
public sealed class PayloadMirrorTests
{
    private static Domain.Payload[] Cases() =>
    [
        Domain.Payload.Nothing,
        Domain.Payload.NewText("hello"),
        Domain.Payload.NewCount(42),
        Domain.Payload.NewBoth("name", 7),
    ];

    [Test]
    public async Task EveryFSharpCaseRoundTripsBackToItself()
    {
        foreach (var expected in Cases())
        {
            var actual = expected.FromFSharp().ToFSharp();
            await Assert.That(actual).IsEqualTo(expected);
        }
    }

    [Test]
    public async Task PayloadsSurviveTheRoundTrip()
    {
        await Assert.That(Domain.Payload.NewText("hello").FromFSharp() is Text { Item: "hello" }).IsTrue();
        await Assert.That(Domain.Payload.NewCount(42).FromFSharp() is Count { Item: 42 }).IsTrue();
        await Assert.That(Domain.Payload.NewBoth("name", 7).FromFSharp() is Both { name: "name", count: 7 }).IsTrue();
    }

    [Test]
    public async Task EveryCSharpCaseConvertsToTheFSharpCaseOfTheSameName()
    {
        await Assert.That(((Payload)new Nothing()).ToFSharp()).IsEqualTo(Domain.Payload.Nothing);
        await Assert.That(((Payload)new Text("hello")).ToFSharp()).IsEqualTo(Domain.Payload.NewText("hello"));
        await Assert.That(((Payload)new Count(42)).ToFSharp()).IsEqualTo(Domain.Payload.NewCount(42));
        await Assert.That(((Payload)new Both("name", 7)).ToFSharp()).IsEqualTo(Domain.Payload.NewBoth("name", 7));
    }

    [Test]
    public async Task AFieldBearingCaseLandsOnItsOwnCSharpCase()
    {
        await Assert.That(Domain.Payload.Nothing.FromFSharp() is Nothing).IsTrue();
        await Assert.That(Domain.Payload.NewText("hello").FromFSharp() is Text).IsTrue();
        await Assert.That(Domain.Payload.NewCount(42).FromFSharp() is Count).IsTrue();
        await Assert.That(Domain.Payload.NewBoth("name", 7).FromFSharp() is Both).IsTrue();
    }

    [Test, FsCheckProperty]
    public bool TextRoundTripsForEveryString(string value)
    {
        var expected = Domain.Payload.NewText(value);
        return expected.FromFSharp().ToFSharp().Equals(expected);
    }

    [Test, FsCheckProperty]
    public bool NamedFieldsRoundTripForEveryPair(string name, int count)
    {
        var expected = Domain.Payload.NewBoth(name, count);
        return expected.FromFSharp().ToFSharp().Equals(expected);
    }

    [Test]
    public async Task ConvertingFromFSharpCostsNoMoreThanConstructingTheUnionDirectly()
    {
        var payload = Domain.Payload.NewBoth("name", 7);

        // The one allocation is the C# union boxing its case, which direct construction pays too.
        var viaConversion = Measure(() => _ = payload.FromFSharp());
        var constructedDirectly = Measure(() => _ = (Payload)new Both("name", 7));

        await Assert.That(viaConversion).IsEqualTo(constructedDirectly);
    }

    private static long Measure(Action action)
    {
        action();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1_000; index++)
        {
            action();
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
