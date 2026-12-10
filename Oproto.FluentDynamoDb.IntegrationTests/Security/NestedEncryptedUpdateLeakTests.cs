using System.Text;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace Oproto.FluentDynamoDb.IntegrationTests.Security;
/// <summary>
/// GitHub issue #392 (security): an <c>[Encrypted]</c> member of a nested <c>[DynamoDbMap]</c> type is not supported. A Put and a
/// read of such a map fail (the generated nested mapper has only the async form, and the parent entity calls the sync form),
/// and an update that assigned a value to such a member stored the value in clear text, because only the properties of the
/// entity are marked for encryption. The assignment is now rejected before any value is captured. Every path is checked for
/// the stored item (raw read against DynamoDB Local), the exception chain and the log: Put, update, a top-level property
/// (control), a nested member, a member of a nested member, the elements of a list of nested entities, a read, and an
/// encryptor that is missing, healthy, failing or cancelled. Every case runs under en-US and de-DE.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ExceptionRedaction")]
public class NestedEncryptedUpdateLeakTests : IntegrationTestBase
{
    // "NSECRET-qq7/31" holds characters outside 0-9a-f, so the table name and the keys (hex GUIDs) cannot contain a marker by chance
    private const string Secret = "NSECRET-qq7/31";
    private static readonly string[] Markers = { Secret, "NSECRET-", "qq7", "/31" };
    private static readonly string[] Cultures = { "en-US", "de-DE" };
    private static readonly string[] Encryptors = { "None", "Healthy", "Failing", "Cancelled" };
    private static readonly string[] RejectedUpdates =
    {
        "Nested", "NestedLiteral", "NestedOfNested", "MixedWithPlainSibling", "ConditionalAssignment", "Transaction",
    };
    private const string SeedPk = "seed-1";
    public NestedEncryptedUpdateLeakTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await NestedEncTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    public static IEnumerable<object[]> CultureCases() => Cultures.Select(c => new object[] { c });
    public static IEnumerable<object[]> RejectedUpdateCases() =>
        from culture in Cultures from encryptor in Encryptors from update in RejectedUpdates
        select new object[] { culture, encryptor, update };
    public static IEnumerable<object[]> PutCases() =>
        from culture in Cultures from encryptor in Encryptors from put in new[] { "Nested", "NestedOfNested", "List", "NestedWithoutValue" }
        select new object[] { culture, encryptor, put };
    // ---- control: a top-level [Encrypted] property -------------------------------------------------------------------------
    // Proves: a Put and an update of a top-level [Encrypted] property store ciphertext (a B attribute) that holds no marker.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task TopLevel_PutAndUpdate_StoreCiphertext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var table = Table(NewEncryptor("Healthy"), logger: null);
        await table.NestedEncItems.Put(new NestedEncItem { Pk = "top-put", TopSecret = Secret }).PutAsync();
        await table.NestedEncItems.Update("top-update").Set(x => new NestedEncItemUpdateModel { TopSecret = Secret }).UpdateAsync();
        foreach (var pk in new[] { "top-put", "top-update" })
        {
            var item = await StoredItemAsync(pk);
            item["top_secret"].B.Should().NotBeNull($"the top-level [Encrypted] property is stored as ciphertext ({pk})");
            AssertNoMarker(item, $"stored item {pk}");
        }
    }
    // Proves: with Debug logging on, an update of a top-level [Encrypted] property does not write the value to the log.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task TopLevel_Update_DebugLogHasNoPlaintext(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var table = Table(NewEncryptor("Healthy"), logger);
        await table.NestedEncItems.Update("top-log").Set(x => new NestedEncItemUpdateModel { TopSecret = Secret }).UpdateAsync();
        AssertNoMarker(logger, "log of a top-level encrypted update");
    }
    // ---- update: a nested [Encrypted] member ------------------------------------------------------------------------------
    // Proves: assigning a value to an [Encrypted] member of a nested map (or of a nested map in a nested map) in an update is
    // rejected whatever the encryptor does (none, healthy, failing, cancelled), the exception, its chain and the log hold no
    // part of the value, the encryptor is not called, and the stored item is not changed.
    [Theory]
    [MemberData(nameof(RejectedUpdateCases))]
    public async Task Update_NestedEncryptedAssignment_IsRejectedAndStoresNothing(string culture, string encryptorKind, string update)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        var before = await StoredItemAsync(SeedPk);
        var encryptor = NewEncryptor(encryptorKind);
        var logger = new TestLogger();
        var table = Table(encryptor, logger);
        var secret = Secret;
        var shouldFlag = true;
        Func<Task> act = update switch
        {
            "Nested" => () => table.NestedEncItems.Update(SeedPk)
                .Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { SecretNote = secret } }).UpdateAsync(),
            "NestedLiteral" => () => table.NestedEncItems.Update(SeedPk)
                .Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { SecretNote = "NSECRET-qq7/31" } }).UpdateAsync(),
            "NestedOfNested" => () => table.NestedEncItems.Update(SeedPk)
                .Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { Deep = new NestedEncDeepUpdateModel { DeepSecret = secret } } }).UpdateAsync(),
            "MixedWithPlainSibling" => () => table.NestedEncItems.Update(SeedPk)
                .Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { PlainNote = "changed", SecretNote = secret } }).UpdateAsync(),
            "ConditionalAssignment" => () => table.NestedEncItems.Update(SeedPk)
                .Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { SecretNote = shouldFlag ? secret : x.Meta.SecretNote.NoUpdate() } }).UpdateAsync(),
            "Transaction" => () => DynamoDbTransactions.Write
                .Add(table.NestedEncItems.Update(SeedPk).Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { SecretNote = secret } }))
                .ExecuteAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(update)),
        };
        var caught = await CatchAsync(act);
        var rejection = ChainOf(caught).OfType<UnsupportedExpressionException>().FirstOrDefault();
        rejection.Should().NotBeNull($"the assignment must be rejected with UnsupportedExpressionException, but the call threw {caught.GetType().Name}");
        rejection!.Message.Should().Contain(update == "NestedOfNested" ? "'Meta.Deep.DeepSecret'" : "'Meta.SecretNote'").And.Contain("[Encrypted]");
        rejection.InnerException.Should().BeNull();
        rejection.Data.Count.Should().Be(0);
        rejection.OriginalExpression.Should().BeNull("the expression of the lambda can hold the literal value");
        AssertNoMarker(caught, logger, $"update {update}, encryptor {encryptorKind}, {culture}");
        if (encryptor is MockFieldEncryptor mock)
        {
            mock.EncryptCalls.Should().BeEmpty("the value is rejected before it is encrypted");
        }
        var after = await StoredItemAsync(SeedPk);
        after.Keys.Should().BeEquivalentTo(before.Keys);
        ToText(after).Should().Be(ToText(before), "a rejected update does not change the stored item");
        AssertNoMarker(after, "stored item after the rejected update");
    }
    // Proves: the members of a nested map that need no encryption are still updated, and an [Encrypted] member can still be
    // removed (no value is sent) or set to null (DynamoDB NULL, no value either).
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task Update_NestedPlainMembers_RemoveAndNull_StillWork(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync(secretNoteText: "legacy");
        var table = Table(NewEncryptor("Healthy"), logger: null);
        await table.NestedEncItems.Update(SeedPk)
            .Set(x => new NestedEncItemUpdateModel
            {
                Meta = new NestedEncMetaUpdateModel
                {
                    PlainNote = "changed",
                    Deep = new NestedEncDeepUpdateModel { DeepPlain = "deep-changed" },
                },
            })
            .UpdateAsync();
        var item = await StoredItemAsync(SeedPk);
        item["meta"].M["plain_note"].S.Should().Be("changed");
        item["meta"].M["deep"].M["deep_plain"].S.Should().Be("deep-changed");
        await table.NestedEncItems.Update(SeedPk)
            .Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { SecretNote = x.Meta.SecretNote.Remove() } })
            .UpdateAsync();
        (await StoredItemAsync(SeedPk))["meta"].M.Should().NotContainKey("secret_note");
        string? nothing = null;
        await table.NestedEncItems.Update(SeedPk)
            .Set(x => new NestedEncItemUpdateModel { Meta = new NestedEncMetaUpdateModel { SecretNote = nothing } })
            .UpdateAsync();
        (await StoredItemAsync(SeedPk))["meta"].M["secret_note"].NULL.Should().BeTrue();
    }
    // ---- Put: a nested type with an [Encrypted] member --------------------------------------------------------------------
    // Proves: a Put of an entity whose nested map type has an [Encrypted] member fails (the nested mapper has no sync form),
    // stores nothing, and the failure holds no part of the value, whatever the encryptor does. This is the behavior that
    // makes the update rejection consistent. A Put with the nested property left null still works.
    [Theory]
    [MemberData(nameof(PutCases))]
    public async Task Put_NestedEncryptedMember_FailsAndStoresNothing(string culture, string encryptorKind, string put)
    {
        using var _ = new CurrentCultureScope(culture);
        var logger = new TestLogger();
        var table = Table(NewEncryptor(encryptorKind), logger);
        var item = put switch
        {
            "Nested" => new NestedEncItem { Pk = "put-1", Meta = new NestedEncMeta { SecretNote = Secret, PlainNote = "pn" } },
            "NestedOfNested" => new NestedEncItem { Pk = "put-1", Meta = new NestedEncMeta { Deep = new NestedEncDeep { DeepSecret = Secret } } },
            "List" => new NestedEncItem { Pk = "put-1", Lines = { new NestedEncLine { LineSecret = Secret } } },
            _ => new NestedEncItem { Pk = "put-1", Meta = new NestedEncMeta { PlainNote = "no secret here" } },
        };
        var caught = await CatchAsync(() => table.NestedEncItems.Put(item).PutAsync());
        ChainOf(caught).Should().Contain(e => e is DynamoDbMappingException || e is NotSupportedException);
        AssertNoMarker(caught, logger, $"Put {put}, encryptor {encryptorKind}, {culture}");
        var stored = await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = "put-1" } });
        stored.Item.Should().BeNullOrEmpty("a failed Put stores nothing");
        // the entity without the nested property is stored as before (an entity with an [Encrypted] property needs an encryptor)
        if (encryptorKind != "None")
        {
            await table.NestedEncItems.Put(new NestedEncItem { Pk = "put-ok", TopPlain = "x" }).PutAsync();
            (await StoredItemAsync("put-ok"))["top_plain"].S.Should().Be("x");
        }
    }
    // ---- update: a list of nested entities --------------------------------------------------------------------------------
    // Proves: a list of nested entities whose element type has an [Encrypted] member cannot be assigned, appended, prepended or
    // set by index in an update, whatever the encryptor does. NestedEncLine.ToString() returns the encrypted member, so the
    // element must never be converted by ToString(). Each case: UnsupportedExpressionException naming the element type, no
    // part of the value in the exception chain, the log or the stored item, the encryptor not called, the item unchanged.
    private static readonly string[] ListUpdates = { "Assign", "Append", "Prepend", "AppendRange", "PrependRange", "SetAt", "SetAtChained", "ListAppend" };
    public static IEnumerable<object[]> ListUpdateCases() =>
        from culture in Cultures from encryptor in Encryptors from update in ListUpdates
        select new object[] { culture, encryptor, update };
    [Theory]
    [MemberData(nameof(ListUpdateCases))]
    public async Task Update_ListOfNestedEntities_IsRejectedAndStoresNothing(string culture, string encryptorKind, string operation)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        var before = await StoredItemAsync(SeedPk);
        var encryptor = NewEncryptor(encryptorKind);
        var logger = new TestLogger();
        var table = Table(encryptor, logger);
        var line = new NestedEncLine { LineSecret = Secret, LinePlain = "p" };
        var update = table.NestedEncItems.Update(SeedPk);
        var caught = await CatchAsync(() => operation switch
        {
            "Assign" => update.Set(x => new NestedEncItemUpdateModel { Lines = new List<NestedEncLine> { line } }).UpdateAsync(),
            "Append" => update.Set(x => x.Lines.Append(line)).UpdateAsync(),
            "Prepend" => update.Set(x => x.Lines.Prepend(line)).UpdateAsync(),
            "AppendRange" => update.Set(x => x.Lines.AppendRange(new[] { line })).UpdateAsync(),
            "PrependRange" => update.Set(x => x.Lines.PrependRange(new[] { line })).UpdateAsync(),
            "SetAt" => update.Set(x => x.Lines.SetAt(0, line)).UpdateAsync(),
            "SetAtChained" => update.Set(x => x.Lines.SetAt(0, line).SetAt(1, line)).UpdateAsync(),
            _ => update.Set(x => x.Lines.ListAppend(line)).UpdateAsync(),
        });
        var rejection = ChainOf(caught).OfType<UnsupportedExpressionException>().FirstOrDefault();
        rejection.Should().NotBeNull($"the element must be rejected with UnsupportedExpressionException, but the call threw {caught.GetType().Name}");
        rejection!.Message.Should().Contain($"'{nameof(NestedEncLine)}'");
        rejection.InnerException.Should().BeNull();
        rejection.Data.Count.Should().Be(0);
        rejection.OriginalExpression.Should().BeNull();
        AssertNoMarker(caught, logger, $"list {operation}, encryptor {encryptorKind}, {culture}");
        if (encryptor is MockFieldEncryptor mock)
        {
            mock.EncryptCalls.Should().BeEmpty("the element is rejected before anything is encrypted");
        }
        var after = await StoredItemAsync(SeedPk);
        ToText(after).Should().Be(ToText(before), "a rejected update does not change the stored item");
        AssertNoMarker(after, $"stored item after list {operation}");
    }
    // Proves: the same rejection inside a transaction, and an update that holds no nested entity still works.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task Update_ListOfNestedEntities_InATransaction_IsRejected_AndOtherListUpdatesStillWork(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync();
        var before = await StoredItemAsync(SeedPk);
        var logger = new TestLogger();
        var table = Table(NewEncryptor("Healthy"), logger);
        var line = new NestedEncLine { LineSecret = Secret };
        var caught = await CatchAsync(() => DynamoDbTransactions.Write
            .Add(table.NestedEncItems.Update(SeedPk).Set(x => x.Lines.Append(line)))
            .ExecuteAsync());
        ChainOf(caught).OfType<UnsupportedExpressionException>().Should().NotBeEmpty();
        AssertNoMarker(caught, logger, $"list Append in a transaction, {culture}");
        ToText(await StoredItemAsync(SeedPk)).Should().Be(ToText(before));
        await table.NestedEncItems.Update(SeedPk)
            .Set(x => new NestedEncItemUpdateModel { TopPlain = "still works", Lines = x.Lines.RemoveAt(0) })
            .UpdateAsync();
        var item = await StoredItemAsync(SeedPk);
        item["top_plain"].S.Should().Be("still works");
    }
    // ---- read: an item that an earlier version stored with the value in clear text ---------------------------------------
    // Proves: reading an item whose nested map holds the clear-text value fails (the nested mapper has no sync form) without
    // the value in the exception chain or the log. The item is read raw to confirm the value is in the store.
    [Theory]
    [MemberData(nameof(CultureCases))]
    public async Task Read_ItemWithClearTextNestedMember_FailsWithoutTheValue(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await SeedAsync(secretNoteText: Secret, deepSecretText: Secret);
        var stored = await StoredItemAsync(SeedPk);
        ToText(stored).Should().Contain(Secret, "the seeded item is what an update of an earlier version stored");
        var logger = new TestLogger();
        var table = Table(NewEncryptor("Healthy"), logger);
        var get = await CatchAsync(() => table.NestedEncItems.Get(SeedPk).GetItemAsync());
        AssertNoMarker(get, logger, $"GetItem, {culture}");
        var query = await CatchAsync(() => table.NestedEncItems.Query(x => x.Pk == SeedPk).ToListAsync());
        AssertNoMarker(query, logger, $"Query, {culture}");
    }
    // ---- helpers ----------------------------------------------------------------------------------------------------------
    private NestedEncTable Table(IFieldEncryptor? encryptor, TestLogger? logger)
    {
        var options = new FluentDynamoDbOptions();
        if (encryptor != null)
        {
            options = options.WithEncryption(encryptor);
        }
        if (logger != null)
        {
            options = options.WithLogger(logger);
        }
        return new NestedEncTable(DynamoDb, TableName, options);
    }
    private static IFieldEncryptor? NewEncryptor(string kind) => kind switch
    {
        "None" => null,
        "Healthy" => new MockFieldEncryptor(),
        "Failing" => new PoisonedEncryptor(cancelled: false),
        _ => new PoisonedEncryptor(cancelled: true),
    };
    // The item that an earlier version could have stored: a nested map without ciphertext. The map has to exist for an update
    // of a path inside it. A raw write, because a Put of the entity fails.
    private async Task SeedAsync(string? secretNoteText = null, string? deepSecretText = null)
    {
        var deep = new Dictionary<string, AttributeValue> { ["deep_plain"] = new AttributeValue { S = "dp" } };
        if (deepSecretText != null)
        {
            deep["deep_secret"] = new AttributeValue { S = deepSecretText };
        }
        var meta = new Dictionary<string, AttributeValue>
        {
            ["plain_note"] = new AttributeValue { S = "orig" },
            ["deep"] = new AttributeValue { IsMSet = true, M = deep },
        };
        if (secretNoteText != null)
        {
            meta["secret_note"] = new AttributeValue { S = secretNoteText };
        }
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = SeedPk },
            ["meta"] = new AttributeValue { IsMSet = true, M = meta },
            ["lines"] = new AttributeValue { IsLSet = true, L = new List<AttributeValue> { new() { S = "seed-line" } } },
        });
    }
    private async Task<Dictionary<string, AttributeValue>> StoredItemAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = pk } })).Item;
    private static async Task<Exception> CatchAsync(Func<Task> call)
    {
        var caught = await TryCatchAsync(call);
        caught.Should().NotBeNull("the call must fail");
        return caught!;
    }
    private static async Task<Exception?> TryCatchAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
    // A stable text of an item (attribute names sorted, binary as UTF-8 text) for the equality and marker checks.
    private static string ToText(Dictionary<string, AttributeValue> item) =>
        string.Join("|", item.OrderBy(kvp => kvp.Key, StringComparer.Ordinal).Select(kvp => $"{kvp.Key}={ToText(kvp.Value)}"));
    private static string ToText(AttributeValue value)
    {
        if (value.B != null) return "B:" + Encoding.UTF8.GetString(value.B.ToArray());
        if (value.S != null) return "S:" + value.S;
        if (value.N != null) return "N:" + value.N;
        if (value.IsMSet) return "M{" + ToText(value.M) + "}";
        if (value.IsLSet) return "L[" + string.Join(",", value.L.Select(ToText)) + "]";
        if (value.SS is { Count: > 0 }) return "SS" + string.Join(",", value.SS);
        if (value.NULL == true) return "NULL";
        return "?";
    }
    private static void AssertNoMarker(Dictionary<string, AttributeValue> item, string what)
    {
        var text = ToText(item);
        Markers.Where(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)).Should().BeEmpty($"{what} must not hold the value");
    }
    private static void AssertNoMarker(TestLogger logger, string what)
    {
        var strings = new List<string>();
        foreach (var entry in logger.LogEntries)
        {
            strings.Add(entry.Message);
            if (entry.Exception != null) strings.AddRange(ChainStrings(entry.Exception).Select(s => s.Text));
        }
        Markers.Where(m => strings.Any(s => s.Contains(m, StringComparison.OrdinalIgnoreCase))).Should().BeEmpty($"{what} must not hold the value");
    }
    private static void AssertNoMarker(Exception caught, TestLogger logger, string what)
    {
        var leaks = ChainStrings(caught)
            .Where(entry => Markers.Any(m => entry.Text.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => entry.Where)
            .ToList();
        leaks.Should().BeEmpty($"no string of the exception chain may hold the value ({what})");
        AssertNoMarker(logger, what);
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
    // Every string the exception chain can hold: message, ToString(), Data, Source, HelpLink, the expression of a translation
    // exception, the mapping context and the raw item of a mapping exception, for every inner and aggregate member.
    private static IEnumerable<(string Where, string Text)> ChainStrings(Exception root)
    {
        foreach (var ex in ChainOf(root))
        {
            var path = ex.GetType().Name;
            yield return ($"{path}.Message", ex.Message);
            yield return ($"{path}.ToString()", ex.ToString());
            if (ex.Source != null) yield return ($"{path}.Source", ex.Source);
            if (ex.HelpLink != null) yield return ($"{path}.HelpLink", ex.HelpLink);
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
            {
                yield return ($"{path}.Data[{entry.Key}]", $"{entry.Key}={entry.Value}");
            }
            if (ex is ExpressionTranslationException { OriginalExpression: not null } translation)
            {
                yield return ($"{path}.OriginalExpression", translation.OriginalExpression.ToString());
            }
            if (ex is DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                {
                    yield return ($"{path}.Context[{kvp.Key}]", $"{kvp.Key}={kvp.Value}");
                }
                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, AttributeValue>())
                {
                    yield return ($"{path}.DynamoDbItem[{kvp.Key}]", ToText(kvp.Value));
                }
            }
        }
    }
    /// <summary>An encryptor that fails (or is cancelled) with an exception that holds the value in its message, Data and inner exception.</summary>
    private sealed class PoisonedEncryptor : IFieldEncryptor
    {
        private readonly bool _cancelled;
        public PoisonedEncryptor(bool cancelled) => _cancelled = cancelled;
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default)
        {
            Exception failure;
            if (_cancelled)
            {
                using var source = new CancellationTokenSource();
                source.Cancel();
                failure = new OperationCanceledException($"cancelled encrypting {Encoding.UTF8.GetString(plaintext)}", new InvalidOperationException($"inner {Secret}"), source.Token);
            }
            else
            {
                failure = new InvalidOperationException($"encrypting {Encoding.UTF8.GetString(plaintext)}", new ArgumentException($"inner {Secret}"));
            }
            failure.Data["plaintext"] = Secret;
            throw failure;
        }
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(ciphertext);
    }
}
