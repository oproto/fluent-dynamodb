using System.Globalization;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Utility;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #382: a path through a nested map resolves the attribute name, format and declared kind of the nested property
/// from <see cref="PropertyMetadata.NestedMetadata"/>; a path that the metadata does not describe keeps the camel-case name of the
/// C# property (the behavior with hand-written metadata).
/// </summary>
public class NestedPropertyMetadataTests
{
    private class HostUpdateExpressions
    {
        public UpdateExpressionProperty<string> Id { get; } = new();
        public InnerUpdateExpressions Inner { get; } = new();
    }

    private class InnerUpdateExpressions
    {
        public UpdateExpressionProperty<DateTime> AtUtc { get; } = new();
    }

    private class HostUpdateModel
    {
        public string? Id { get; set; }
        public InnerUpdateModel? Inner { get; set; }
    }

    private class InnerUpdateModel
    {
        public DateTime? AtUtc { get; set; }
        public DateTime? AtDate { get; set; }
        public string? DisplayName { get; set; }
        public string? Secret { get; set; }
        public DeepUpdateModel? Deep { get; set; }
    }

    private class DeepUpdateModel
    {
        public DateTime? SeenAt { get; set; }
    }

    private static EntityMetadata InnerMetadata(bool withDeep) => new()
    {
        TableName = "inner",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "AtUtc", AttributeName = "at_utc", PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc },
            new PropertyMetadata { PropertyName = "AtDate", AttributeName = "at_date", PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd" },
            new PropertyMetadata { PropertyName = "DisplayName", AttributeName = "display_name", PropertyType = typeof(string) },
            new PropertyMetadata { PropertyName = "Secret", AttributeName = "secret_text", PropertyType = typeof(string), IsEncrypted = true },
            withDeep
                ? new PropertyMetadata
                {
                    PropertyName = "Deep", AttributeName = "deep_map", PropertyType = typeof(object),
                    NestedMetadata = () => new EntityMetadata
                    {
                        TableName = "deep",
                        Properties = new[] { new PropertyMetadata { PropertyName = "SeenAt", AttributeName = "seen_at", PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc } }
                    }
                }
                : new PropertyMetadata { PropertyName = "Deep", AttributeName = "deep_map", PropertyType = typeof(object) },
        }
    };

    private static EntityMetadata HostMetadata(bool withNested, bool withDeep = true) => new()
    {
        TableName = "hosts",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
            new PropertyMetadata
            {
                PropertyName = "Inner", AttributeName = "inner_map", PropertyType = typeof(object),
                NestedMetadata = withNested ? () => InnerMetadata(withDeep) : null
            },
        }
    };

    private static (string Expression, ExpressionContext Context) Translate(
        EntityMetadata metadata, System.Linq.Expressions.Expression<Func<HostUpdateExpressions, HostUpdateModel>> lambda)
    {
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
        var expression = new UpdateExpressionTranslator(null, null, null, null).TranslateUpdateExpression(lambda, context);
        return (expression, context);
    }

    [Fact]
    public void WithNestedMetadata_TheAttributeNamesAreTheMappedNames()
    {
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
        var (_, context) = Translate(HostMetadata(withNested: true), x => new HostUpdateModel
        {
            Inner = new InnerUpdateModel { AtUtc = local, DisplayName = "n", Deep = new DeepUpdateModel { SeenAt = local } }
        });
        context.AttributeNames.AttributeNames.Values.Should().BeEquivalentTo(new[] { "inner_map", "at_utc", "display_name", "deep_map", "seen_at" });
        var texts = context.AttributeValues.AttributeValues.Values.Select(v => v.S).ToArray();
        texts.Should().Contain(local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        texts.Should().Contain("n");
    }

    [Fact]
    public void WithNestedMetadata_TheFormatIsAppliedAfterTheKind()
    {
        var local = new DateTime(2025, 3, 3, 22, 30, 0, DateTimeKind.Local);
        var (_, context) = Translate(HostMetadata(withNested: true), x => new HostUpdateModel { Inner = new InnerUpdateModel { AtDate = local } });
        context.AttributeValues.AttributeValues.Values.Single().S.Should().Be(local.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void WithoutNestedMetadata_TheNameIsTheCamelCaseNameAndTheValueIsNotConverted()
    {
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
        var (_, context) = Translate(HostMetadata(withNested: false), x => new HostUpdateModel { Inner = new InnerUpdateModel { AtUtc = local, DisplayName = "n" } });
        context.AttributeNames.AttributeNames.Values.Should().BeEquivalentTo(new[] { "inner_map", "atUtc", "displayName" });
        context.AttributeValues.AttributeValues.Values.Select(v => v.S).Should().Contain(local.ToString("O", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void WhereTheMetadataStopsDescribingThePath_TheDeeperSegmentsKeepTheFallback()
    {
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
        var (_, context) = Translate(HostMetadata(withNested: true, withDeep: false), x => new HostUpdateModel
        {
            Inner = new InnerUpdateModel { Deep = new DeepUpdateModel { SeenAt = local } }
        });
        context.AttributeNames.AttributeNames.Values.Should().BeEquivalentTo(new[] { "inner_map", "deep_map", "seenAt" });
        context.AttributeValues.AttributeValues.Values.Single().S.Should().Be(local.ToString("O", CultureInfo.InvariantCulture));
    }

    // An [Encrypted] member of a nested map is still captured without the entity's encryption marking: the request builder encrypts
    // from the metadata of the entity, and this change does not alter that. Its attribute name is resolved.
    [Fact]
    public void EncryptedNestedMember_ResolvesTheNameAndKeepsTheValueHandling()
    {
        var (_, context) = Translate(HostMetadata(withNested: true), x => new HostUpdateModel { Inner = new InnerUpdateModel { Secret = "s" } });
        context.AttributeNames.AttributeNames.Values.Should().BeEquivalentTo(new[] { "inner_map", "secret_text" });
        context.ParameterMetadata.Should().BeEmpty();
        context.AttributeValues.AttributeValues.Values.Single().S.Should().Be("s");
    }

    [Fact]
    public void Resolve_ReturnsNullForShortPathsAndUnknownSegments()
    {
        var metadata = HostMetadata(withNested: true);
        NestedPropertyMetadata.Resolve(metadata, new[] { "Inner" }).Should().BeNull("a path of one segment is a property of the entity");
        NestedPropertyMetadata.Resolve(metadata, new[] { "Inner", "Missing" }).Should().BeNull();
        NestedPropertyMetadata.Resolve(metadata, new[] { "Missing", "AtUtc" }).Should().BeNull();
        NestedPropertyMetadata.Resolve(null, new[] { "Inner", "AtUtc" }).Should().BeNull();
        NestedPropertyMetadata.Resolve(metadata, new[] { "Inner", "AtUtc" })!.AttributeName.Should().Be("at_utc");
        NestedPropertyMetadata.Resolve(metadata, new[] { "Inner", "Deep", "SeenAt" })!.AttributeName.Should().Be("seen_at");
    }
}
