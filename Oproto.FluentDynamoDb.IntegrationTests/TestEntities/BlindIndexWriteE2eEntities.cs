#pragma warning disable BIDX012 // these entities truncate the index on purpose, to test the truncated forms
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Entities of the blind index write path end-to-end tests (DynamoDB Local). The index properties declare no GSI: the tests
// create the tables themselves with the GSIs on the index attributes, because a GSI on an index property would make the
// generator emit an index class that hides a base member (CS0108).

/// <summary>Generated table class of <see cref="BiE2eItem"/>.</summary>
public partial class BiE2eTable;

/// <summary>
/// A rotation window: two bound indexes of one source with different key versions, providers, normalizers and bits.
/// <c>ssn_idx</c> is vector V01 (default provider, version 1, no normalization, 256 bits).
/// </summary>
[DynamoDbTable(typeof(BiE2eTable))]
public partial class BiE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [DynamoDbAttribute("label")]
    public string? Label { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndex2 { get; set; }
}

/// <summary>Generated table class of the composite entities of the blind index tests.</summary>
public partial class BiE2eCompositeTable;

/// <summary>W13: a composite parent with a blind index and a related collection of children that have their own.</summary>
[DynamoDbTable(typeof(BiE2eCompositeTable), IsDefault = true)]
public partial class BiE2eParent
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [RelatedEntity("CUSTOMER#*#NOTE#*", EntityType = typeof(BiE2eChild))]
    public List<BiE2eChild> Notes { get; set; } = new();
}

/// <summary>Related child of <see cref="BiE2eParent"/> with its own encrypted source and blind index.</summary>
[DynamoDbTable(typeof(BiE2eCompositeTable))]
public partial class BiE2eChild
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>Generated table class of <see cref="BiE2eStreamItem"/>.</summary>
public partial class BiE2eStreamTable;

/// <summary>W15: an entity with a blind index and stream conversion. The stream mapper does not read the index property.</summary>
[DynamoDbTable(typeof(BiE2eStreamTable))]
[GenerateStreamConversion]
public partial class BiE2eStreamItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; } = "initializer";
}

/// <summary>Generated table class of <see cref="BiE2eDynamicItem"/>.</summary>
public partial class BiE2eDynamicTable;

/// <summary>W26: an entity with dynamic fields and a blind index, for the update path tests.</summary>
[DynamoDbTable(typeof(BiE2eDynamicTable))]
[EnableDynamicFields]
public partial class BiE2eDynamicItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [DynamoDbAttribute("label")]
    public string? Label { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>
/// An in-memory encryptor that round-trips (XOR with a constant), so the stored ciphertext differs from the plaintext. It is
/// not a security mechanism.
/// </summary>
public sealed class BiE2eXorEncryptor : IFieldEncryptor
{
    public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());

    public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
}
