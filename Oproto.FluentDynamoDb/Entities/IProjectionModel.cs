namespace Oproto.FluentDynamoDb.Entities;
/// <summary>
/// Interface for projection models that provide the names of the attributes they read.
/// Implemented by source-generated projection classes.
/// Enables AOT compatibility by avoiding reflection-based property discovery.
/// Items are mapped through <see cref="IReadOnlyEntity.FromDynamoDb{TSelf}"/> or, for projections with encrypted
/// or blob storage properties, <see cref="IReadOnlyEntity.FromDynamoDbAsync{TSelf}"/>.
/// </summary>
/// <typeparam name="TSelf">The implementing projection type.</typeparam>
public interface IProjectionModel<TSelf> : IReadOnlyEntity where TSelf : IProjectionModel<TSelf>
{
    /// <summary>
    /// Gets the stored DynamoDB attribute names this model reads, in order and without duplicates.
    /// The names are plain (not aliased). The Query builder aliases them with <c>#proj0</c>, <c>#proj1</c>, ...
    /// when it builds the request, so reserved words and names with hyphens or dots are safe.
    /// </summary>
    static abstract IReadOnlyList<string> ProjectedAttributeNames { get; }
}
