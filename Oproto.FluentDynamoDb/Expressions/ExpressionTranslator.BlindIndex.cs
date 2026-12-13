using System.Linq.Expressions;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.Expressions;

/// <summary>
/// The search by a blind index (specification 5.6): <c>x.Ssn == value</c> and <c>x.SsnIndex == value</c> become an equality on
/// the index attribute. The translator is synchronous and the hasher is not, so it writes a placeholder parameter and records
/// the search on the builder; the terminal hashes the text for its own call and re-checks every returned item.
/// </summary>
public partial class ExpressionTranslator
{
    /// <summary>
    /// Translates <c>property == value</c> (either operand order) when the property is a blind index or the source of one.
    /// </summary>
    /// <param name="node">The comparison. When the other operand is <c>null</c> the node is replaced by a copy that holds the
    /// constant that was evaluated once, so that no later step evaluates the operand again.</param>
    /// <param name="translation">The expression text, when the method returns true.</param>
    /// <param name="nullComparison">True when the other operand is <c>null</c>: the comparison tests the attribute itself.</param>
    /// <returns>True when the comparison is a blind index search and is translated.</returns>
    private bool TryTranslateBlindIndexSearch(
        ref BinaryExpression node,
        ParameterExpression entityParameter,
        ExpressionContext context,
        out string translation,
        out bool nullComparison)
    {
        translation = string.Empty;
        nullComparison = false;
        if (context.RejectBlindIndexedProperties || context.EntityMetadata == null)
        {
            return false;
        }
        if (node.NodeType != ExpressionType.Equal && node.NodeType != ExpressionType.NotEqual)
        {
            return false;
        }

        var leftProperty = GetDirectBlindIndexedProperty(node.Left, entityParameter, context);
        var rightProperty = GetDirectBlindIndexedProperty(node.Right, entityParameter, context);
        PropertyMetadata property;
        Expression valueSide;
        bool valueIsLeft;
        if (leftProperty != null && rightProperty == null && !ReferencesEntityParameter(node.Right, entityParameter))
        {
            property = leftProperty;
            valueSide = node.Right;
            valueIsLeft = false;
        }
        else if (rightProperty != null && leftProperty == null && !ReferencesEntityParameter(node.Left, entityParameter))
        {
            property = rightProperty;
            valueSide = node.Left;
            valueIsLeft = true;
        }
        else
        {
            // two properties, or a shape that is not a comparison with a value: the rejection of the caller names it
            return false;
        }

        // The value is read once. A null tests the attribute itself (unchanged since #317 for the source).
        var value = EvaluateExpression(valueSide);
        if (value is null)
        {
            var constant = Expression.Constant(null, valueSide.Type);
            node = valueIsLeft
                ? node.Update(constant, node.Conversion, node.Right)
                : node.Update(node.Left, node.Conversion, constant);
            nullComparison = true;
            return false;
        }

        if (node.NodeType == ExpressionType.NotEqual)
        {
            // x.Ssn != value: the caller's rejection names the property
            return false;
        }

        if (context.BlindIndexUnsafeDepth > 0)
        {
            throw new UnsupportedExpressionException(
                $"Property '{property.PropertyName}' has a blind index (or is one). Its equality cannot be used under || or !, " +
                "because the result of one branch cannot be re-checked without dropping valid items. " +
                "Run one search for each value, each with its own equality.",
                node);
        }

        if (value is not string text)
        {
            throw new UnsupportedExpressionException(
                $"Property '{property.PropertyName}' has a blind index and can only be compared with a string.",
                node);
        }

        var (index, indexProperty) = ResolveSearchIndex(property, context, node);

        string? normalized;
        try
        {
            normalized = BlindIndexAlgorithm.Normalize(text, index.Normalization);
        }
        catch (BlindIndexException)
        {
            throw new BlindIndexException($"The search value for the blind index '{index.Label}' is not valid Unicode.");
        }

        if (normalized is null)
        {
            throw new BlindIndexException(
                $"The search value for the blind index '{index.Label}' is empty after normalization, so there is nothing to search for.");
        }

        // A key condition of a query validates the index property: the search is a key condition of the GSI whose key it is
        if (context.ValidationMode == ExpressionValidationMode.KeysOnly &&
            context.EntityMetadata.IsDynamicEntity != true &&
            !IsIndexKey(index, indexProperty, context))
        {
            throw new InvalidKeyExpressionException(property.PropertyName, node);
        }

        var nameCount = context.AttributeNames.AttributeNames.Count;
        var namePlaceholder = nameCount < 10 ? string.Concat("#attr", nameCount.ToString()) : $"#attr{nameCount}";
        // The label of a blind index is the attribute name of its index property
        context.AttributeNames.WithAttribute(namePlaceholder, indexProperty?.AttributeName ?? index.Label);

        var parameterName = context.ParameterGenerator.GenerateParameterName();
        // The placeholder is replaced by the stored text of the terminal call. Until then it is a value no request can carry:
        // the public request builders throw while a search is pending.
        context.AttributeValues.AttributeValues.Add(parameterName, new AttributeValue { S = string.Empty });
        context.AttributeValues.BlindIndexPredicates.Add(new BlindIndexSearchPredicate(
            parameterName,
            index,
            context.EntityMetadata.Properties.FirstOrDefault(p => p.PropertyName == index.SourcePropertyName)?.AttributeName,
            text,
            normalized));

        if (_logger != null && _logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug(
                LogEventIds.ExpressionTranslation,
                "Expression parameter {ParameterName} = {Value} (Property: {PropertyName})",
                parameterName,
                "[REDACTED]",
                property.PropertyName);
        }

        translation = $"{namePlaceholder} = {parameterName}";
        return true;
    }

