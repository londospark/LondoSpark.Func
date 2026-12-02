using System;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using LondoSpark.Func.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

using Fixtures = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Tests;

/// <summary>LSF0106 and LSF0110-LSF0118: the fidelity checks a union mirror must pass.</summary>
/// <remarks>
/// The Roslyn version under test predates the <c>union</c> keyword, so a mirror is written as a
/// <c>[Union]</c> struct with one case constructor per case. The generator reads both forms the same way.
/// </remarks>
public sealed class UnionMirrorDiagnosticsTests
{
    [Test]
    public async Task AFaithfulMirrorGeneratesBothConversions()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Like;
            public readonly record struct Curious;
            public readonly record struct Neutral;
            public readonly record struct Dislike;
            public readonly record struct Unknown;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Like value) => Value = value;
                public Mirrored(Curious value) => Value = value;
                public Mirrored(Neutral value) => Value = value;
                public Mirrored(Dislike value) => Value = value;
                public Mirrored(Unknown value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(source).Contains("static class MirroredMirror");
        await Assert.That(source).Contains("ToFSharp(this global::Sample.Mirrored value)");
        await Assert.That(source).Contains("FromFSharp(this global::LondoSpark.Func.Fixtures.Preference value)");
    }

    [Test]
    public async Task AMissingCaseNamesTheCase()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Like;
            public readonly record struct Curious;
            public readonly record struct Neutral;
            public readonly record struct Dislike;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Like value) => Value = value;
                public Mirrored(Curious value) => Value = value;
                public Mirrored(Neutral value) => Value = value;
                public Mirrored(Dislike value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0111");
        await Assert.That(diagnostic.GetMessage(CultureInfo.InvariantCulture)).Contains("Unknown");
        await Assert.That(source).IsEmpty();

        // Reported on the mirror's name, in source, so #pragma and .editorconfig severities apply.
        await Assert.That(diagnostic.Location.IsInSource).IsTrue();
        await Assert.That(diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length)).IsEqualTo("Mirrored");
    }

    [Test]
    public async Task AnInventedCaseNamesTheCase()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Like;
            public readonly record struct Curious;
            public readonly record struct Neutral;
            public readonly record struct Dislike;
            public readonly record struct Unknown;
            public readonly record struct Bogus;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Like value) => Value = value;
                public Mirrored(Curious value) => Value = value;
                public Mirrored(Neutral value) => Value = value;
                public Mirrored(Dislike value) => Value = value;
                public Mirrored(Unknown value) => Value = value;
                public Mirrored(Bogus value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0112");
        await Assert.That(diagnostic.GetMessage(CultureInfo.InvariantCulture)).Contains("Bogus");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task APayloadTypeMismatchNamesTheCase()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Nothing;
            public sealed record Text(int Item);
            public sealed record Count(int Item);
            public sealed record Both(string name, int count);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Payload))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nothing value) => Value = value;
                public Mirrored(Text value) => Value = value;
                public Mirrored(Count value) => Value = value;
                public Mirrored(Both value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0113");
        await Assert.That(diagnostic.GetMessage(CultureInfo.InvariantCulture)).Contains("Text");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ANullablePayloadIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Email(string address);
            public sealed record Phone(string number);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Contact))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Email value) => Value = value;
                public Mirrored(Phone value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0114");
        await Assert.That(diagnostic.GetMessage(CultureInfo.InvariantCulture)).Contains("Email");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ATargetThatIsNotAUnionIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Like;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.NotAUnion))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Like value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0110");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task AStructUnionIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Valid(int expiry);
            public readonly record struct Expired;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Token))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Valid value) => Value = value;
                public Mirrored(Expired value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0118");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task AProjectWithoutFSharpCoreSaysSo()
    {
        var (diagnostics, source) = Generate(
            """
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Like;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Like value) => Value = value;
                public object? Value { get; }
            }
            """,
            includeFSharpCore: false);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0107");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task SeveralMissingCasesAreNamedTogether()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Like;
            public readonly record struct Curious;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Like value) => Value = value;
                public Mirrored(Curious value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0111");
        await Assert.That(message).Contains("Neutral");
        await Assert.That(message).Contains("Dislike");
        await Assert.That(message).Contains("Unknown");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ACaseNameDifferenceIsReportedInBothDirections()
    {
        var (diagnostics, _) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct like;
            public readonly record struct Curious;
            public readonly record struct Neutral;
            public readonly record struct Dislike;
            public readonly record struct Unknown;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(like value) => Value = value;
                public Mirrored(Curious value) => Value = value;
                public Mirrored(Neutral value) => Value = value;
                public Mirrored(Dislike value) => Value = value;
                public Mirrored(Unknown value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics.Select(static diagnostic => diagnostic.Id))
            .IsEquivalentTo(["LSF0111", "LSF0112"]);
    }

    [Test]
    public async Task ANamedFieldRenamedInTheMirrorIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Nothing;
            public sealed record Text(string Item);
            public sealed record Count(int Item);
            public sealed record Both(string label, int count);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Payload))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nothing value) => Value = value;
                public Mirrored(Text value) => Value = value;
                public Mirrored(Count value) => Value = value;
                public Mirrored(Both value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0113");
        await Assert.That(diagnostic.GetMessage(CultureInfo.InvariantCulture)).Contains("name");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task AFieldArityMismatchIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Nothing;
            public sealed record Text(string Item);
            public sealed record Count(int Item);
            public sealed record Both(string name);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Payload))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nothing value) => Value = value;
                public Mirrored(Text value) => Value = value;
                public Mirrored(Count value) => Value = value;
                public Mirrored(Both value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0113");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task PayloadsTheMirrorCannotContainAreRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Payload(object Item);
            public sealed record Numbers(int[] Item);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Unsupported))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Payload value) => Value = value;
                public Mirrored(Numbers value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics.Length).IsEqualTo(2);
        await Assert.That(diagnostics.All(static diagnostic => diagnostic.Id == "LSF0113")).IsTrue();
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task TwoCasesWithTheSamePayloadTypeGenerate()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Alpha(string Item);
            public readonly record struct Beta(string Item);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Ambiguous))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Alpha value) => Value = value;
                public Mirrored(Beta value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(source).Contains("NewAlpha");
        await Assert.That(source).Contains("NewBeta");
    }

    [Test]
    public async Task ACaseFieldMayDifferOnlyByCasing()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Nothing;
            public sealed record Text(string Item);
            public sealed record Count(int Item);
            public sealed record Both(string Name, int Count);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Payload))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nothing value) => Value = value;
                public Mirrored(Text value) => Value = value;
                public Mirrored(Count value) => Value = value;
                public Mirrored(Both value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(source).Contains("NewBoth(@case.Name, @case.Count)");
    }

    [Test]
    public async Task AClassIsNotAUnionDeclaration()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Like;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
            public sealed class Mirrored
            {
                public Mirrored(Like value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0106");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task AGenericUnionIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Wrap(int Item);
            public readonly record struct Empty;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Wrapper<int>))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Wrap value) => Value = value;
                public Mirrored(Empty value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0118");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ARecursiveCycleThroughAValueTypeIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Literal(int Item);
            public readonly record struct Add(Expression left, Expression right);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Expression))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Expression
            {
                public Expression(Literal value) => Value = value;
                public Expression(Add value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0115");
        await Assert.That(source).IsEmpty();
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ARecursiveCycleThroughAReferenceTypeGenerates()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Literal(int Item);
            public sealed record Add(Expression left, Expression right);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Expression))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Expression
            {
                public Expression(Literal value) => Value = value;
                public Expression(Add value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(source).Contains("NewAdd");
    }

    [Test]
    public async Task ANullRepresentedUnionIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Absent;
            public sealed record Present(int Item);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.NullTrue))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Absent value) => Value = value;
                public Mirrored(Present value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0116");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ACustomEqualityUnionIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record One(int Item);
            public sealed record Two(string Item);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Custom))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(One value) => Value = value;
                public Mirrored(Two value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0117");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ASingleCaseUnionWarnsButStillGenerates()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Single(int Item);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.OnlyOne))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Single value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0119");
        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Warning);
        await Assert.That(source).Contains("ToFSharp");
    }

    [Test]
    public async Task AUnitPayloadWarnsButStillGenerates()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Done(Microsoft.FSharp.Core.Unit Item);
            public readonly record struct Again;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.HasUnit))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Done value) => Value = value;
                public Mirrored(Again value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0120");
        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Warning);
        await Assert.That(source).Contains("ToFSharp");
        await Assert.That(source).Contains("FromFSharp");
    }

    [Test]
    public async Task TheMirrorAttributeAppliesOnlyToStructs()
    {
        var usage = (AttributeUsageAttribute)Attribute.GetCustomAttribute(typeof(MirrorFSharpUnionAttribute), typeof(AttributeUsageAttribute))!;

        await Assert.That(usage.ValidOn).IsEqualTo(AttributeTargets.Struct);
    }

    [Test]
    public async Task APrivateRepresentationIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Shown;
            public readonly record struct Concealed;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Hidden))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Shown value) => Value = value;
                public Mirrored(Concealed value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0118");
        await Assert.That(diagnostic.GetMessage(CultureInfo.InvariantCulture)).Contains("private representation");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task UseNullAsTrueValueIsFoundAmongOtherRepresentationFlags()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Nowhere;
            public sealed record Somewhere(int Item);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.NullTrueCombined))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nowhere value) => Value = value;
                public Mirrored(Somewhere value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics.Single().Id).IsEqualTo("LSF0116");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task ACaseParameterWithoutAReadablePropertyIsAMismatch()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Nothing;
            public sealed class Text { public Text(string item) { } }
            public sealed record Count(int Item);
            public sealed record Both(string Name, int Count);

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Payload))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nothing value) => Value = value;
                public Mirrored(Text value) => Value = value;
                public Mirrored(Count value) => Value = value;
                public Mirrored(Both value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0113");
        await Assert.That(diagnostic.GetMessage(CultureInfo.InvariantCulture)).Contains("'item' has no public property");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task AnInternalOrNestedMirrorGetsAMatchingConversionClass()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public readonly record struct Like;
            public readonly record struct Curious;
            public readonly record struct Neutral;
            public readonly record struct Dislike;
            public readonly record struct Unknown;

            public static class Outer
            {
                [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
                [System.Runtime.CompilerServices.Union]
                internal readonly struct Mirrored
                {
                    public Mirrored(Like value) => Value = value;
                    public Mirrored(Curious value) => Value = value;
                    public Mirrored(Neutral value) => Value = value;
                    public Mirrored(Dislike value) => Value = value;
                    public Mirrored(Unknown value) => Value = value;
                    public object? Value { get; }
                }
            }
            """);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(source).Contains("internal static class OuterMirroredMirror");
        await Assert.That(source).Contains("global::Sample.Like _ =>");
    }

    [Test]
    public async Task AnOptionPayloadConvertsThroughTheAdapter()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Nickname(Option<string> name);
            public sealed record Handle(Option<string> handle);
            public readonly record struct Absent;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Aliases))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nickname value) => Value = value;
                public Mirrored(Handle value) => Value = value;
                public Mirrored(Absent value) => Value = value;
                public object? Value { get; }
            }
            """);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(source).Contains("FSharpOptionExtensions.ToFSharpOption(@case.name)");
        await Assert.That(source).Contains("FSharpOptionExtensions.ToFSharpValueOption(@case.handle)");
        await Assert.That(source).Contains("FSharpOptionExtensions.ToOption(");
    }

    [Test]
    public async Task AnOptionPayloadWithTheWrongMirrorTypeIsRejected()
    {
        var (diagnostics, source) = Generate("""
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Nickname(string name);
            public sealed record Handle(Option<string> handle);
            public readonly record struct Absent;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Aliases))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nickname value) => Value = value;
                public Mirrored(Handle value) => Value = value;
                public Mirrored(Absent value) => Value = value;
                public object? Value { get; }
            }
            """);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0113");
        await Assert.That(source).IsEmpty();
    }

    [Test]
    public async Task AnOptionPayloadWithoutTheAdapterIsReportedOnce()
    {
        var (diagnostics, source) = Generate(
            """
            using LondoSpark.Func;

            namespace Sample;

            public sealed record Nickname(Option<string> name);
            public sealed record Handle(Option<string> handle);
            public readonly record struct Absent;

            [MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Aliases))]
            [System.Runtime.CompilerServices.Union]
            public readonly struct Mirrored
            {
                public Mirrored(Nickname value) => Value = value;
                public Mirrored(Handle value) => Value = value;
                public Mirrored(Absent value) => Value = value;
                public object? Value { get; }
            }
            """,
            includeAdapter: false);

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("LSF0108");
        await Assert.That(source).IsEmpty();
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, string Source) Generate(
        string source,
        bool includeFSharpCore = true,
        bool includeAdapter = true)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(path => includeFSharpCore
                || !Path.GetFileName(path).StartsWith("FSharp.Core", StringComparison.Ordinal))
            .Where(path => includeAdapter
                || Path.GetFileName(path) != "LondoSpark.Func.FSharp.dll")
            .Append(typeof(MirrorFSharpUnionAttribute).Assembly.Location)
            .Append(typeof(Fixtures.Preference).Assembly.Location)
            .Concat(includeAdapter ? [typeof(LondoSpark.Func.FSharp.FSharpOptionExtensions).Assembly.Location] : [])
            .Distinct(StringComparer.Ordinal)
            .Select(static path => MetadataReference.CreateFromFile(path));

        var compilation = CSharpCompilation.Create(
            "UnionMirrorTest",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview))],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var result = CSharpGeneratorDriver
            .Create(new FSharpUnionMirrorGenerator())
            .RunGenerators(compilation)
            .GetRunResult();

        return (result.Diagnostics, string.Concat(result.GeneratedTrees.Select(static tree => tree.ToString())));
    }
}
