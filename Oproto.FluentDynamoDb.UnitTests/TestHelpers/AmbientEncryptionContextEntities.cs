#pragma warning disable SEC001 // the tests use [Encrypted] with a recording encryptor, no KMS package
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.TestHelpers;

/// <summary>Generated table class for the entities of the ambient encryption context id tests (#276).</summary>
public partial class CtxIdTable;

/// <summary>Entity with one <c>[Encrypted]</c> property, for the single item terminals.</summary>
[DynamoDbTable(typeof(CtxIdTable))]
[Scannable]
public partial class CtxIdItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    /// <summary>Not in the projection, so the projection does not cover every property (PROJ101).</summary>
    [DynamoDbAttribute("label")]
    public string? Label { get; set; }
}

/// <summary>Projection of <see cref="CtxIdItem"/> with the encrypted property (control: projections already deliver the id).</summary>
[DynamoDbProjection(typeof(CtxIdItem))]
public partial class CtxIdItemSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
}

/// <summary>Generated table class for the composite entities of the ambient encryption context id tests (#276).</summary>
public partial class CtxIdCompositeTable;

/// <summary>Composite parent with an encrypted property and an encrypted related collection.</summary>
[DynamoDbTable(typeof(CtxIdCompositeTable), IsDefault = true)]
public partial class CtxIdCustomer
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

    [RelatedEntity("CUSTOMER#*#NOTE#*", EntityType = typeof(CtxIdNote))]
    public List<CtxIdNote> Notes { get; set; } = new();
}

/// <summary>Related child of <see cref="CtxIdCustomer"/> with an encrypted property.</summary>
[DynamoDbTable(typeof(CtxIdCompositeTable))]
public partial class CtxIdNote
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("note_text")]
    public string? Text { get; set; }
}

/// <summary>
/// Field encryptor that records every call with the <see cref="FieldEncryptionContext"/> it received.
/// Encrypt returns the plaintext, decrypt returns the bytes of "plain". No key material is involved.
/// </summary>
public sealed class RecordingFieldEncryptor : IFieldEncryptor
{
    public List<(string FieldName, FieldEncryptionContext Context)> EncryptCalls { get; } = new();

    public List<(string FieldName, FieldEncryptionContext Context)> DecryptCalls { get; } = new();

    public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
    {
        EncryptCalls.Add((fieldName, context));
        return Task.FromResult(plaintext);
    }

    public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
    {
        DecryptCalls.Add((fieldName, context));
        return Task.FromResult(System.Text.Encoding.UTF8.GetBytes("plain"));
    }

    /// <summary>The ContextId of each decrypt call, null shown as "&lt;null&gt;".</summary>
    public List<string> DecryptContextIds => DecryptCalls.Select(c => c.Context.ContextId ?? "<null>").ToList();

    /// <summary>The ContextId of each encrypt call, null shown as "&lt;null&gt;".</summary>
    public List<string> EncryptContextIds => EncryptCalls.Select(c => c.Context.ContextId ?? "<null>").ToList();
}
