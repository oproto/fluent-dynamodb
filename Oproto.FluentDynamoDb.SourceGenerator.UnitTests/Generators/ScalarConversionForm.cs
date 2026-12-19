namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The place in the generated code where a scalar conversion appears. One value per entity shape that the
/// golden table builds: the shape decides which generated files the probe reads.
/// </summary>
internal enum ScalarConversionForm
{
    /// <summary>A plain, scalar or collection property: <c>ToDynamoDb</c> and <c>FromDynamoDb</c> of the entity (S/N/BOOL/B/SS/NS/BS/L).</summary>
    AttributeValue,

    /// <summary>An <c>[Encrypted]</c> property: the plaintext text that the encryptor receives and returns.</summary>
    EncryptedText,

    /// <summary>A partition key with <c>Prefix</c> on the property itself: the key builder and the mapper's prefix code.</summary>
    KeyTextPartitionPrefixed,

    /// <summary>A sort key with <c>Prefix</c> on the property itself.</summary>
    KeyTextSortPrefixed,

    /// <summary>A computed partition key with <c>Separator</c> and an <c>[Extracted]</c> property: key builder, extraction, mapper.</summary>
    KeyTextPartitionSeparator,

    /// <summary>A computed sort key with <c>Separator</c> and an <c>[Extracted]</c> property.</summary>
    KeyTextSortSeparator,

    /// <summary>A computed partition key with a named-placeholder <c>Format</c> and an <c>[Extracted]</c> property.</summary>
    KeyTextPartitionFormat,

    /// <summary>A computed sort key with a named-placeholder <c>Format</c> and an <c>[Extracted]</c> property.</summary>
    KeyTextSortFormat,

    /// <summary>A computed sort key whose format has one placeholder: the single-value extraction helper.</summary>
    KeyTextSortSingle,

    /// <summary>A GSI partition key on the property: the key builder of the index.</summary>
    KeyTextGsi,

    /// <summary>A property of an entity with <c>[GenerateStreamConversion]</c>: the stream mapper.</summary>
    Stream,

    /// <summary>A GSI key with <c>KeysOnly</c> projection: the generated keys-only record in the table class.</summary>
    KeysOnlyRecord,

    /// <summary>A non-string, unprefixed partition key: the <c>SetKey</c> code of the generated table class.</summary>
    TableSetKey,
    /// <summary>A <c>[TimeToLive]</c> DateTime or DateTimeOffset property: the Unix epoch seconds written to and read from an <c>N</c> attribute.</summary>
    TimeToLive,
    /// <summary>A <c>GeoLocation</c> property with <c>[StoreCoordinates]</c>: the latitude and longitude written to and read from <c>N</c> attributes.</summary>
    GeoLocationCoordinates,
}
