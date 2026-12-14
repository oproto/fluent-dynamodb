using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Utility;

/// <summary>
/// Resolves the metadata of a property inside a nested <c>[DynamoDbMap]</c> entity from the generated
/// <see cref="PropertyMetadata.NestedMetadata"/> providers (issue #382), so that a path such as <c>Inner.Deep.SeenAt</c> has the
/// attribute name, <see cref="PropertyMetadata.Format"/> and <see cref="PropertyMetadata.DateTimeKind"/> that the generated mapper
/// of the nested type uses.
/// </summary>
internal static class NestedPropertyMetadata
{
    /// <summary>
    /// The metadata of the last property of <paramref name="path"/>, a chain of C# property names that starts at a property of
    /// the entity. Returns null when the chain has fewer than two names, when a segment is not mapped, or when a property on the
    /// way has no nested metadata (hand-written metadata, a dictionary, a list, or a property that the generator did not describe);
    /// the caller then keeps its behavior for an unresolved path.
    /// </summary>
    /// <param name="root">The metadata of the entity.</param>
    /// <param name="path">The C# property names from the entity down to the nested property.</param>
    internal static PropertyMetadata? Resolve(EntityMetadata? root, IReadOnlyList<string> path)
    {
        if (root == null || path.Count < 2)
        {
            return null;
        }

        var current = FindProperty(root, path[0]);
        for (var i = 1; i < path.Count && current != null; i++)
        {
            current = current.NestedMetadata is { } provider ? FindProperty(provider(), path[i]) : null;
        }

        return current;
    }

    /// <summary>
    /// True when a property on the way to the last segment of <paramref name="path"/> (every segment but the last) is
    /// <c>[Sensitive]</c> or <c>[Encrypted]</c>. The nested type cannot know that its parent is personal data, so a message about
    /// the last segment has to leave out what it would otherwise print of a value (the key of a map).
    /// </summary>
    internal static bool ParentHidesValues(EntityMetadata? root, IReadOnlyList<string> path)
    {
        if (root == null || path.Count < 2)
        {
            return false;
        }
        var current = FindProperty(root, path[0]);
        for (var i = 0; i < path.Count - 1 && current != null; i++)
        {
            if (current.IsSensitive || current.IsEncrypted)
            {
                return true;
            }
            current = current.NestedMetadata is { } provider ? FindProperty(provider(), path[i + 1]) : null;
        }
        return false;
    }

    /// <summary>
    /// The attribute name of each segment of <paramref name="path"/>: the attribute name from the metadata where it resolves, and
    /// null where it does not (the caller applies its fallback for that segment).
    /// </summary>
    internal static string?[] ResolveAttributeNames(EntityMetadata? root, IReadOnlyList<string> path)
    {
        var names = new string?[path.Count];
        var current = root == null || path.Count == 0 ? null : FindProperty(root, path[0]);
        for (var i = 0; i < path.Count; i++)
        {
            if (i > 0)
            {
                current = current?.NestedMetadata is { } provider ? FindProperty(provider(), path[i]) : null;
            }

            names[i] = current?.AttributeName;
        }

        return names;
    }

    private static PropertyMetadata? FindProperty(EntityMetadata metadata, string propertyName)
    {
        foreach (var property in metadata.Properties)
        {
            if (property.PropertyName == propertyName)
            {
                return property;
            }
        }

        return null;
    }
}
