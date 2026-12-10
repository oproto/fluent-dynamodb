using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Storage;

namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Issue #395: the numeric key of a <see cref="DynamicTable"/> is the invariant text of the number under every
/// culture. A culture whose negative sign is not the hyphen-minus (sv-SE writes U+2212) must not change the key.
/// </summary>
public class DynamicTableNumericKeyCultureTests
{
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "sv-SE", "fr-FR" }.Select(c => new object[] { c });

    private static async Task WithCultureAsync(string name, Func<Task> action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            await action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static DynamicTable CreateTable(IAmazonDynamoDB client) =>
        new(client, "numeric-keys", new DynamicTableKeyOptions
        {
            PartitionKeyName = "pk",
            PartitionKeyType = ScalarAttributeType.N,
            SortKeyName = "sk",
            SortKeyType = ScalarAttributeType.N
        });

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task GetAsync_NegativeNumericKeys_AreInvariantText(string culture)
    {
        await WithCultureAsync(culture, async () =>
        {
            var client = Substitute.For<IAmazonDynamoDB>();
            GetItemRequest? captured = null;
            client.GetItemAsync(Arg.Do<GetItemRequest>(r => captured = r), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new GetItemResponse()));

            await CreateTable(client).GetAsync(-1234567L, -7L);

            captured.Should().NotBeNull();
            captured!.Key["pk"].N.Should().Be("-1234567", $"the partition key under {culture}");
            captured.Key["sk"].N.Should().Be("-7", $"the sort key under {culture}");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task DeleteAsync_NegativeNumericKeys_AreInvariantText(string culture)
    {
        await WithCultureAsync(culture, async () =>
        {
            var client = Substitute.For<IAmazonDynamoDB>();
            DeleteItemRequest? captured = null;
            client.DeleteItemAsync(Arg.Do<DeleteItemRequest>(r => captured = r), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new DeleteItemResponse()));

            await CreateTable(client).DeleteAsync(-1234567L, -7L);

            captured.Should().NotBeNull();
            captured!.Key["pk"].N.Should().Be("-1234567", $"the partition key under {culture}");
            captured.Key["sk"].N.Should().Be("-7", $"the sort key under {culture}");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task Update_NegativeNumericKeys_AreInvariantText(string culture)
    {
        await WithCultureAsync(culture, () =>
        {
            var request = CreateTable(Substitute.For<IAmazonDynamoDB>())
                .Update(-1234567L, -7L)
                .ToUpdateItemRequest();

            request.Key["pk"].N.Should().Be("-1234567", $"the partition key under {culture}");
            request.Key["sk"].N.Should().Be("-7", $"the sort key under {culture}");
            return Task.CompletedTask;
        });
    }
}
