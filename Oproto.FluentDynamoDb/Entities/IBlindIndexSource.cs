namespace Oproto.FluentDynamoDb.Entities;

/// <summary>
/// Implemented by the generated code of an entity that has a bound blind index, and of a projection that lists the source
/// property of one. It returns the un-normalized source text of an index, so that code which reads an item can compare it with
/// a normalized search text without reflection.
/// </summary>
/// <remarks>
/// The interface is added by the source generator. It has one instance method and no static member, so it adds no constraint
/// to any existing generic method: a caller tests <c>item is IBlindIndexSource</c>.
/// </remarks>
public interface IBlindIndexSource
{
    /// <summary>
    /// Gets the text of the source property of a blind index, as the writer hashes it (before normalization).
    /// </summary>
    /// <param name="indexAttributeName">The DynamoDB attribute name of the index property (its label).</param>
    /// <returns>The source text, or <c>null</c> when the source is <c>null</c> (a <c>null</c> source has no index).</returns>
    /// <exception cref="ArgumentException">The type has no blind index with this attribute name. The message names the attribute, never a value.</exception>
    string? GetBlindIndexSourceText(string indexAttributeName);
}
