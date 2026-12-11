using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Projection redesign stage 5 (#259): the generated <c>GetEntityMetadata()</c> of a projection and of a
/// keys-only record holds, for each mapped property, the same key flags, supported operations, key format,
/// format, encryption flags and DateTimeKind as the entity (invariant I6). The tests compile an entity, a
/// projection of it and a keys-only index with the real generator and compare the metadata objects.
/// </summary>
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
    Justification = "Source generator integration tests require dynamic assembly loading")]
[Trait("Category", "Unit")]
public class ProjectionQueryableMetadataTests
{
    private const string Source = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;

namespace TestNamespace
{
    [DynamoDbTable(""orders"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER"")]
    public partial class Order
    {
        [PartitionKey(Prefix = ""CUSTOMER"")]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;

        [SortKey(Prefix = ""ORDER"", Separator = ""_"")]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;

        [GsiPartitionKey(""status-index"", Name = ""StatusIndex"", ProjectionType = ProjectionType.KeysOnly)]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;

        [GsiPartitionKey(""category-index"", Name = ""CategoryIndex"")]
        [DynamoDbAttribute(""category"")]
        public string Category { get; set; } = string.Empty;

        [GsiSortKey(""category-index"")]
        [DynamoDbAttribute(""created"", Format = ""yyyy-MM-dd"", DateTimeKind = DateTimeKind.Utc)]
        public DateTime Created { get; set; }

        [LsiSortKey(""amount-index"", Name = ""AmountIndex"")]
        [DynamoDbAttribute(""amount"")]
        public decimal Amount { get; set; }

        [Encrypted]
        [Sensitive]
        [DynamoDbAttribute(""ssn"")]
        public string? Ssn { get; set; }

        [DynamoDbAttribute(""note"")]
        public string? Note { get; set; }

        [TimeToLive]
        [DynamoDbAttribute(""expires"")]
        public DateTime ExpiresAt { get; set; }
    }

    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;

        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;

        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;

        [DynamoDbAttribute(""category"")]
        public string Category { get; set; } = string.Empty;

        [DynamoDbAttribute(""created"")]
        public DateTime Created { get; set; }

        [DynamoDbAttribute(""amount"")]
        public decimal Amount { get; set; }

        [DynamoDbAttribute(""ssn"")]
        public string? Ssn { get; set; }
    }

    [DynamoDbProjection(typeof(Order))]
    public partial class NoteOnly
    {
        [DynamoDbAttribute(""note"")]
        public string? Note { get; set; }
    }
}";

    // Computed key on a multi-entity table, and a projection of one of its entities.
    private const string ComputedKeySource = @"
using System;
using Oproto.FluentDynamoDb.Attributes;

namespace TestNamespace
{
    public partial class EventsTable { }

    [DynamoDbTable(typeof(EventsTable), IsDefault = true)]
    public partial class Event
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        [Computed(""Year"", ""Month"", Separator = ""#"")]
        public string Pk { get; set; } = string.Empty;

        [Extracted(""Pk"", 0)]
        public int Year { get; set; }

        [Extracted(""Pk"", 1)]
        public int Month { get; set; }

        [SortKey(Prefix = ""EVT"")]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;

        [DynamoDbAttribute(""title"")]
        public string? Title { get; set; }
    }

    [DynamoDbTable(typeof(EventsTable))]
    public partial class Venue
    {
        [PartitionKey(Prefix = ""VENUE"")]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;

        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;

        [DynamoDbAttribute(""city"")]
        public string? City { get; set; }
    }

    [DynamoDbProjection(typeof(Event))]
    public partial class EventView
    {
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;

        public int Year { get; set; }

        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;

        [DynamoDbAttribute(""title"")]
        public string? Title { get; set; }
    }
}";

    private static Assembly Compile(string source) =>
        DynamicCompilationHelper.CompileAndLoad(
            source,
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new DynamoDbSourceGenerator()).Assembly;

