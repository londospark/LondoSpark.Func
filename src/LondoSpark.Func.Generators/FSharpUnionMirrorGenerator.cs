using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

using Microsoft.CodeAnalysis;

namespace LondoSpark.Func.Generators;

/// <summary>Writes reflection-free conversions between a declared C# union and the F# union it mirrors.</summary>
/// <remarks>
/// <para>
/// The consumer marks a hand-written C# union with <c>[MirrorFSharpUnion(typeof(TheFSharpUnion))]</c>. This
/// generator proves the two agree, then writes <c>ToFSharp</c> and <c>FromFSharp</c>: a switch over the F#
/// <c>Tag</c> and its case factories, with no reflection and no boxing of case payloads.
/// </para>
/// <para>
/// Every check is a compile-time diagnostic. A mirror that omits a case, invents one, or changes a payload does
/// not compile, so the two declarations cannot drift apart silently.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class FSharpUnionMirrorGenerator : IIncrementalGenerator
{
    private const string AttributeMetadataName = "LondoSpark.Func.MirrorFSharpUnionAttribute";
    private const string CompilationMappingMetadataName = "Microsoft.FSharp.Core.CompilationMappingAttribute";
    private const string FSharpAdapterMetadataName = "LondoSpark.Func.FSharp.FSharpOptionExtensions";

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    private static readonly SymbolDisplayFormat MessageFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    internal static readonly DiagnosticDescriptor NotAUnion = new(
        "LSF0110",
        "Mirrored type is not an F# union",
        "'{0}' is not an F# discriminated union; the mirror must name a union",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Only an F# discriminated union has the Tag, Tags, and case factories a mirror converts between.");

    internal static readonly DiagnosticDescriptor MissingCases = new(
        "LSF0111",
        "Mirror omits F# cases",
        "The mirror does not declare the F# case(s) {0}; every F# case needs a C# case type of the same name",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor UnknownCases = new(
        "LSF0112",
        "Mirror declares cases the F# union does not have",
        "The mirror declares case(s) {0} that are not in the F# union",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor PayloadMismatch = new(
        "LSF0113",
        "Case payload does not match the F# case",
        "Case '{0}' does not match the F# case: {1}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor NullablePayload = new(
        "LSF0114",
        "Case payload is nullable",
        "Case '{0}' declares '{1}', which F# may leave null; express absence with Option<T>",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor ValueTypeUnion = new(
        "LSF0118",
        "Struct and generic F# unions are not supported",
        "'{0}' is a {1}; only reference-type, non-generic F# unions can be mirrored in this version",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor RecursiveValueType = new(
        "LSF0115",
        "Recursive union cycle is value-typed",
        "Case '{0}' holds the union itself, but its mirrored case type '{1}' is a value type, which makes the type infinitely sized",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor NullRepresented = new(
        "LSF0116",
        "Union represents a case as null",
        "'{0}' uses UseNullAsTrueValue, which represents the {1} case as null; a union struct cannot express that",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor CustomEquality = new(
        "LSF0117",
        "Union defines custom equality or comparison",
        "'{0}' declares {1}; the mirror's structural equality would not match the union's",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor SingleCase = new(
        "LSF0119",
        "Single-case union mirrors as a union",
        "'{0}' has one case, so it is not a choice; consider mirroring '{1}' as a record instead",
        "Usage",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor UnitPayload = new(
        "LSF0120",
        "unit payload collapses to a nullary case",
        "Case '{0}' holds unit, which carries no information; consider declaring the F# case nullary",
        "Usage",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor NotAUnionDeclaration = new(
        "LSF0106",
        "Mirror must be a union declaration",
        "'{0}' must be a union declaration with one public constructor per case",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The mirror is a value-type union whose public one-parameter constructors name its case types.");

    internal static readonly DiagnosticDescriptor MissingFSharpCore = new(
        "LSF0107",
        "Project does not reference FSharp.Core",
        "This project does not reference FSharp.Core, so the F# union's metadata cannot be read; reference FSharp.Core or LondoSpark.Func.FSharp",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "F# marks a union with CompilationMappingAttribute, which only resolves when FSharp.Core is referenced.");

    internal static readonly DiagnosticDescriptor MissingFSharpAdapter = new(
        "LSF0108",
        "Project does not reference LondoSpark.Func.FSharp",
        "Case '{0}' holds an F# option, which converts through LondoSpark.Func.FSharp; reference that package",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An option payload becomes Option<T>, and the generated conversion calls the F# adapter's ToOption and ToFSharpOption.");

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var models = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeMetadataName,
            static (_, _) => true,
            static (attributeContext, _) => Describe(attributeContext));

        context.RegisterSourceOutput(models, static (output, model) =>
        {
            foreach (var problem in model.Problems)
            {
                output.ReportDiagnostic(problem.ToDiagnostic());
            }

            if (model.Problems.All(static problem => problem.Descriptor.DefaultSeverity != DiagnosticSeverity.Error)
                && !model.Cases.IsEmpty)
            {
                output.AddSource($"{model.HintName}.Mirror.g.cs", Render(model));
            }
        });
    }

    private static MirrorModel Describe(GeneratorAttributeSyntaxContext context)
    {
        var location = LocationInfo.From(context.TargetNode.GetLocation());
        var problems = new List<Problem>();

        if (context.TargetSymbol is not INamedTypeSymbol mirror)
        {
            return Invalid(location, NotAUnionDeclaration, "The annotated symbol");
        }

        var union = context.Attributes.FirstOrDefault() is { ConstructorArguments.Length: > 0 } attribute
            ? attribute.ConstructorArguments[0].Value as INamedTypeSymbol
            : null;

        if (union is null)
        {
            problems.Add(new Problem(NotAUnion, location, new EquatableArray<string>(["The attribute argument"])));
            return Failed(mirror, union, problems);
        }

        var compilation = context.SemanticModel.Compilation;
        var payloads = new Payloads(
            compilation.GetTypeByMetadataName("LondoSpark.Func.Option`1"),
            compilation.GetTypeByMetadataName("Microsoft.FSharp.Core.FSharpOption`1"),
            compilation.GetTypeByMetadataName("Microsoft.FSharp.Core.FSharpValueOption`1"),
            compilation.GetTypeByMetadataName(FSharpAdapterMetadataName) is not null);

        if (compilation.GetTypeByMetadataName(CompilationMappingMetadataName) is null)
        {
            problems.Add(new Problem(MissingFSharpCore, location, new EquatableArray<string>([])));
            return Failed(mirror, union, problems);
        }

        if (!IsFSharpUnion(union))
        {
            problems.Add(new Problem(NotAUnion, location, new EquatableArray<string>([union.Name])));
            return Failed(mirror, union, problems);
        }

        if (HasCompilationRepresentationFlag(union, "UseNullAsTrueValue"))
        {
            problems.Add(new Problem(NullRepresented, location, new EquatableArray<string>([union.Name, "nullary"])));
            return Failed(mirror, union, problems);
        }

        if (HasAttribute(union, "Microsoft.FSharp.Core.CustomEqualityAttribute")
            || HasAttribute(union, "Microsoft.FSharp.Core.CustomComparisonAttribute"))
        {
            problems.Add(new Problem(
                CustomEquality,
                location,
                new EquatableArray<string>([
                    union.Name,
                    HasAttribute(union, "Microsoft.FSharp.Core.CustomComparisonAttribute") ? "custom equality and comparison" : "custom equality"])));
            return Failed(mirror, union, problems);
        }

        if (!mirror.IsValueType || mirror.InstanceConstructors.IsEmpty)
        {
            problems.Add(new Problem(NotAUnionDeclaration, location, new EquatableArray<string>([mirror.Name])));
            return Failed(mirror, union, problems);
        }

        if (union.TypeParameters.Length > 0 || union.IsValueType)
        {
            problems.Add(new Problem(
                ValueTypeUnion,
                location,
                new EquatableArray<string>([union.Name, union.IsValueType ? "struct union" : "generic union"])));
            return Failed(mirror, union, problems);
        }

        var cases = ReadCases(union);
        if (cases.IsEmpty)
        {
            problems.Add(new Problem(NotAUnion, location, new EquatableArray<string>([union.Name])));
            return Failed(mirror, union, problems);
        }

        var declared = DeclaredCases(mirror);
        if (cases.Length == 1)
        {
            problems.Add(new Problem(SingleCase, location, new EquatableArray<string>([union.Name, cases[0].Name])));
        }

        var missing = new List<string>();
        var extra = new List<string>();

        foreach (var (name, _) in cases)
        {
            if (!declared.ContainsKey(name))
            {
                missing.Add(name);
            }
        }

        foreach (var name in declared.Keys)
        {
            if (!cases.Any(@case => @case.Name == name))
            {
                extra.Add(name);
            }
        }

        if (missing.Count > 0)
        {
            problems.Add(new Problem(MissingCases, location, new EquatableArray<string>([string.Join(", ", missing)])));
        }

        if (extra.Count > 0)
        {
            problems.Add(new Problem(UnknownCases, location, new EquatableArray<string>([string.Join(", ", extra)])));
        }

        if (problems.Any(static problem => problem.Descriptor.DefaultSeverity == DiagnosticSeverity.Error))
        {
            return Failed(mirror, union, problems);
        }

        var modelCases = ImmutableArray.CreateBuilder<MirrorCase>(cases.Length);
        var adapterReported = false;
        foreach (var (name, tag) in cases)
        {
            var caseType = declared[name];
            var fields = CaseFields(union.GetTypeMembers(name).FirstOrDefault());
            var declaredFields = DeclaredFields(caseType, fields.Length);
            if (declaredFields is null)
            {
                problems.Add(new Problem(
                    PayloadMismatch,
                    location,
                    new EquatableArray<string>([name, $"no public constructor takes {fields.Length} parameter(s)"])));
                continue;
            }

            var mismatches = new List<string>();
            var recursive = false;
            foreach (var candidate in fields)
            {
                if (SymbolEqualityComparer.Default.Equals(candidate.Type, union))
                {
                    recursive = true;
                    break;
                }
            }

            // A value-typed case that holds the union makes the type infinitely sized; report it once per case.
            if (recursive && caseType.IsValueType)
            {
                problems.Add(new Problem(RecursiveValueType, location, new EquatableArray<string>([name, caseType.Name])));
            }

            for (var index = 0; index < fields.Length; index++)
            {
                var field = fields[index];
                var declaredField = declaredFields.Value[index];
                var conversion = payloads.Classify(field.Type);

                // An F# option represents None as a null reference, and the conversion to Option<T> absorbs that,
                // so an option payload is the one reference payload whose nullability is already handled.
                if (conversion == FieldConversion.None && field.Nullable != NullableAnnotation.NotAnnotated)
                {
                    problems.Add(new Problem(NullablePayload, location, new EquatableArray<string>([name, field.Type.ToDisplayString(MessageFormat)])));
                }

                if (field.Type.ToDisplayString() == "Microsoft.FSharp.Core.Unit")
                {
                    // unit carries no information, so it is not a payload the containment rules apply to.
                    problems.Add(new Problem(UnitPayload, location, new EquatableArray<string>([name])));
                    continue;
                }

                if (SymbolEqualityComparer.Default.Equals(field.Type, union))
                {
                    // A recursive field names the mirror type, not the F# type.
                    if (!caseType.IsValueType && !SymbolEqualityComparer.Default.Equals(declaredField.Type, mirror))
                    {
                        mismatches.Add($"field {index} must be the mirror type '{mirror.Name}' for a recursive case");
                    }

                    continue;
                }

                if (!payloads.Matches(field.Type, declaredField.Type))
                {
                    mismatches.Add($"field {index} is '{field.Display}' in F# but '{declaredField.Display}' in the mirror");
                }
                else if (!IsPositional(field.Name)
                    && !string.Equals(field.Name, declaredField.Name, StringComparison.OrdinalIgnoreCase))
                {
                    // Casing is free: the generated conversion is positional, so the name is a drift check, not
                    // part of the encoding. A different name still means a renamed or reordered F# field.
                    mismatches.Add($"field {index} is named '{field.Name}' in F# but '{declaredField.Name}' in the mirror");
                }

                if (!payloads.IsContainable(field.Type))
                {
                    mismatches.Add($"'{field.Display}' is not a supported payload type");
                }

                if (conversion != FieldConversion.None && !payloads.HasAdapter && !adapterReported)
                {
                    adapterReported = true;
                    problems.Add(new Problem(MissingFSharpAdapter, location, new EquatableArray<string>([name])));
                }
            }

            if (mismatches.Count > 0)
            {
                problems.Add(new Problem(
                    PayloadMismatch,
                    location,
                    new EquatableArray<string>([name, string.Join("; ", mismatches)])));
                continue;
            }

            modelCases.Add(new MirrorCase(
                name,
                caseType.ToDisplayString(TypeFormat),
                tag,
                new EquatableArray<MirrorField>([.. fields.Select(field => new MirrorField(field.Name, payloads.Classify(field.Type)))])));
        }

        return problems.Any(static problem => problem.Descriptor.DefaultSeverity == DiagnosticSeverity.Error)
            ? Failed(mirror, union, problems)
            : new MirrorModel(
                mirror.ContainingNamespace.IsGlobalNamespace ? null : mirror.ContainingNamespace.ToDisplayString(),
                mirror.Name,
                mirror.ToDisplayString(TypeFormat),
                Hint(mirror),
                union.ToDisplayString(TypeFormat),
                new EquatableArray<MirrorCase>([.. modelCases]),
                new EquatableArray<Problem>([.. problems]));
    }

    private static bool IsFSharpUnion(INamedTypeSymbol type)    {
        foreach (var attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass is not { } attributeClass
                || attributeClass.ToDisplayString() != CompilationMappingMetadataName
                || attribute.ConstructorArguments.Length == 0)
            {
                continue;
            }

            var argument = attribute.ConstructorArguments[0];
            if (argument.Type is not INamedTypeSymbol flags)
            {
                continue;
            }

            var sumType = flags.GetMembers("SumType").OfType<IFieldSymbol>().FirstOrDefault();
            if (sumType?.ConstantValue is { } constant && Equals(constant, argument.Value))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAttribute(INamedTypeSymbol type, string attributeName)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == attributeName)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasCompilationRepresentationFlag(INamedTypeSymbol type, string flagName)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass is not { } attributeClass
                || attributeClass.ToDisplayString() != "Microsoft.FSharp.Core.CompilationRepresentationAttribute"
                || attribute.ConstructorArguments.Length == 0)
            {
                continue;
            }

            var argument = attribute.ConstructorArguments[0];
            if (argument.Type is not INamedTypeSymbol flags)
            {
                continue;
            }

            var flag = flags.GetMembers(flagName).OfType<IFieldSymbol>().FirstOrDefault();
            if (flag?.ConstantValue is { } constant && Equals(constant, argument.Value))
            {
                return true;
            }
        }

        return false;
    }

    private static ImmutableArray<(string Name, int Tag)> ReadCases(INamedTypeSymbol union)
    {
        if (union.GetTypeMembers("Tags").FirstOrDefault() is { } tags)
        {
            var builder = ImmutableArray.CreateBuilder<(string, int)>();
            foreach (var member in tags.GetMembers())
            {
                if (member is IFieldSymbol { IsConst: true, ConstantValue: int tag } field)
                {
                    builder.Add((field.Name, tag));
                }
            }

            return builder.ToImmutable();
        }

        // A union with one case needs no tag, so F# may omit Tags. Its New factory still names the case.
        foreach (var member in union.GetMembers())
        {
            if (member is IMethodSymbol { IsStatic: true, Parameters.Length: 1 } factory
                && factory.Name.StartsWith("New", StringComparison.Ordinal)
                && SymbolEqualityComparer.Default.Equals(factory.ReturnType, union))
            {
                return [(factory.Name.Substring(3), 0)];
            }
        }

        return [];
    }

    private static Dictionary<string, INamedTypeSymbol> DeclaredCases(INamedTypeSymbol mirror)
    {
        var cases = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);
        foreach (var constructor in mirror.InstanceConstructors)
        {
            if (constructor.DeclaredAccessibility != Accessibility.Public || constructor.Parameters.Length != 1)
            {
                continue;
            }

            if (constructor.Parameters[0].Type is not INamedTypeSymbol caseType
                || SymbolEqualityComparer.Default.Equals(caseType, mirror))
            {
                continue;
            }

            if (!cases.ContainsKey(caseType.Name))
            {
                cases[caseType.Name] = caseType;
            }
        }

        return cases;
    }

    private static ImmutableArray<FieldShape> CaseFields(INamedTypeSymbol? caseType)    {
        if (caseType is null)
        {
            return [];
        }

        var builder = ImmutableArray.CreateBuilder<FieldShape>();
        foreach (var member in caseType.GetMembers())
        {
            if (member is IPropertySymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false } property
                && property.Parameters.IsEmpty)
            {
                builder.Add(new FieldShape(property.Name, property.Type, property.Type.ToDisplayString(TypeFormat), property.NullableAnnotation));
            }
        }

        return builder.ToImmutable();
    }

    private static ImmutableArray<ParameterShape>? DeclaredFields(INamedTypeSymbol caseType, int arity)
    {
        foreach (var constructor in caseType.InstanceConstructors)
        {
            if (constructor.DeclaredAccessibility != Accessibility.Public)
            {
                continue;
            }

            // A record's copy constructor takes the record itself and is not a payload.
            if (constructor.Parameters.Length == 1
                && SymbolEqualityComparer.Default.Equals(constructor.Parameters[0].Type, caseType))
            {
                continue;
            }

            if (constructor.Parameters.Length != arity)
            {
                continue;
            }

            return [.. constructor.Parameters.Select(static parameter =>
                new ParameterShape(parameter.Name, parameter.Type, parameter.Type.ToDisplayString(TypeFormat)))];
        }

        return arity == 0 ? [] : null;
    }

    private static bool IsPositional(string name) =>
        name == "Item"
        || (name.Length > 4
            && name.StartsWith("Item", StringComparison.Ordinal)
            && name.Skip(4).All(static character => character is >= '0' and <= '9'));

    private static string ConvertToFSharp(FieldConversion conversion, string argument) =>
        conversion switch
        {
            FieldConversion.Option => "global::LondoSpark.Func.FSharp.FSharpOptionExtensions.ToFSharpOption(" + argument + ")",
            FieldConversion.ValueOption => "global::LondoSpark.Func.FSharp.FSharpOptionExtensions.ToFSharpValueOption(" + argument + ")",
            _ => argument
        };

    private static string ConvertFromFSharp(FieldConversion conversion, string expression) =>
        conversion == FieldConversion.None
            ? expression
            : "global::LondoSpark.Func.FSharp.FSharpOptionExtensions.ToOption(" + expression + ")";

    // An F# option payload crosses as the library's Option<T>, through the F# adapter.
    private sealed class Payloads(
        INamedTypeSymbol? option,
        INamedTypeSymbol? fsharpOption,
        INamedTypeSymbol? fsharpValueOption,
        bool hasAdapter)
    {
        public bool HasAdapter => hasAdapter;

        public FieldConversion Classify(ITypeSymbol type) =>
            Is(fsharpOption, type) ? FieldConversion.Option
            : Is(fsharpValueOption, type) ? FieldConversion.ValueOption
            : FieldConversion.None;

        public bool Matches(ITypeSymbol fsharp, ITypeSymbol declared)
        {
            if (!TryElement(fsharp, out var element))
            {
                return SymbolEqualityComparer.Default.Equals(fsharp, declared);
            }

            return option is not null
                && declared is INamedTypeSymbol { TypeArguments.Length: 1 } named
                && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, option)
                && SymbolEqualityComparer.Default.Equals(named.TypeArguments[0], element);
        }

        public bool IsContainable(ITypeSymbol type, int depth = 0)
        {
            if (depth > 4)
            {
                return false;
            }

            if (TryElement(type, out var element))
            {
                return IsContainable(element, depth + 1);
            }

            if (type is not INamedTypeSymbol named || named.IsGenericType)
            {
                return false;
            }

            return named.SpecialType == SpecialType.System_String
                || named.TypeKind == TypeKind.Enum
                || (named.IsValueType && !IsFSharpUnion(named));
        }

        private bool TryElement(ITypeSymbol type, out ITypeSymbol element)
        {
            if (type is INamedTypeSymbol { TypeArguments.Length: 1 } named
                && (Is(fsharpOption, named) || Is(fsharpValueOption, named)))
            {
                element = named.TypeArguments[0];
                return true;
            }

            element = type;
            return false;
        }

        private static bool Is(INamedTypeSymbol? definition, ITypeSymbol type) =>
            definition is not null
            && SymbolEqualityComparer.Default.Equals((type as INamedTypeSymbol)?.OriginalDefinition, definition);
    }

    private static MirrorModel Invalid(LocationInfo location, DiagnosticDescriptor descriptor, string argument) =>
        new(null, "Mirror", "Mirror", "Mirror", string.Empty, default, new EquatableArray<Problem>([new Problem(descriptor, location, new EquatableArray<string>([argument]))]));

    private static MirrorModel Failed(INamedTypeSymbol mirror, INamedTypeSymbol? union, List<Problem> problems) =>
        new(
            mirror.ContainingNamespace.IsGlobalNamespace ? null : mirror.ContainingNamespace.ToDisplayString(),
            mirror.Name,
            mirror.ToDisplayString(TypeFormat),
            Hint(mirror),
            union?.ToDisplayString(TypeFormat) ?? string.Empty,
            default,
            new EquatableArray<Problem>([.. problems]));

    private static string Hint(INamedTypeSymbol mirror) =>
        mirror.ContainingNamespace.IsGlobalNamespace
            ? mirror.Name
            : mirror.ContainingNamespace.ToDisplayString() + "." + mirror.Name;

    private static string Render(MirrorModel model)
    {
        var builder = new StringBuilder(2048);
        builder.AppendLine("// <auto-generated/>");
        builder.AppendLine("#nullable enable");
        builder.AppendLine();
        if (model.Namespace is { } ns)
        {
            builder.Append("namespace ").Append(ns).AppendLine(";");
            builder.AppendLine();
        }

        builder.Append("/// <summary>Converts <see cref=\"").Append(model.TypeName).Append("\"/> to and from the F# union.</summary>").AppendLine();
        builder.Append("public static class ").Append(model.TypeName).AppendLine("Mirror");
        builder.AppendLine("{");

        builder.AppendLine("    /// <summary>Converts to the F# union.</summary>");
        builder.Append("    public static ").Append(model.FSharpType).Append(" ToFSharp(this ").Append(model.MirrorType).AppendLine(" value) =>");
        builder.AppendLine("        value switch");
        builder.AppendLine("        {");
        foreach (var @case in model.Cases)
        {
            builder.Append("            ").Append(@case.Name);
            AppendArguments(builder, @case.Fields.Count, static (target, index) => target.Append("var arg").Append(index));
            builder.Append(" => ").Append(model.FSharpType).Append('.');
            if (@case.Fields.Count == 0)
            {
                builder.Append(@case.Name);
            }
            else
            {
                builder.Append("New").Append(@case.Name);
                AppendArguments(builder, @case.Fields.Count, (target, index) =>
                    target.Append(ConvertToFSharp(@case.Fields[index].Conversion, "arg" + index)));
            }

            builder.AppendLine(",");
        }

        builder.AppendLine("            _ => throw new global::System.InvalidOperationException(\"A default union value contains no case.\")");
        builder.AppendLine("        };");
        builder.AppendLine();

        builder.AppendLine("    /// <summary>Converts from the F# union; every case is answered.</summary>");
        builder.Append("    public static ").Append(model.MirrorType).Append(" FromFSharp(this ").Append(model.FSharpType).AppendLine(" value) =>");
        builder.AppendLine("        value.Tag switch");
        builder.AppendLine("        {");
        foreach (var @case in model.Cases)
        {
            builder.Append("            ").Append(@case.Tag).Append(" => new ").Append(@case.Type).Append('(');
            for (var index = 0; index < @case.Fields.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append(", ");
                }

                builder.Append(ConvertFromFSharp(
                    @case.Fields[index].Conversion,
                    "((" + model.FSharpType + "." + @case.Name + ")value)." + @case.Fields[index].Name));
            }

            builder.Append(')').AppendLine(",");
        }

        builder.AppendLine("            _ => throw new global::System.InvalidOperationException(\"The F# union has no case with that tag.\")");
        builder.AppendLine("        };");
        builder.AppendLine("}");

        return builder.ToString();
    }

    private static void AppendArguments(StringBuilder builder, int count, Action<StringBuilder, int> append)
    {
        if (count == 0)
        {
            return;
        }

        builder.Append('(');
        for (var index = 0; index < count; index++)
        {
            if (index > 0)
            {
                builder.Append(", ");
            }

            append(builder, index);
        }

        builder.Append(')');
    }

    private readonly record struct FieldShape(string Name, ITypeSymbol Type, string Display, NullableAnnotation Nullable);

    private readonly record struct ParameterShape(string Name, ITypeSymbol Type, string Display);

    private sealed record MirrorModel(
        string? Namespace,
        string TypeName,
        string MirrorType,
        string HintName,
        string FSharpType,
        EquatableArray<MirrorCase> Cases,
        EquatableArray<Problem> Problems);

    private sealed record MirrorCase(string Name, string Type, int Tag, EquatableArray<MirrorField> Fields);

    private sealed record MirrorField(string Name, FieldConversion Conversion);

    private enum FieldConversion
    {
        None,
        Option,
        ValueOption
    }

    private sealed record Problem(DiagnosticDescriptor Descriptor, LocationInfo Location, EquatableArray<string> Arguments)
    {
        public Diagnostic ToDiagnostic()
        {
            var arguments = new object?[Arguments.Count];
            var index = 0;
            foreach (var argument in Arguments)
            {
                arguments[index++] = argument;
            }

            return Diagnostic.Create(Descriptor, Location.ToLocation(), arguments);
        }
    }
}
