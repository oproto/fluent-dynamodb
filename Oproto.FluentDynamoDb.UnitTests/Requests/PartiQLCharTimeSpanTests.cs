using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.Requests;

/// <summary>
/// PartiQL parameters of type char and TimeSpan follow the entity stored form (issue #285).
/// </summary>
public class PartiQLCharTimeSpanTests
{
    private class Row : IDynamoDbEntity
    {
        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null)
            where TSelf : IDynamoDbEntity => new();

        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options, KeyInputMode keyInputMode)
            where TSelf : IDynamoDbEntity => new();

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity => (TSelf)(object)new Row();

        public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null)
            where TSelf : IDynamoDbEntity => (TSelf)(object)new Row();

        public static Task<TSelf> FromDynamoDbAsync<TSelf>(IList<Dictionary<string, AttributeValue>> items, IBlobStorageProvider? blobProvider, IFieldEncryptor? fieldEncryptor, FluentDynamoDbOptions? options, CancellationToken cancellationToken)
            where TSelf : IDynamoDbEntity => Task.FromResult((TSelf)(object)new Row());

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => string.Empty;
        public static bool MatchesEntity(Dictionary<string, AttributeValue> item) => true;
        public static bool RequiresWriteTransaction => false;

        public static EntityMetadata GetEntityMetadata() => new()
        {
            TableName = "Test",
            Properties = Array.Empty<PropertyMetadata>(),
            Indexes = Array.Empty<IndexMetadata>(),
            Relationships = Array.Empty<RelationshipMetadata>()
        };
    }

    private static ExecuteStatementRequest Build(string statement, params object[] parameters)
    {
        var builder = new PartiQLRequestBuilder<Row>(Substitute.For<Amazon.DynamoDBv2.IAmazonDynamoDB>());
        builder.WithStatement(statement, parameters);
        return builder.ToRequest();
    }

    [Fact]
    public void TimeSpanParameter_IsTicksAsNumber()
    {
        var request = Build("SELECT * FROM T WHERE ts > {0}", TimeSpan.FromDays(-2));

        request.Parameters.Should().ContainSingle().Which.N.Should().Be("-1728000000000");
    }

    [Fact]
    public void TimeSpanParameterWithExplicitFormat_KeepsTheCallersText()
    {
        var request = Build("SELECT * FROM T WHERE ts = {0:c}", TimeSpan.FromMinutes(90));

        request.Parameters.Should().ContainSingle().Which.S.Should().Be("01:30:00");
    }

    [Fact]
    public void CharParameter_IsOneCharacterString()
    {
        var request = Build("SELECT * FROM T WHERE c = {0}", 'z');

        request.Parameters.Should().ContainSingle().Which.S.Should().Be("z");
    }
}