    /// <summary>
    /// The property that an operand reads when it is exactly <c>x.Property</c> (a conversion is looked through) and the property is a
    /// blind index or the source of one.
    /// </summary>
    private static PropertyMetadata? GetDirectBlindIndexedProperty(Expression node, ParameterExpression entityParameter, ExpressionContext context)
    {
        if (context.EntityMetadata == null)
        {
            return null;
        }

        if (StripConvert(node) is not MemberExpression member || member.Expression != entityParameter)
        {
            return null;
        }

        var property = context.EntityMetadata.Properties.FirstOrDefault(p => p.PropertyName == member.Member.Name);
        return property is { BlindIndex: not null } or { BoundBlindIndexes.Count: > 0 } ? property : null;
    }

    /// <summary>
    /// Finds the index that a search by <paramref name="property"/> uses: the property itself when it is an index property, or the
    /// one bound index of a source. A source with more than one bound index is ambiguous: the caller names the index property.
    /// </summary>
    private static (BlindIndexMetadata Index, PropertyMetadata? IndexProperty) ResolveSearchIndex(
        PropertyMetadata property,
        ExpressionContext context,
        Expression node)
    {
        BlindIndexMetadata index;
        if (property.BlindIndex != null)
        {
            index = property.BlindIndex;
        }
        else
        {
            var bound = property.BoundBlindIndexes!;
            if (bound.Count > 1)
            {
                var names = bound.Select(b => IndexPropertyName(context, b)).ToList();
                if (bound.Any(b => !HasIndexProperty(context, b)))
                {
                    // a projection cannot name an index property (BIDX011): the entity type that declares them can
                    throw new UnsupportedExpressionException(
                        $"Property '{property.PropertyName}' has more than one blind index ({string.Join(", ", names.Select(n => $"'{n}'"))}) and a projection " +
                        "cannot name an index property. Build the query on the entity type, search by one of its index properties, and name the projection " +
                        "in the terminal, for example ToListAsync<Entity, Projection>().",
                        node);
                }
                throw new UnsupportedExpressionException(
                    $"Property '{property.PropertyName}' has more than one blind index ({string.Join(", ", names.Select(n => $"'{n}'"))}). " +
                    $"Search by an index property, for example x.{names[^1]} == value.",
                    node);
            }
            index = bound[0];
        }

        // A projection lists the source of the index and never the index property (BIDX011), so its metadata has no property for
        // the index; the search then names the index attribute by the label of the index
        var indexProperty = context.EntityMetadata!.Properties.FirstOrDefault(p => p.BlindIndex != null && p.BlindIndex.Label == index.Label);
        return (index, indexProperty);
    }

    /// <summary>
    /// Whether the index attribute is a key of the index that the query names. An entity has the index property in its metadata and
    /// is checked like any key property; a projection has not, and is checked by the attribute name of the index key.
    /// </summary>
    private bool IsIndexKey(BlindIndexMetadata index, PropertyMetadata? indexProperty, ExpressionContext context)
    {
        if (indexProperty != null)
        {
            return IsKeyProperty(indexProperty.PropertyName, indexProperty, context);
        }

        if (string.IsNullOrEmpty(context.IndexName) || context.EntityMetadata?.Indexes == null)
        {
            return false;
        }

        var named = context.EntityMetadata.Indexes
            .FirstOrDefault(i => string.Equals(i.IndexName, context.IndexName, StringComparison.OrdinalIgnoreCase));
        return named != null &&
               (string.Equals(named.PartitionKeyAttributeName, index.Label, StringComparison.Ordinal) ||
                string.Equals(named.SortKeyAttributeName, index.Label, StringComparison.Ordinal));
    }

    private static bool HasIndexProperty(ExpressionContext context, BlindIndexMetadata index) =>
        context.EntityMetadata!.Properties.Any(p => p.BlindIndex != null && p.BlindIndex.Label == index.Label);

    private static string IndexPropertyName(ExpressionContext context, BlindIndexMetadata index) =>
        context.EntityMetadata!.Properties.FirstOrDefault(p => p.BlindIndex != null && p.BlindIndex.Label == index.Label)?.PropertyName
        ?? index.Label;

    /// <summary>
    /// The exception for a use of a blind index or its source that is not an equality with a value: a message that names the
    /// property and the rule, and never a value.
    /// </summary>
    private static UnsupportedExpressionException BlindIndexEqualityOnly(string propertyName, Expression? expression) =>
        new(
            $"Property '{propertyName}' has a blind index (or is one), which can only be searched for equality: x.{propertyName} == value. " +
            "!=, <, >, Between, StartsWith, Contains, Size(), a member of the property, a comparison with another property and an equality " +
            "under || or ! are not supported, because a keyed hash has no order and every search is re-checked against the decrypted value. " +
            "AttributeExists(), AttributeNotExists() and a comparison with null test the attribute itself.",
            expression);
}
