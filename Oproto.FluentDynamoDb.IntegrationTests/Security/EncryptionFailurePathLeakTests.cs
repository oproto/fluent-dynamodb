using System.Text;
using Amazon.DynamoDBv2.Model;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace Oproto.FluentDynamoDb.IntegrationTests.Security;
/// <summary>
/// GitHub issue #349 (security), paths 1 and 4: the failures that come after the decrypt and the failure of an encrypt. No
/// string of the exception that reaches the caller (<c>Message</c>, <c>ToString()</c>, <c>Data</c>, the mapping context,
/// every inner exception, every <see cref="AggregateException"/> member) and no log call (message, exception chain) may
/// contain the value of the property.
/// </summary>
/// <remarks>
/// Path 1: a cancelled decrypt (the exception of the encryptor holds the value in its message, its <c>Data</c> and an inner
/// exception), and a property setter that throws with the assigned value (an <c>[Encrypted]</c> string, the same with an
/// <see cref="AggregateException"/>, a <c>[Sensitive]</c> string, and a <c>[Sensitive]</c> string whose setter throws a
/// <see cref="DynamoDbMappingException"/>, which the stream mapper used to let through). Both are read through
/// <c>GetItemAsync</c>, <c>Query</c>, <c>Scan</c>, a projection query and the stream mapper against DynamoDB Local, and
/// through the generated mapper and stream mapper with an in-memory fake encryptor and no table.
/// Path 4: an encryptor that fails on the write (Put, <c>ToDynamoDbAsync</c>, Update, transaction) with an exception that holds
/// the value everywhere. Every case runs under en-US and de-DE.
/// </remarks>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ExceptionRedaction")]
public class EncryptionFailurePathLeakTests : IntegrationTestBase
{
    private const string Secret = "SECRET-12/28/1990-9f3";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "9f3" };
    // The ids that the test itself generates (the table name of IntegrationTestBase and the "fp-" and "put-" keys) are random
    // hex GUIDs, and a GUID contains the marker fragment "9f3" by chance (about 0.7%). They are replaced by a fixed text before
    // the strings are searched, so that the fragment does not match them. Nothing else is excluded.
    private static readonly System.Text.RegularExpressions.Regex TestGeneratedId = new(
        @"(?:test_EncryptionFailurePathLeakTests_|fp-|put-)[0-9a-f]{32}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static readonly string[] Cultures = { "en-US", "de-DE" };
    private static readonly string[] SetterProperties = { "EncText", "EncTextAgg", "SenText", "SenTextMapping" };
    private static readonly string[] EncryptorFailures = { "Aggregate", "InvalidOperation", "Cancelled" };
    private readonly MockFieldEncryptor _encryptor = new();
    public EncryptionFailurePathLeakTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await EncryptedFailurePathTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
    }
    public override async Task DisposeAsync()
    {
        SetterFailure.ThrowOn.Value = null;
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    public static IEnumerable<object[]> CultureCases() => Cultures.Select(c => new object[] { c });
    public static IEnumerable<object[]> SetterCases() =>
        from culture in Cultures from property in SetterProperties select new object[] { culture, property };
    public static IEnumerable<object[]> WriteCases() =>
        from culture in Cultures from failure in EncryptorFailures select new object[] { culture, failure };
    // ---- path 1: a cancelled decrypt ----------------------------------------------------------------------------------
    // Proves: GetItemAsync of an item whose decrypt is cancelled leaks nothing, and the caller can still see a cancellation.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task GetItem_CancelledDecrypt_ChainHasNoPlaintext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync();
        var logger = new TestLogger();
        var reader = ReaderTable(new CancellingFieldEncryptor(), logger);
        await AssertCancelledAsync(() => reader.EncryptedSetterLeakItems.Get(pk).GetItemAsync(), logger, culture);
    }
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task Query_CancelledDecrypt_ChainHasNoPlaintext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync();
        var logger = new TestLogger();
        var reader = ReaderTable(new CancellingFieldEncryptor(), logger);
        await AssertCancelledAsync(() => reader.EncryptedSetterLeakItems.Query(x => x.Pk == pk).ToListAsync(), logger, culture);
    }
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task Scan_CancelledDecrypt_ChainHasNoPlaintext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync();
        var logger = new TestLogger();
        var reader = ReaderTable(new CancellingFieldEncryptor(), logger);
        await AssertCancelledAsync(
            () => reader.EncryptedSetterLeakItems.Scan().WithFilter(x => x.Pk == pk).ToListAsync(), logger, culture);
    }
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task Projection_CancelledDecrypt_ChainHasNoPlaintext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync();
        var logger = new TestLogger();
        var reader = ReaderTable(new CancellingFieldEncryptor(), logger);
        await AssertCancelledAsync(
            () => reader.EncryptedSetterLeakItems.Query(x => x.Pk == pk)
                .ToListAsync<EncryptedSetterLeakItem, EncryptedSetterLeakView>(),
            logger, culture);
    }
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task StreamMapper_CancelledDecrypt_ChainHasNoPlaintext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var image = ToStreamImage(await StoredItemAsync(await StoreAsync()));
        await AssertCancelledAsync(
            () => EncryptedSetterLeakItem.FromDynamoDbStreamAsync(image, new CancellingFieldEncryptor()), null, culture);
    }
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task Mapper_WithFakeEncryptor_CancelledDecrypt_ChainHasNoPlaintext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        await AssertCancelledAsync(
            () => EncryptedSetterLeakItem.FromDynamoDbAsync<EncryptedSetterLeakItem>(
                FakeItem(), blobProvider: null, fieldEncryptor: new CancellingFieldEncryptor(), options: options),
            logger, culture);
    }
    // ---- path 1: a property setter that throws ------------------------------------------------------------------------
    // Proves: GetItemAsync, whose property setter throws with the assigned value, leaks nothing.
    [Theory]
    [MemberData(nameof(SetterCases))]
    public async Task GetItem_ThrowingSetter_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(senValue: Secret);
        var logger = new TestLogger();
        var reader = ReaderTable(new FixedPlaintextFieldEncryptor(Secret), logger);
        await AssertSetterFailureAsync(() => reader.EncryptedSetterLeakItems.Get(pk).GetItemAsync(), logger, property, culture);
    }
    [Theory]
    [MemberData(nameof(SetterCases))]
    public async Task Query_ThrowingSetter_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(senValue: Secret);
        var logger = new TestLogger();
        var reader = ReaderTable(new FixedPlaintextFieldEncryptor(Secret), logger);
        await AssertSetterFailureAsync(
            () => reader.EncryptedSetterLeakItems.Query(x => x.Pk == pk).ToListAsync(), logger, property, culture);
    }
    [Theory]
    [MemberData(nameof(SetterCases))]
    public async Task Projection_ThrowingSetter_ChainHasNoPlaintext(string culture, string property)
    {
        if (property is not ("EncText" or "SenText"))
        {
            return; // the projection has these two properties only
        }
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(senValue: Secret);
        var logger = new TestLogger();
        var reader = ReaderTable(new FixedPlaintextFieldEncryptor(Secret), logger);
        await AssertSetterFailureAsync(
            () => reader.EncryptedSetterLeakItems.Query(x => x.Pk == pk)
                .ToListAsync<EncryptedSetterLeakItem, EncryptedSetterLeakView>(),
            logger, property, culture);
    }
    [Theory]
    [MemberData(nameof(SetterCases))]
    public async Task StreamMapper_ThrowingSetter_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var image = ToStreamImage(await StoredItemAsync(await StoreAsync(senValue: Secret)));
        await AssertSetterFailureAsync(
            () => EncryptedSetterLeakItem.FromDynamoDbStreamAsync(image, new FixedPlaintextFieldEncryptor(Secret)),
            null, property, culture);
    }
    [Theory]
    [MemberData(nameof(SetterCases))]
    public async Task Mapper_WithFakeEncryptor_ThrowingSetter_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        await AssertSetterFailureAsync(
            () => EncryptedSetterLeakItem.FromDynamoDbAsync<EncryptedSetterLeakItem>(
                FakeItem(senValue: Secret), blobProvider: null, fieldEncryptor: new FixedPlaintextFieldEncryptor(Secret), options: options),
            logger, property, culture);
    }
    // ---- path 4: a failed encrypt -------------------------------------------------------------------------------------
    // Proves: Put with an encryptor that fails on the write leaks nothing, and the failure names the property and the type.
    [Theory]
    [MemberData(nameof(WriteCases))]
    public async Task Put_EncryptorFailure_ChainHasNoPlaintext(string culture, string failure)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var table = ReaderTable(new FailingEncryptEncryptor(failure), logger);
        var caught = await AssertNoPlaintextAsync(
            () => table.EncryptedSetterLeakItems.Put(NewItem("put-" + Guid.NewGuid().ToString("N"))).PutAsync(), logger, culture, "Put");
        AssertWriteFailureShape(caught, failure);
    }
    // Proves: the generated ToDynamoDbAsync leaks nothing when the encryptor fails.
    [Theory]
    [MemberData(nameof(WriteCases))]
    public async Task ToDynamoDbAsync_EncryptorFailure_ChainHasNoPlaintext(string culture, string failure)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var caught = await AssertNoPlaintextAsync(
            () => EncryptedSetterLeakItem.ToDynamoDbAsync<EncryptedSetterLeakItem>(
                NewItem("todb"), blobProvider: null, fieldEncryptor: new FailingEncryptEncryptor(failure), options: options),
            logger, culture, "ToDynamoDbAsync");
        AssertWriteFailureShape(caught, failure);
    }
    // Proves: an Update that encrypts a value with an encryptor that fails leaks nothing, whatever the encryptor throws
    // (the InvalidOperationException used to bypass the wrapper), and the message does not carry the message of the encryptor.
    [Theory]
    [MemberData(nameof(WriteCases))]
    public async Task Update_EncryptorFailure_ChainHasNoPlaintext(string culture, string failure)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var table = ReaderTable(new FailingEncryptEncryptor(failure), logger);
        var caught = await AssertNoPlaintextAsync(
            () => table.EncryptedSetterLeakItems.Update("update-pk")
                .Set(x => new EncryptedSetterLeakItemUpdateModel { EncWrite = Secret })
                .UpdateAsync(),
            logger, culture, "Update");
        // The terminal wraps the failure of the builder in a DynamoDbMappingException, so the FieldEncryptionException is in the chain
        var encryption = ChainOf(caught).OfType<FieldEncryptionException>().FirstOrDefault();
        encryption.Should().NotBeNull("a failed encrypt is a FieldEncryptionException");
        encryption!.Message.Should().Contain("EncWrite").And.Contain(FailureTypeName(failure));
        encryption.InnerException.Should().BeNull();
        encryption.Data.Count.Should().Be(0);
    }
    // Proves: the same update inside a transaction (which rewraps the message of the update builder) leaks nothing.
    [Theory]
    [MemberData(nameof(WriteCases))]
    public async Task Transaction_UpdateEncryptorFailure_ChainHasNoPlaintext(string culture, string failure)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var table = ReaderTable(new FailingEncryptEncryptor(failure), logger);
        await AssertNoPlaintextAsync(
            () => DynamoDbTransactions.Write
                .Add(table.EncryptedSetterLeakItems.Update("update-pk").Set(x => new EncryptedSetterLeakItemUpdateModel { EncWrite = Secret }))
                .ExecuteAsync(),
            logger, culture, "Transaction update");
    }
    // Proves: a Put inside a transaction (deferred serialization) leaks nothing when the encryptor fails.
    [Theory]
    [MemberData(nameof(WriteCases))]
    public async Task Transaction_PutEncryptorFailure_ChainHasNoPlaintext(string culture, string failure)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var table = ReaderTable(new FailingEncryptEncryptor(failure), logger);
        var caught = await AssertNoPlaintextAsync(
            () => DynamoDbTransactions.Write.Add(table.EncryptedSetterLeakItems.Put(NewItem("tx-put"))).ExecuteAsync(),
            logger, culture, "Transaction put");
        AssertWriteFailureShape(caught, failure);
    }
    // ---- helpers ------------------------------------------------------------------------------------------------------
    private static string FailureTypeName(string failure) => failure switch
    {
        "Aggregate" => nameof(AggregateException),
        "InvalidOperation" => nameof(InvalidOperationException),
        _ => nameof(OperationCanceledException),
    };
    // The write failure is a FieldEncryptionException that names the property and the type of the cause, and has no cause;
    // a cancellation stays a cancellation.
    private static void AssertWriteFailureShape(Exception caught, string failure)
    {
        var chain = ChainOf(caught).ToList();
        if (failure == "Cancelled")
        {
            chain.Should().Contain(e => e is OperationCanceledException, "a cancellation stays a cancellation");
            return;
        }
        var encryption = chain.OfType<FieldEncryptionException>().FirstOrDefault();
        encryption.Should().NotBeNull("a failed encrypt is a FieldEncryptionException");
        encryption!.Message.Should().StartWith("Encryption of 'Enc").And.Contain($"failed ({FailureTypeName(failure)})");
        encryption.InnerException.Should().BeNull();
        encryption.Data.Count.Should().Be(0);
    }
    private static EncryptedSetterLeakItem NewItem(string pk) => new()
    {
        Pk = pk,
        EncText = "text",
        EncTextAgg = "agg",
        SenText = "sen",
        SenTextMapping = "map",
        EncWrite = Secret,
    };
    // Stores an item through the real write path: every encrypted property holds a value, the [Sensitive] ones hold senValue.
    private async Task<string> StoreAsync(string senValue = "plain")
    {
        var pk = $"fp-{Guid.NewGuid():N}";
        var writer = ReaderTable(_encryptor, logger: null);
        await writer.EncryptedSetterLeakItems.Put(new EncryptedSetterLeakItem
        {
            Pk = pk, EncText = "a", EncTextAgg = "b", SenText = senValue, SenTextMapping = senValue, EncWrite = "w",
        }).PutAsync();
        return pk;
    }
    private async Task<Dictionary<string, AttributeValue>> StoredItemAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = pk } })).Item;
    private EncryptedFailurePathTable ReaderTable(IFieldEncryptor encryptor, TestLogger? logger)
    {
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
        if (logger != null)
        {
            options = options.WithLogger(logger);
        }
        return new EncryptedFailurePathTable(DynamoDb, TableName, options);
    }
    // The item the mapper reads without a table: ciphertext in the encrypted attributes (the fake encryptor ignores it).
    private static Dictionary<string, AttributeValue> FakeItem(string senValue = "plain")
    {
        AttributeValue Cipher() => new() { B = new MemoryStream(new byte[] { 1, 2, 3 }) };
        return new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "fake" },
            ["enc_text"] = Cipher(),
            ["enc_text_agg"] = Cipher(),
            ["sen_text"] = new AttributeValue { S = senValue },
            ["sen_text_mapping"] = new AttributeValue { S = senValue },
            ["enc_write"] = Cipher(),
        };
    }
    private static Dictionary<string, DynamoDBEvent.AttributeValue> ToStreamImage(Dictionary<string, AttributeValue> item) =>
        item.ToDictionary(kvp => kvp.Key, kvp => new DynamoDBEvent.AttributeValue
        {
            S = kvp.Value.S,
            N = kvp.Value.N,
            B = kvp.Value.B != null ? new MemoryStream(kvp.Value.B.ToArray()) : null,
        });
    private async Task AssertCancelledAsync(Func<Task> read, TestLogger? logger, string culture)
    {
        var caught = await AssertNoPlaintextAsync(read, logger, culture, "a cancelled decrypt");
        ChainOf(caught).Should().Contain(e => e is OperationCanceledException, "the caller can still see that the decrypt was cancelled");
    }
    private async Task AssertSetterFailureAsync(Func<Task> read, TestLogger? logger, string property, string culture)
    {
        SetterFailure.ThrowOn.Value = property;
        try
        {
            await AssertNoPlaintextAsync(read, logger, culture, $"the setter of '{property}' throws");
        }
        finally
        {
            SetterFailure.ThrowOn.Value = null;
        }
    }
    // Runs the call, requires that it fails, and requires that no string of the exception chain and no log call holds the text.
    private static async Task<Exception> AssertNoPlaintextAsync(Func<Task> call, TestLogger? logger, string culture, string what)
    {
        Exception? caught = null;
        try
        {
            await call();
        }
        catch (Exception ex)
        {
            caught = ex;
        }
        caught.Should().NotBeNull($"the call must fail ({what}, culture {culture})");
        var strings = ChainStrings(caught!).ToList();
        foreach (var entry in logger?.LogEntries ?? Array.Empty<TestLogger.LogEntry>())
        {
            strings.Add(($"log {entry.EventId} message", entry.Message));
            if (entry.Exception != null)
            {
                strings.AddRange(ChainStrings(entry.Exception).Select(s => ($"log {entry.EventId} exception: {s.Where}", s.Text)));
            }
        }
        var leaks = strings
            .Where(entry =>
            {
                var text = TestGeneratedId.Replace(entry.Text, "<test-generated-id>");
                return Markers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase));
            })
            .Select(entry => $"{entry.Where}: {Shorten(entry.Text)}")
            .ToList();
        leaks.Should().BeEmpty(
            $"no string of the exception chain or of a log call may contain the value ({what}, {culture}), but the chain was: " +
            string.Join(" | ", ChainStrings(caught!).Where(e => e.Where.EndsWith(".Message")).Select(e => $"{e.Where}: {Shorten(e.Text)}")));
        return caught!;
    }
    private static IEnumerable<Exception> ChainOf(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Exception>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var ex = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ex;
            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions) pending.Push(inner);
            }
            if (ex.InnerException != null) pending.Push(ex.InnerException);
        }
    }
    private static string Shorten(string text) => text.Length <= 400 ? text : text[..400] + "...";
    // Every string the exception chain can hold: message, ToString(), Data, Source, HelpLink, the mapping context and the
    // raw item of a mapping exception, then the same for every inner exception and every member of an AggregateException.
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
            if (ex.Source != null) yield return ($"{path}.Source", ex.Source);
            if (ex.HelpLink != null) yield return ($"{path}.HelpLink", ex.HelpLink);
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
            {
                yield return ($"{path}.Data[{entry.Key}]", $"{entry.Key}={entry.Value}");
            }
            if (ex is DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                {
                    yield return ($"{path}.Context[{kvp.Key}]", $"{kvp.Key}={kvp.Value}");
                }
                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, AttributeValue>())
                {
                    var stored = kvp.Value.B != null
                        ? Encoding.UTF8.GetString(kvp.Value.B.ToArray())
                        : kvp.Value.S ?? kvp.Value.N ?? string.Empty;
                    yield return ($"{path}.DynamoDbItem[{kvp.Key}]", stored);
                }
            }
            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Push(($"{path}.InnerExceptions[{inner.GetType().Name}]", inner));
                }
            }
            if (ex.InnerException != null)
            {
                pending.Push(($"{path}.InnerException[{ex.InnerException.GetType().Name}]", ex.InnerException));
            }
        }
    }
    /// <summary>An encryptor whose decrypt is cancelled with an exception that holds the value everywhere.</summary>
    private sealed class CancellingFieldEncryptor : IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(plaintext);
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default)
        {
            using var source = new CancellationTokenSource();
            source.Cancel();
            var cancelled = new OperationCanceledException($"cancelled while decrypting {Secret}", new InvalidOperationException($"inner {Secret}"), source.Token);
            cancelled.Data["plaintext"] = Secret;
            throw cancelled;
        }
    }
    /// <summary>An encryptor whose encrypt fails with an exception that holds the value in its message, Data and inner exceptions.</summary>
    private sealed class FailingEncryptEncryptor : IFieldEncryptor
    {
        private readonly string _failure;
        public FailingEncryptEncryptor(string failure) => _failure = failure;
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default)
        {
            Exception failure;
            switch (_failure)
            {
                case "Aggregate":
                    failure = new AggregateException($"encrypting {Secret}", new InvalidOperationException($"inner {Secret}"));
                    break;
                case "InvalidOperation":
                    failure = new InvalidOperationException($"encrypting {Secret}", new ArgumentException($"inner {Secret}"));
                    break;
                default:
                    using (var source = new CancellationTokenSource())
                    {
                        source.Cancel();
                        failure = new OperationCanceledException($"cancelled encrypting {Secret}", new InvalidOperationException($"inner {Secret}"), source.Token);
                    }
                    break;
            }
            failure.Data["plaintext"] = Secret;
            throw failure;
        }
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(ciphertext);
    }
    /// <summary>An in-memory fake that decrypts every ciphertext to the same text.</summary>
    private sealed class FixedPlaintextFieldEncryptor : IFieldEncryptor
    {
        private readonly byte[] _plaintext;
        public FixedPlaintextFieldEncryptor(string plaintext) => _plaintext = Encoding.UTF8.GetBytes(plaintext);
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(plaintext);
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult((byte[])_plaintext.Clone());
    }
}
