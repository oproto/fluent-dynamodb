using System.Diagnostics.CodeAnalysis;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using SourceGenAccessModifier = Oproto.FluentDynamoDb.SourceGenerator.Models.AccessModifier;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Tests for entities whose computed partition key and computed sort key share a source
/// property (the "daily partition" pattern, GitHub issue #249). The typed overloads must
/// take one parameter per distinct source property, and that parameter must feed both keys.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
    Justification = "Source generator tests require dynamic assembly loading")]
public class SharedSourceKeyTypedOverloadTests
{
    [Fact]
    public void GetTypedOverloadParameters_SameSourceInPkAndSk_ReturnsSingleParameter()
    {
        var entity = CreateEntity(
            pkSources: new[] { "Timestamp" },
            skSources: new[] { "Timestamp" },
            ("Timestamp", "DateTime"));

        var parameters = OverloadParameterResolver.GetTypedOverloadParameters(entity);

        parameters.Should().NotBeNull();
        parameters!.Select(p => $"{p.Type} {p.Name}").Should().Equal("DateTime timestamp");
    }

    [Fact]
    public void GetTypedOverloadParameters_PartiallySharedSources_DeduplicatesAndKeepsFirstSeenOrder()
    {
        // PK: (Timestamp, Region), SK: (Sequence, Timestamp)
        var entity = CreateEntity(
            pkSources: new[] { "Timestamp", "Region" },
            skSources: new[] { "Sequence", "Timestamp" },
            ("Timestamp", "DateTime"), ("Region", "string"), ("Sequence", "int"));

        var parameters = OverloadParameterResolver.GetTypedOverloadParameters(entity);

        parameters.Should().NotBeNull();
        parameters!.Select(p => $"{p.Type} {p.Name}").Should()
            .Equal("DateTime timestamp", "string region", "int sequence");
    }

    [Fact]
    public void GenerateTableClass_SameSourceInPkAndSk_EmitsSingleParameterFeedingBothKeys()
    {
        var entity = CreateEntity(
            pkSources: new[] { "Timestamp" },
            skSources: new[] { "Timestamp" },
            ("Timestamp", "DateTime"));

        var code = TableGenerator.GenerateTableClass(entity.TableName, new List<EntityModel> { entity });

        code.Should().Contain("Get(DateTime timestamp)");
        code.Should().Contain("Delete(DateTime timestamp)");
        code.Should().NotContain("DateTime timestamp, DateTime timestamp");
        code.Should().Contain("Event.Keys.Pk(timestamp)");
        code.Should().Contain("Event.Keys.Sk(timestamp)");
    }

    [Fact]
    public void GeneratedCode_DailyPartitionPattern_CompilesWithoutErrors()
    {
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;

[assembly: FluentDynamoDbSchemaVersion(1, 0)]

namespace TestNamespace
{
    [DynamoDbTable(""events"")]
    public partial class Event
    {
        public DateTime Timestamp { get; set; }

        [PartitionKey]
        [Computed(nameof(Timestamp), Format = ""EVENT#{0:yyyy-MM-dd}"")]
        [DynamoDbAttribute(""pk"")]
        public string PartitionKey { get; set; } = string.Empty;

        [SortKey]
        [Computed(nameof(Timestamp), Format = ""{0:HH:mm:ss.fff}"")]
        [DynamoDbAttribute(""sk"")]
        public string SortKey { get; set; } = string.Empty;
    }
}";

        // CompileAndLoad throws CompilationFailedException on any compile error (CS0100, CS0229 on base).
        var result = DynamicCompilationHelper.CompileAndLoad(
            source,
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new DynamoDbSourceGenerator());

        result.Assembly.GetType("TestNamespace.EventsTable").Should().NotBeNull();
    }

    private static EntityModel CreateEntity(
        string[] pkSources,
        string[] skSources,
        params (string Name, string Type)[] sourceProps)
    {
        var properties = sourceProps.Select(s => new PropertyModel
        {
            PropertyName = s.Name,
            PropertyType = s.Type,
            AttributeName = s.Name.ToLowerInvariant()
        }).ToList();

        properties.Add(new PropertyModel
        {
            PropertyName = "Pk",
            PropertyType = "string",
            AttributeName = "pk",
            IsPartitionKey = true,
            ComputedKey = new ComputedKeyModel { SourceProperties = pkSources, Separator = "#" }
        });
        properties.Add(new PropertyModel
        {
            PropertyName = "Sk",
            PropertyType = "string",
            AttributeName = "sk",
            IsSortKey = true,
            ComputedKey = new ComputedKeyModel { SourceProperties = skSources, Separator = "#" }
        });

        return new EntityModel
        {
            ClassName = "Event",
            Namespace = "TestNamespace",
            TableName = "events",
            Properties = properties.ToArray(),
            Indexes = Array.Empty<IndexModel>(),
            IsScannable = false,
            IsDefault = true,
            EntityPropertyConfig = new EntityPropertyConfig
            {
                Generate = true,
                Modifier = SourceGenAccessModifier.Public
            },
            AccessorConfigs = new List<AccessorConfig>()
        };
    }
}
