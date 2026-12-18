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

    // An [Encrypted] member of a nested map: its attribute name is resolved, and a null value (no data) is captured as before.
    // A value is rejected (issue #392): this test used to assign "s" and assert that it was captured as clear text.
    [Fact]
    public void EncryptedNestedMember_NullAssignmentResolvesTheName()
    {
        var (_, context) = Translate(HostMetadata(withNested: true), x => new HostUpdateModel { Inner = new InnerUpdateModel { Secret = null } });
        context.AttributeNames.AttributeNames.Values.Should().BeEquivalentTo(new[] { "inner_map", "secret_text" });
        context.ParameterMetadata.Should().BeEmpty();
        context.AttributeValues.AttributeValues.Values.Single().NULL.Should().BeTrue();
    }

    [Fact]
    public void EncryptedNestedMember_ValueAssignmentIsRejectedWithoutCapturingIt()
    {
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), HostMetadata(withNested: true), ExpressionValidationMode.None);
        System.Linq.Expressions.Expression<Func<HostUpdateExpressions, HostUpdateModel>> expression =
            x => new HostUpdateModel { Inner = new InnerUpdateModel { Secret = "s" } };
        var translator = new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);
        var act = () => translator.TranslateUpdateExpression(expression, context);
        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*'Inner.Secret'*[Encrypted]*");
        context.AttributeValues.AttributeValues.Should().BeEmpty();
    }

    // A nested member whose attribute name is the camel-case form of its member name has the same attribute name before and after
    // this change, but its Format and declared kind now apply (disclosed under #382 in the changelog).
    private class CamelHostUpdateExpressions
    {
        public CamelInnerUpdateExpressions Inner { get; } = new();
    }

    private class CamelInnerUpdateExpressions
    {
        public UpdateExpressionProperty<DateTime> Day { get; } = new();
    }

    private class CamelHostUpdateModel
    {
        public CamelInnerUpdateModel? Inner { get; set; }
    }

    private class CamelInnerUpdateModel
    {
        public DateTime? Day { get; set; }
        public DateTime? SeenAt { get; set; }
        public decimal? Amount { get; set; }
    }

    private class CamelHost
    {
        public CamelInner Inner { get; set; } = new();
    }

    private class CamelInner
    {
        public DateTime Day { get; set; }
        public DateTime SeenAt { get; set; }
        public decimal Amount { get; set; }
    }

    private static EntityMetadata CamelHostMetadata(bool withNested) => new()
    {
        TableName = "camel",
        Properties = new[]
        {
            new PropertyMetadata
            {
                PropertyName = "Inner", AttributeName = "inner", PropertyType = typeof(object),
                NestedMetadata = withNested
                    ? () => new EntityMetadata
                    {
                        TableName = "camelInner",
                        Properties = new[]
                        {
                            new PropertyMetadata { PropertyName = "Day", AttributeName = "day", PropertyType = typeof(DateTime), Format = "yyyy-MM-dd" },
                            new PropertyMetadata { PropertyName = "SeenAt", AttributeName = "seenAt", PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc },
                            new PropertyMetadata { PropertyName = "Amount", AttributeName = "amount", PropertyType = typeof(decimal), Format = "F2" },
                        }
                    }
                    : null
            },
        }
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CamelCaseNestedMemberWithFormatOrKind_UpdateAppliesThemOnlyWithNestedMetadata(bool withNested)
    {
        var local = new DateTime(2025, 3, 3, 22, 30, 0, 123, DateTimeKind.Local);
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), CamelHostMetadata(withNested), ExpressionValidationMode.None);
        new UpdateExpressionTranslator(null, null, null, null).TranslateUpdateExpression<CamelHostUpdateExpressions, CamelHostUpdateModel>(
            x => new CamelHostUpdateModel { Inner = new CamelInnerUpdateModel { Day = local, SeenAt = local, Amount = 3.5m } }, context);
        context.AttributeNames.AttributeNames.Values.Should().BeEquivalentTo(new[] { "inner", "day", "seenAt", "amount" }, "the name is the same either way");
        var values = context.AttributeValues.AttributeValues.Values.ToArray();
        if (withNested)
        {
            // Day: Format only, so the clock of the value; SeenAt: declared Utc; Amount: Format F2 gives text
            values.Select(v => v.S).Should().BeEquivalentTo(new[]
            {
                local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                "3.50",
            });
        }
        else
        {
            values.Select(v => v.S).Where(s => s != null).Should().OnlyContain(s => s == local.ToString("O", CultureInfo.InvariantCulture));
            values.Single(v => v.N != null).N.Should().Be("3.5");
        }
    }

    [Fact]
    public void CamelCaseNestedMemberWithFormatOrKind_ConditionAppliesThem()
    {
        var local = new DateTime(2025, 3, 3, 22, 30, 0, 123, DateTimeKind.Local);
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), CamelHostMetadata(withNested: true), ExpressionValidationMode.None);
        new ExpressionTranslator().Translate<CamelHost>(x => x.Inner.Day == local && x.Inner.SeenAt == local && x.Inner.Amount == 3.5m, context);
        context.AttributeValues.AttributeValues.Values.Select(v => v.S).Should().BeEquivalentTo(new[]
        {
            local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            "3.50",
        });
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
