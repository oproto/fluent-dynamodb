using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;

namespace Oproto.FluentDynamoDb.SourceGenerator.Analyzers;

/// <summary>
/// Reports DYNDB147: a call of a synchronous response accessor (<c>BatchGetResponse.GetItem&lt;T&gt;</c>,
/// <c>OperationContextData.DeserializeRawItem&lt;T&gt;</c>, ...) with an entity <c>T</c> that has <c>[Encrypted]</c> or
/// <c>[BlobStorage]</c> properties. At run time the call throws, because the properties can only be read with the
/// async twin of the method (GitHub issue #306).
/// </summary>
/// <remarks>
/// <para>
/// <b>Which methods:</b> the library marks every such accessor with the internal attribute
/// <c>Oproto.FluentDynamoDb.Hydration.SynchronousEntityReadAttribute</c>. The analyzer reads the attribute data of the
/// called method from the referenced assembly (an internal attribute type is readable from metadata), so a new
/// accessor needs only the attribute. The async twin is the name of the method plus <c>Async</c>.
/// </para>
/// <para>
/// <b>Which entities:</b> the rule of the generated hydrator registration (<c>HydratorGenerator.RequiresHydrator</c>,
/// called by the generated table constructor). The entity is a <c>[DynamoDbTable]</c> class, and a property declared
/// on that class (not inherited, not on a nested <c>[DynamoDbMap]</c> type) has <c>[Encrypted]</c> or
/// <c>[BlobStorage]</c>. The generator reads the properties of the declaration that has <c>[DynamoDbTable]</c>, so a
/// property in another part of a partial class does not count when the type is in source.
/// </para>
/// <para>
/// A call whose type argument is a type parameter (a generic wrapper) is not analyzed; the run-time exception remains
/// the check for it.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SyncReadOfAsyncEntityAnalyzer : DiagnosticAnalyzer
{
    private const string LibraryNamespace = "Oproto.FluentDynamoDb";
    private const string AttributesNamespace = "Oproto.FluentDynamoDb.Attributes";
    private const string MarkerNamespace = "Oproto.FluentDynamoDb.Hydration";
    private const string MarkerName = "SynchronousEntityReadAttribute";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.SyncReadOfAsyncEntity);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static startContext =>
        {
            // Without a reference to the library there is nothing to report (no type of the library is imported)
            if (!ReferencesLibrary(startContext.Compilation))
            {
                return;
            }

            var cache = new ConcurrentDictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default);
            startContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, cache),
                OperationKind.Invocation);
        });
    }

    private static bool ReferencesLibrary(Compilation compilation)
    {
        foreach (var assembly in compilation.ReferencedAssemblyNames)
        {
            if (string.Equals(assembly.Name, LibraryNamespace, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return string.Equals(compilation.AssemblyName, LibraryNamespace, StringComparison.Ordinal);
    }

    private static void AnalyzeInvocation(
        OperationAnalysisContext context, ConcurrentDictionary<INamedTypeSymbol, bool> cache)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.TypeArguments.Length != 1 || !IsMarked(method.OriginalDefinition))
        {
            return;
        }

        // A type parameter (generic wrapper) or an error type: the entity is not known here
        if (method.TypeArguments[0] is not INamedTypeSymbol entity || entity.TypeKind == TypeKind.Error)
        {
            return;
        }

        if (!cache.GetOrAdd(entity, static e => NeedsAsyncHydration(e)))
        {
            return;
        }

        var owner = method.ContainingType.Name;
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.SyncReadOfAsyncEntity,
            NameLocation(invocation.Syntax),
            entity.Name,
            owner,
            method.Name,
            method.Name + "Async"));
    }

    private static Location NameLocation(SyntaxNode syntax)
    {
        if (syntax is InvocationExpressionSyntax invocation)
        {
            return invocation.Expression switch
            {
                MemberAccessExpressionSyntax memberAccess => memberAccess.Name.GetLocation(),
                MemberBindingExpressionSyntax memberBinding => memberBinding.Name.GetLocation(),
                var other => other.GetLocation(),
            };
        }

        return syntax.GetLocation();
    }

    private static bool IsMarked(IMethodSymbol method)
    {
        foreach (var attribute in method.GetAttributes())
        {
            if (IsType(attribute.AttributeClass, MarkerNamespace, MarkerName))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The rule of <c>HydratorGenerator.RequiresHydrator</c> for an entity that a generated table registers: a
    /// <c>[DynamoDbTable]</c> class with an <c>[Encrypted]</c> or <c>[BlobStorage]</c> property declared on it.
    /// </summary>
    private static bool NeedsAsyncHydration(INamedTypeSymbol entity)
    {
        AttributeData? table = null;
        foreach (var attribute in entity.GetAttributes())
        {
            if (IsDerivedFrom(attribute.AttributeClass, AttributesNamespace, "DynamoDbTableAttribute"))
            {
                table = attribute;
                break;
            }
        }

        if (table == null)
        {
            return false;
        }

        // The declaration the generator analyzes: the one that carries [DynamoDbTable]. A type from metadata has no syntax.
        var tableDeclaration = table.ApplicationSyntaxReference?.GetSyntax()
            .FirstAncestorOrSelf<TypeDeclarationSyntax>();

        foreach (var member in entity.GetMembers())
        {
            if (member is not IPropertySymbol property || !HasAsyncAttribute(property))
            {
                continue;
            }

            if (tableDeclaration == null || IsDeclaredIn(property, tableDeclaration))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAsyncAttribute(IPropertySymbol property)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (IsType(attribute.AttributeClass, AttributesNamespace, "EncryptedAttribute")
                || IsType(attribute.AttributeClass, AttributesNamespace, "BlobStorageAttribute"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDeclaredIn(IPropertySymbol property, TypeDeclarationSyntax declaration)
    {
        foreach (var reference in property.DeclaringSyntaxReferences)
        {
            var owner = reference.GetSyntax().FirstAncestorOrSelf<TypeDeclarationSyntax>();
            if (owner != null && owner.SyntaxTree == declaration.SyntaxTree && owner.Span == declaration.Span)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsType(INamedTypeSymbol? type, string ns, string name)
        => type != null
           && string.Equals(type.Name, name, StringComparison.Ordinal)
           && string.Equals(type.ContainingNamespace?.ToDisplayString(), ns, StringComparison.Ordinal);

    private static bool IsDerivedFrom(INamedTypeSymbol? type, string ns, string name)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            if (IsType(current, ns, name))
            {
                return true;
            }
        }

        return false;
    }
}
