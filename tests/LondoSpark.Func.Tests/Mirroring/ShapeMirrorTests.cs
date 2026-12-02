using System.Threading.Tasks;

using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

using Domain = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Tests.Mirroring.Shapes.Cases
{
    public readonly record struct Like;

    public readonly record struct Curious;

    public readonly record struct Neutral;

    public readonly record struct Dislike;

    public readonly record struct Unknown;

#pragma warning disable CA1720 // The case is named after the F# case it mirrors.
    public sealed record Single(int Item);
#pragma warning restore CA1720

    public readonly record struct Alone;

    public readonly record struct Nothing;

    /// <summary>A plain class with no <c>Deconstruct</c>: the mirror reads its payload through its property.</summary>
    public sealed class Text
    {
        public Text(string item) => Item = item;

        public string Item { get; }
    }

    public readonly record struct Count(int Item);

    public readonly record struct Both(string Name, int Count);

    public readonly record struct Alpha(string Item);

    public readonly record struct Beta(string Item);
}

namespace LondoSpark.Func.Tests.Mirroring.Shapes.Internal
{
    using LondoSpark.Func.Tests.Mirroring.Shapes.Cases;

    /// <summary>An internal mirror whose case types live in another namespace.</summary>
    [MirrorFSharpUnion(typeof(Domain.Preference))]
    internal union InternalPreference(Like, Curious, Neutral, Dislike, Unknown);
}

namespace LondoSpark.Func.Tests.Mirroring.Shapes.Nested
{
    using LondoSpark.Func.Tests.Mirroring.Shapes.Cases;

    /// <summary>Two nested mirrors with the same name get distinct conversion classes and files.</summary>
    public static class First
    {
        [MirrorFSharpUnion(typeof(Domain.Preference))]
        public union Mirrored(Like, Curious, Neutral, Dislike, Unknown);
    }

    public static class Second
    {
        [MirrorFSharpUnion(typeof(Domain.Ambiguous))]
        internal union Mirrored(Alpha, Beta);
    }
}

namespace LondoSpark.Func.Tests.Mirroring.Shapes
{
    using LondoSpark.Func.Tests.Mirroring.Shapes.Cases;
    using LondoSpark.Func.Tests.Mirroring.Shapes.Internal;
    using LondoSpark.Func.Tests.Mirroring.Shapes.Nested;

#pragma warning disable LSF0119 // A single-case union is the point of these mirrors.
    /// <summary>A single case with a payload, whose field F# stores on the union type itself.</summary>
    [MirrorFSharpUnion(typeof(Domain.OnlyOne))]
    public union OnlyOne(Single);

    /// <summary>A single nullary case, for which F# writes neither Tags nor a New factory.</summary>
    [MirrorFSharpUnion(typeof(Domain.Lonely))]
    public union Lonely(Alone);
#pragma warning restore LSF0119

    /// <summary>A mirror whose case is a plain class.</summary>
    [MirrorFSharpUnion(typeof(Domain.Payload))]
    public union Payload(Nothing, Text, Count, Both);

    /// <summary>Mirror shapes the generator once wrote uncompilable conversions for.</summary>
    public sealed class ShapeMirrorTests
    {
        [Test]
        public async Task AnInternalMirrorWithCasesInAnotherNamespaceRoundTrips()
        {
            await Assert.That(InternalPreferenceMirror.FromFSharp(Domain.Preference.Neutral) is Neutral).IsTrue();
            await Assert.That(((InternalPreference)new Dislike()).ToFSharp()).IsEqualTo(Domain.Preference.Dislike);
            await Assert.That(typeof(InternalPreferenceMirror).IsPublic).IsFalse();
        }

        [Test]
        public async Task ASingleCaseWithAPayloadRoundTrips()
        {
            await Assert.That(Domain.OnlyOne.NewSingle(7).FromFSharp() is Single { Item: 7 }).IsTrue();
            await Assert.That(((OnlyOne)new Single(9)).ToFSharp()).IsEqualTo(Domain.OnlyOne.NewSingle(9));
        }

        [Test]
        public async Task ASingleNullaryCaseRoundTrips()
        {
            await Assert.That(Domain.Lonely.Alone.FromFSharp() is Alone).IsTrue();
            await Assert.That(((Lonely)new Alone()).ToFSharp()).IsEqualTo(Domain.Lonely.Alone);
        }

        [Test]
        public async Task AClassCaseWithoutDeconstructRoundTrips()
        {
            await Assert.That(Domain.Payload.NewText("hi").FromFSharp() is Text { Item: "hi" }).IsTrue();
            await Assert.That(((Payload)new Text("hi")).ToFSharp()).IsEqualTo(Domain.Payload.NewText("hi"));
            await Assert.That(((Payload)new Both("n", 2)).ToFSharp()).IsEqualTo(Domain.Payload.NewBoth("n", 2));
        }

        [Test]
        public async Task NestedMirrorsOfTheSameNameConvertIndependently()
        {
            await Assert.That(((First.Mirrored)new Like()).ToFSharp()).IsEqualTo(Domain.Preference.Like);
            await Assert.That(((Second.Mirrored)new Beta("b")).ToFSharp()).IsEqualTo(Domain.Ambiguous.NewBeta("b"));
            await Assert.That(typeof(FirstMirroredMirror).IsPublic).IsTrue();
            await Assert.That(typeof(SecondMirroredMirror).IsPublic).IsFalse();
        }
    }
}
