namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Selects what <see cref="PropertyMappingEmitter.EmitPropertyMetadata"/> emits for a property.
/// </summary>
internal enum MetadataMode
{
    /// <summary>The metadata of an entity: every member the property has.</summary>
    Entity,

    /// <summary>
    /// The metadata of a projection or a keys-only record. It omits <c>ComputedField</c>, <c>ExtractedField</c>
    /// and <c>ComputedFieldTargets</c>, because projections are read-only and a projection never writes
    /// computed or extracted keys.
    /// </summary>
    Projection
}
