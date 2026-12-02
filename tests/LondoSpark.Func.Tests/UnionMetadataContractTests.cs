using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using Microsoft.FSharp.Core;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

using Fixtures = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Tests;

/// <summary>Pins the F# metadata the generator reads, so an F# upgrade that changes it fails here.</summary>
public sealed class UnionMetadataContractTests
{
    [Test]
    public async Task AUnionIsMarkedAsASumType()
    {
        var mapping = typeof(Fixtures.Preference)
            .GetCustomAttributesData()
            .Single(static attribute => attribute.AttributeType.Name == "CompilationMappingAttribute");

        await Assert.That(mapping.ConstructorArguments[0].Value).IsEqualTo((int)SourceConstructFlags.SumType);
    }

    [Test]
    public async Task TagConstantsFollowDeclarationOrder()
    {
        var tags = typeof(Fixtures.Preference).GetNestedType("Tags", BindingFlags.Public | BindingFlags.NonPublic);
        await Assert.That(tags).IsNotNull();

        var names = tags!
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(static field => field.IsLiteral)
            .OrderBy(static field => field.GetRawConstantValue())
            .Select(static field => field.Name);

        await Assert.That(names).IsEquivalentTo(["Like", "Curious", "Neutral", "Dislike", "Unknown"]);
    }

    [Test]
    public async Task FieldBearingCasesAreNestedTypesWithTheDeclaredFieldNames()
    {
        var both = typeof(Fixtures.Payload).GetNestedType("Both", BindingFlags.Public | BindingFlags.NonPublic);
        await Assert.That(both).IsNotNull();

        var names = both!
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(static property => property.Name)
            .OrderBy(static name => name, StringComparer.Ordinal);

        await Assert.That(names).IsEquivalentTo(["count", "name"]);
    }

    [Test]
    public async Task NullnessReachesMetadata()
    {
        var context = new NullabilityInfoContext();

        var email = typeof(Fixtures.Contact)
            .GetNestedType("Email", BindingFlags.Public | BindingFlags.NonPublic)!
            .GetProperty("address")!;
        var phone = typeof(Fixtures.Contact)
            .GetNestedType("Phone", BindingFlags.Public | BindingFlags.NonPublic)!
            .GetProperty("number")!;

        await Assert.That(context.Create(email).ReadState).IsEqualTo(NullabilityState.Nullable);
        await Assert.That(context.Create(phone).ReadState).IsEqualTo(NullabilityState.NotNull);
    }

    [Test]
    public async Task ASingleCaseUnionStillNamesItsCase()
    {
        // F# may omit Tags when there is one case; the New factory must still exist.
        await Assert.That(typeof(Fixtures.OnlyOne).GetMethod("NewSingle")).IsNotNull();
    }
}
