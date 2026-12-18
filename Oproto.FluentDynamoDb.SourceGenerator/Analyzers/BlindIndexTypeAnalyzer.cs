using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
namespace Oproto.FluentDynamoDb.SourceGenerator.Analyzers;
/// <summary>
/// Reports BIDX008: <c>[BlindIndex]</c> on a property of a type that is not a <c>[DynamoDbTable]</c> entity (a nested
/// <c>[DynamoDbEntity]</c> type, a projection, or a type that has no DynamoDB attribute at all). The source generator only sees
/// types that have one of its attributes, so this check is an analyzer: it covers every type with the same rule.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BlindIndexTypeAnalyzer : DiagnosticAnalyzer
{
    private const string AttributesNamespace = "Oproto.FluentDynamoDb.Attributes";
    private const string BlindIndexMetadataName = AttributesNamespace + ".BlindIndexAttribute";
    private const string TableMetadataName = AttributesNamespace + ".DynamoDbTableAttribute";
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.BlindIndexOnNonTableEntity);
    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static startContext =>
        {
            var blindIndex = startContext.Compilation.GetTypeByMetadataName(BlindIndexMetadataName);
            if (blindIndex == null)
            {
                // The library of this version is not referenced: nothing to report
                return;
            }
            var table = startContext.Compilation.GetTypeByMetadataName(TableMetadataName);
            startContext.RegisterSymbolAction(
                symbolContext => AnalyzeProperty(symbolContext, blindIndex, table),
                SymbolKind.Property);
        });
    }
    private static void AnalyzeProperty(SymbolAnalysisContext context, INamedTypeSymbol blindIndex, INamedTypeSymbol? table)
    {
        var property = (IPropertySymbol)context.Symbol;
        var attribute = property.GetAttributes()
            .FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, blindIndex));
        if (attribute == null)
        {
            return;
        }
        var containingType = property.ContainingType;
        if (table != null && containingType.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, table)))
        {
            return;
        }
        var location = attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
            ?? property.Locations.FirstOrDefault()
            ?? Location.None;
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.BlindIndexOnNonTableEntity, location, property.Name, containingType.Name));
    }
}
