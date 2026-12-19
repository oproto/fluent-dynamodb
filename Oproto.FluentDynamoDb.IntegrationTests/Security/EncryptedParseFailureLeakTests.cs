using System.Reflection;
using System.Text;
using Amazon.Lambda.DynamoDBEvents;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace Oproto.FluentDynamoDb.IntegrationTests.Security;
/// <summary>
/// GitHub issue #344 (security): when the text of an <c>[Encrypted]</c> property does not parse after decryption, or the
/// stored text of a <c>[Sensitive]</c> property does not parse, no string in the exception that reaches the caller
/// (<c>Message</c>, <c>ToString()</c>, <c>Data</c>, the mapping context, every inner exception, every
/// <see cref="AggregateException"/> member) may contain that text. A logger that writes the exception chain would
/// otherwise write the plaintext of the property to the log.
/// </summary>
/// <remarks>
/// The item is stored through the real write path. An encryptor that wraps <see cref="MockFieldEncryptor"/> replaces the
/// plaintext of ONE property with <see cref="Secret"/>, which no parser accepts. The item is then read through
/// <c>GetItemAsync</c>, <c>Query</c>, <c>Scan</c>, a projection query and <c>FromDynamoDbStreamAsync</c> against
/// DynamoDB Local, and through the generated mapper and stream mapper with an in-memory fake encryptor and no table.
/// Every case runs under en-US and de-DE. The encrypted enum is covered too
/// (GitHub issue #314).
/// </remarks>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ExceptionRedaction")]
public class EncryptedParseFailureLeakTests : IntegrationTestBase
{
    /// <summary>A text that no parser of a supported property type accepts and that is easy to find in a chain.</summary>
    private const string Secret = "SECRET-12/28/1990-9f3";
    private static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "9f3" };
    private static readonly string[] Cultures = { "en-US", "de-DE" };
    private static readonly PropertyInfo[] EncryptedProperties = PropertiesWith<EncryptedAttribute>();
    private static readonly PropertyInfo[] SensitiveProperties = PropertiesWith<SensitiveAttribute>()
        .Where(p => p.GetCustomAttribute<EncryptedAttribute>() == null).ToArray();
    private readonly MockFieldEncryptor _encryptor = new();
    public EncryptedParseFailureLeakTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await EncryptedParseLeakTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    /// <summary>Every culture with the name of every <c>[Encrypted]</c> and every non-encrypted <c>[Sensitive]</c> property.</summary>
    public static IEnumerable<object[]> Cases() =>
        from culture in Cultures
        from property in EncryptedProperties.Concat(SensitiveProperties)
        select new object[] { culture, property.Name };
    // Proves: the entity declares an encrypted property of every type that is parsed from text, so a gap in the list
    // would show here and not as a silent hole in the cases below.
    [Fact]
    public void TheEntityCoversEveryEncryptedScalarType()
    {
        var types = EncryptedProperties
            .Select(p => Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType)
            .Distinct().OrderBy(t => t.Name).Select(t => t.Name).ToArray();
        types.Should().BeEquivalentTo(new[]
        {
            "Int32", "Int64", "Int16", "Decimal", "Double", "Single", "Boolean", "Guid", "DateTime", "DateTimeOffset",
            "DateOnly", "TimeOnly", "TimeSpan", "Char", nameof(EncryptedParseLeakColor),
        });
        EncryptedProperties.Count(p => Nullable.GetUnderlyingType(p.PropertyType) != null).Should().BeGreaterThan(5);
    }
    // Proves: GetItemAsync leaks nothing of the text that does not parse.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task GetItem_ParseFailure_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(property);
        var reader = ReaderTable();
        await AssertNoPlaintextAsync(() => reader.EncryptedParseLeakItems.Get(pk).GetItemAsync(), culture, property);
    }
    // Proves: Query().ToListAsync() leaks nothing of the text that does not parse.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Query_ParseFailure_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(property);
        var reader = ReaderTable();
        await AssertNoPlaintextAsync(() => reader.EncryptedParseLeakItems.Query(x => x.Pk == pk).ToListAsync(), culture, property);
    }
    // Proves: Scan().ToListAsync() (the call of the issue) leaks nothing of the text that does not parse.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Scan_ParseFailure_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(property);
        var reader = ReaderTable();
        await AssertNoPlaintextAsync(
            () => reader.EncryptedParseLeakItems.Scan().WithFilter(x => x.Pk == pk).ToListAsync(), culture, property);
    }
    // Proves: a projection read leaks nothing of the text that does not parse.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Projection_ParseFailure_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(property);
        var reader = ReaderTable();
        await AssertNoPlaintextAsync(
            () => reader.EncryptedParseLeakItems.Query(x => x.Pk == pk)
                .ToListAsync<EncryptedParseLeakItem, EncryptedParseLeakView>(),
            culture, property);
    }
    // Proves: FromDynamoDbStreamAsync of an image of the stored item leaks nothing of the text that does not parse.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task StreamMapper_ParseFailure_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var pk = await StoreAsync(property);
        var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = pk },
        })).Item;
        var image = ToStreamImage(stored);
        await AssertNoPlaintextAsync(
            () => EncryptedParseLeakItem.FromDynamoDbStreamAsync(image, _encryptor), culture, property);
    }
    // Proves: the generated mapper, with an in-memory fake encryptor and no table, leaks nothing of the text that does
    // not parse (unit level, no DynamoDB).
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Mapper_WithFakeEncryptor_ParseFailure_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var item = FakeItem(property);
        await AssertNoPlaintextAsync(
            () => EncryptedParseLeakItem.FromDynamoDbAsync<EncryptedParseLeakItem>(
                item, blobProvider: null, fieldEncryptor: new FixedPlaintextFieldEncryptor(Secret)),
            culture, property);
    }
    // Proves: the generated stream mapper, with an in-memory fake encryptor and no table, leaks nothing of the text that
    // does not parse (unit level, no DynamoDB).
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task StreamMapper_WithFakeEncryptor_ParseFailure_ChainHasNoPlaintext(string culture, string property)
    {
        using var _ = new CurrentCultureScope(culture);
        var image = ToStreamImage(FakeItem(property));
        await AssertNoPlaintextAsync(
            () => EncryptedParseLeakItem.FromDynamoDbStreamAsync(image, new FixedPlaintextFieldEncryptor(Secret)),
            culture, property);
    }
    // The exception of an encryptor can hold the decrypted text in its message, its Data and its inner exceptions. None of it
    // may reach the caller: the failure of an [Encrypted] property names the property and the type of the exception only.
    [Fact]
    public async Task GetItem_EncryptorFailure_ChainHasNoPlaintext()
    {
        var pk = await StoreValidAsync();
        var reader = ThrowingReaderTable();
        await AssertDecryptionFailureAsync(() => reader.EncryptedParseLeakItems.Get(pk).GetItemAsync());
    }
    [Fact]
    public async Task Query_EncryptorFailure_ChainHasNoPlaintext()
    {
        var pk = await StoreValidAsync();
        var reader = ThrowingReaderTable();
        await AssertDecryptionFailureAsync(() => reader.EncryptedParseLeakItems.Query(x => x.Pk == pk).ToListAsync());
    }
    [Fact]
    public async Task Scan_EncryptorFailure_ChainHasNoPlaintext()
    {
        var pk = await StoreValidAsync();
        var reader = ThrowingReaderTable();
        await AssertDecryptionFailureAsync(() => reader.EncryptedParseLeakItems.Scan().WithFilter(x => x.Pk == pk).ToListAsync());
    }
    [Fact]
    public async Task Projection_EncryptorFailure_ChainHasNoPlaintext()
    {
        var pk = await StoreValidAsync();
        var reader = ThrowingReaderTable();
        await AssertDecryptionFailureAsync(() => reader.EncryptedParseLeakItems.Query(x => x.Pk == pk)
            .ToListAsync<EncryptedParseLeakItem, EncryptedParseLeakView>());
    }
    [Fact]
    public async Task StreamMapper_EncryptorFailure_ChainHasNoPlaintext()
    {
        var pk = await StoreValidAsync();
        var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = pk },
        })).Item;
        var image = ToStreamImage(stored);
        await AssertDecryptionFailureAsync(() => EncryptedParseLeakItem.FromDynamoDbStreamAsync(image, new ThrowingFieldEncryptor()));
    }
    [Fact]
    public async Task Mapper_WithThrowingEncryptor_ChainHasNoPlaintext()
    {
        var item = FakeItem(nameof(EncryptedParseLeakItem.EncInt));
        await AssertDecryptionFailureAsync(() => EncryptedParseLeakItem.FromDynamoDbAsync<EncryptedParseLeakItem>(
            item, blobProvider: null, fieldEncryptor: new ThrowingFieldEncryptor()));
    }
    private async Task AssertDecryptionFailureAsync(Func<Task> read)
    {
        var caught = await AssertNoPlaintextAsync(read, "en-US", "an encrypted property (the encryptor throws)");
        var messages = ChainStrings(caught).Where(e => e.Where.EndsWith(".Message")).Select(e => e.Text).ToList();
        messages.Should().Contain(m => m.StartsWith("Decryption of '") && m.Contains("failed (AggregateException)"),
            "the sanitized exception names the property and the type of the exception of the encryptor");
        ChainOf(caught).Select(e => e.GetType()).Should().NotContain(typeof(AggregateException), "the exception of the encryptor is not kept");
    }
    private EncryptedParseLeakTable ThrowingReaderTable() =>
        new(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(new ThrowingFieldEncryptor()));
    // Decision, with its evidence: a property that is neither [Sensitive] nor [Encrypted] keeps the message of the BCL in the
    // inner exception. The user did not mark the value as one that must stay out of the logs, and the message is the
    // diagnostic that shows which text failed to parse (the data migration guide relies on it).
    [Fact]
    public async Task PlainProperty_ParseFailure_KeepsTheBclMessage()
    {
        var pk = $"plain-{Guid.NewGuid():N}";
        await ReaderTable().EncryptedParseLeakItems.Put(ValidItem(pk)).PutAsync();
        await DynamoDb.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = TableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = pk } },
            UpdateExpression = "SET #a = :v",
            ExpressionAttributeNames = new Dictionary<string, string> { ["#a"] = AttributeNameOf(nameof(EncryptedParseLeakItem.PlainDateOnly)) },
            ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":v"] = new AttributeValue { S = Secret } },
        });

        var act = () => ReaderTable().EncryptedParseLeakItems.Get(pk).GetItemAsync();

        var root = (await act.Should().ThrowAsync<DynamoDbMappingException>()).Which;
        var propertyFailure = ChainOf(root).OfType<DynamoDbMappingException>()
            .Single(e => e.PropertyName == nameof(EncryptedParseLeakItem.PlainDateOnly));
        propertyFailure.InnerException.Should().BeAssignableTo<FormatException>();
        propertyFailure.InnerException!.Message.Should().Contain("12/28/1990", because: "the BCL message of a property that is not sensitive is kept");
    }

    // Stores an item whose one property holds the text that does not parse. Returns the partition key.
    private async Task<string> StoreAsync(string property)
    {
        var pk = $"leak-{Guid.NewGuid():N}";
        var isEncrypted = EncryptedProperties.Any(p => p.Name == property);
        var writer = new EncryptedParseLeakTable(DynamoDb, TableName,
            new FluentDynamoDbOptions().WithEncryption(
                new PlaintextSubstitutingEncryptor(_encryptor, isEncrypted ? property : "none", Secret)));
        await writer.EncryptedParseLeakItems.Put(ValidItem(pk)).PutAsync();
        if (!isEncrypted)
        {
            await DynamoDb.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = TableName,
                Key = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = pk } },
                UpdateExpression = "SET #a = :v",
                ExpressionAttributeNames = new Dictionary<string, string> { ["#a"] = AttributeNameOf(property) },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":v"] = new AttributeValue { S = Secret } },
            });
        }
        return pk;
    }
    // Stores a valid item, with every encrypted property encrypted by the real write path.
    private async Task<string> StoreValidAsync()
    {
        var pk = $"valid-{Guid.NewGuid():N}";
        await ReaderTable().EncryptedParseLeakItems.Put(ValidItem(pk)).PutAsync();
        return pk;
    }
    private EncryptedParseLeakTable ReaderTable() =>
        new(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(_encryptor));
    // The item the mapper reads without a table: the primary key and the one attribute with the text that does not parse.
    private static Dictionary<string, AttributeValue> FakeItem(string property)
    {
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = "fake" } };
        item[AttributeNameOf(property)] = EncryptedProperties.Any(p => p.Name == property)
            ? new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) }
            : new AttributeValue { S = Secret };
        return item;
    }
    private static EncryptedParseLeakItem ValidItem(string pk) => new()
    {
        Pk = pk,
        EncInt = 42, EncIntN = 42,
        EncLong = 5_000_000_000L, EncLongN = 5_000_000_000L,
        EncShort = 7, EncShortN = 7,
        EncDecimal = 1234.5m, EncDecimalN = 1234.5m,
        EncDouble = 2.5, EncDoubleN = 2.5,
        EncFloat = 1.5f, EncFloatN = 1.5f,
        EncBool = true, EncBoolN = true,
        EncGuid = Guid.NewGuid(), EncGuidN = Guid.NewGuid(),
        EncDateTime = new DateTime(2024, 12, 28, 14, 30, 45), EncDateTimeN = new DateTime(2024, 12, 28, 14, 30, 45),
        EncDateTimeUtc = new DateTime(2024, 12, 28, 14, 30, 45, DateTimeKind.Utc),
        EncDateTimeLocal = new DateTime(2024, 12, 28, 14, 30, 45, DateTimeKind.Local),
        EncDateTimeFormat = new DateTime(2024, 12, 28, 14, 30, 45),
        EncDateTimeOffset = new DateTimeOffset(2024, 12, 28, 14, 30, 45, TimeSpan.Zero),
        EncDateTimeOffsetN = new DateTimeOffset(2024, 12, 28, 14, 30, 45, TimeSpan.Zero),
        EncDateOnly = new DateOnly(1990, 12, 28), EncDateOnlyN = new DateOnly(1990, 12, 28),
        EncDateOnlyFormat = new DateOnly(1990, 12, 28),
        EncTimeOnly = new TimeOnly(14, 30, 45), EncTimeOnlyN = new TimeOnly(14, 30, 45),
        EncTimeOnlyFormat = new TimeOnly(14, 30),
        EncTimeSpan = TimeSpan.FromMinutes(90), EncTimeSpanN = TimeSpan.FromMinutes(90),
        EncChar = 'x', EncCharN = 'x',
        EncEnum = EncryptedParseLeakColor.Green, EncEnumN = EncryptedParseLeakColor.Green,
        SenDateTime = new DateTime(2024, 12, 28, 14, 30, 45),
        SenDateTimeOffset = new DateTimeOffset(2024, 12, 28, 14, 30, 45, TimeSpan.Zero),
        SenDateOnly = new DateOnly(1990, 12, 28),
        SenTimeOnly = new TimeOnly(14, 30, 45),
        SenGuid = Guid.NewGuid(),
        SenEnum = EncryptedParseLeakColor.Green,
        SenDateTimeN = new DateTime(2024, 12, 28, 14, 30, 45),
        SenDateTimeUtc = new DateTime(2024, 12, 28, 14, 30, 45, DateTimeKind.Utc),
        SenDateTimeFormat = new DateTime(2024, 12, 28, 14, 30, 45),
        SenDateOnlyFormat = new DateOnly(1990, 12, 28),
        PlainDateOnly = new DateOnly(1990, 12, 28),
        SenIntFormat = 42,
        SenDecimalFormat = 12.5m,
    };
    private static PropertyInfo[] PropertiesWith<TAttribute>() where TAttribute : Attribute =>
        typeof(EncryptedParseLeakItem).GetProperties().Where(p => p.GetCustomAttribute<TAttribute>() != null).ToArray();
    private static string AttributeNameOf(string property) =>
        typeof(EncryptedParseLeakItem).GetProperty(property)!.GetCustomAttribute<DynamoDbAttributeAttribute>()!.AttributeName;
    private static Dictionary<string, DynamoDBEvent.AttributeValue> ToStreamImage(Dictionary<string, AttributeValue> item) =>
        item.ToDictionary(kvp => kvp.Key, kvp => new DynamoDBEvent.AttributeValue
        {
            S = kvp.Value.S,
            N = kvp.Value.N,
            B = kvp.Value.B != null ? new MemoryStream(kvp.Value.B.ToArray()) : null,
        });
    // Runs the read, requires that it fails, and requires that no string of the exception chain holds the text.
    private static async Task<Exception> AssertNoPlaintextAsync(Func<Task> read, string culture, string property)
    {
        Exception? caught = null;
        try
        {
            await read();
        }
        catch (Exception ex)
        {
            caught = ex;
        }
        var because = $"'{property}' holds a text that does not parse (culture {culture})";
        caught.Should().NotBeNull($"the read must fail: {because}");
        var leaks = ChainStrings(caught!)
            .Where(entry => Markers.Any(marker => entry.Text.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => $"{entry.Where}: {Shorten(entry.Text)}")
            .ToList();
        leaks.Should().BeEmpty(
            $"no string of the exception chain may contain the text of '{property}' ({culture}), but the chain was: " +
            string.Join(" | ", ChainStrings(caught!).Where(e => e.Where.EndsWith(".Message")).Select(e => $"{e.Where}: {Shorten(e.Text)}")));
        return caught!;
    }
    private static IEnumerable<Exception> ChainOf(Exception root)
    {
        for (var ex = root; ex != null; ex = ex.InnerException)
        {
            yield return ex;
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
    /// <summary>Encrypts the plaintext of one field as <c>substitute</c> and passes everything else through.</summary>
    private sealed class PlaintextSubstitutingEncryptor : IFieldEncryptor
    {
        private readonly IFieldEncryptor _inner;
        private readonly string _fieldName;
        private readonly string _substitute;
        public PlaintextSubstitutingEncryptor(IFieldEncryptor inner, string fieldName, string substitute)
        {
            _inner = inner;
            _fieldName = fieldName;
            _substitute = substitute;
        }
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) =>
            _inner.EncryptAsync(fieldName == _fieldName ? Encoding.UTF8.GetBytes(_substitute) : plaintext, fieldName,
                context, cancellationToken);
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) =>
            _inner.DecryptAsync(ciphertext, fieldName, context, cancellationToken);
    }
    /// <summary>
    /// An encryptor whose failure holds the decrypted text everywhere an exception can: the message, <c>Data</c>, an inner
    /// exception and an <see cref="AggregateException"/>.
    /// </summary>
    private sealed class ThrowingFieldEncryptor : IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(plaintext);
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default)
        {
            var inner = new InvalidOperationException($"inner failure with {Secret}");
            inner.Data["plaintext"] = Secret;
            var outer = new AggregateException($"decryption failed for {Secret}", inner);
            outer.Data["plaintext"] = Secret;
            throw outer;
        }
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
