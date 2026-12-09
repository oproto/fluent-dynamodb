using System.Text;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Streams.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.IntegrationTests.Security;

/// <summary>
/// Issue #341 (new stream read paths): the stream mapper reads a nested entity, a list of nested entities, a
/// <c>Dictionary&lt;string, int&gt;</c>, a <c>[JsonBlob]</c> and a <c>GeoLocation</c> with the code of the entity mapper. No
/// string of the exception chain of a failed read, from the generated mapper or from the <c>Process&lt;T&gt;()</c> pipeline,
/// may contain the stored value of a <c>[Sensitive]</c> property, a <c>[Sensitive]</c> member of a nested entity, or a
/// decrypted value that was read before the failure.
/// </summary>
[Trait("Category", "Integration")]
[Trait("Feature", "ExceptionRedaction")]
[Trait("Issue", "341")]
public class StreamSdkReadPathLeakTests
{
    // Every marker holds a character outside 0-9a-f ('S', 'R', 'T', '-' or 'Q'), so no generated id contains it
    private const string Marker = "SECRET-QX7";
    private const string BadValue = "BAD-VALUE-QZ9";

    private static FluentDynamoDbOptions Options() => new FluentDynamoDbOptions().WithSystemTextJson();

    private static LambdaAttributeValue S(string value) => new() { S = value };

    private static LambdaAttributeValue N(string value) => new() { N = value };

    private static Dictionary<string, LambdaAttributeValue> Image(params (string Name, LambdaAttributeValue Value)[] attributes)
    {
        var image = new Dictionary<string, LambdaAttributeValue> { ["pk"] = S("g1") };
        foreach (var (name, value) in attributes)
        {
            image[name] = value;
        }

        return image;
    }

    private static LambdaAttributeValue Map(params (string Name, LambdaAttributeValue Value)[] members) =>
        new() { M = members.ToDictionary(m => m.Name, m => m.Value) };

    private static LambdaAttributeValue ListOf(params LambdaAttributeValue[] items) => new() { L = items.ToList() };

    private static IEnumerable<object[]> Failures() => new[]
    {
        new object[] { "sensitive dictionary value", Image(("counts", Map(("k", N(Marker))))), false },
        new object[] { "sensitive json blob (the STJ serializer fails)", Image(("meta", S("{\"Title\":\"" + Marker + "\",\"Revision\":\"" + Marker + "\"}"))), false },
        new object[] { "sensitive json blob (the serializer quotes the json)", Image(("meta", S("{\"Title\":\"" + Marker + "\"}"))), true },
        new object[] { "sensitive list of nested entities", Image(("wallets", ListOf(Map(("label", S(Marker)), ("balance", N(Marker)))))), false },
        new object[] { "sensitive member of a nested entity", Image(("wallet", Map(("label", S("till")), ("balance", N(Marker))))), false },
        new object[] { "sensitive geo location", Image(("location", S(Marker))), false },
        new object[] { "sensitive single nested entity (a member that is not sensitive fails)", Image(("home", Map(("street", S("main")), ("floor", N(Marker))))), false },
        new object[] { "sensitive coordinate geo location (the latitude fails)", Image(("place", S("8928308280fffff")), ("place_lat", N(Marker)), ("place_lon", N("10.5"))), false },
        new object[] { "sensitive coordinate geo location (the longitude fails)", Image(("place", S("8928308280fffff")), ("place_lat", N("10.5")), ("place_lon", N(Marker))), false },
    };

    public static IEnumerable<object[]> FailureCases() => Failures();

    private static FluentDynamoDbOptions OptionsFor(bool quotingSerializer) =>
        quotingSerializer ? new FluentDynamoDbOptions().WithJsonSerializer(new QuotingSerializer()) : Options();

