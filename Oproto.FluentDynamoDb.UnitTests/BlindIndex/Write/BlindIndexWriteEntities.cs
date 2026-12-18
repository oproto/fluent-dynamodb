#pragma warning disable BIDX012 // these entities truncate the index on purpose, to test the truncated forms
#pragma warning disable SEC001 // the tests use [Encrypted] with an in-memory encryptor, no KMS package
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

// The index properties declare no GSI: a GSI makes the generator emit an index class that hides a base member (CS0108), and the
// write path does not need one.
// One small entity per combination of label, normalizer and truncation that a test vector of the specification uses.
// The attribute names, the normalizers and the bits match the vector rows (V01, V04 to V06, V08, V10, V15, V16, V20).

/// <summary>V01 to V03, V18, V19 and V23: label <c>ssn_idx</c>, no normalization, 256 bits, key version 1.</summary>
public partial class BiPlainTable;
[DynamoDbTable(typeof(BiPlainTable))]
public partial class BiPlain
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("label")] public string? Label { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>V08 and V20: <c>DigitsOnly</c>.</summary>
public partial class BiDigitsTable;
[DynamoDbTable(typeof(BiDigitsTable))]
public partial class BiDigit
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>V04: 64 bits.</summary>
public partial class BiBits64Table;
[DynamoDbTable(typeof(BiBits64Table))]
public partial class BiBits64
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Bits = 64)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>V05: 20 bits.</summary>
public partial class BiBits20Table;
[DynamoDbTable(typeof(BiBits20Table))]
public partial class BiBits20
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Bits = 20)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>V06: 13 bits.</summary>
public partial class BiBits13Table;
[DynamoDbTable(typeof(BiBits13Table))]
public partial class BiBits13
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Bits = 13)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>V10: label <c>email_idx</c>, <c>Email</c>.</summary>
public partial class BiEmailTable;
[DynamoDbTable(typeof(BiEmailTable))]
public partial class BiEmail
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("email")] public string? Email { get; set; }
    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
}

/// <summary>V15: label <c>name_idx</c>, <c>Trim</c>.</summary>
public partial class BiTrimTable;
[DynamoDbTable(typeof(BiTrimTable))]
public partial class BiTrim
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("full_name")] public string? Name { get; set; }
    [BlindIndex(Source = nameof(Name), Normalization = BlindIndexNormalization.Trim)]
    [DynamoDbAttribute("name_idx")]
    public string? NameIndex { get; set; }
}

/// <summary>V16: key version 2.</summary>
public partial class BiKeyVersion2Table;
[DynamoDbTable(typeof(BiKeyVersion2Table))]
public partial class BiKeyVersion2
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>An index that names a provider that is not registered, and an index whose key version no hasher has.</summary>
public partial class BiProviderTable;
[DynamoDbTable(typeof(BiProviderTable))]
public partial class BiProvider
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), Provider = "unregistered")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>Key version 9, which no test hasher offers.</summary>
public partial class BiUnknownVersionTable;
[DynamoDbTable(typeof(BiUnknownVersionTable))]
public partial class BiUnknownVersion
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 9)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>A rotation window: two indexes of one source, different key versions, providers, normalizers and bits.</summary>
public partial class BiRotationTable;
[DynamoDbTable(typeof(BiRotationTable))]
public partial class BiRotation
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("label")] public string? Label { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndex2 { get; set; }
}

/// <summary>Three indexes on one source with distinct key versions.</summary>
public partial class BiThreeTable;
[DynamoDbTable(typeof(BiThreeTable))]
public partial class BiThree
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndex2 { get; set; }
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 3, Normalization = BlindIndexNormalization.Trim, Bits = 128)]
    [DynamoDbAttribute("ssn_idx3")]
    public string? SsnIndex3 { get; set; }
}

/// <summary>An entity with dynamic fields: a dynamic field named like the index attribute is not written.</summary>
public partial class BiDynamicTable;
[DynamoDbTable(typeof(BiDynamicTable))]
[EnableDynamicFields]
public partial class BiDynamic
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>W13: a composite parent and a related child, both with a blind index.</summary>
public partial class BiCompositeTable;
[DynamoDbTable(typeof(BiCompositeTable), IsDefault = true)]
public partial class BiParent
{
    [PartitionKey(Prefix = "CUSTOMER")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "CUSTOMER")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [RelatedEntity("CUSTOMER#*#NOTE#*", EntityType = typeof(BiChild))]
    public List<BiChild> Notes { get; set; } = new();
}

[DynamoDbTable(typeof(BiCompositeTable))]
public partial class BiChild
{
    [PartitionKey(Prefix = "CUSTOMER")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

/// <summary>Generated table class of <see cref="BiKmsItem"/>.</summary>
public partial class BiKmsTable;

/// <summary>
/// Two KMS-backed indexes (the default provider: <c>ssn_idx</c> is vector DK1 or DK2, <c>email_idx</c> is DK3) and one local
/// index on the SSN (<c>Provider = "local"</c>, key version 2).
/// </summary>
[DynamoDbTable(typeof(BiKmsTable))]
public partial class BiKmsItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [Encrypted]
    [DynamoDbAttribute("email")]
    public string? Email { get; set; }

    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local")]
    [DynamoDbAttribute("ssn_idx_local")]
    public string? SsnIndexLocal { get; set; }

    [BlindIndex(Source = nameof(Email), Normalization = BlindIndexNormalization.Email)]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
}

/// <summary>An entity without a blind index: the control of every boundary test.</summary>
public partial class BiControlTable;
[DynamoDbTable(typeof(BiControlTable))]
public partial class BiControl
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("ssn_idx")] public string? SsnIndex { get; set; }
}

/// <summary>
/// An in-memory encryptor that round-trips: XOR with a constant. It makes the stored ciphertext differ from the plaintext and
/// records the calls, and it is not a security mechanism.
/// </summary>
public sealed class BiXorEncryptor : IFieldEncryptor
{
    public List<string> EncryptedFields { get; } = new();

    public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
    {
        EncryptedFields.Add(fieldName);
        return Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());
    }

    public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
}
