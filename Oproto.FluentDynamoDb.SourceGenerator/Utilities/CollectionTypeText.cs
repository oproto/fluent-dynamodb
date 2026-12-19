namespace Oproto.FluentDynamoDb.SourceGenerator.Utilities;

/// <summary>
/// How a generic collection type, written as text, is stored: a DynamoDB List (L) or a Set (SS, NS or BS).
/// </summary>
internal enum CollectionTypeKind
{
    /// <summary>The type is not a generic collection that the mapper converts.</summary>
    None,

    /// <summary>A list: <c>List</c>, <c>IList</c>, <c>ICollection</c>, <c>IEnumerable</c>, <c>IReadOnlyList</c> or <c>IReadOnlyCollection</c>.</summary>
    List,

    /// <summary>A set: <c>HashSet</c>, <c>ISet</c> or <c>IReadOnlySet</c>.</summary>
    Set
}

/// <summary>
/// Recognizes the generic collection types of a property from the text of its type, with or without the
/// <c>System.Collections.Generic.</c> prefix. The analyzer stores a property type with the prefix
/// (<c>ITypeSymbol.ToDisplayString()</c>), hand-built models and older code use the short spelling, so every place
/// that looks at the text goes through here (GitHub issue #339).
/// </summary>
/// <remarks>
/// The mapper reads a list into a <c>List&lt;T&gt;</c> and a set into a <c>HashSet&lt;T&gt;</c>. Both are assignable to
/// every interface in the table below, so the declared type of the property does not change what is created.
/// </remarks>
internal static class CollectionTypeText
{
    private const string GenericNamespace = "System.Collections.Generic.";

    /// <summary>
    /// Parses a type such as <c>IList&lt;string&gt;</c>, <c>System.Collections.Generic.ISet&lt;int&gt;?</c>.
    /// </summary>
    /// <param name="type">The type as written, with an optional trailing <c>?</c>.</param>
    /// <param name="kind">The kind of collection, or <see cref="CollectionTypeKind.None"/>.</param>
    /// <param name="typeName">The simple name of the collection type (for example <c>IList</c>).</param>
    /// <param name="elementType">The element type text, for example <c>string</c>.</param>
    /// <returns>True for a list or a set.</returns>
    public static bool TryParse(string type, out CollectionTypeKind kind, out string typeName, out string elementType)
    {
        kind = CollectionTypeKind.None;
        typeName = string.Empty;
        elementType = string.Empty;
        var text = type.TrimEnd('?');
        if (text.StartsWith(GenericNamespace, System.StringComparison.Ordinal))
        {
            text = text.Substring(GenericNamespace.Length);
        }

        var open = text.IndexOf('<');
        if (open <= 0 || !text.EndsWith(">", System.StringComparison.Ordinal))
        {
            return false;
        }

        var name = text.Substring(0, open);
        switch (name)
        {
            case "List":
            case "IList":
            case "ICollection":
            case "IEnumerable":
            case "IReadOnlyList":
            case "IReadOnlyCollection":
                kind = CollectionTypeKind.List;
                break;
            case "HashSet":
            case "ISet":
            case "IReadOnlySet":
                kind = CollectionTypeKind.Set;
                break;
            default:
                return false;
        }

        typeName = name;
        elementType = text.Substring(open + 1, text.Length - open - 2).Trim();
        return true;
    }

    /// <summary>The kind of collection, or <see cref="CollectionTypeKind.None"/> for any other type.</summary>
    public static CollectionTypeKind GetKind(string type) =>
        TryParse(type, out var kind, out _, out _) ? kind : CollectionTypeKind.None;

    /// <summary>Whether the type is a set (<c>HashSet</c>, <c>ISet</c> or <c>IReadOnlySet</c>).</summary>
    public static bool IsSet(string type) => GetKind(type) == CollectionTypeKind.Set;

    /// <summary>Whether the type is a list (<c>List</c>, <c>IList</c>, <c>ICollection</c>, <c>IEnumerable</c>, ...).</summary>
    public static bool IsList(string type) => GetKind(type) == CollectionTypeKind.List;

    /// <summary>
    /// Whether the type has no <c>Count</c> property: <c>IEnumerable&lt;T&gt;</c> only has the <c>Count()</c> method.
    /// </summary>
    public static bool NeedsCountMethod(string type) =>
        TryParse(type, out _, out var name, out _) && name == "IEnumerable";

    /// <summary>
    /// Whether the type has no <c>Add</c> method, so a list of nested entities cannot be filled in place:
    /// <c>IEnumerable&lt;T&gt;</c>, <c>IReadOnlyList&lt;T&gt;</c> and <c>IReadOnlyCollection&lt;T&gt;</c>.
    /// </summary>
    public static bool IsReadOnly(string type) =>
        TryParse(type, out _, out var name, out _) && name is "IEnumerable" or "IReadOnlyList" or "IReadOnlyCollection" or "IReadOnlySet";

    /// <summary>
    /// The element type of a list or set, or <c>object</c> when the type is not one of them.
    /// </summary>
    public static string GetElementType(string type) =>
        TryParse(type, out _, out _, out var element) ? element : "object";
}
