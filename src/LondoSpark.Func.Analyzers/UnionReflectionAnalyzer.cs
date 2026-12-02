using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace LondoSpark.Func.Analyzers;

/// <summary>Reports reflection over a discriminated union, which a mirrored boundary never needs.</summary>
/// <remarks>
/// <c>FSharpType.GetUnionCases</c>, <c>FSharpValue.GetUnionFields</c>, and <c>FSharpValue.MakeUnion</c> allocate and
/// dispatch at runtime. A mirrored union converts through a generated switch over the tag, and when a type is
/// genuinely unknown, <c>FSharpValue.PreComputeUnionTagReader</c> and <c>FSharpValue.PreComputeUnionReader</c> give
/// the same answers without allocating per call. <c>FSharpType.IsUnion</c> stays allowed: it allocates nothing and
/// is a reasonable type test.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnionReflectionAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The identifier of the diagnostic produced by this analyzer.</summary>
    public const string DiagnosticId = "LSF0006";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Union reflection is not needed",
        "'{0}' reflects over a union; call the generated mirror conversion, or a PreCompute reader on a hot path",
        "Usage",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "GetUnionCases, GetUnionFields, and MakeUnion allocate and switch at runtime. A mirrored union converts through a generated tag switch, and PreComputeUnionTagReader or PreComputeUnionReader is the allocation-free way to read a union whose type is only known at runtime.",
        helpLinkUri: "https://github.com/londospark/LondoSpark.Func/blob/main/docs/union-mirroring.md");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var value = compilation.GetTypeByMetadataName("Microsoft.FSharp.Reflection.FSharpValue");
            var type = compilation.GetTypeByMetadataName("Microsoft.FSharp.Reflection.FSharpType");

            if (value is null && type is null)
                return;

            compilationContext.RegisterOperationAction(
                operationContext => Report(operationContext, value, type),
                OperationKind.Invocation,
                OperationKind.MethodReference);
        });
    }

    private static void Report(OperationAnalysisContext context, INamedTypeSymbol? value, INamedTypeSymbol? type)
    {
        // A call, or a method group such as 'Func<...> read = FSharpValue.GetUnionFields;'.
        var method = context.Operation switch
        {
            IInvocationOperation invocation => invocation.TargetMethod,
            IMethodReferenceOperation reference => reference.Method,
            _ => null
        };

        if (method is not { IsStatic: true, ContainingType: { } containing })
            return;

        var reflected = SymbolEqualityComparer.Default.Equals(containing, value)
            ? method.Name is "GetUnionFields" or "MakeUnion"
            : SymbolEqualityComparer.Default.Equals(containing, type) && method.Name is "GetUnionCases";

        if (!reflected)
            return;

        context.ReportDiagnostic(
            Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), containing.Name + "." + method.Name));
    }
}