    [Theory]
    [MemberData(nameof(FailureCases))]
    public async Task FromDynamoDbStreamAsync_FailureChainHasNoStoredValue(string name, Dictionary<string, LambdaAttributeValue> image, bool quotingSerializer)
    {
        _ = name;
        var secret = new LambdaAttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) };
        image["secret"] = secret;

        await AssertNoValueAsync(() => StreamGuardedItem.FromDynamoDbStreamAsync(image, new FixedPlaintextEncryptor(Marker), OptionsFor(quotingSerializer)));
    }

    [Theory]
    [MemberData(nameof(FailureCases))]
    public async Task Process_FailureChainHasNoStoredValue(string name, Dictionary<string, LambdaAttributeValue> image, bool quotingSerializer)
    {
        _ = name;
        image["secret"] = new LambdaAttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) };
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord { NewImage = image, Keys = new Dictionary<string, LambdaAttributeValue> { ["pk"] = image["pk"] } },
        };

        await AssertNoValueAsync(() => record.Process<StreamGuardedItem>()
            .WithFieldEncryptor(new FixedPlaintextEncryptor(Marker))
            .WithOptions(OptionsFor(quotingSerializer))
            .OnInsert((_, _) => Task.CompletedTask)
            .ProcessAsync());
    }

    // A read that fails after the decrypt succeeded: the decrypted value is the marker and the failing nested value another text
    [Fact]
    public async Task DecryptedValue_IsNotInTheFailureOfANestedRead()
    {
        var image = Image(
            ("secret", new LambdaAttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) }),
            ("wallet", Map(("balance", N(BadValue)))));

        var caught = await AssertNoValueAsync(
            () => StreamGuardedItem.FromDynamoDbStreamAsync(image, new FixedPlaintextEncryptor(Marker), Options()),
            BadValue);

        caught.Should().BeOfType<DynamoDbMappingException>("the nested read failed after the property was decrypted");
    }

    // The two branches that wrap a failed read of a [Sensitive] property: the leaf of the chain is a FormatException that names
    // the property and the type only, without an inner exception or exception data
    [Theory]
    [InlineData("home", "Home", "StreamSdkAddress")]
    [InlineData("place_lat", "Place", "GeoLocation")]
    [InlineData("place_lon", "Place", "GeoLocation")]
    public async Task SensitiveNestedMapAndCoordinateGeoLocation_FailWithASanitizedLeaf(string failingAttribute, string property, string propertyType)
    {
        var image = failingAttribute switch
        {
            "home" => Image(("home", Map(("street", S("main")), ("floor", N(Marker))))),
            "place_lat" => Image(("place", S("8928308280fffff")), ("place_lat", N(Marker)), ("place_lon", N("10.5"))),
            _ => Image(("place", S("8928308280fffff")), ("place_lat", N("10.5")), ("place_lon", N(Marker))),
        };
        image["secret"] = new LambdaAttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) };
        var logger = new TestLogger();
        var caught = await AssertNoValueAsync(() => StreamGuardedItem.FromDynamoDbStreamAsync(
            image, new FixedPlaintextEncryptor("DECRYPTED-QW5"), Options().WithLogger(logger)), "DECRYPTED-QW5");
        var leaf = caught;
        while (leaf.InnerException != null) leaf = leaf.InnerException;
        leaf.Should().BeAssignableTo<FormatException>();
        leaf.InnerException.Should().BeNull();
        leaf.Data.Count.Should().Be(0);
        leaf.Message.Should().Contain($"'{property}'").And.Contain(propertyType);
        foreach (var entry in logger.LogEntries)
        {
            entry.Message.Should().NotContain(Marker);
            if (entry.Exception != null)
                ChainStrings(entry.Exception).Where(e => e.Text.Contains(Marker, StringComparison.Ordinal)).Should().BeEmpty();
        }
    }

    // The options logger of the nested read gets the failure too: neither its text nor a logged exception may hold the value
    [Theory]
    [MemberData(nameof(FailureCases))]
    public async Task FromDynamoDbStreamAsync_LogHasNoStoredValue(string name, Dictionary<string, LambdaAttributeValue> image, bool quotingSerializer)
    {
        _ = name;
        image["secret"] = new LambdaAttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) };
        var logger = new TestLogger();
        var options = OptionsFor(quotingSerializer).WithLogger(logger);

        await AssertNoValueAsync(() => StreamGuardedItem.FromDynamoDbStreamAsync(image, new FixedPlaintextEncryptor(Marker), options));

        foreach (var entry in logger.LogEntries)
        {
            entry.Message.Should().NotContain(Marker);
            if (entry.Exception != null)
            {
                ChainStrings(entry.Exception).Where(e => e.Text.Contains(Marker, StringComparison.Ordinal)).Should().BeEmpty();
            }
        }
    }

    // Control: the same failure of a property that is not [Sensitive] does carry the stored value, so the check above can fail
    [Fact]
    public void Control_ANonSensitiveDictionaryValue_IsPartOfTheFailure()
    {
        var image = Image(("counts", Map(("k", N(Marker)))));
        image["entity_type"] = S("SDK_ITEM");

        Action read = () => StreamSdkItem.FromDynamoDbStream(image);

        var thrown = read.Should().Throw<Exception>().Which;
        ChainStrings(thrown).Should().Contain(e => e.Text.Contains(Marker, StringComparison.Ordinal),
            "the value of a property without [Sensitive] is in the message of the parse failure");
    }

    // The property setter of a nested read fails after the value was read: the exception of the user code is not a source of a leak
    [Fact]
    public async Task Process_WithoutOptions_FailsWithoutTheStoredValue()
    {
        var image = Image(
            ("secret", new LambdaAttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) }),
            ("meta", S("{\"Title\":\"" + Marker + "\"}")));
        var record = new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = "INSERT",
            Dynamodb = new DynamoDBEvent.StreamRecord { NewImage = image, Keys = new Dictionary<string, LambdaAttributeValue> { ["pk"] = image["pk"] } },
        };

        await AssertNoValueAsync(() => record.Process<StreamGuardedItem>()
            .WithFieldEncryptor(new FixedPlaintextEncryptor(Marker))
            .OnInsert((_, _) => Task.CompletedTask)
            .ProcessAsync());
    }

    private static async Task<Exception> AssertNoValueAsync(Func<Task> call, params string[] extraMarkers)
    {
        Exception? caught = null;
        try { await call(); }
        catch (Exception ex) { caught = ex; }

        caught.Should().NotBeNull("the read fails");
        var markers = new[] { Marker, "SECRET-", "QX7" }.Concat(extraMarkers).ToArray();
        var leaks = ChainStrings(caught!)
            .Where(e => markers.Any(m => e.Text.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(e => $"{e.Where}: {(e.Text.Length <= 300 ? e.Text : e.Text[..300] + "...")}")
            .ToList();
        leaks.Should().BeEmpty("no string of the exception chain may hold the value");
        return caught!;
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

    /// <summary>Decrypts every ciphertext to a fixed text.</summary>
    private sealed class FixedPlaintextEncryptor : IFieldEncryptor
    {
        private readonly string _plaintext;

        public FixedPlaintextEncryptor(string plaintext) => _plaintext = plaintext;

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(plaintext);

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context,
            CancellationToken cancellationToken = default) => Task.FromResult(Encoding.UTF8.GetBytes(_plaintext));
    }

    /// <summary>A serializer whose failure quotes the JSON, as the message of a serializer can.</summary>
    private sealed class QuotingSerializer : IJsonBlobSerializer
    {
        public string Serialize<T>(T value) => throw new NotSupportedException();

        public T? Deserialize<T>(string json) =>
            throw new InvalidOperationException($"cannot read {json}", new FormatException($"inner {json}"));
    }
}
