using System.Collections;
using System.Reflection;
using System.Text;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

/// <summary>
/// GitHub issue #330, PR 4: what a <c>Strict</c> entity does when it writes an item. The check compares the exact <c>Kind</c> of the
/// raw value with the declared kind before the conversion of the declared kind, the <c>Format</c> and the <c>AttributeValue</c>; a
/// value that passes writes the item that the same entity writes in <c>Lenient</c>. The tests run in three process time zones and two
/// cultures (the text of a value that passes depends on the zone, the verdict does not).
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
public class StrictWriteTests
{
    // A value whose text no message may hold: the year 1987 and the fraction 987 are in none of the other test values
    private static readonly string[] MarkerParts = { "1987", "06-05", "04:03:02", "987" };
    private static DateTime Marker(DateTimeKind kind) => new(1987, 6, 5, 4, 3, 2, 987, kind);
    private static DateTime Clock(DateTimeKind kind) => StoredFormatEnvironment.ClockValue(kind.ToString());
    public static IEnumerable<object[]> Zones() => StoredFormatEnvironment.Zones.Select(z => new object[] { z });
    public static IEnumerable<object[]> ScalarProperties() => new[]
    {
        new object[] { "UtcValue", DateTimeKind.Utc }, new object[] { "LocalValue", DateTimeKind.Local }, new object[] { "WallValue", DateTimeKind.Unspecified },
        new object[] { "UtcDay", DateTimeKind.Utc }, new object[] { "UtcRound", DateTimeKind.Utc }, new object[] { "PrivateUtc", DateTimeKind.Utc },
    };
    public static IEnumerable<object[]> ScalarMatrix() =>
        from zone in StoredFormatEnvironment.Zones
        from property in ScalarProperties()
        from actual in Enum.GetValues<DateTimeKind>()
        select new object[] { zone, property[0], property[1], actual };

    private static void Set(object entity, string property, object? value) =>
        entity.GetType().GetProperty(property)!.SetValue(entity, value);

    // The same values in a Strict entity and in its Lenient twin
    private static (StrictKinds Strict, LenientKinds Lenient) Pair(Action<object>? change = null)
    {
        var strict = new StrictKinds { Pk = "p" };
        var lenient = new LenientKinds { Pk = "p" };
        foreach (var entity in new object[] { strict, lenient })
        {
            Set(entity, "UtcValue", Clock(DateTimeKind.Utc));
            Set(entity, "LocalValue", Clock(DateTimeKind.Local));
            Set(entity, "WallValue", Clock(DateTimeKind.Unspecified));
            Set(entity, "UtcDay", Clock(DateTimeKind.Utc));
            Set(entity, "UtcRound", Clock(DateTimeKind.Utc));
            Set(entity, "PrivateUtc", Clock(DateTimeKind.Utc));
            change?.Invoke(entity);
        }
        return (strict, lenient);
    }

