#pragma warning disable SEC001 // the tests use [Encrypted] with an in-memory encryptor, no KMS package
using System.Text;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using FluentResults;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

public partial class FrFormatTable;

/// <summary>Entity with <c>[Encrypted]</c> properties that declare a <c>Format</c> (GitHub issue #425).</summary>
[DynamoDbTable(typeof(FrFormatTable))]
public partial class FrFormat
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("d8", Format = "yyyyMMdd")] public DateOnly Day { get; set; }
    [Encrypted] [DynamoDbAttribute("qty", Format = "D5")] public int Quantity { get; set; }
    [Encrypted] [DynamoDbAttribute("amt", Format = "N2")] public decimal Total { get; set; }
}

/// <summary>
/// GitHub issue #425: <c>GetItemAsyncResult()</c> reads an <c>[Encrypted]</c> property that declares a <c>Format</c> through the
/// generated entity mapper of the core terminal. An item written by this version (the text of the Format) and an item with the
/// invariant text of an earlier Put both read, in both test cultures, and an unreadable text becomes a failed result without the text.
/// </summary>
public class EncryptedFormatReadResultTests
{
    private const string Marker = "ZQ-not-a-date-9f3";
    private static readonly DateOnly Expected = new(2025, 3, 4);
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    public static TheoryData<string> Cultures => new() { "en-US", "de-DE" };

    private FrFormatTable Table(IFieldEncryptor encryptor) => new(_client, "t", new FluentDynamoDbOptions().WithEncryption(encryptor));

    // Writes the item with a Put whose encryptor encrypts the given texts, and returns the item that the Put sent.
    private async Task<Dictionary<string, AttributeValue>> StoredAsync(Dictionary<string, string> texts)
    {
        PutItemRequest? sent = null;
        _client.PutItemAsync(Arg.Do<PutItemRequest>(r => sent = r), Arg.Any<CancellationToken>()).Returns(new PutItemResponse());
        await Table(new SubstitutingEncryptor(new FrXorEncryptor(), texts)).FrFormats.Put(new FrFormat
        {
            Pk = "p", Day = Expected, Quantity = 42, Total = 1234.5m,
        }).PutAsync();
        sent.Should().NotBeNull();
        return sent!.Item;
    }

    private async Task<Result<FrFormat?>> ReadAsync(Dictionary<string, AttributeValue> item)
    {
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>()).Returns(new GetItemResponse { Item = item });
        return await Table(new FrXorEncryptor()).FrFormats.Get("p").GetItemAsyncResult();
    }

    private static void AssertRead(Result<FrFormat?> result, string because)
    {
        result.IsSuccess.Should().BeTrue(because);
        result.Value.Should().NotBeNull(because);
        result.Value!.Day.Should().Be(Expected, because);
        result.Value.Quantity.Should().Be(42, because);
        result.Value.Total.Should().Be(1234.5m, because);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task GetItemAsyncResult_ReadsTheTextOfTheFormat(string culture)
    {
        using var _ = new CultureScope(culture);
        var item = await StoredAsync(new() { ["Day"] = "20250304", ["Quantity"] = "00042", ["Total"] = "1,234.50" });
        AssertRead(await ReadAsync(item), "text of the Format");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task GetItemAsyncResult_FallsBackToTheInvariantTextOfAnEarlierPut(string culture)
    {
        using var _ = new CultureScope(culture);
        var item = await StoredAsync(new() { ["Day"] = "2025-03-04", ["Quantity"] = "42", ["Total"] = "1234.5" });
        AssertRead(await ReadAsync(item), "invariant text");
    }

    [Fact]
    public async Task GetItemAsyncResult_OfAnUnreadableText_IsAFailedResultWithoutTheText()
    {
        var item = await StoredAsync(new() { ["Day"] = Marker, ["Quantity"] = "00042", ["Total"] = "1,234.50" });
        var result = await ReadAsync(item);
        result.IsFailed.Should().BeTrue();
        var strings = new List<string>();
        foreach (var error in result.Errors)
        {
            strings.Add(error.Message);
            strings.AddRange(error.Reasons.Select(r => r.Message));
            for (var inner = (error as ExceptionalError)?.Exception; inner != null; inner = inner.InnerException)
            {
                strings.Add(inner.Message);
                strings.Add(inner.ToString());
                foreach (System.Collections.DictionaryEntry entry in inner.Data)
                {
                    strings.Add($"{entry.Key}={entry.Value}");
                }
            }
        }
        strings.Should().OnlyContain(s => !s.Contains(Marker, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Encrypts a given text instead of the plaintext of some fields (by property name) and passes everything else through.</summary>
    private sealed class SubstitutingEncryptor : IFieldEncryptor
    {
        private readonly IFieldEncryptor _inner;
        private readonly Dictionary<string, string> _substitutes;
        public SubstitutingEncryptor(IFieldEncryptor inner, Dictionary<string, string> substitutes)
        {
            _inner = inner;
            _substitutes = substitutes;
        }
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => _inner.EncryptAsync(_substitutes.TryGetValue(fieldName, out var text) ? Encoding.UTF8.GetBytes(text) : plaintext, fieldName, context, cancellationToken);
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => _inner.DecryptAsync(ciphertext, fieldName, context, cancellationToken);
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly System.Globalization.CultureInfo _previous = System.Globalization.CultureInfo.CurrentCulture;
        private readonly System.Globalization.CultureInfo _previousUi = System.Globalization.CultureInfo.CurrentUICulture;
        public CultureScope(string name)
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(name);
            System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = culture;
        }
        public void Dispose()
        {
            System.Globalization.CultureInfo.CurrentCulture = _previous;
            System.Globalization.CultureInfo.CurrentUICulture = _previousUi;
        }
    }
}
