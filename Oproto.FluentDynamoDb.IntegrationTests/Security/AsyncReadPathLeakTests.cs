using System.Text;
using Amazon.DynamoDBv2.Model;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Streams.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.Security;

/// <summary>
/// Issue #306 (async read paths): no string of the exception chain of the async read paths (batch get,
/// transaction get, PartiQL SELECT, the Process&lt;T&gt;() stream pipeline) may contain the decrypted value (held by
/// the encryptor's exception) or the stored value of a <c>[Sensitive]</c> property.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ExceptionRedaction")]
public class AsyncReadPathLeakTests : IntegrationTestBase
{
    // The marker cannot match an id that the test generates: the table name of IntegrationTestBase and the "pr-" keys are
    // lowercase hex GUIDs (0-9, a-f), and every marker holds a character outside that set ('S', 'R', 'T', '-' or '/'), so no
    // GUID, and no fragment of one, contains a marker (EncryptionFailurePathLeakTests had a random "9f3" false positive,
    // because it also searched for that GUID-compatible fragment). No scrubbing of the searched strings is needed.
    private const string Secret = "SECRET-12/28/1990-QX7";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990" };

    public AsyncReadPathLeakTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await EncryptedFailurePathTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private async Task<string> StoreAsync()
    {
        var pk = $"pr-{Guid.NewGuid():N}";
        var writer = new EncryptedFailurePathTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(new MockFieldEncryptor()));
        await writer.EncryptedSetterLeakItems.Put(new EncryptedSetterLeakItem
        {
            Pk = pk, EncText = "a", EncTextAgg = "b", SenText = Secret, SenTextMapping = Secret, EncWrite = "w",
        }).PutAsync();
        return pk;
    }

    private EncryptedFailurePathTable Reader(IFieldEncryptor encryptor) =>
        new(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));

    public static IEnumerable<object[]> Failures() => new[] { new object[] { "Cancelled" }, new object[] { "Invalid" } };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task BatchGet_ExecuteAndMapAsync(string failure)
    {
        var pk = await StoreAsync();
        var table = Reader(new FailingDecryptEncryptor(failure));
        await AssertNoPlaintextAsync(() => DynamoDbBatch.Get.Add(table.EncryptedSetterLeakItems.Get(pk)).ExecuteAndMapAsync<EncryptedSetterLeakItem>());
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task BatchGet_ResponseGetItemAsync(string failure)
    {
        var pk = await StoreAsync();
        var table = Reader(new FailingDecryptEncryptor(failure));
        var response = await DynamoDbBatch.Get.Add(table.EncryptedSetterLeakItems.Get(pk)).ExecuteAsync();
        await AssertNoPlaintextAsync(() => response.GetItemAsync<EncryptedSetterLeakItem>(0));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task TransactionGet_ExecuteAndMapAsync(string failure)
    {
        var pk = await StoreAsync();
        var table = Reader(new FailingDecryptEncryptor(failure));
        await AssertNoPlaintextAsync(() => DynamoDbTransactions.Get.Add(table.EncryptedSetterLeakItems.Get(pk)).ExecuteAndMapAsync<EncryptedSetterLeakItem>());
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task TransactionGet_ResponseGetItemAsync(string failure)
    {
        var pk = await StoreAsync();
        var table = Reader(new FailingDecryptEncryptor(failure));
        var response = await DynamoDbTransactions.Get.Add(table.EncryptedSetterLeakItems.Get(pk)).ExecuteAsync();
        await AssertNoPlaintextAsync(() => response.GetItemAsync<EncryptedSetterLeakItem>(0));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task PartiQL_ToListAsync(string failure)
    {
        var pk = await StoreAsync();
        var table = Reader(new FailingDecryptEncryptor(failure));
        await AssertNoPlaintextAsync(() => table.ExecutePartiQL<EncryptedSetterLeakItem>(
            $"SELECT * FROM \"{TableName}\" WHERE pk = {{0}}", pk).ToListAsync());
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task StreamPipeline_Process(string failure)
    {
        var pk = await StoreAsync();
        var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
        var image = stored.ToDictionary(kvp => kvp.Key, kvp => new DynamoDBEvent.AttributeValue
        {
            S = kvp.Value.S, N = kvp.Value.N, B = kvp.Value.B != null ? new MemoryStream(kvp.Value.B.ToArray()) : null,
        });
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord { NewImage = image, Keys = image.Where(k => k.Key == "pk").ToDictionary(k => k.Key, k => k.Value) },
        };
        await AssertNoPlaintextAsync(() => record.Process<EncryptedSetterLeakItem>()
            .WithFieldEncryptor(new FailingDecryptEncryptor(failure))
            .OnInsert((_, _) => Task.CompletedTask).ProcessAsync());
    }

    // A property setter throws after a successful decrypt; the item holds a [Sensitive] value that is the marker.
    [Fact]
    public async Task BatchGet_ResponseGetItemAsync_SetterFailure_DoesNotCarryTheSensitiveStoredValue()
    {
        var pk = await StoreAsync();
        var table = Reader(new MockFieldEncryptor());
        var response = await DynamoDbBatch.Get.Add(table.EncryptedSetterLeakItems.Get(pk)).ExecuteAsync();
        SetterFailure.ThrowOn.Value = "EncText";
        try { await AssertNoPlaintextAsync(() => response.GetItemAsync<EncryptedSetterLeakItem>(0)); }
        finally { SetterFailure.ThrowOn.Value = null; }
    }

    [Fact]
    public async Task TransactionGet_ResponseGetItemAsync_SetterFailure_DoesNotCarryTheSensitiveStoredValue()
    {
        var pk = await StoreAsync();
        var table = Reader(new MockFieldEncryptor());
        var response = await DynamoDbTransactions.Get.Add(table.EncryptedSetterLeakItems.Get(pk)).ExecuteAsync();
        SetterFailure.ThrowOn.Value = "EncText";
        try { await AssertNoPlaintextAsync(() => response.GetItemAsync<EncryptedSetterLeakItem>(0)); }
        finally { SetterFailure.ThrowOn.Value = null; }
    }

    [Fact]
    public async Task PartiQL_ToListAsync_SetterFailure_DoesNotCarryTheSensitiveStoredValue()
    {
        var pk = await StoreAsync();
        var table = Reader(new MockFieldEncryptor());
        SetterFailure.ThrowOn.Value = "EncText";
        try
        {
            await AssertNoPlaintextAsync(() => table.ExecutePartiQL<EncryptedSetterLeakItem>(
                $"SELECT * FROM \"{TableName}\" WHERE pk = {{0}}", pk).ToListAsync());
        }
        finally { SetterFailure.ThrowOn.Value = null; }
    }

    private static async Task AssertNoPlaintextAsync(Func<Task> call)
    {
        Exception? caught = null;
        try { await call(); }
        catch (Exception ex) { caught = ex; }
        caught.Should().NotBeNull("the decrypt fails");
        var leaks = ChainStrings(caught!)
            .Where(e => Markers.Any(m => e.Text.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(e => $"{e.Where}: {(e.Text.Length <= 300 ? e.Text : e.Text[..300] + "...")}")
            .ToList();
        leaks.Should().BeEmpty("no string of the exception chain may hold the value");
    }

    private static IEnumerable<(string Where, string Text)> ChainStrings(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(string Path, Exception Ex)>();
        pending.Push((root.GetType().Name, root));
        while (pending.Count > 0)
        {
            var (path, ex) = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ($"{path}.Message", ex.Message);
            yield return ($"{path}.ToString()", ex.ToString());
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
                yield return ($"{path}.Data[{entry.Key}]", $"{entry.Key}={entry.Value}");
            if (ex is DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                    yield return ($"{path}.Context[{kvp.Key}]", $"{kvp.Key}={kvp.Value}");
                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, AttributeValue>())
                {
                    var stored = kvp.Value.B != null ? Encoding.UTF8.GetString(kvp.Value.B.ToArray()) : kvp.Value.S ?? kvp.Value.N ?? string.Empty;
                    yield return ($"{path}.DynamoDbItem[{kvp.Key}]", stored);
                }
            }
            if (ex is AggregateException aggregate)
                foreach (var inner in aggregate.InnerExceptions)
                    pending.Push(($"{path}.InnerExceptions[{inner.GetType().Name}]", inner));
            if (ex.InnerException != null)
                pending.Push(($"{path}.InnerException[{ex.InnerException.GetType().Name}]", ex.InnerException));
        }
    }

    private sealed class FailingDecryptEncryptor : IFieldEncryptor
    {
        private readonly string _failure;
        public FailingDecryptEncryptor(string failure) => _failure = failure;

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(plaintext);

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default)
        {
            Exception failure;
            if (_failure == "Cancelled")
            {
                using var source = new CancellationTokenSource();
                source.Cancel();
                failure = new OperationCanceledException($"cancelled while decrypting {Secret}", new InvalidOperationException($"inner {Secret}"), source.Token);
            }
            else
            {
                failure = new InvalidOperationException($"cannot decrypt {Secret}", new ArgumentException($"inner {Secret}"));
            }
            failure.Data["plaintext"] = Secret;
            throw failure;
        }
    }
}
