using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using LondoSpark.Func.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace LondoSpark.Func.Tests;

/// <summary>LSF0006: union reflection is never needed on a mirrored boundary.</summary>
public sealed class UnionReflectionAnalyzerTests
{
    private const string DiagnosticId = UnionReflectionAnalyzer.DiagnosticId;

    [Test]
    public async Task GetUnionCasesIsReported()
    {
        var diagnostics = await AnalyzeAsync("""
            using Microsoft.FSharp.Core;
            using Microsoft.FSharp.Reflection;

            public static class Sample
            {
                public static UnionCaseInfo[] Cases() =>
                    FSharpType.GetUnionCases(typeof(FSharpOption<int>), null);
            }
            """);

        await AssertSingle(diagnostics, "FSharpType.GetUnionCases");
    }

    [Test]
    public async Task AMethodGroupIsReported()
    {
        var diagnostics = await AnalyzeAsync("""
            using System;
            using Microsoft.FSharp.Core;
            using Microsoft.FSharp.Reflection;

            public static class Sample
            {
                public static Func<object, Type, FSharpOption<System.Reflection.BindingFlags>, Tuple<UnionCaseInfo, object[]>> Reader() =>
                    FSharpValue.GetUnionFields;
            }
            """);

        await AssertSingle(diagnostics, "FSharpValue.GetUnionFields");
    }

    [Test]
    public async Task GetUnionFieldsIsReported()
    {
        var diagnostics = await AnalyzeAsync("""
            using Microsoft.FSharp.Core;
            using Microsoft.FSharp.Reflection;

            public static class Sample
            {
                public static object[] Fields() =>
                    FSharpValue.GetUnionFields(FSharpOption<int>.Some(1), typeof(FSharpOption<int>), null);
            }
            """);

        await AssertSingle(diagnostics, "FSharpValue.GetUnionFields");
    }

    [Test]
    public async Task MakeUnionIsReported()
    {
        var diagnostics = await AnalyzeAsync("""
            using Microsoft.FSharp.Core;
            using Microsoft.FSharp.Reflection;

            public static class Sample
            {
                public static object Make(UnionCaseInfo info) =>
                    FSharpValue.MakeUnion(info, [], null);
            }
            """);

        await AssertSingle(diagnostics, "FSharpValue.MakeUnion");
    }

    [Test]
    public async Task IsUnionAndThePreComputeReadersAreAllowed()
    {
        var diagnostics = await AnalyzeAsync("""
            using Microsoft.FSharp.Core;
            using Microsoft.FSharp.Reflection;

            public static class Sample
            {
                public static bool Is(object value) => FSharpType.IsUnion(value.GetType());

                public static object TagReader() => FSharpValue.PreComputeUnionTagReader(typeof(FSharpOption<int>));
            }
            """);

        await Assert.That(diagnostics.Any(diagnostic => diagnostic.Id == DiagnosticId)).IsFalse();
    }

    private static async Task AssertSingle(ImmutableArray<Diagnostic> diagnostics, string expectedMethod)
    {
        var matching = diagnostics
            .Where(diagnostic => diagnostic.Id == DiagnosticId)
            .ToArray();

        await Assert.That(matching.Length).IsEqualTo(1);
        await Assert.That(matching[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture)).Contains(expectedMethod);
        await Assert.That(matching[0].Severity).IsEqualTo(DiagnosticSeverity.Warning);
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(Microsoft.FSharp.Reflection.FSharpValue).Assembly.Location)
            .Distinct(StringComparer.Ordinal)
            .Select(static path => MetadataReference.CreateFromFile(path));

        var compilation = CSharpCompilation.Create(
            "UnionReflectionTest",
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        return await compilation
            .WithAnalyzers([new UnionReflectionAnalyzer()])
            .GetAnalyzerDiagnosticsAsync();
    }
}