    private static EntityMetadata Metadata(Assembly assembly, string typeName)
    {
        var type = assembly.GetType(typeName)
            ?? throw new InvalidOperationException($"{typeName} not found in the compiled assembly");
        return (EntityMetadata)type.GetMethod("GetEntityMetadata", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;
    }

    private static void AssertSamePropertyMetadata(PropertyMetadata actual, PropertyMetadata expected)
    {
        actual.PropertyName.Should().Be(expected.PropertyName);
        actual.AttributeName.Should().Be(expected.AttributeName);
        actual.PropertyType.Should().Be(expected.PropertyType, $"the type of {expected.PropertyName}");
        actual.IsPartitionKey.Should().Be(expected.IsPartitionKey, $"IsPartitionKey of {expected.PropertyName}");
        actual.IsSortKey.Should().Be(expected.IsSortKey, $"IsSortKey of {expected.PropertyName}");
        actual.IsCollection.Should().Be(expected.IsCollection, $"IsCollection of {expected.PropertyName}");
        actual.IsNullable.Should().Be(expected.IsNullable, $"IsNullable of {expected.PropertyName}");
        actual.SupportedOperations.Should().Equal(expected.SupportedOperations, $"SupportedOperations of {expected.PropertyName}");
        actual.KeyFormat?.Prefix.Should().Be(expected.KeyFormat?.Prefix, $"KeyFormat.Prefix of {expected.PropertyName}");
        actual.KeyFormat?.Separator.Should().Be(expected.KeyFormat?.Separator, $"KeyFormat.Separator of {expected.PropertyName}");
        (actual.KeyFormat == null).Should().Be(expected.KeyFormat == null, $"KeyFormat of {expected.PropertyName}");
        actual.Format.Should().Be(expected.Format, $"Format of {expected.PropertyName}");
        actual.IsEncrypted.Should().Be(expected.IsEncrypted, $"IsEncrypted of {expected.PropertyName}");
        actual.IsSensitive.Should().Be(expected.IsSensitive, $"IsSensitive of {expected.PropertyName}");
        actual.IsBlobStored.Should().Be(expected.IsBlobStored, $"IsBlobStored of {expected.PropertyName}");
        actual.DateTimeKind.Should().Be(expected.DateTimeKind, $"DateTimeKind of {expected.PropertyName}");
    }

    private static void AssertSameIndexMetadata(IndexMetadata actual, IndexMetadata expected)
    {
        actual.IndexName.Should().Be(expected.IndexName);
        actual.IndexType.Should().Be(expected.IndexType);
        actual.PartitionKeyProperty.Should().Be(expected.PartitionKeyProperty);
        actual.SortKeyProperty.Should().Be(expected.SortKeyProperty);
        actual.PartitionKeyAttributeName.Should().Be(expected.PartitionKeyAttributeName);
        actual.PartitionKeyAttributeType.Should().Be(expected.PartitionKeyAttributeType);
        actual.SortKeyAttributeName.Should().Be(expected.SortKeyAttributeName);
        actual.SortKeyAttributeType.Should().Be(expected.SortKeyAttributeType);
        actual.ProjectionType.Should().Be(expected.ProjectionType);
        actual.KeyFormat.Should().Be(expected.KeyFormat);
        actual.ProjectedProperties.Should().Equal(expected.ProjectedProperties);
        actual.HasProjectionModel.Should().Be(expected.HasProjectionModel);
    }

    [Fact]
    public void Projection_TableAndKeyMetadata_IsTheSourceEntitys()
    {
        var assembly = Compile(Source);
        var entity = Metadata(assembly, "TestNamespace.Order");
        var projection = Metadata(assembly, "TestNamespace.OrderSummary");

        projection.TableName.Should().Be(entity.TableName);
        projection.EntityDiscriminator.Should().Be("ORDER").And.Be(entity.EntityDiscriminator);
        projection.PartitionKeyAttributeName.Should().Be(entity.PartitionKeyAttributeName);
        projection.PartitionKeyAttributeType.Should().Be(entity.PartitionKeyAttributeType);
        projection.SortKeyAttributeName.Should().Be(entity.SortKeyAttributeName);
        projection.SortKeyAttributeType.Should().Be(entity.SortKeyAttributeType);
        projection.TtlAttributeName.Should().Be("expires").And.Be(entity.TtlAttributeName);
        projection.IsMultiItemEntity.Should().BeFalse();
        projection.RequiresWriteTransaction.Should().BeFalse();
        projection.Relationships.Should().BeEmpty();
    }

    [Fact]
    public void Projection_Properties_AreTheProjectedOnesWithTheEntitysFlagsAndOperations()
    {
        var assembly = Compile(Source);
        var entity = Metadata(assembly, "TestNamespace.Order");
        var projection = Metadata(assembly, "TestNamespace.OrderSummary");

        projection.Properties.Select(p => p.PropertyName).Should()
            .Equal("Pk", "Sk", "Status", "Category", "Created", "Amount", "Ssn");
        foreach (var property in projection.Properties)
        {
            var source = entity.Properties.Single(p => p.PropertyName == property.PropertyName);
            AssertSamePropertyMetadata(property, source);
            property.SupportedOperations.Should().NotBeNullOrEmpty($"{property.PropertyName} must be queryable");
        }
    }

    [Fact]
    public void Projection_KeyFlagsAndOperations_FollowTheTableKeys()
    {
        var projection = Metadata(Compile(Source), "TestNamespace.OrderSummary");

        var pk = projection.Properties.Single(p => p.PropertyName == "Pk");
        pk.IsPartitionKey.Should().BeTrue();
        pk.SupportedOperations.Should().Equal(DynamoDbOperation.Equals);
        pk.KeyFormat!.Prefix.Should().Be("CUSTOMER");

        var sk = projection.Properties.Single(p => p.PropertyName == "Sk");
        sk.IsSortKey.Should().BeTrue();
        sk.SupportedOperations.Should().Equal(
            DynamoDbOperation.Equals, DynamoDbOperation.BeginsWith, DynamoDbOperation.Between,
            DynamoDbOperation.GreaterThan, DynamoDbOperation.LessThan);
        sk.KeyFormat!.Prefix.Should().Be("ORDER");
        sk.KeyFormat.Separator.Should().Be("_");

        var category = projection.Properties.Single(p => p.PropertyName == "Category");
        category.IsPartitionKey.Should().BeFalse("a GSI key is not a table key");
        category.SupportedOperations.Should().Equal(
            DynamoDbOperation.Equals, DynamoDbOperation.GreaterThan, DynamoDbOperation.LessThan,
            DynamoDbOperation.Contains, DynamoDbOperation.In);
    }

    [Fact]
    public void Projection_FormatDateTimeKindAndSecurityFlags_ArePropagatedFromTheSource()
    {
        var projection = Metadata(Compile(Source), "TestNamespace.OrderSummary");

        var created = projection.Properties.Single(p => p.PropertyName == "Created");
        created.Format.Should().Be("yyyy-MM-dd");
        created.DateTimeKind.Should().Be(DateTimeKind.Utc);

        var ssn = projection.Properties.Single(p => p.PropertyName == "Ssn");
        ssn.IsEncrypted.Should().BeTrue("flags must reach the translator so a future #251 fix covers projections");
        ssn.IsSensitive.Should().BeTrue();
        ssn.IsNullable.Should().BeTrue();
    }

    [Fact]
    public void Projection_Indexes_AreEveryIndexOfTheSourceEntity()
    {
        var assembly = Compile(Source);
        var entity = Metadata(assembly, "TestNamespace.Order");

        // Also for a projection that lacks the index key properties: the entries are harmless.
        foreach (var typeName in new[] { "TestNamespace.OrderSummary", "TestNamespace.NoteOnly" })
        {
            var projection = Metadata(assembly, typeName);
            projection.Indexes.Select(i => i.IndexName).Should().Equal(entity.Indexes.Select(i => i.IndexName));
            projection.Indexes.Select(i => i.IndexName).Should()
                .BeEquivalentTo("status-index", "category-index", "amount-index");
            for (var i = 0; i < entity.Indexes.Length; i++)
            {
                AssertSameIndexMetadata(projection.Indexes[i], entity.Indexes[i]);
            }
        }
    }

    [Fact]
    public void Projection_WithoutKeyProperties_HasOnlyItsOwnProperties()
    {
        var projection = Metadata(Compile(Source), "TestNamespace.NoteOnly");

        projection.Properties.Should().ContainSingle().Which.PropertyName.Should().Be("Note");
        projection.Properties[0].IsPartitionKey.Should().BeFalse();
        projection.Properties[0].SupportedOperations.Should().NotBeEmpty();
    }

    [Fact]
    public void Projection_OmitsComputedAndExtractedMetadata()
    {
        var assembly = Compile(ComputedKeySource);
        var entity = Metadata(assembly, "TestNamespace.Event");
        var projection = Metadata(assembly, "TestNamespace.EventView");

        // The computed partition key keeps its key flag and operations, as on the entity.
        var pk = projection.Properties.Single(p => p.PropertyName == "Pk");
        AssertSamePropertyMetadata(pk, entity.Properties.Single(p => p.PropertyName == "Pk"));
        pk.IsPartitionKey.Should().BeTrue();
        projection.Properties.Should().OnlyContain(p =>
            p.ComputedField == null && p.ExtractedField == null && p.ComputedFieldTargets == null,
            "projections are read-only");
        // [Extracted] properties are not stored attributes
        projection.Properties.Select(p => p.PropertyName).Should().NotContain("Year");
    }

    [Fact]
    public void Projection_OnMultiEntityTable_UsesItsSourceEntitysMetadata()
    {
        var assembly = Compile(ComputedKeySource);
        var entity = Metadata(assembly, "TestNamespace.Event");
        var projection = Metadata(assembly, "TestNamespace.EventView");

        projection.TableName.Should().Be(entity.TableName);
        projection.PartitionKeyAttributeName.Should().Be("pk");
        projection.SortKeyAttributeName.Should().Be("sk");
        projection.Properties.Single(p => p.PropertyName == "Sk").KeyFormat!.Prefix.Should().Be("EVT");
    }

    [Fact]
    public void Projection_GetPartitionKey_DelegatesToTheSourceEntity()
    {
        var assembly = Compile(ComputedKeySource);
        var projectionType = assembly.GetType("TestNamespace.EventView")!;
        var getPartitionKey = projectionType.GetMethod("GetPartitionKey", BindingFlags.Public | BindingFlags.Static)!;
        var item = new Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>
        {
            ["pk"] = new() { S = "2024#12" },
            ["sk"] = new() { S = "EVT#1" },
        };

        var projectionResult = getPartitionKey.Invoke(null, new object[] { item });
        var entityResult = assembly.GetType("TestNamespace.Event")!
            .GetMethod("GetPartitionKey", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, new object[] { item });

        projectionResult.Should().Be(entityResult);
    }

    [Fact]
    public void KeysOnlyRecord_Properties_AreItsKeysWithTheEntitysFlagsAndOperations()
    {
        var assembly = Compile(Source);
        var entity = Metadata(assembly, "TestNamespace.Order");
        var record = Metadata(assembly, "TestNamespace.OrdersTable+StatusIndexKeysProjection");

        record.TableName.Should().Be(entity.TableName);
        record.PartitionKeyAttributeName.Should().Be(entity.PartitionKeyAttributeName);
        record.SortKeyAttributeName.Should().Be(entity.SortKeyAttributeName);
        // GSI partition key first, then the table keys
        record.Properties.Select(p => p.PropertyName).Should().Equal("Status", "Pk", "Sk");
        foreach (var property in record.Properties)
        {
            AssertSamePropertyMetadata(property, entity.Properties.Single(p => p.PropertyName == property.PropertyName));
            property.SupportedOperations.Should().NotBeNullOrEmpty();
        }
        record.Properties.Single(p => p.PropertyName == "Pk").IsPartitionKey.Should().BeTrue();
        record.Properties.Single(p => p.PropertyName == "Sk").IsSortKey.Should().BeTrue();
        record.Properties.Single(p => p.PropertyName == "Status").IsPartitionKey.Should().BeFalse();
    }

    [Fact]
    public void KeysOnlyRecord_Indexes_HoldsOnlyTheOwningIndex()
    {
        var assembly = Compile(Source);
        var entity = Metadata(assembly, "TestNamespace.Order");
        var record = Metadata(assembly, "TestNamespace.OrdersTable+StatusIndexKeysProjection");

        var index = record.Indexes.Should().ContainSingle().Subject;
        AssertSameIndexMetadata(index, entity.Indexes.Single(i => i.IndexName == "status-index"));
        index.HasProjectionModel.Should().BeTrue();
        index.ProjectedProperties.Should().Equal("status", "pk", "sk");
    }

    [Fact]
    public void KeysOnlyRecord_OnLsi_HoldsTheLsiAndTheTableKeys()
    {
        const string source = @"
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;

namespace TestNamespace
{
    [DynamoDbTable(""orders"")]
    public partial class Order
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;

        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;

        [LsiSortKey(""status-index"", Name = ""StatusIndex"", ProjectionType = ProjectionType.KeysOnly)]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }
}";
        var assembly = Compile(source);
        var entity = Metadata(assembly, "TestNamespace.Order");
        var record = Metadata(assembly, "TestNamespace.OrdersTable+StatusIndexKeysProjection");

        record.Properties.Select(p => p.PropertyName).Should().Equal("Pk", "Status", "Sk");
        foreach (var property in record.Properties)
        {
            AssertSamePropertyMetadata(property, entity.Properties.Single(p => p.PropertyName == property.PropertyName));
        }
        var index = record.Indexes.Should().ContainSingle().Subject;
        AssertSameIndexMetadata(index, entity.Indexes.Single());
        index.IndexType.Should().Be(IndexType.LocalSecondaryIndex);
    }

