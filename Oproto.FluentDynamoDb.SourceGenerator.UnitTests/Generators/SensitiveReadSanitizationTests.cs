using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Pins what the mapper emits for the read of a <c>[Sensitive]</c> or <c>[Encrypted]</c> property (issue #344): no
/// exception that the generated code throws or logs may hold the stored value or the message of the exception that the
/// parse raised. The behavior itself is proven end to end by <c>EncryptedParseFailureLeakTests</c> in the integration tests.
/// </summary>
[Trait("Category", "Unit")]
public class SensitiveReadSanitizationTests
{
    private static EntityModel Entity(params PropertyModel[] properties) => new()
    {
        ClassName = "TestEntity",
        Namespace = "TestNamespace",
        TableName = "test_table",
        HasGeospatialPackage = true,
        Properties = new[]
        {
            new PropertyModel { PropertyName = "Id", AttributeName = "pk", PropertyType = "string", IsPartitionKey = true },
        }.Concat(properties).ToArray(),
    };

    private static PropertyModel Property(string name, string type, bool sensitive, string? format = null) => new()
    {
        PropertyName = name,
        AttributeName = name.ToLowerInvariant(),
        PropertyType = type,
        Format = format,
        Security = sensitive ? new SecurityInfo { IsSensitive = true } : null,
    };

    [Theory]
    [InlineData("DateTime", null)]
    [InlineData("DateOnly", null)]
    [InlineData("Guid", null)]
    [InlineData("DateTime", "yyyy-MM-dd")]
    [InlineData("int", "D5")]
    public void ASensitiveProperty_IsReadThroughTheRedactingFactoryAndASanitizedCatch(string type, string? format)
    {
        var code = MapperGenerator.GenerateEntityImplementation(Entity(Property("Birth", type, sensitive: true, format)));

        code.Should().MatchRegex(@"DynamoDbMappingException\.SensitivePropertyConversionFailed\(\s*typeof\(TestEntity\),\s*""Birth""");
        code.Should().Contain("ex = DynamoDbMappingException.SanitizeSensitiveFailure(\"Birth\"");
        code.Should().NotMatchRegex(@"DynamoDbMappingException\.PropertyConversionFailed\(\s*typeof\(TestEntity\),\s*""Birth""");
    }

    [Fact]
    public void ANonSensitiveProperty_IsReadAsBefore()
    {
        var code = MapperGenerator.GenerateEntityImplementation(Entity(Property("Birth", "DateTime", sensitive: false)));

        code.Should().MatchRegex(@"DynamoDbMappingException\.PropertyConversionFailed\(\s*typeof\(TestEntity\),\s*""Birth""");
        code.Should().NotContain("SensitivePropertyConversionFailed").And.NotContain("SanitizeSensitiveFailure");
    }

    [Fact]
    public void ASensitiveGeoLocation_ThrowsTheRedactedExceptionAndNeverTheCoordinatesOrTheMessage()
    {
        var geo = Property("Where", "GeoLocation", sensitive: true);
        geo.SpatialIndexType = "S2";
        geo.LatitudeAttributeName = "where_lat";
        geo.LongitudeAttributeName = "where_lon";

        var code = MapperGenerator.GenerateEntityImplementation(Entity(geo));

        code.Should().Contain("DynamoDbMappingException.SensitivePropertyConversionFailed(");
        code.Should().NotContain("Latitude: '").And.NotContain("Error: {ex.Message}");
    }

    [Theory]
    [InlineData("DateTime")]
    [InlineData("DateTimeOffset?")]
    public void ASensitiveTtlProperty_IsRedactedOnTheWriteAndTheRead(string type)
    {
        var ttl = Property("ExpiresAt", type, sensitive: true);
        ttl.ComplexType = new ComplexTypeInfo { IsTtl = true };

        var code = MapperGenerator.GenerateEntityImplementation(Entity(ttl));

        code.Should().NotMatchRegex(@"DynamoDbMappingException\.PropertyConversionFailed\(\s*typeof\(TestEntity\),\s*""ExpiresAt""");
        code.Should().MatchRegex(@"DynamoDbMappingException\.SensitivePropertyConversionFailed\(\s*typeof\(TestEntity\),\s*""ExpiresAt""");
        code.Should().NotContain("WithContext(\"TtlValue\"");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheJsonOfABlob_IsDeserializedInATryBlockOnlyForASensitiveProperty(bool sensitive)
    {
        var blob = Property("Doc", "BlobData<Document>", sensitive);
        blob.ComplexType = new ComplexTypeInfo { IsBlobStorage = true, IsJsonBlob = true, BlobDataInnerType = "Document" };
        var code = MapperGenerator.GenerateEntityImplementation(Entity(blob));

        var sanitized = "throw DynamoDbMappingException.SanitizeSensitiveFailure(\"Doc\", typeof(Document), ex);";
        if (sensitive)
        {
            code.Should().Contain(sanitized);
        }
        else
        {
            code.Should().NotContain("SanitizeSensitiveFailure");
        }
    }

    [Fact]
    public void ANonSensitiveGeoLocation_KeepsTheDetailedMessage()
    {
        var geo = Property("Where", "GeoLocation", sensitive: false);
        geo.SpatialIndexType = "S2";

        var code = MapperGenerator.GenerateEntityImplementation(Entity(geo));

        code.Should().Contain("Error: {ex.Message}").And.NotContain("SensitivePropertyConversionFailed");
    }

    [Fact]
    public void TheItemOfAnEntityConstructionFailure_HasTheSensitiveAttributesRedacted()
    {
        var code = MapperGenerator.GenerateEntityImplementation(Entity(
            Property("Birth", "DateTime", sensitive: true),
            Property("Name", "string", sensitive: false)));

        code.Should().Contain("SensitiveDataRedactor.RedactSensitiveFields(");
        code.Should().Contain("new HashSet<string> { \"birth\" }");
    }

    [Fact]
    public void AnEncryptedProperty_IsReadWithATryParseAndThrowsASanitizedFormatException()
    {
        var encrypted = Property("Birth", "DateOnly", sensitive: true);
        encrypted.Security = new SecurityInfo { IsSensitive = true, IsEncrypted = true, EncryptionConfig = new EncryptionConfig() };

        var code = MapperGenerator.GenerateEntityImplementation(Entity(encrypted));

        code.Should().Contain("DateOnly.TryParseExact(BirthString");
        code.Should().Contain("throw new FormatException(\"The decrypted value of 'Birth' is not a valid DateOnly in the expected invariant text form.\");");
        code.Should().NotContain("DateOnly.ParseExact(");
    }
}
