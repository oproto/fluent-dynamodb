using System.Reflection;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.BlindIndex;
/// <summary>
/// Compile-time validation of the blind index API of the algorithm core (docs/reference/BlindIndexSpecification.md and
/// docs/core-features/encryption-guide.md): the hashers, the algorithm, the exception and the options registration.
/// </summary>
public class BlindIndexApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task AllBlindIndexAlgorithmPatterns_ShouldCompile()
    {
        var masterKey = new byte[32];
        // === Hashers (profile L: HKDF-SHA-256 from a master key per key version) ===
        // Master keys held in memory, one per key version
        IBlindIndexHasher hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey, [2] = new byte[32] });
        // Tenant required: an operation without a tenant id fails
        hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }, requireContextId: true);
        // Master keys fetched on use, for example from a key store
        hasher = new LocalBlindIndexHasher((keyVersion, ct) => Task.FromResult(masterKey), new[] { 1, 2 });
        IReadOnlyList<int> keyVersions = hasher.KeyVersions;
        byte[] mac = await hasher.ComputeMacAsync(new byte[] { 1, 2, 3 }, 1, "tenant-a", CancellationToken.None);
        // === The algorithm ===
        // Normalizers are named rules
        string? normalized = BlindIndexAlgorithm.Normalize(" Alice@Example.COM ", BlindIndexNormalization.Email);
        foreach (var normalization in new[]
                 {
                     BlindIndexNormalization.None, BlindIndexNormalization.Trim, BlindIndexNormalization.AsciiLowercase,
                     BlindIndexNormalization.Email, BlindIndexNormalization.DigitsOnly
                 })
        {
            _ = BlindIndexAlgorithm.Normalize("123-45-6789", normalization);
        }
        // The HMAC message: domain, tenant, index attribute name, normalized value
        byte[] message = BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", "123456789");
        // Lowercase hex of the tag, truncated to 8 to 256 bits
        string text = BlindIndexAlgorithm.FormatStoredValue(mac, 256);
        // The stored text of a value; null when there is no index (null, or empty after normalization)
        string? stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, "123-45-6789", CancellationToken.None);
        stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 64, 2, "123456789");
        // === Failures are sanitized ===
        try
        {
            await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123456789");
        }
        catch (BlindIndexException ex)
        {
            _ = ex.Message;
        }
        // === Options: the default provider and named providers ===
        var options = new FluentDynamoDbOptions()
            .WithBlindIndex(hasher)
            .WithBlindIndex("local", new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }));
        IBlindIndexHasher? defaultHasher = options.BlindIndexHasher;
        IBlindIndexHasher? named = options.GetBlindIndexHasher("local");
        IBlindIndexHasher? fromNull = options.GetBlindIndexHasher(null);
        // A null hasher clears the default provider
        options = options.WithBlindIndex((IBlindIndexHasher?)null);
    }
    [Fact(Skip = "API Surface Validation")]
    public void BlindIndexAttributePatterns_ShouldCompile()
    {
        // === The attribute (the generated mapper writes each index from its source) ===
        // Every named property: Source (nameof), KeyVersion (default 1), Provider (default null), Normalization, Bits (default 256)
        var attribute = new BlindIndexAttribute
        {
            Source = nameof(BlindIndexEmployee.Ssn),
            KeyVersion = 2,
            Provider = "local",
            Normalization = BlindIndexNormalization.Email,
            Bits = 64
        };
        string? source = attribute.Source;
        int keyVersion = attribute.KeyVersion;
        string? provider = attribute.Provider;
        BlindIndexNormalization normalization = attribute.Normalization;
        int bits = attribute.Bits;
        // The declaration is on the compiled entity
        BlindIndexAttribute? declared = typeof(BlindIndexEmployee).GetProperty(nameof(BlindIndexEmployee.SsnIndex))!
            .GetCustomAttribute<BlindIndexAttribute>();
        // === The declaration in the metadata type (set by the generator) ===
        var metadata = new BlindIndexMetadata
        {
            Label = "ssn_idx",
            SourcePropertyName = nameof(BlindIndexEmployee.Ssn),
            KeyVersion = 1,
            ProviderName = null,
            Normalization = BlindIndexNormalization.DigitsOnly,
            Bits = 256
        };
        var property = new PropertyMetadata { BlindIndex = metadata, BoundBlindIndexes = new[] { metadata } };
        BlindIndexMetadata? index = property.BlindIndex;
        IReadOnlyList<BlindIndexMetadata>? indexes = property.BoundBlindIndexes;
    }

    [Fact(Skip = "API Surface Validation")]
    public async Task BlindIndexWritePathPatterns_ShouldCompile()
    {
        // === The generated entity gives the un-normalized source text of each index (for the re-check of a search) ===
        Oproto.FluentDynamoDb.Entities.IBlindIndexSource source = new BlindIndexEmployee { Ssn = "123-45-6789" };
        string? text = source.GetBlindIndexSourceText("ssn_idx");

        // === The metadata of the generated entity ===
        PropertyMetadata ssnIndex = BlindIndexEmployee.GetEntityMetadata().Properties.Single(p => p.PropertyName == nameof(BlindIndexEmployee.SsnIndex));
        BlindIndexMetadata? declaration = ssnIndex.BlindIndex;

        // === The helper that generated code calls (not an API to call directly: it hides from IntelliSense) ===
        var options = new FluentDynamoDbOptions().WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = new byte[32] }));
        string? stored = await BlindIndexWriteSupport.ComputeStoredValueAsync(
            options, "ssn_idx", null, 1, BlindIndexNormalization.None, 256, "123-45-6789", CancellationToken.None);
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task BlindIndexSearchPatterns_ShouldCompile()
    {
        // === A search by the source or by the index property, in a filter of an entity builder ===
        Amazon.DynamoDBv2.IAmazonDynamoDB client = null!;
        var options = new FluentDynamoDbOptions();
        var bySource = new Oproto.FluentDynamoDb.Requests.QueryRequestBuilder<BlindIndexEmployee>(client, options)
            .ForTable("employees").Where(x => x.Pk == "e1").WithFilter(x => x.Ssn == "123-45-6789");
        var byIndex = new Oproto.FluentDynamoDb.Requests.ScanRequestBuilder<BlindIndexEmployee>(client, options)
            .ForTable("employees").WithFilter(x => x.SsnIndex == "123-45-6789");
        // === The terminals that answer it: the entity, and a projection that lists the source ===
        List<BlindIndexEmployee> entities = await Oproto.FluentDynamoDb.Requests.Extensions.EntityExecuteAsyncExtensions.ToListAsync(bySource);
        List<BlindIndexEmployee> scanned = await Oproto.FluentDynamoDb.Requests.Extensions.EntityExecuteAsyncExtensions.ToListAsync(byIndex);
        List<BlindIndexEmployeeSummary> summaries = await Oproto.FluentDynamoDb.Requests.Extensions.ProjectionExtensions
            .ToListAsync<BlindIndexEmployee, BlindIndexEmployeeSummary>(bySource);
        // A builder typed on the projection searches by the source
        var onProjection = new Oproto.FluentDynamoDb.Requests.QueryRequestBuilder<BlindIndexEmployeeSummary>(client, options)
            .ForTable("employees").UsingIndex("ssn-index").Where(x => x.Ssn == "123-45-6789");
        List<BlindIndexEmployeeSummary> projected = await Oproto.FluentDynamoDb.Requests.Extensions.ProjectionExtensions.ToListAsync(onProjection);
        // The projection lists the source, which is what the re-check reads
        bool listsTheSource = BlindIndexEmployeeSummary.ProjectedAttributeNames.Contains("ssn");
    }
}
