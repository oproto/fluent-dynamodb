using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Resolves source property names to their types for typed parameter convenience overload generation.
/// </summary>
internal static class OverloadParameterResolver
{
    /// <summary>
    /// Represents a resolved parameter for a typed convenience overload.
    /// </summary>
    internal sealed class ParameterInfo
    {
        public string Name { get; }
        public string Type { get; }
        public bool IsNullable { get; }

        public ParameterInfo(string name, string type, bool isNullable)
        {
            Name = name;
            Type = type;
            IsNullable = isNullable;
        }
    }

    /// <summary>
    /// Resolves the parameter list for a typed convenience overload from a computed key property.
    /// Returns null if any source property cannot be resolved to a property in EntityModel.Properties.
    /// </summary>
    /// <param name="entity">The entity model containing all properties.</param>
    /// <param name="keyProperty">The computed key property whose source properties are being resolved.</param>
    /// <returns>A list of resolved parameters, or null if any source property cannot be found.</returns>
    internal static List<ParameterInfo>? ResolveParameters(EntityModel entity, PropertyModel keyProperty)
    {
        var parameters = new List<ParameterInfo>();
        foreach (var sourcePropName in keyProperty.ComputedKey!.SourceProperties)
        {
            var prop = entity.Properties.FirstOrDefault(
                p => p.PropertyName == sourcePropName);
            if (prop == null)
                return null; // unresolvable — diagnostic will be emitted by caller

            parameters.Add(new ParameterInfo(
                ToCamelCase(prop.PropertyName),
                prop.PropertyType,
                prop.IsNullable));
        }
        return parameters;
    }

    /// <summary>
    /// Returns the combined typed overload parameter list for an entity's keys (PK + SK) in declaration order.
    /// For computed keys, resolves individual source property parameters.
    /// For non-computed keys, uses a single parameter with standard naming ("pK" or "sK"): a <c>string</c> for a
    /// prefixed key, the property type for a bare key.
    /// A source property used by both keys appears once, at its first position.
    /// Returns null if any source property resolution fails.
    /// </summary>
    /// <param name="entity">The entity model to resolve parameters for.</param>
    /// <returns>The combined parameter list, or null if resolution fails.</returns>
    internal static List<ParameterInfo>? GetTypedOverloadParameters(EntityModel entity)
    {
        var parameters = new List<ParameterInfo>();
        var pk = entity.PartitionKeyProperty;
        var sk = entity.SortKeyProperty;

        if (pk?.IsComputed == true)
        {
            var pkParams = ResolveParameters(entity, pk);
            if (pkParams == null) return null;
            AddDistinct(parameters, pkParams);
        }
        else if (pk != null && !pk.IsConstantKey)
        {
            parameters.Add(new ParameterInfo("pK", KeyParameterType(pk), false));
        }

        if (sk?.IsComputed == true)
        {
            var skParams = ResolveParameters(entity, sk);
            if (skParams == null) return null;
            AddDistinct(parameters, skParams);
        }
        else if (sk != null && !sk.IsConstantKey)
        {
            parameters.Add(new ParameterInfo("sK", KeyParameterType(sk), false));
        }

        return parameters;
    }

    /// <summary>
    /// Appends parameters whose names are not already in the list. When the partition key and the
    /// sort key are computed from the same source property, one parameter feeds both keys.
    /// </summary>
    private static void AddDistinct(List<ParameterInfo> parameters, List<ParameterInfo> toAdd)
    {
        foreach (var parameter in toAdd)
        {
            if (!parameters.Any(p => p.Name == parameter.Name))
                parameters.Add(parameter);
        }
    }
    /// <summary>
    /// Returns the standard overload parameter types for the entity's existing accessor methods (the property type for a bare key, <c>string</c> for a prefixed key).
    /// Uses "pK" for partition key and "sK" for sort key.
    /// </summary>
    /// <param name="entity">The entity model to get standard parameters for.</param>
    /// <returns>A list of standard overload parameters.</returns>
    internal static List<ParameterInfo> GetStandardOverloadParameters(EntityModel entity)
    {
        var parameters = new List<ParameterInfo>();
        if (entity.PartitionKeyProperty != null && !entity.PartitionKeyProperty.IsConstantKey)
            parameters.Add(new ParameterInfo("pK", KeyParameterType(entity.PartitionKeyProperty), false));
        if (entity.SortKeyProperty != null && !entity.SortKeyProperty.IsConstantKey)
            parameters.Add(new ParameterInfo("sK", KeyParameterType(entity.SortKeyProperty), false));
        return parameters;
    }
    /// <summary>
    /// The type of the parameter that stands for a non-computed key in a typed overload: the type the standard
    /// accessor overload takes for that key (<c>TableGenerator.GetKeyParameterType</c>). A prefixed key takes the
    /// key text as a <c>string</c>. A bare key keeps its own type, which the standard overload converts to the
    /// stored text, so the typed overload forwards the value unchanged.
    /// </summary>
    private static string KeyParameterType(PropertyModel key) =>
        !string.IsNullOrEmpty(key.KeyFormat?.Prefix) || key.IsComputed
            ? "string"
            : key.PropertyType.TrimEnd('?');

    /// <summary>
    /// Converts a property name to camelCase (first character lowercased, rest unchanged).
    /// A result that is a reserved C# keyword (a property named <c>Namespace</c>) is escaped with @,
    /// so the name is valid as a parameter name.
    /// </summary>
    /// <param name="propertyName">The property name to convert.</param>
    /// <returns>The camelCase version of the property name.</returns>
    internal static string ToCamelCase(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
            return propertyName;
        return PropertyMappingEmitter.EscapePropertyName(char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1), includeDynamoDbReservedWords: false);
    }
}
