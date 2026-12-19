namespace Oproto.FluentDynamoDb.Attributes;
/// <summary>
/// Declares a string property as a blind index of an <c>[Encrypted]</c> string property of the same entity: a keyed hash
/// (HMAC-SHA-256) of the normalized value. The generated mapper writes the index from its source on every write that goes
/// through it (<c>Put</c>, a put in a batch or a transaction) and keeps it on an update of the source. A search by equality
/// (<c>x.Ssn == value</c> or <c>x.SsnIndex == value</c>) uses it. The property is the index attribute: declare it with
/// <c>[DynamoDbAttribute]</c> and, to search by a key condition instead of a filter, with <c>[GsiPartitionKey]</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Status in this version.</b> The attribute is validated by the source generator (diagnostics BIDX001 to BIDX012). For a
/// valid declaration the generated <c>ToDynamoDbAsync</c> hashes the source after it is encrypted and writes the lowercase hex
/// text as a string attribute (no attribute when the source is <c>null</c> or empty after normalization), the property reads back
/// <c>null</c>, and the generated metadata carries the declaration. A hasher registered with
/// <c>FluentDynamoDbOptions.WithBlindIndex</c> computes the hash, with the ambient tenant id. A <c>Set</c> of the source in an
/// update expression keeps the index. A key condition, query filter or scan filter that compares the source or the index
/// property with a value is translated to an equality on the index, and <c>ToListAsync()</c> of the entity checks every returned
/// item against its decrypted source. A projection that lists the source property answers the same search. A projection without
/// it, <c>Count()</c>, a manual projection, the raw response and the composite terminals throw before any request is sent.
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
