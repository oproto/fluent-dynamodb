using Microsoft.CodeAnalysis;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;
/// <summary>
/// Classifies property types from their type symbols: dictionaries, lists, scalars and nested entities. The entity
/// analysis and the shape validator share these rules, so the types that the mapper converts and the types that are
/// rejected cannot drift apart (GitHub issue #248).
/// </summary>
internal static class PropertyTypeShapes
{
    /// <summary>The type without a <c>Nullable&lt;T&gt;</c> wrapper (<c>int?</c> is <c>int</c>).</summary>
    public static ITypeSymbol UnwrapNullable(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;
    /// <summary>Whether the type is <c>Nullable&lt;T&gt;</c>.</summary>
    public static bool IsNullableValueType(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
    /// <summary>Whether the symbol has an attribute with the given class name (for example <c>DynamoDbMapAttribute</c>).</summary>
    public static bool HasAttribute(ISymbol symbol, string attributeName) =>
        symbol.GetAttributes().Any(a => a.AttributeClass?.Name == attributeName);
    /// <summary>Whether the type is marked <c>[DynamoDbEntity]</c> or <c>[DynamoDbTable]</c>.</summary>
    public static bool IsNestedEntity(ITypeSymbol type) =>
        HasAttribute(type, "DynamoDbEntityAttribute") || HasAttribute(type, "DynamoDbTableAttribute");
    /// <summary>Whether the type is a <c>System.Collections.Generic.Dictionary&lt;TKey, TValue&gt;</c>.</summary>
    public static bool TryGetDictionary(ITypeSymbol type, out ITypeSymbol key, out ITypeSymbol value)
    {
        if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 2 } named
            && named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.Dictionary<TKey, TValue>")
        {
            key = named.TypeArguments[0];
            value = named.TypeArguments[1];
            return true;
        }
        key = value = type;
        return false;
    }
    private static readonly string[] ListTypeDefinitions =
    {
        "System.Collections.Generic.List<T>",
        "System.Collections.Generic.IList<T>",
        "System.Collections.Generic.ICollection<T>",
        "System.Collections.Generic.IEnumerable<T>",
        "System.Collections.Generic.IReadOnlyList<T>",
        "System.Collections.Generic.IReadOnlyCollection<T>"
    };

    private static readonly string[] SetTypeDefinitions =
    {
        "System.Collections.Generic.HashSet<T>",
        "System.Collections.Generic.ISet<T>",
        "System.Collections.Generic.IReadOnlySet<T>"
    };

    /// <summary>
    /// Whether the type is a list that the mapper stores as a DynamoDB List (L): <c>List&lt;T&gt;</c>,
    /// <c>IList&lt;T&gt;</c>, <c>ICollection&lt;T&gt;</c>, <c>IEnumerable&lt;T&gt;</c>, <c>IReadOnlyList&lt;T&gt;</c> or
    /// <c>IReadOnlyCollection&lt;T&gt;</c> (issue #339). The same spellings as <see cref="Utilities.CollectionTypeText"/>.
    /// </summary>
    public static bool TryGetList(ITypeSymbol type, out ITypeSymbol element) =>
        TryGetGenericCollection(type, ListTypeDefinitions, out element);

    /// <summary>
    /// Whether the type is a set that the mapper stores as a DynamoDB Set (SS, NS or BS): <c>HashSet&lt;T&gt;</c>,
    /// <c>ISet&lt;T&gt;</c> or <c>IReadOnlySet&lt;T&gt;</c>.
    /// </summary>
    public static bool TryGetSet(ITypeSymbol type, out ITypeSymbol element) =>
        TryGetGenericCollection(type, SetTypeDefinitions, out element);

    private static bool TryGetGenericCollection(ITypeSymbol type, string[] definitions, out ITypeSymbol element)
    {
        if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
            && System.Array.IndexOf(definitions, named.OriginalDefinition.ToDisplayString()) >= 0)
        {
            element = named.TypeArguments[0];
            return true;
        }

        element = type;
        return false;
    }

