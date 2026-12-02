using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using LondoSpark.Func.Analyzers;
using LondoSpark.Func.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace LondoSpark.Func.Tests;

/// <summary>Facts that live in more than one place: each diagnostic's lists, and the version every package shares.</summary>
/// <remarks>
/// A new diagnostic needs a descriptor, a release-notes row, a README row, and, for a union mirror, a row in the
/// design doc. The build only enforces the release notes, so these tests catch the rest.
/// </remarks>
public sealed partial class RepositoryConsistencyTests
{
    [Test]
    public async Task EveryAnalyzerDiagnosticHasAReleaseNoteRow()
    {
        var releases = ReleaseRows("src/LondoSpark.Func.Analyzers/AnalyzerReleases.Unshipped.md");

        await Assert.That(releases).IsEquivalentTo(Rows(AnalyzerDescriptors()));
    }

    [Test]
    public async Task EveryGeneratorDiagnosticHasAReleaseNoteRow()
    {
        var releases = ReleaseRows("src/LondoSpark.Func.Generators/AnalyzerReleases.Unshipped.md");

        await Assert.That(releases).IsEquivalentTo(Rows(GeneratorDescriptors(null)));
    }

    [Test]
    public async Task TheReadmeListsEveryDiagnosticWithItsSeverity()
    {
        var readme = TableRows("README.md");

        await Assert.That(readme).IsEquivalentTo(Rows(AnalyzerDescriptors().Concat(GeneratorDescriptors(null))));
    }

    [Test]
    public async Task TheMirroringDesignListsEveryMirrorDiagnosticWithItsSeverity()
    {
        var design = TableRows("docs/union-mirroring.md");

        await Assert.That(design).IsEquivalentTo(Rows(GeneratorDescriptors(typeof(FSharpUnionMirrorGenerator))));
    }

    [Test]
    public async Task EveryPackagedAssemblySharesOneVersion()
    {
        Assembly[] assemblies =
        [
            typeof(Option<>).Assembly,
            typeof(LondoSpark.Func.FSharp.FSharpOptionExtensions).Assembly,
            typeof(LondoSpark.Func.Json.OptionJsonConverter<>).Assembly,
            typeof(LondoSpark.Func.AspNetCore.HttpResultExtensions).Assembly,
            typeof(UnionCaseNames).Assembly,
            typeof(LondoSpark.Func.CodeFixes.ImportUnionCasesCodeFixProvider).Assembly,
            typeof(InstructionsGenerator).Assembly,
        ];

        var versions = assemblies.Select(Version).Distinct().ToArray();

        await Assert.That(versions.Length).IsEqualTo(1);
    }

    [Test]
    public async Task TheVersionBeingBuiltHasNotBeenReleased()
    {
        var version = Version(typeof(Option<>).Assembly);
        var changelog = File.ReadAllText(Path.Combine(Root(), "CHANGELOG.md"));

        // A released version has its own heading; main must already carry the next one.
        await Assert.That(changelog).DoesNotContain($"## [{version}]");
    }

    private static string Version(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    private static IEnumerable<DiagnosticDescriptor> AnalyzerDescriptors() =>
        typeof(UnionCaseNames).Assembly.GetTypes()
            .Where(static type => !type.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(type))
            .SelectMany(static type => ((DiagnosticAnalyzer)Activator.CreateInstance(type)!).SupportedDiagnostics);

    // The generators keep their descriptors in static fields; null reads every generator.
    private static IEnumerable<DiagnosticDescriptor> GeneratorDescriptors(Type? generator) =>
        (generator is null ? typeof(InstructionsGenerator).Assembly.GetTypes() : [generator])
            .SelectMany(static type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(static field => field.FieldType == typeof(DiagnosticDescriptor))
            .Select(static field => (DiagnosticDescriptor)field.GetValue(null)!);

    private static string[] Rows(IEnumerable<DiagnosticDescriptor> descriptors) =>
        [.. descriptors.Select(static descriptor => $"{descriptor.Id} {descriptor.DefaultSeverity}").Distinct().Order(StringComparer.Ordinal)];

    // "LSF0001 | Usage | Error | ..." in a release-tracking file.
    private static string[] ReleaseRows(string path) =>
        [.. File.ReadLines(Path.Combine(Root(), path))
            .Select(static line => ReleaseRow().Match(line))
            .Where(static match => match.Success)
            .Select(static match => $"{match.Groups[1].Value} {match.Groups[2].Value}")
            .Order(StringComparer.Ordinal)];

    // "| `LSF0001` | Error | ..." in a Markdown table.
    private static string[] TableRows(string path) =>
        [.. File.ReadLines(Path.Combine(Root(), path))
            .Select(static line => TableRow().Match(line))
            .Where(static match => match.Success)
            .Select(static match => $"{match.Groups[1].Value} {match.Groups[2].Value}")
            .Order(StringComparer.Ordinal)];

    private static string Root([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));

    [GeneratedRegex(@"^(LSF\d{4})\s*\|\s*\w+\s*\|\s*(\w+)\s*\|")]
    private static partial Regex ReleaseRow();

    [GeneratedRegex(@"^\|\s*`(LSF\d{4})`\s*\|\s*(\w+)\s*\|")]
    private static partial Regex TableRow();
}
