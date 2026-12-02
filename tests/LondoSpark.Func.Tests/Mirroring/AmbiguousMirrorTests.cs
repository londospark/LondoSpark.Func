using System.Threading.Tasks;

using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

using Domain = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Tests.Mirroring.AmbiguousCases;

public readonly record struct Alpha(string Item);

public readonly record struct Beta(string Item);

/// <summary>Two F# cases with the same payload type. The tag distinguishes them, never the payload.</summary>
[MirrorFSharpUnion(typeof(Domain.Ambiguous))]
public union Ambiguous(Alpha, Beta);

public sealed class AmbiguousMirrorTests
{
    [Test]
    public async Task TwoCasesWithTheSamePayloadTypeStayDistinct()
    {
        var alpha = Domain.Ambiguous.NewAlpha("same");
        var beta = Domain.Ambiguous.NewBeta("same");

        await Assert.That(alpha.FromFSharp() is Alpha).IsTrue();
        await Assert.That(beta.FromFSharp() is Beta).IsTrue();
    }

    [Test]
    public async Task TheSamePayloadWithDifferentTagsDoesNotCollapse()
    {
        var alpha = Domain.Ambiguous.NewAlpha("same");
        var beta = Domain.Ambiguous.NewBeta("same");

        var alphaBack = alpha.FromFSharp().ToFSharp();
        var betaBack = beta.FromFSharp().ToFSharp();

        await Assert.That(alphaBack.Equals(alpha)).IsTrue();
        await Assert.That(betaBack.Equals(beta)).IsTrue();
        await Assert.That(alphaBack.Equals(betaBack)).IsFalse();
    }

    [Test]
    public async Task EveryCSharpCaseConvertsToTheTagItNames()
    {
        await Assert.That(((Ambiguous)new Alpha("same")).ToFSharp().Equals(Domain.Ambiguous.NewAlpha("same"))).IsTrue();
        await Assert.That(((Ambiguous)new Beta("same")).ToFSharp().Equals(Domain.Ambiguous.NewBeta("same"))).IsTrue();
    }
}