    /// <summary>
    /// Whether the type is a scalar that has a single <c>AttributeValue</c> conversion: a number, <c>bool</c>,
    /// <c>char</c>, <c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c>, <c>TimeSpan</c>,
    /// <c>Guid</c>, <c>Ulid</c>, a one-dimensional <c>byte[]</c> or an enum. <c>string</c> and a nullable value
    /// type are not included.
    /// </summary>
    public static bool IsScalarValue(ITypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Enum)
        {
            return true;
        }
        if (type is IArrayTypeSymbol array)
        {
            return array.Rank == 1 && array.ElementType.SpecialType == SpecialType.System_Byte;
        }
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
            case SpecialType.System_Char:
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_Decimal:
            case SpecialType.System_Single:
            case SpecialType.System_Double:
            case SpecialType.System_DateTime:
                return true;
        }
        return type.ContainingNamespace?.ToDisplayString() == "System"
            && type.Name is "DateTimeOffset" or "DateOnly" or "TimeOnly" or "TimeSpan" or "Guid" or "Ulid";
    }
    /// <summary>
    /// How a map value is converted: <c>string</c>, <c>object</c>, <c>AttributeValue</c> or a scalar.
    /// <see cref="MapValueKind.Unsupported"/> for any other type, including a nullable value type.
    /// </summary>
    public static MapValueKind ClassifyMapValue(ITypeSymbol value, out string? scalarType, out bool isEnum)
    {
        scalarType = null;
        isEnum = false;
        if (value.SpecialType == SpecialType.System_String)
        {
            return MapValueKind.String;
        }
        if (value.SpecialType == SpecialType.System_Object)
        {
            return MapValueKind.Object;
        }
        if (value.ToDisplayString() == "Amazon.DynamoDBv2.Model.AttributeValue")
        {
            return MapValueKind.AttributeValue;
        }
        if (IsScalarValue(value))
        {
            scalarType = value.ToDisplayString();
            isEnum = value.TypeKind == TypeKind.Enum;
            return MapValueKind.Scalar;
        }
        return MapValueKind.Unsupported;
    }
    /// <summary>
    /// Whether a <c>List&lt;T&gt;</c> element type has a conversion: <c>string</c>, <c>object</c> or a scalar.
    /// </summary>
    public static bool IsSupportedListElement(ITypeSymbol element) =>
        element.SpecialType is SpecialType.System_String or SpecialType.System_Object || IsScalarValue(element);

    /// <summary>
    /// The entity types that the generated code of <paramref name="entity"/> calls into: the type of a mapped
    /// <c>[DynamoDbMap]</c> property (or the element of its list) and the child type of a <c>[RelatedEntity]</c>.
    /// The generated mapper calls <c>FromDynamoDb</c> on these types, so they must be generated too. A
    /// <c>[JsonBlob]</c> property is not listed: the JSON path serializes the payload and never calls its mapper. The
    /// child of a bare <c>[RelatedEntity]</c> is listed too, so that a child that has errors is reported as DYNDB139
    /// and not as FDDB130 (a bare relationship to a type that is not an entity keeps FDDB130, as that type is never
    /// rejected).
    /// </summary>
    public static string[] CollectReferencedEntityTypes(INamedTypeSymbol entity)
    {
        var references = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var property in entity.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.IsStatic || property.IsIndexer)
            {
                continue;
            }
            var type = UnwrapNullable(property.Type);
            if (TryGetList(type, out var element))
            {
                type = UnwrapNullable(element);
            }
            var related = property.GetAttributes().FirstOrDefault(a => a.AttributeClass?.Name == "RelatedEntityAttribute");
            if (related != null)
            {
                var explicitType = related.NamedArguments.FirstOrDefault(n => n.Key == "EntityType").Value.Value as ITypeSymbol;
                if (related.ConstructorArguments.Length > 0 && related.ConstructorArguments[0].Value is string { Length: > 0 })
                {
                    AddEntityType(references, type);
                    if (explicitType != null)
                    {
                        AddEntityType(references, explicitType);
                    }
                }
                else
                {
                    // A bare [RelatedEntity]: the child is the explicit EntityType, else the property type. A child that
                    // was rejected is reported as DYNDB139, not as FDDB130 (it is a known entity, and it has errors)
                    AddEntityType(references, explicitType ?? type);
                }
            }
            else if (HasAttribute(property, "DynamoDbAttributeAttribute")
                && HasAttribute(property, "DynamoDbMapAttribute")
                && !HasAttribute(property, "JsonBlobAttribute"))
            {
                AddEntityType(references, type);
            }
        }
        return references.ToArray();
    }

    private static void AddEntityType(ISet<string> references, ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named && IsNestedEntity(named))
        {
            // Without the nullable annotation (`Inner?` prints as "Ns.Inner?"), so the name matches the declared symbol.
            references.Add(named.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString());
        }
    }
}