    private static string Text(Dictionary<string, AttributeValue> item) => string.Join("\n", item.OrderBy(kvp => kvp.Key, StringComparer.Ordinal).Select(kvp => kvp.Key + "=" + Describe(kvp.Value)));
    private static string Describe(AttributeValue v) =>
        v.S ?? v.N ?? (v.L != null ? "[" + string.Join(",", v.L.Select(Describe)) + "]" : v.M != null ? "{" + string.Join(",", v.M.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + ":" + Describe(k.Value))) + "}" : "?");

    // ---- A scalar, for every Kind and every declared kind ------------------------------------------------------------------

    [ZoneTheory]
    [MemberData(nameof(ScalarMatrix))]
    public void AScalar_PassesWhenTheKindIsTheDeclaredKind_AndThrowsOtherwise(string zone, string property, DateTimeKind declared, DateTimeKind actual)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var (strict, lenient) = Pair(e => Set(e, property, Clock(actual)));
            if (declared == actual)
            {
                Text(StrictKinds.ToDynamoDb(strict)).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)), $"{property} in {zone} under {culture}: a value that passes writes the text of Lenient");
                return;
            }
            var ex = Assert.Throws<DynamoDbMappingException>(() => StrictKinds.ToDynamoDb(strict));
            ex.PropertyName.Should().Be(property);
            ex.EntityType.Should().Be(typeof(StrictKinds));
            ex.Message.Should().Contain($"declared DateTimeKind.{declared} but the value has Kind {actual}");
            // The Lenient twin writes the same value without a word
            LenientKinds.ToDynamoDb(lenient).Should().NotBeNull();
        });
    }

    [ZoneTheory]
    [MemberData(nameof(Zones))]
    public void ALocalOrUnspecifiedValue_DeclaredUtc_Throws_AndTheMessageSaysToConvertExplicitly(string zone)
    {
        StoredFormatEnvironment.Run(zone, _ =>
        {
            foreach (var kind in new[] { DateTimeKind.Local, DateTimeKind.Unspecified })
            {
                var (strict, _) = Pair(e => Set(e, "UtcValue", Clock(kind)));
                var ex = Assert.Throws<DynamoDbMappingException>(() => StrictKinds.ToDynamoDb(strict));
                ex.Message.Should().Contain("value.ToUniversalTime()").And.Contain($"Kind {kind}");
            }
        });
    }

    [Fact]
    public void DefaultNowAndToday_AreRejectedForAUtcProperty_AndUtcNowPasses()
    {
        foreach (var bad in new[] { default, DateTime.MinValue, DateTime.Now, DateTime.Today })
        {
            var (strict, _) = Pair(e => Set(e, "UtcValue", bad));
            Assert.Throws<DynamoDbMappingException>(() => StrictKinds.ToDynamoDb(strict));
        }
        var (ok, _) = Pair(e => Set(e, "UtcValue", DateTime.UtcNow));
        StrictKinds.ToDynamoDb(ok)["utc_value"].S.Should().EndWith("Z");
    }

    // ---- Nullable ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ANullValue_IsNotChecked_AndNotWritten()
    {
        var (strict, _) = Pair();
        strict.UtcMaybe = null;
        StrictKinds.ToDynamoDb(strict).Should().NotContainKey("utc_maybe");
    }

    [Theory]
    [InlineData(DateTimeKind.Utc, true)]
    [InlineData(DateTimeKind.Local, false)]
    [InlineData(DateTimeKind.Unspecified, false)]
    public void ANullableValue_IsCheckedWhenItHasAValue(DateTimeKind actual, bool passes)
    {
        var (strict, lenient) = Pair(e => Set(e, "UtcMaybe", Clock(actual)));
        if (passes)
        {
            Text(StrictKinds.ToDynamoDb(strict)).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)));
            return;
        }
        Assert.Throws<DynamoDbMappingException>(() => StrictKinds.ToDynamoDb(strict)).PropertyName.Should().Be("UtcMaybe");
    }

    // ---- Collections and maps -----------------------------------------------------------------------------------------------------

    [ZoneTheory]
    [MemberData(nameof(Zones))]
    public void AListElement_IsCheckedOnce_AndTheMessageNamesItsIndex_TheFirstMismatchWins(string zone)
    {
        StoredFormatEnvironment.Run(zone, _ =>
        {
            var (strict, lenient) = Pair();
            strict.Dates = new List<DateTime> { Clock(DateTimeKind.Utc), Clock(DateTimeKind.Utc), Clock(DateTimeKind.Local), Clock(DateTimeKind.Unspecified) };
            var ex = Assert.Throws<DynamoDbMappingException>(() => StrictKinds.ToDynamoDb(strict));
            ex.Message.Should().Contain("element 2 has Kind Local").And.NotContain("element 3");
            ex.PropertyName.Should().Be("Dates");
            ex.InnerException.Should().BeNull("the exception of the guard reaches the caller as it is, not wrapped as a conversion failure");
            ex.Message.Should().NotContain("Failed to convert");

            strict.Dates = new List<DateTime> { Clock(DateTimeKind.Utc), Clock(DateTimeKind.Utc) };
            lenient.Dates = new List<DateTime> { Clock(DateTimeKind.Utc), Clock(DateTimeKind.Utc) };
            Text(StrictKinds.ToDynamoDb(strict)).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)));
        });
    }

    [Fact]
    public void AnEmptyOrNullCollection_IsNotChecked_AndWritesWhatLenientWrites()
    {
        var (strict, lenient) = Pair();
        strict.Dates = new List<DateTime>();
        lenient.Dates = new List<DateTime>();
        strict.Meta = new Dictionary<string, DateTime>();
        lenient.Meta = new Dictionary<string, DateTime>();
        Text(StrictKinds.ToDynamoDb(strict)).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)));
        strict.Dates = null!;
        strict.Meta = null!;
        StrictKinds.ToDynamoDb(strict).Should().NotContainKey("dates").And.NotContainKey("meta");
    }

    [Fact]
    public void AOneShotSequence_IsEnumeratedOnce_AndAMismatchNamesTheIndex()
    {
        var (strict, _) = Pair();
        var sequence = new CountingSequence(Clock(DateTimeKind.Utc), Clock(DateTimeKind.Local), Clock(DateTimeKind.Utc));
        strict.Sequence = sequence;
        var ex = Assert.Throws<DynamoDbMappingException>(() => StrictKinds.ToDynamoDb(strict));
        ex.Message.Should().Contain("element 1 has Kind Local");
        sequence.Enumerations.Should().Be(1, "the sequence is copied into a list once, and the list is checked and written");

        var good = new CountingSequence(Clock(DateTimeKind.Utc), Clock(DateTimeKind.Utc));
        strict.Sequence = good;
        StrictKinds.ToDynamoDb(strict)["sequence"].L.Should().HaveCount(2);
        good.Enumerations.Should().Be(1);
    }

    [Fact]
    public void AMapValue_IsChecked_AndTheMessageNamesItsKey()
    {
        var (strict, lenient) = Pair();
        strict.Meta = new Dictionary<string, DateTime> { ["opened"] = Clock(DateTimeKind.Utc), ["closed"] = Clock(DateTimeKind.Local) };
        var ex = Assert.Throws<DynamoDbMappingException>(() => StrictKinds.ToDynamoDb(strict));
        ex.Message.Should().Contain("the value for key 'closed' has Kind Local");
        ex.PropertyName.Should().Be("Meta");
        ex.InnerException.Should().BeNull();

        strict.Meta = new Dictionary<string, DateTime> { ["opened"] = Clock(DateTimeKind.Utc) };
        lenient.Meta = new Dictionary<string, DateTime> { ["opened"] = Clock(DateTimeKind.Utc) };
        Text(StrictKinds.ToDynamoDb(strict)).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)));
    }

    // ---- [Sensitive]: the guard exception reaches the caller, and holds nothing of the value --------------------------------------

    [Fact]
    public void ASensitiveList_ThrowsTheGuardException_NotTheSanitizedConversionException()
    {
        var logger = new RecordingLogger();
        var (strict, _) = Pair();
        strict.PrivateDates = new List<DateTime> { Marker(DateTimeKind.Utc), Marker(DateTimeKind.Local) };
        var ex = Capture(() => StrictKinds.ToDynamoDb(strict, new FluentDynamoDbOptions().WithLogger(logger)));
        ex.Should().BeOfType<DynamoDbMappingException>();
        ex.Message.Should().Contain("element 1 has Kind Local");
        ex.Message.Should().NotContain("SanitizeSensitive").And.NotContain("could not be converted");
        LeakChain.AssertNoMarker(ex, logger, MarkerParts);
    }

    [Fact]
    public void ASensitiveMap_LeavesTheKeyOutOfTheMessage_AndAnOrdinaryMapNamesIt()
    {
        var logger = new RecordingLogger();
        var (strict, _) = Pair();
        strict.PrivateMeta = new Dictionary<string, DateTime> { ["alice@example.test"] = Marker(DateTimeKind.Utc) };
        var ex = Capture(() => StrictKinds.ToDynamoDb(strict, new FluentDynamoDbOptions().WithLogger(logger)));
        ex.Should().BeOfType<DynamoDbMappingException>();
        ex.Message.Should().Contain("a value has Kind Utc");
        LeakChain.AssertNoMarker(ex, logger, MarkerParts.Append("alice@example.test").ToArray());
    }

    [Fact]
    public void ASensitiveScalar_NamesThePropertyAndTheKindsOnly()
    {
        var logger = new RecordingLogger();
        var (strict, _) = Pair(e => Set(e, "PrivateUtc", Marker(DateTimeKind.Local)));
        var ex = Capture(() => StrictKinds.ToDynamoDb(strict, new FluentDynamoDbOptions().WithLogger(logger)));
        ex.Should().BeOfType<DynamoDbMappingException>();
        ex.Message.Should().Contain("PrivateUtc").And.Contain("Utc").And.Contain("Local");
        LeakChain.AssertNoMarker(ex, logger, MarkerParts);
    }

    // ---- [Encrypted] -------------------------------------------------------------------------------------------------------------

    private static IFieldEncryptor IdentityEncryptor()
    {
        var encryptor = Substitute.For<IFieldEncryptor>();
        encryptor.EncryptAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<FieldEncryptionContext>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult((byte[])call[0]));
        return encryptor;
    }

    [ZoneTheory]
    [MemberData(nameof(Zones))]
    public async Task AnEncryptedValue_IsCheckedBeforeItIsEncrypted_AndThePlaintextIsTheOneOfLenient(string zone)
    {
        await StoredFormatEnvironment.RunAsync(zone, async _ =>
        {
            var encryptor = IdentityEncryptor();
            var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
            var strict = new StrictSecret { Pk = "p", SecretUtc = Clock(DateTimeKind.Utc), SecretLocal = Clock(DateTimeKind.Local) };
            var lenient = new LenientSecret { Pk = "p", SecretUtc = Clock(DateTimeKind.Utc), SecretLocal = Clock(DateTimeKind.Local) };
            var strictItem = await StrictSecret.ToDynamoDbAsync(strict, null, encryptor, options, CancellationToken.None).ConfigureAwait(false);
            var lenientItem = await LenientSecret.ToDynamoDbAsync(lenient, null, encryptor, options, CancellationToken.None).ConfigureAwait(false);
            Encoding.UTF8.GetString(strictItem["secret_utc"].B.ToArray()).Should().Be(Encoding.UTF8.GetString(lenientItem["secret_utc"].B.ToArray()));
            Encoding.UTF8.GetString(strictItem["secret_local"].B.ToArray()).Should().Be(Encoding.UTF8.GetString(lenientItem["secret_local"].B.ToArray()));

            encryptor.ClearReceivedCalls();
            strict.SecretUtc = Marker(DateTimeKind.Local);
            var logger = new RecordingLogger();
            var ex = await Capture(() => StrictSecret.ToDynamoDbAsync(strict, null, encryptor, new FluentDynamoDbOptions().WithEncryption(encryptor).WithLogger(logger), CancellationToken.None)).ConfigureAwait(false);
            ex.Should().BeOfType<DynamoDbMappingException>().Which.PropertyName.Should().Be("SecretUtc");
            await encryptor.DidNotReceiveWithAnyArgs().EncryptAsync(default!, default!, default!, default).ConfigureAwait(false);
            LeakChain.AssertNoMarker(ex, logger, MarkerParts);

            strict.SecretUtc = Clock(DateTimeKind.Utc);
            strict.SecretLocal = Marker(DateTimeKind.Utc);
            ex = await Capture(() => StrictSecret.ToDynamoDbAsync(strict, null, encryptor, options, CancellationToken.None)).ConfigureAwait(false);
            ex.Should().BeOfType<DynamoDbMappingException>().Which.PropertyName.Should().Be("SecretLocal");
            LeakChain.AssertNoMarker(ex, null, MarkerParts);

            strict.SecretLocal = null;
            (await StrictSecret.ToDynamoDbAsync(strict, null, encryptor, options, CancellationToken.None).ConfigureAwait(false)).Should().NotContainKey("secret_local");
        }).ConfigureAwait(false);
    }

    // ---- [TimeToLive] (decision D11) ----------------------------------------------------------------------------------------------

    [ZoneTheory]
    [MemberData(nameof(Zones))]
    public void ATimeToLiveValue_RejectsUnspecifiedOnly_AndUtcAndLocalWriteTheSecondsOfLenient(string zone)
    {
        StoredFormatEnvironment.Run(zone, _ =>
        {
            var at = new DateTime(2030, 3, 4, 9, 30, 0);
            foreach (var kind in new[] { DateTimeKind.Utc, DateTimeKind.Local })
            {
                var value = DateTime.SpecifyKind(at, kind);
                StrictExpiring.ToDynamoDb(new StrictExpiring { Pk = "p", ExpiresAt = value })["expires_at"].N
                    .Should().Be(LenientExpiring.ToDynamoDb(new LenientExpiring { Pk = "p", ExpiresAt = value })["expires_at"].N);
                StrictExpiringMaybe.ToDynamoDb(new StrictExpiringMaybe { Pk = "p", ExpiresAt = value })["expires_at"].N.Should().NotBeNull();
            }
            var unspecified = DateTime.SpecifyKind(at, DateTimeKind.Unspecified);
            var ex = Assert.Throws<DynamoDbMappingException>(() => StrictExpiring.ToDynamoDb(new StrictExpiring { Pk = "p", ExpiresAt = unspecified }));
            ex.PropertyName.Should().Be("ExpiresAt");
            ex.InnerException.Should().BeNull();
            ex.Message.Should().Contain("Unspecified").And.Contain("local time");
            Assert.Throws<DynamoDbMappingException>(() => StrictExpiringMaybe.ToDynamoDb(new StrictExpiringMaybe { Pk = "p", ExpiresAt = unspecified }));
            StrictExpiringMaybe.ToDynamoDb(new StrictExpiringMaybe { Pk = "p", ExpiresAt = null }).Should().NotContainKey("expires_at");
            // Lenient writes the same Unspecified value without a word (it takes it for local time)
            LenientExpiring.ToDynamoDb(new LenientExpiring { Pk = "p", ExpiresAt = unspecified }).Should().ContainKey("expires_at");
        });
    }

    // ---- Nested types resolve their own mode (decision D20) -------------------------------------------------------------------------

    [Fact]
    public void AStrictNestedType_IsCheckedByItsOwnMode_AndTheExceptionReachesTheCallerAsItIs()
    {
        var parent = new StrictParent { Pk = "p", Inner = new StrictInner { Moment = Clock(DateTimeKind.Local) } };
        var ex = Assert.Throws<DynamoDbMappingException>(() => StrictParent.ToDynamoDb(parent));
        ex.EntityType.Should().Be(typeof(StrictInner));
        ex.PropertyName.Should().Be("Moment");
        ex.InnerException.Should().BeNull("the parent lets the guard exception of the nested type through");

        parent = new StrictParent { Pk = "p", Inners = new List<StrictInner> { new() { Moment = Clock(DateTimeKind.Utc) }, new() { Moment = Clock(DateTimeKind.Unspecified) } } };
        Assert.Throws<DynamoDbMappingException>(() => StrictParent.ToDynamoDb(parent)).EntityType.Should().Be(typeof(StrictInner));

        parent = new StrictParent { Pk = "p", Inner = new StrictInner { Moment = Clock(DateTimeKind.Utc) }, Inners = new List<StrictInner> { new() { Moment = Clock(DateTimeKind.Utc) } } };
        StrictParent.ToDynamoDb(parent)["inner"].M["moment"].S.Should().EndWith("Z");
    }

    // ---- A [Sensitive] parent of a Strict nested type hides what the nested check names (a map key can be personal data) -----------
    private const string MarkerKey = "ZQX!leak@kw";
    public static IEnumerable<object[]> PrivateParents() => new[]
    {
        new object[] { "object", (Func<DateTime, string, StrictPrivateParent>)((value, key) => new StrictPrivateParent
            { Pk = "p", PrivateInner = new StrictVisits { Moment = Clock(DateTimeKind.Utc), Visits = new() { [key] = value } } }) },
        new object[] { "list", (Func<DateTime, string, StrictPrivateParent>)((value, key) => new StrictPrivateParent
            { Pk = "p", PrivateInners = new List<StrictVisits> { new() { Moment = Clock(DateTimeKind.Utc), Visits = new() { [key] = value } } } }) },
        new object[] { "scalar of the object", (Func<DateTime, string, StrictPrivateParent>)((value, key) => new StrictPrivateParent
            { Pk = "p", PrivateInner = new StrictVisits { Moment = value, Visits = new() { [key] = Clock(DateTimeKind.Utc) } } }) },
    };
    [Theory]
    [MemberData(nameof(PrivateParents))]
    public void ASensitiveParent_OfAStrictNestedType_LeaksNeitherTheKeyNorTheValue(string shape, Func<DateTime, string, StrictPrivateParent> build)
    {
        _ = shape;
        var logger = new RecordingLogger();
        var parent = build(Marker(DateTimeKind.Local), MarkerKey);
        var ex = Capture(() => StrictPrivateParent.ToDynamoDb(parent, new FluentDynamoDbOptions().WithLogger(logger)));
        ex.Should().BeOfType<DynamoDbMappingException>();
        LeakChain.AssertNoMarker(ex, logger, MarkerParts.Append(MarkerKey).Append("ZQX").ToArray());
    }
    [Fact]
    public void AnOrdinaryParent_OfAStrictNestedType_StillNamesTheKeyAndTheExceptionOfTheGuardReachesTheCallerAsItIs()
    {
        var parent = new StrictPrivateParent { Pk = "p", Inner = new StrictVisits { Moment = Clock(DateTimeKind.Utc), Visits = new() { ["opened"] = Clock(DateTimeKind.Local) } } };
        var ex = Assert.Throws<DynamoDbMappingException>(() => StrictPrivateParent.ToDynamoDb(parent));
        ex.EntityType.Should().Be(typeof(StrictVisits));
        ex.Message.Should().Contain("the value for key 'opened' has Kind Local");
        ex.InnerException.Should().BeNull();
    }
    [Fact]
    public void AWeakerNestedType_IsNotCheckedByAStrictParent()
    {
        var parent = new StrictParent { Pk = "p", Weak = new WeakInner { Moment = Clock(DateTimeKind.Local) } };
        var item = StrictParent.ToDynamoDb(parent);
        item["weak"].M["moment"].S.Should().EndWith("Z", "the weaker nested type writes by its own rules: it converts the Local value to UTC, and nothing is checked");
    }

    [Fact]
    public void ALenientParent_OfAStrictNestedType_StillGetsTheGuardOfTheNestedType()
    {
        var parent = new LenientParent { Pk = "p", Inner = new StrictInner { Moment = Clock(DateTimeKind.Local) } };
        var ex = Assert.Throws<DynamoDbMappingException>(() => LenientParent.ToDynamoDb(parent));
        ex.EntityType.Should().Be(typeof(StrictInner));
    }

    // ---- Put, batch and transaction: nothing is sent for a rejected value ----------------------------------------------------------

    private static (IAmazonDynamoDB Client, List<TransactWriteItemsRequest> Transactions, List<BatchWriteItemRequest> Batches, List<PutItemRequest> Puts) Recorder()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var transactions = new List<TransactWriteItemsRequest>();
        var batches = new List<BatchWriteItemRequest>();
        var puts = new List<PutItemRequest>();
        client.PutItemAsync(Arg.Do<PutItemRequest>(puts.Add), Arg.Any<CancellationToken>()).Returns(new PutItemResponse());
        client.BatchWriteItemAsync(Arg.Do<BatchWriteItemRequest>(batches.Add), Arg.Any<CancellationToken>()).Returns(new BatchWriteItemResponse());
        client.TransactWriteItemsAsync(Arg.Do<TransactWriteItemsRequest>(transactions.Add), Arg.Any<CancellationToken>()).Returns(new TransactWriteItemsResponse());
        return (client, transactions, batches, puts);
    }

    [Fact]
    public async Task APut_OfARejectedValue_ThrowsBeforeAnyRequest_AndAValidOneIsSent()
    {
        var (client, _, _, puts) = Recorder();
        var table = new StrictKindsTable(client, "t");
        var (bad, _) = Pair(e => Set(e, "UtcValue", Clock(DateTimeKind.Local)));
        await Assert.ThrowsAsync<DynamoDbMappingException>(() => table.StrictKindss.Put(bad).PutAsync()).ConfigureAwait(false);
        client.ReceivedCalls().Should().BeEmpty("nothing is sent for a rejected value");
        puts.Should().BeEmpty();

        var (good, lenient) = Pair();
        await table.StrictKindss.Put(good).PutAsync().ConfigureAwait(false);
        puts.Should().ContainSingle();
        Text(puts[0].Item).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)));
    }

    [Fact]
    public async Task ABatchWrite_OfARejectedValue_ThrowsBeforeAnyRequest_AndAValidOneIsSent()
    {
        var (client, _, batches, _) = Recorder();
        var table = new StrictKindsTable(client, "t");
        var (bad, _) = Pair(e => Set(e, "LocalValue", Clock(DateTimeKind.Utc)));
        Assert.Throws<DynamoDbMappingException>(() => DynamoDbBatch.Write.Add(table.StrictKindss.Put(bad)));
        client.ReceivedCalls().Should().BeEmpty();

        var (good, lenient) = Pair();
        await DynamoDbBatch.Write.Add(table.StrictKindss.Put(good)).ExecuteAsync().ConfigureAwait(false);
        batches.Should().ContainSingle();
        Text(batches[0].RequestItems["t"][0].PutRequest.Item).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)));
    }

    [Fact]
    public async Task ATransactionWrite_OfARejectedValue_ThrowsBeforeAnyRequest_AndAValidOneIsSent()
    {
        var (client, transactions, _, _) = Recorder();
        var table = new StrictKindsTable(client, "t");
        var (bad, _) = Pair(e => Set(e, "WallValue", Clock(DateTimeKind.Utc)));
        Assert.Throws<DynamoDbMappingException>(() => DynamoDbTransactions.Write.Add(table.StrictKindss.Put(bad)));
        client.ReceivedCalls().Should().BeEmpty();

        var (good, lenient) = Pair();
        await DynamoDbTransactions.Write.Add(table.StrictKindss.Put(good)).ExecuteAsync().ConfigureAwait(false);
        transactions.Should().ContainSingle();
        Text(transactions[0].TransactItems[0].Put.Item).Should().Be(Text(LenientKinds.ToDynamoDb(lenient)));
    }

    // ---- A typed bare DateTime key ------------------------------------------------------------------------------------------------

    [Fact]
    public void ATypedKeyParameter_IsChecked_AndTheExceptionIsAnArgumentExceptionWithTheParameterName()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        var table = new StrictSlotTable(client, "t");
        var utc = Clock(DateTimeKind.Utc);
        var local = Clock(DateTimeKind.Local);

        table.StrictSlots.Get(utc, local).Should().NotBeNull();
        table.StrictSlots.Delete(utc, local).Should().NotBeNull();

        var ex = Assert.Throws<ArgumentException>(() => table.StrictSlots.Get(local, local));
        ex.ParamName.Should().NotBeNullOrEmpty();
        ex.Message.Should().Contain("declared DateTimeKind.Utc but the value has Kind Local");
        Assert.Throws<ArgumentException>(() => table.StrictSlots.Get(utc, utc)).Message.Should().Contain("declared DateTimeKind.Local");
        Assert.Throws<ArgumentException>(() => table.StrictSlots.Delete(local, local));
        Assert.Throws<ArgumentException>(() => table.StrictSlots.Update(local, local));
        client.ReceivedCalls().Should().BeEmpty();
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------------------------

    private static Exception Capture(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new InvalidOperationException("The action did not throw.");
    }

    private static async Task<Exception> Capture(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new InvalidOperationException("The action did not throw.");
    }

    // A sequence that can be enumerated once as far as the writer is concerned: it counts how often GetEnumerator is called
    private sealed class CountingSequence : IEnumerable<DateTime>
    {
        private readonly DateTime[] _values;

        public CountingSequence(params DateTime[] values) => _values = values;

        public int Enumerations { get; private set; }

        public IEnumerator<DateTime> GetEnumerator()
        {
            Enumerations++;
            return ((IEnumerable<DateTime>)_values).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
