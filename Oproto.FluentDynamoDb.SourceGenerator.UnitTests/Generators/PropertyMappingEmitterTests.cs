using System.Text;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Direct tests of the shared property-level emitter entry points. The entity output as a whole is
/// pinned by the regeneration diff and by the existing generator tests.
/// </summary>
[Trait("Category", "Unit")]
public class PropertyMappingEmitterTests
{
    [Fact]
    public void EmitUsings_WithoutGeospatial_WritesTheEighteenSharedUsings()
    {
        var sb = new StringBuilder();

        PropertyMappingEmitter.EmitUsings(sb, hasGeospatial: false);

        var lines = Lines(sb);
        lines.Should().HaveCount(18);
        lines.Should().OnlyContain(l => l.StartsWith("using ") && l.EndsWith(";"));
        lines.First().Should().Be("using System;");
        lines.Last().Should().Be("using Oproto.FluentDynamoDb.Context;");
        lines.Should().NotContain(l => l.Contains("Geospatial"));
    }

    [Fact]
    public void EmitUsings_WithGeospatial_AppendsTheGeospatialNamespaces()
    {
        var sb = new StringBuilder();

        PropertyMappingEmitter.EmitUsings(sb, hasGeospatial: true);

        var lines = Lines(sb);
        lines.Should().HaveCount(21);
        lines.Skip(18).Should().Equal(
            "using Oproto.FluentDynamoDb.Geospatial.GeoHash;",
            "using Oproto.FluentDynamoDb.Geospatial.S2;",
            "using Oproto.FluentDynamoDb.Geospatial.H3;");
    }

    [Fact]
    public void RequiresAsync_IsTrueOnlyForEncryptedAndBlobStorageProperties()
    {
        var plain = new PropertyModel { PropertyName = "Name", PropertyType = "string" };
        var encrypted = new PropertyModel { PropertyName = "Secret", PropertyType = "string", Security = new SecurityInfo { IsEncrypted = true } };
        var blob = new PropertyModel { PropertyName = "Doc", PropertyType = "string", ComplexType = new ComplexTypeInfo { IsBlobStorage = true } };
        var map = new PropertyModel { PropertyName = "Address", PropertyType = "Address", ComplexType = new ComplexTypeInfo { IsMap = true } };

        PropertyMappingEmitter.RequiresAsync(plain).Should().BeFalse();
        PropertyMappingEmitter.RequiresAsync(encrypted).Should().BeTrue();
        PropertyMappingEmitter.RequiresAsync(blob).Should().BeTrue();
        PropertyMappingEmitter.RequiresAsync(map).Should().BeFalse();
    }

    [Fact]
    public void MappingTarget_From_CopiesTheEntityValuesAndFindsTheKeys()
    {
        var pk = new PropertyModel { PropertyName = "Pk", AttributeName = "pk", PropertyType = "string", IsPartitionKey = true };
        var sk = new PropertyModel { PropertyName = "Sk", AttributeName = "sk", PropertyType = "string", IsSortKey = true };
        var entity = new EntityModel
        {
            ClassName = "Order",
            HasGeospatialPackage = true,
            Properties = new[] { pk, sk },
            Indexes = new[] { new IndexModel { IndexName = "gsi1" } }
        };

        var target = MappingTarget.From(entity);

        target.TypeName.Should().Be("Order");
        target.HasGeospatialPackage.Should().BeTrue();
        target.Properties.Should().Equal(pk, sk);
        target.Indexes.Should().HaveCount(1);
        target.PartitionKeyProperty.Should().BeSameAs(entity.PartitionKeyProperty);
        target.SortKeyProperty.Should().BeSameAs(entity.SortKeyProperty);
    }

    [Fact]
    public void EmitRead_StringProperty_ReadsTheAttributeIntoTheEntityVariable()
    {
        var property = new PropertyModel { PropertyName = "Name", AttributeName = "name", PropertyType = "string" };
        var target = new MappingTarget("Customer", false, new[] { property }, Array.Empty<IndexModel>());
        var sb = new StringBuilder();

        PropertyMappingEmitter.EmitRead(sb, property, target);

        var code = sb.ToString();
        code.Should().Contain("item.TryGetValue(\"name\"");
        code.Should().Contain("entity.@Name = nameValue.S;");
    }

    [Fact]
    public void EmitRead_MapProperty_NamesTheTargetTypeInTheFailureMessage()
    {
        var property = new PropertyModel
        {
            PropertyName = "Address",
            AttributeName = "address",
            PropertyType = "Address",
            ComplexType = new ComplexTypeInfo { IsMap = true }
        };
        var target = new MappingTarget("Customer", false, new[] { property }, Array.Empty<IndexModel>());
        var sb = new StringBuilder();

        PropertyMappingEmitter.EmitRead(sb, property, target);

        sb.ToString().Should().Contain("typeof(Customer)");
    }

    [Fact]
    public void EmitExtractedKeys_WritesOneExtractionPerProperty()
    {
        var pk = new PropertyModel { PropertyName = "Pk", AttributeName = "pk", PropertyType = "string", IsPartitionKey = true };
        var year = new PropertyModel
        {
            PropertyName = "Year",
            PropertyType = "int",
            ExtractedKey = new ExtractedKeyModel { SourceProperty = "Pk", Index = 0, Separator = "#" }
        };
        var month = new PropertyModel
        {
            PropertyName = "Month",
            PropertyType = "int",
            ExtractedKey = new ExtractedKeyModel { SourceProperty = "Pk", Index = 1, Separator = "#" }
        };
        var target = new MappingTarget("Event", false, new[] { pk, year, month }, Array.Empty<IndexModel>());
        var sb = new StringBuilder();

        PropertyMappingEmitter.EmitExtractedKeys(sb, new[] { year, month }, target);

        var code = sb.ToString();
        code.Should().Contain("entity.@Year = int.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);");
        code.Should().Contain("entity.@Month = int.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);");
    }

    private static List<string> Lines(StringBuilder sb) =>
        sb.ToString().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).ToList();
}
