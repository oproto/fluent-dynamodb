using System;
using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Marks a property as the sort key for a Global Secondary Index (GSI).
/// The key role is encoded in the attribute name, eliminating the need for boolean flags.
/// </summary>
/// <remarks>
/// Discriminator configuration is an index-level concern that belongs on the
/// <see cref="GsiPartitionKeyAttribute"/> declaration. If only a <c>[GsiSortKey]</c> specifies
/// <see cref="Name"/>, <see cref="ProjectionType"/> or <see cref="ProjectedProperties"/>, those values are used as fallbacks when
/// the <c>[GsiPartitionKey]</c> for the same index doesn't specify them.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
public class GsiSortKeyAttribute : Attribute
{
    /// <summary>
    /// Gets the name of the Global Secondary Index.
    /// </summary>
    public string IndexName { get; }

    /// <summary>
    /// Gets or sets the C# property name for the generated index accessor.
    /// If not specified, the name is derived from <see cref="IndexName"/> using PascalCase conversion.
    /// </summary>
    /// <example>
    /// <code>
    /// [GsiSortKey("status-index", Name = "StatusIndex")]
    /// // Generates: table.StatusIndex.Query&lt;T&gt;()
    /// </code>
    /// </example>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the DynamoDB projection type for this index.
    /// Defaults to <see cref="Metadata.ProjectionType.All"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This property is metadata only and reflects the actual DynamoDB index configuration.
    /// It does not affect query behavior - use <c>[UseProjection]</c> or <c>WithProjection()</c>
    /// to control what attributes are returned from queries.
    /// </para>
    /// <para>
    /// When set to <see cref="Metadata.ProjectionType.KeysOnly"/>, a read-only projection record
    /// is auto-generated containing the GSI keys and base table keys.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// [GsiSortKey("status-index", ProjectionType = ProjectionType.KeysOnly)]
    /// [DynamoDbAttribute("createdAt")]
    /// public DateTime CreatedAt { get; set; }
    /// </code>
    /// </example>
    public ProjectionType ProjectionType { get; set; } = ProjectionType.All;

    /// <summary>
    /// Gets or sets the names of the entity properties that an index with
    /// <see cref="Metadata.ProjectionType.Include"/> projects in addition to its keys.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each name is the C# name of a property of this entity that has a <c>[DynamoDbAttribute]</c>
    /// (use <c>nameof</c>). The generator maps the names to DynamoDB attribute names and
    /// passes them to table creation as the <c>NonKeyAttributes</c> of the index projection.
    /// Key attributes are projected automatically and need not be listed.
    /// </para>
    /// <para>
    /// The list is used only when <see cref="ProjectionType"/> is <see cref="Metadata.ProjectionType.Include"/>.
    /// An unknown name is error DYNDB142. A list on an index that is not <c>Include</c> is warning DYNDB144.
    /// An <c>Include</c> index with no listed non-key property is warning FDDB070.
    /// </para>
    /// <para>
    /// The <c>[GsiPartitionKey]</c> list of the same index wins. This list is the fallback when the
    /// <c>[GsiPartitionKey]</c> does not set one, and DYNDB143 reports a list that differs from it.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// [GsiSortKey("status-index", ProjectionType = ProjectionType.Include,
    ///     ProjectedProperties = new[] { nameof(Total) })]
    /// [DynamoDbAttribute("createdAt")]
    /// public DateTime CreatedAt { get; set; }
    /// </code>
    /// </example>
    public string[]? ProjectedProperties { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="GsiSortKeyAttribute"/> class.
    /// </summary>
    /// <param name="indexName">The name of the Global Secondary Index.</param>
    public GsiSortKeyAttribute(string indexName)
    {
        IndexName = indexName;
    }
}
