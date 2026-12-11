namespace Oproto.FluentDynamoDb.Attributes;
/// <summary>
/// Declares a string property as a blind index of an <c>[Encrypted]</c> string property of the same entity: a keyed hash
/// (HMAC-SHA-256) of the normalized value. In this version the declaration is only validated and has no effect at run time:
/// nothing computes, writes or searches the index yet. The property is the index attribute: declare it with
/// <c>[DynamoDbAttribute]</c> and, for the later search by a query instead of a filter, with <c>[GsiPartitionKey]</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Status in this version.</b> The attribute is accepted and validated by the source generator (diagnostics BIDX001 to BIDX011),
/// and the generated metadata of the entity does not carry it yet. It has <b>no effect at run time</b>: the generated mapper does
/// not compute or write the index value, and no query or filter is translated to the index. Only the declaration rules are enforced.
/// The write path and the search follow in later releases of the blind index feature. The hash is meant to be stored as lowercase hex in
/// its own attribute, so that a later release can find the value by equality without decrypting every item.
/// </para>
/// <para>
/// The stored text, the normalizers and the key handling are specified in <c>docs/reference/BlindIndexSpecification.md</c>.
/// The hash is keyed per tenant and per index attribute name, so the same text gives different values for different tenants
/// and different indexes.
/// </para>
/// <para>
/// Not part of any declaration after data exists: <see cref="KeyVersion"/>, <see cref="Provider"/>, <see cref="Normalization"/>,
/// <see cref="Bits"/> and the attribute name of the property. The item does not record them, so a change in place makes the
/// stored values of existing items unreachable. Declare a second index with another <see cref="KeyVersion"/> instead.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
public sealed class BlindIndexAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the name of the <c>[Encrypted]</c> <c>string</c> property of the same entity that this index is derived from.
    /// Use <c>nameof</c>.
    /// </summary>
    /// <remarks>
    /// Optional by design, so that a later release can add a form in which the caller assigns the plain value, without a breaking
    /// change. In this version it is required: a <c>[BlindIndex]</c> without it is error BIDX006.
    /// </remarks>
    public string? Source { get; set; }
    /// <summary>
    /// Gets or sets the version of the key that this index uses, 1 to 2147483647. The default is 1.
    /// </summary>
    /// <remarks>
    /// It selects the key and is not stored in the item. It is a constant of the declaration, not of the hasher configuration.
    /// A second index on the same source needs a different <see cref="KeyVersion"/> and its own attribute (key rotation);
    /// two indexes of one source with the same version are error BIDX007. Never change it in place once items exist.
    /// </remarks>
    public int KeyVersion { get; set; } = 1;
    /// <summary>
    /// Gets or sets the name of the hasher registered in the options that this index uses. <c>null</c> (the default) is the default
    /// hasher. A non-null name must not be empty or white space and has at most 64 characters (BIDX005). It is not
    /// stored and not hashed.
    /// </summary>
    public string? Provider { get; set; }
    /// <summary>
    /// Gets or sets the normalization applied to the value before it is hashed, for the stored value and for a searched value.
    /// The default is <see cref="BlindIndexNormalization.None"/>.
    /// </summary>
    public BlindIndexNormalization Normalization { get; set; } = BlindIndexNormalization.None;
    /// <summary>
    /// Gets or sets the truncation length in bits, 8 to 256. 256 (the default) is no truncation. Immutable once data is written.
    /// </summary>
    public int Bits { get; set; } = 256;
}
