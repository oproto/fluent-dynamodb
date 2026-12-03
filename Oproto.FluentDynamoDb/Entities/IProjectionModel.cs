namespace Oproto.FluentDynamoDb.Entities;
/// <summary>
/// Interface for projection models that provide their projection expression.
/// Implemented by source-generated projection classes.
/// Enables AOT compatibility by avoiding reflection-based property discovery.
/// Items are mapped through <see cref="IReadOnlyEntity.FromDynamoDb{TSelf}"/> or, for projections with encrypted
/// or blob storage properties, <see cref="IReadOnlyEntity.FromDynamoDbAsync{TSelf}"/>.
/// </summary>
/// <typeparam name="TSelf">The implementing projection type.</typeparam>
public interface IProjectionModel<TSelf> : IReadOnlyEntity where TSelf : IProjectionModel<TSelf>
{
    /// <summary>
    /// Gets the DynamoDB projection expression for this model.
    /// </summary>
    static abstract string ProjectionExpression { get; }
}
