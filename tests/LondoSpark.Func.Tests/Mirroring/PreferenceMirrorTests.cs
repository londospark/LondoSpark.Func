using System;
using System.Threading.Tasks;

using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

using Domain = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Tests.Mirroring.Preferences;

public readonly record struct Like;

public readonly record struct Curious;

public readonly record struct Neutral;

public readonly record struct Dislike;

public readonly record struct Unknown;

/// <summary>A hand-written mirror of <see cref="Domain.Preference"/>; the generator writes the conversions.</summary>
[MirrorFSharpUnion(typeof(Domain.Preference))]
public union Preference(Like, Curious, Neutral, Dislike, Unknown);

/// <summary>Round trips through a real union declaration, compiled by the real C# 15 compiler.</summary>
public sealed class PreferenceMirrorTests
{
    private static Domain.Preference[] Cases() =>
    [
        Domain.Preference.Like,
        Domain.Preference.Curious,
        Domain.Preference.Neutral,
        Domain.Preference.Dislike,
        Domain.Preference.Unknown,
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
    public async Task EveryFSharpCaseLandsOnItsOwnCSharpCase()
    {
        await Assert.That(Domain.Preference.Like.FromFSharp() is Like).IsTrue();
        await Assert.That(Domain.Preference.Curious.FromFSharp() is Curious).IsTrue();
        await Assert.That(Domain.Preference.Neutral.FromFSharp() is Neutral).IsTrue();
        await Assert.That(Domain.Preference.Dislike.FromFSharp() is Dislike).IsTrue();
        await Assert.That(Domain.Preference.Unknown.FromFSharp() is Unknown).IsTrue();
    }

    [Test]
    public async Task EveryCSharpCaseConvertsToTheFSharpCaseOfTheSameName()
    {
        await Assert.That(((Preference)new Like()).ToFSharp()).IsEqualTo(Domain.Preference.Like);
        await Assert.That(((Preference)new Curious()).ToFSharp()).IsEqualTo(Domain.Preference.Curious);
        await Assert.That(((Preference)new Neutral()).ToFSharp()).IsEqualTo(Domain.Preference.Neutral);
        await Assert.That(((Preference)new Dislike()).ToFSharp()).IsEqualTo(Domain.Preference.Dislike);
        await Assert.That(((Preference)new Unknown()).ToFSharp()).IsEqualTo(Domain.Preference.Unknown);
    }

    [Test]
    public async Task ReadingTheUnionAllocatesNothing()
    {
        Preference mirror = new Dislike();
        _ = mirror.ToFSharp();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1_000; index++)
        {
            _ = mirror.ToFSharp();
        }

        await Assert.That(GC.GetAllocatedBytesForCurrentThread() - before).IsEqualTo(0);
    }

    [Test]
    public async Task ConstructingTheUnionCostsNoMoreThanConstructingItDirectly()
    {
        var domain = Domain.Preference.Dislike;

        // A C# union boxes its case when it is constructed, so FromFSharp allocates. The conversion must add
        // nothing on top of that: it costs exactly what writing the case by hand costs.
        var viaConversion = Measure(() => _ = domain.FromFSharp());
        var constructedDirectly = Measure(() => _ = (Preference)new Dislike());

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
