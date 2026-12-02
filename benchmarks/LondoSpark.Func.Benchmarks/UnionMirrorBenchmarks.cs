using System;

using BenchmarkDotNet.Attributes;

using LondoSpark.Func.Benchmarks.Mirroring;

using Domain = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Benchmarks;

/// <summary>The cost of crossing the C#/F# boundary, with the allocations each representation forces.</summary>
/// <remarks>
/// A C# union boxes its case when it is constructed, so <c>FromFSharp</c> allocates whatever the union costs to
/// build. <c>ToFSharp</c> allocates only when it must build an F# case object. Neither direction uses reflection.
/// </remarks>
[MemoryDiagnoser]
public class UnionMirrorBenchmarks
{
    private static readonly Preference Nullary = CreateNullary();
    private static readonly Domain.Preference NullaryDomain = Domain.Preference.Dislike;
    private static readonly Payload PayloadValue = new Both("name", 7);
    private static readonly Domain.Payload PayloadDomain = Domain.Payload.NewBoth("name", 7);

    [Benchmark(Baseline = true)]
    public Domain.Preference NullaryToFSharp() => Nullary.ToFSharp();

    [Benchmark]
    public Preference NullaryFromFSharp() => NullaryDomain.FromFSharp();

    [Benchmark]
    public Domain.Payload PayloadToFSharp() => PayloadValue.ToFSharp();

    [Benchmark]
    public Payload PayloadFromFSharp() => PayloadDomain.FromFSharp();

    [GlobalSetup]
    public void VerifyRoundTrips()
    {
        if (!Equals(Nullary.ToFSharp(), NullaryDomain)
            || !Equals(NullaryDomain.FromFSharp().ToFSharp(), NullaryDomain)
            || !Equals(PayloadValue.ToFSharp(), PayloadDomain)
            || !Equals(PayloadDomain.FromFSharp().ToFSharp(), PayloadDomain))
        {
            throw new InvalidOperationException("A union mirror failed its round trip.");
        }
    }

    // A factory keeps CA1805 quiet: the case type is an empty struct, so an inline initialiser looks like default.
    private static Preference CreateNullary() => new Dislike();
}