    // The projection property carries no [JsonBlob] or [BlobStorage] (the source decides), so the metadata is where a lambda condition
    // on a projection learns that the stored shape is not a native list or map (review of #390).
    [Fact]
    public void Projection_OfAJsonBlobAndABlobStorageProperty_HasIsBlobStoredLikeTheEntity()
    {
        const string source = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace TestNamespace
{
    [DynamoDbTable(""items"")]
    public partial class Item
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [JsonBlob]
        [DynamoDbAttribute(""slots_json"", DateTimeKind = DateTimeKind.Utc)]
        public List<DateTime> SlotsJson { get; set; } = new();
        [BlobStorage]
        [DynamoDbAttribute(""doc"")]
        public BlobData<byte[]>? Document { get; set; }
        [DynamoDbAttribute(""slots"", DateTimeKind = DateTimeKind.Utc)]
        public List<DateTime> Slots { get; set; } = new();
    }
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {
        public string Pk { get; set; } = string.Empty;
        public List<DateTime> SlotsJson { get; set; } = new();
        public BlobData<byte[]>? Document { get; set; }
        public List<DateTime> Slots { get; set; } = new();
    }
}";
        var assembly = Compile(source);
        var entity = Metadata(assembly, "TestNamespace.Item");
        var projection = Metadata(assembly, "TestNamespace.ItemView");
        foreach (var metadata in new[] { entity, projection })
        {
            metadata.Properties.Single(p => p.PropertyName == "SlotsJson").IsBlobStored.Should().BeTrue();
            metadata.Properties.Single(p => p.PropertyName == "Document").IsBlobStored.Should().BeTrue();
            metadata.Properties.Single(p => p.PropertyName == "Slots").IsBlobStored.Should().BeFalse("a native list is stored as L");
            metadata.Properties.Single(p => p.PropertyName == "Pk").IsBlobStored.Should().BeFalse();
        }
        foreach (var property in projection.Properties)
        {
            AssertSamePropertyMetadata(property, entity.Properties.Single(p => p.PropertyName == property.PropertyName));
        }
    }
}
