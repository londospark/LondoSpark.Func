using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace LondoSpark.Func.Generators;

/// <summary>A location without a syntax tree reference, so diagnostics can be cached with the model.</summary>
internal sealed record LocationInfo(string FilePath, TextSpan Span, LinePositionSpan LineSpan)
{
    public static LocationInfo From(Location location) =>
        new(location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, location.GetLineSpan().Span);

    /// <summary>Rebinds the location to its syntax tree, so <c>#pragma warning disable</c> and per-file severities apply.</summary>
    /// <param name="trees">The compilation's syntax trees.</param>
    /// <returns>A source location when the tree is found; otherwise a file location.</returns>
    public Location ToLocation(ImmutableArray<SyntaxTree> trees) =>
        trees.FirstOrDefault(tree => tree.FilePath == FilePath) is { } tree
            ? Location.Create(tree, Span)
            : Location.Create(FilePath, Span, LineSpan);
}

/// <summary>Reports a generator's diagnostics against the compilation's own syntax trees.</summary>
internal static class GeneratorDiagnostics
{
    /// <summary>
    /// Registers diagnostic reporting for models that have problems. Only those models are combined with the
    /// compilation, so source output for healthy models stays cached between edits.
    /// </summary>
    public static void Register<TModel>(
        IncrementalGeneratorInitializationContext context,
        IncrementalValuesProvider<TModel> models,
        System.Func<TModel, ImmutableArray<SyntaxTree>, IEnumerable<Diagnostic>> diagnostics,
        System.Func<TModel, bool> hasProblems)
    {
        var trees = context.CompilationProvider.Select(static (compilation, _) => compilation.SyntaxTrees.ToImmutableArray());
        context.RegisterSourceOutput(
            models.Where(hasProblems).Combine(trees),
            (output, pair) =>
            {
                foreach (var diagnostic in diagnostics(pair.Left, pair.Right))
                {
                    output.ReportDiagnostic(diagnostic);
                }
            });
    }
}
