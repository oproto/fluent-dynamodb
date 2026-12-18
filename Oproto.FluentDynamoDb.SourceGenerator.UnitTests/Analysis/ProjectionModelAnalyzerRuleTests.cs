using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Analysis;

/// <summary>
/// Tests for the projection model and the analyzer rules P1 to P5 (design 3.3 and 3.4):
/// PROJ001, PROJ002, PROJ007 and PROJ008, with the real attributes and the real analyzers.
/// </summary>
[Trait("Category", "Unit")]
public class ProjectionModelAnalyzerRuleTests
{
    private const string Usings = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
";

    private const string OrderEntity = @"
namespace Shop
{
    [DynamoDbTable(""orders"")]
    public partial class Order
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;

        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;

        [DynamoDbAttribute(""qty"")]
        public int Quantity { get; set; }

        [DynamoDbAttribute(""note"")]
        public string? Note { get; set; }

        public string NotStored { get; set; } = string.Empty;
    }
}";

    #region Descriptors

    [Fact]
    public void Proj007_IsAnErrorWithTheDesignedMessage()
    {
        var descriptor = DiagnosticDescriptors.ProjectionPropertyCannotBeMapped;

        descriptor.Id.Should().Be("PROJ007");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
        descriptor.IsEnabledByDefault.Should().BeTrue();
        descriptor.MessageFormat.ToString().Should().Be("Property '{0}' on projection '{1}' cannot be mapped: {2}");
        descriptor.HelpLinkUri.Should().EndWith("PROJ007");
    }

    [Fact]
    public void Proj008_IsAWarningWithTheDesignedMessage()
    {
        var descriptor = DiagnosticDescriptors.ProjectionPropertyAttributeIgnored;

        descriptor.Id.Should().Be("PROJ008");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Warning);
        descriptor.IsEnabledByDefault.Should().BeTrue();
        descriptor.MessageFormat.ToString().Should().Be(
            "Attribute '{0}' on projection property '{1}' is ignored. Mapping settings come from source property '{2}'.");
        descriptor.HelpLinkUri.Should().EndWith("PROJ008");
    }

    #endregion

    #region Model

    [Fact]
    public void ValidProjection_BuildsModelWithMappedProperties()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        public int? Quantity { get; set; }
        public string Status { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Diagnostics.Should().BeEmpty();
        var model = result.Model!;
        model.SourceEntity.ClassName.Should().Be("Order");
        model.MappedProperties.Select(p => p.PropertyName).Should().Equal("Pk", "Quantity", "Status");
        model.StoredProperties.Select(p => p.AttributeName).Should().Equal("pk", "qty", "status");
        model.ExtractedProperties.Should().BeEmpty();
        model.RequiresAsync.Should().BeFalse();
        model.ProjectedAttributeNames.Should().Equal("pk", "qty", "status");
    }

    [Fact]
    public void MappedProperty_TakesTypeTextAndNullabilityFromTheProjectionProperty()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public int? Quantity { get; set; }
        public string Note { get; set; } = string.Empty;
    }
}", "OrderSummary");

        // Nullability may differ from the source (P2), so no PROJ002
        result.Diagnostics.Should().NotContain(d => d.Id == "PROJ002");
        var quantity = result.Model!.MappedProperties.Single(p => p.PropertyName == "Quantity");
        quantity.PropertyType.Should().Be("int?");
        quantity.IsNullable.Should().BeTrue();
        quantity.AttributeName.Should().Be("qty");

        var note = result.Model.MappedProperties.Single(p => p.PropertyName == "Note");
        note.PropertyType.Should().Be("string");
        note.IsNullable.Should().BeFalse();

        // The source entity's own models are not changed
        var sourceQuantity = result.Model.SourceEntity.Properties.Single(p => p.PropertyName == "Quantity");
        sourceQuantity.PropertyType.Should().Be("int");
        sourceQuantity.IsNullable.Should().BeFalse();
    }

    [Fact]
    public void ToMappingProperty_CopiesEverySourceSettingAndNeverMutatesTheSource()
    {
        var source = new PropertyModel
        {
            PropertyName = "Ssn",
            PropertyType = "string",
            AttributeName = "ssn",
            Format = "N",
            Security = new SecurityInfo { IsEncrypted = true, IsSensitive = true },
            LatitudeAttributeName = "lat",
            LongitudeAttributeName = "lon",
            IsPartitionKey = true
        };
        var projectionProperty = new ProjectionPropertyModel
        {
            PropertyName = "Ssn",
            PropertyType = "string?",
            IsNullable = true,
            AttributeName = "ssn",
            SourceProperty = source
        };

        var mapped = projectionProperty.ToMappingProperty();

        mapped.Should().NotBeSameAs(source);
        mapped.PropertyType.Should().Be("string?");
        mapped.IsNullable.Should().BeTrue();
        mapped.AttributeName.Should().Be("ssn");
        mapped.Format.Should().Be("N");
        mapped.Security.Should().BeSameAs(source.Security);
        mapped.LatitudeAttributeName.Should().Be("lat");
        mapped.IsPartitionKey.Should().BeTrue();
        source.PropertyType.Should().Be("string");
        source.IsNullable.Should().BeFalse();
    }

    [Fact]
    public void RequiresAsync_IsTrueForAnEncryptedSourceProperty()
    {
        var source = new PropertyModel
        {
            PropertyName = "Ssn",
            PropertyType = "string",
            AttributeName = "ssn",
            Security = new SecurityInfo { IsEncrypted = true }
        };
        var model = new ProjectionModel
        {
            ClassName = "P",
            Properties = new[]
            {
                new ProjectionPropertyModel { PropertyName = "Ssn", PropertyType = "string", AttributeName = "ssn", SourceProperty = source }
            }
        };

        model.RequiresAsync.Should().BeTrue();
    }

    [Fact]
    public void ProjectedAttributeNames_KeepDeclarationOrder_DropDuplicates_AndSkipExtractedProperties()
    {
        PropertyModel Stored(string name, string attribute) =>
            new() { PropertyName = name, PropertyType = "string", AttributeName = attribute };
        var extracted = new PropertyModel
        {
            PropertyName = "Year",
            PropertyType = "int",
            ExtractedKey = new ExtractedKeyModel { SourceProperty = "Pk", Index = 0 }
        };
        var model = new ProjectionModel
        {
            ClassName = "P",
            Properties = new[]
            {
                new ProjectionPropertyModel { PropertyName = "B", PropertyType = "string", SourceProperty = Stored("B", "b") },
                new ProjectionPropertyModel { PropertyName = "Year", PropertyType = "int", SourceProperty = extracted },
                new ProjectionPropertyModel { PropertyName = "A", PropertyType = "string", SourceProperty = Stored("A", "a") },
                new ProjectionPropertyModel { PropertyName = "A2", PropertyType = "string", SourceProperty = Stored("A2", "a") }
            }
        };

        model.ProjectedAttributeNames.Should().Equal("b", "a");
        model.ExtractedProperties.Select(p => p.PropertyName).Should().Equal("Year");
        model.StoredProperties.Select(p => p.PropertyName).Should().Equal("B", "A", "A2");
    }

    [Fact]
    public void ReferencedNamespaces_ContainSourceEntityAndNestedTypeNamespaces_ButNotTheProjectionsOwn()
    {
        var result = Analyze(@"
namespace Maps
{
    [DynamoDbEntity]
    public partial class Address
    {
        [DynamoDbAttribute(""city"")]
        public string City { get; set; } = string.Empty;
    }
    public enum Tier { Basic, Premium }
}
namespace Shop
{
    [DynamoDbTable(""customers"")]
    public partial class Customer
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [DynamoDbMap]
        [DynamoDbAttribute(""address"")]
        public Maps.Address Address { get; set; } = new();
        [DynamoDbMap]
        [DynamoDbAttribute(""history"")]
        public List<Maps.Address> History { get; set; } = new();
        [DynamoDbAttribute(""tier"")]
        public Maps.Tier Tier { get; set; }
    }
}
namespace Views
{
    [DynamoDbProjection(typeof(Shop.Customer))]
    public partial class CustomerView
    {
        [DynamoDbMap]
        public Maps.Address Address { get; set; } = new();
        public List<Maps.Address> History { get; set; } = new();
        public Maps.Tier Tier { get; set; }
    }
}", "CustomerView", ignoreDiagnostics: new[] { "PROJ008" });

        result.Model.Should().NotBeNull();
        result.Model!.ReferencedNamespaces.Should().Equal("Maps", "Shop");
    }

    [Fact]
    public void ReferencedNamespaces_ExcludeTheProjectionsOwnNamespace()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string Status { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Model!.ReferencedNamespaces.Should().BeEmpty();
    }

    #endregion

    #region P1: name match and stored source property

    [Fact]
    public void P1_PropertyWithoutSourceProperty_ReportsProj001()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string OrderStatus { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Model.Should().BeNull();
        result.Diagnostics.Select(d => d.Id).Should().Equal("PROJ001");
    }

    [Fact]
    public void P1_NameMatchIsCaseSensitive()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string status { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Model.Should().BeNull();
        result.Diagnostics.Select(d => d.Id).Should().Equal("PROJ001");
    }

    [Fact]
    public void P1_SourcePropertyWithoutAttributeMapping_ReportsProj007()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string NotStored { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Model.Should().BeNull();
        var diagnostic = result.Diagnostics.Single();
        diagnostic.Id.Should().Be("PROJ007");
        diagnostic.GetMessage().Should().StartWith("Property 'NotStored' on projection 'OrderSummary' cannot be mapped:");
        diagnostic.GetMessage().Should().Contain("no [DynamoDbAttribute]");
    }

    [Fact]
    public void P1_RelatedEntitySourceProperty_ReportsProj007()
    {
        var result = Analyze(@"
namespace Shop
{
    [DynamoDbTable(""invoices"")]
    public partial class Invoice
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;
        [RelatedEntity(""LINE#*"", EntityType = typeof(InvoiceLine))]
        public List<InvoiceLine> Lines { get; set; } = new();
    }
    [DynamoDbTable(""invoices"")]
    public partial class InvoiceLine
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;
    }
    [DynamoDbProjection(typeof(Invoice))]
    public partial class InvoiceView
    {
        public List<InvoiceLine> Lines { get; set; } = new();
    }
}", "InvoiceView");

        result.Model.Should().BeNull();
        var diagnostic = result.Diagnostics.Single(d => d.Id == "PROJ007");
        diagnostic.GetMessage().Should().Contain("related entity");
    }

    #endregion

    #region P2: type match

    [Fact]
    public void P2_DifferentType_ReportsProj002()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string Quantity { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Model.Should().BeNull();
        result.Diagnostics.Select(d => d.Id).Should().Equal("PROJ002");
    }

    #endregion

    #region P3: setter

    [Theory]
    [InlineData("{ get; }", "no setter")]
    [InlineData("{ get; init; }", "'init'")]
    public void P3_PropertyWithoutACallableSetter_ReportsProj007(string accessors, string expectedReason)
    {
        var result = Analyze(OrderEntity + $@"
namespace Shop
{{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {{
        public string Status {accessors} = string.Empty;
    }}
}}", "OrderSummary");

        result.Model.Should().BeNull();
        var diagnostic = result.Diagnostics.Single();
        diagnostic.Id.Should().Be("PROJ007");
        diagnostic.GetMessage().Should().Contain(expectedReason);
    }

    [Theory]
    [InlineData("{ get; set; }")]
    [InlineData("{ get; private set; }")]
    [InlineData("{ get; internal set; }")]
    public void P3_SetterDeclaredOnTheProjectionIsCallableWithAnyAccessibility(string accessors)
    {
        var result = Analyze(OrderEntity + $@"
namespace Shop
{{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {{
        public string Status {accessors} = string.Empty;
    }}
}}", "OrderSummary");

        result.Diagnostics.Should().BeEmpty();
        result.Model.Should().NotBeNull();
    }

    [Fact]
    public void P3_ConstantKeySourceProperty_MayBeGetOnly()
    {
        var result = Analyze(@"
namespace Shop
{
    [DynamoDbTable(""customers"")]
    public partial class Customer
    {
        [PartitionKey(Prefix = ""CUSTOMER"")]
        [DynamoDbAttribute(""pk"")]
        public string CustomerId { get; set; } = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk => ""PROFILE"";
        [DynamoDbAttribute(""name"")]
        public string Name { get; set; } = string.Empty;
    }
    [DynamoDbProjection(typeof(Customer))]
    public partial class CustomerView
    {
        public string Sk => ""PROFILE"";
        public string Name { get; set; } = string.Empty;
    }
}", "CustomerView");

        result.Diagnostics.Should().NotContain(d => d.Id == "PROJ007");
        result.Model.Should().NotBeNull();
    }

    [Fact]
    public void ProjectionProperty_InAnotherPartialDeclaration_IsMapped()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string Status { get; set; } = string.Empty;
    }
    public partial class OrderSummary
    {
        public int Quantity { get; set; }
    }
}", "OrderSummary");

        result.Diagnostics.Should().BeEmpty();
        result.Model!.MappedProperties.Select(p => p.PropertyName).Should().BeEquivalentTo("Status", "Quantity");
    }

    [Fact]
    public void InheritedProperty_WithAPublicSetter_IsMapped()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    public class SummaryBase
    {
        public string Status { get; set; } = string.Empty;
    }
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary : SummaryBase
    {
        public int Quantity { get; set; }
    }
}", "OrderSummary");

        result.Diagnostics.Should().BeEmpty();
        result.Model!.MappedProperties.Select(p => p.PropertyName).Should().BeEquivalentTo("Status", "Quantity");
    }

    [Fact]
    public void InheritedProperty_WithAPrivateSetter_ReportsProj007()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    public class SummaryBase
    {
        public string Status { get; private set; } = string.Empty;
    }
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary : SummaryBase
    {
        public int Quantity { get; set; }
    }
}", "OrderSummary");

        result.Model.Should().BeNull();
        var diagnostic = result.Diagnostics.Single();
        diagnostic.Id.Should().Be("PROJ007");
        diagnostic.GetMessage().Should().Contain("not accessible");
    }

    [Fact]
    public void StaticProperty_IsNotAProjectionProperty()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string Status { get; set; } = string.Empty;
        public static string Label { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Diagnostics.Should().BeEmpty();
        result.Model!.MappedProperties.Should().ContainSingle();
    }

    #endregion

    #region P4: extracted keys

    private const string EventEntity = @"
namespace Shop
{
    [DynamoDbTable(""events"")]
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
        [DynamoDbAttribute(""title"")]
        public string Title { get; set; } = string.Empty;
    }
}";

    [Fact]
    public void P4_ExtractedPropertyWithItsSourceProperty_IsMappedButNotRequested()
    {
        var result = Analyze(EventEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Event))]
    public partial class EventView
    {
        public string Pk { get; set; } = string.Empty;
        public int Year { get; set; }
        public string Title { get; set; } = string.Empty;
    }
}", "EventView");

        result.Diagnostics.Should().BeEmpty();
        var model = result.Model!;
        model.ExtractedProperties.Select(p => p.PropertyName).Should().Equal("Year");
        model.ProjectedAttributeNames.Should().Equal("pk", "title");
    }

    [Fact]
    public void P4_ExtractedPropertyWithoutItsSourceProperty_ReportsProj007()
    {
        var result = Analyze(EventEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Event))]
    public partial class EventView
    {
        public int Year { get; set; }
        public string Title { get; set; } = string.Empty;
    }
}", "EventView");

        result.Model.Should().BeNull();
        var diagnostic = result.Diagnostics.Single();
        diagnostic.Id.Should().Be("PROJ007");
        diagnostic.GetMessage().Should().Contain("extracted from 'Pk'");
    }

    #endregion

    #region P5: ignored attributes

    [Theory]
    [InlineData("[Encrypted]", "Encrypted")]
    [InlineData("[Sensitive]", "Sensitive")]
    [InlineData("[BlobStorage]", "BlobStorage")]
    [InlineData("[JsonBlob]", "JsonBlob")]
    [InlineData("[DynamoDbMap]", "DynamoDbMap")]
    [InlineData("[Computed(\"Quantity\")]", "Computed")]
    [InlineData("[Extracted(\"Pk\", 0)]", "Extracted")]
    [InlineData("[DynamoDbAttribute(\"other\")]", "DynamoDbAttribute")]
    public void P5_MappingAttributeOnAProjectionProperty_ReportsProj008(string attribute, string expectedName)
    {
        var result = Analyze(OrderEntity + $@"
namespace Shop
{{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {{
        {attribute}
        public string Status {{ get; set; }} = string.Empty;
    }}
}}", "OrderSummary");

        var warning = result.Diagnostics.Single(d => d.Id == "PROJ008");
        warning.Severity.Should().Be(DiagnosticSeverity.Warning);
        warning.GetMessage().Should().Be(
            $"Attribute '{expectedName}' on projection property 'Status' is ignored. Mapping settings come from source property 'Status'.");
        // A warning does not stop the projection from being analyzed
        result.Model.Should().NotBeNull();
    }

    [Fact]
    public void P5_DynamoDbAttributeRepeatingTheSourceAttributeName_IsNotReported()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }
}", "OrderSummary");

        result.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void P5_Proj008_IsReportedAtTheAttribute()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [Encrypted]
        public string Status { get; set; } = string.Empty;
    }
}", "OrderSummary");

        var warning = result.Diagnostics.Single(d => d.Id == "PROJ008");
        warning.Location.GetLineSpan().StartLinePosition.Line.Should().BeGreaterThan(0);
        warning.Location.SourceTree!.GetText().ToString(warning.Location.SourceSpan).Should().Contain("Encrypted");
    }

    #endregion

    #region Records

    [Fact]
    public void RecordProjection_ReportsProj007PerProperty()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial record OrderSummary(string Status, int Quantity);
}", "OrderSummary");

        result.Model.Should().BeNull();
        result.Diagnostics.Should().OnlyContain(d => d.Id == "PROJ007");
        result.Diagnostics.Select(d => d.GetMessage()).Should().Contain(m =>
            m.StartsWith("Property 'Status' on projection 'OrderSummary' cannot be mapped: records are not supported"));
        result.Diagnostics.Should().HaveCount(2);
    }

    [Fact]
    public void RecordProjection_WithoutProperties_ReportsProj007Once()
    {
        var result = Analyze(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial record OrderSummary;
}", "OrderSummary");

        result.Model.Should().BeNull();
        result.Diagnostics.Select(d => d.Id).Should().Equal("PROJ007");
    }

    #endregion

    #region Generator

    [Fact]
    public void Generator_StillGeneratesAProjectionThatOnlyHasWarnings()
    {
        var generated = RunGenerator(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [Encrypted]
        public string Status { get; set; } = string.Empty;
    }
}");

        generated.Diagnostics.Should().Contain(d => d.Id == "PROJ008");
        generated.Diagnostics.Should().NotContain(d => d.Id == "PROJ007");
        generated.SourceNames.Should().Contain("OrderSummary.g.cs");
    }

    [Fact]
    public void Generator_ReportsRecordProjectionsAndGeneratesNothingForThem()
    {
        var generated = RunGenerator(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial record OrderSummary(string Status);
}");

        generated.Diagnostics.Should().Contain(d => d.Id == "PROJ007");
        generated.SourceNames.Should().NotContain(n => n.StartsWith("OrderSummary"));
    }

    [Fact]
    public void Generator_ReportsProj007AndGeneratesNothingForTheProjection()
    {
        var generated = RunGenerator(OrderEntity + @"
namespace Shop
{
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        public string Status { get; init; } = string.Empty;
    }
}");

        generated.Diagnostics.Should().Contain(d => d.Id == "PROJ007");
        generated.SourceNames.Should().NotContain(n => n.StartsWith("OrderSummary"));
    }

    #endregion

    #region Helpers

    private sealed record AnalysisResult(ProjectionModel? Model, IReadOnlyList<Diagnostic> Diagnostics);

    private sealed record GeneratorResult(IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<string> SourceNames);

    private static CSharpCompilation CreateCompilation(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"ProjectionRules_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(Usings + source) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        // The consumer source itself must be valid, so every diagnostic comes from the analyzers under test
        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        return compilation;
    }

    private static AnalysisResult Analyze(string source, string projectionName, string[]? ignoreDiagnostics = null)
    {
        var compilation = CreateCompilation(source);
        var tree = compilation.SyntaxTrees.Single();
        var semanticModel = compilation.GetSemanticModel(tree);

        var entities = new List<EntityModel>();
        foreach (var typeDecl in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            var isEntity = typeDecl.AttributeLists.SelectMany(l => l.Attributes)
                .Any(a => a.Name.ToString().StartsWith("DynamoDbTable", StringComparison.Ordinal) ||
                          a.Name.ToString().StartsWith("DynamoDbEntity", StringComparison.Ordinal));
            if (!isEntity)
                continue;

            var entity = new EntityAnalyzer().AnalyzeEntity(typeDecl, semanticModel);
            if (entity != null)
                entities.Add(entity);
        }

        var projectionDecl = tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
            .First(t => t.Identifier.ValueText == projectionName &&
                        t.AttributeLists.SelectMany(l => l.Attributes).Any(a => a.Name.ToString().Contains("DynamoDbProjection")));

        var analyzer = new ProjectionModelAnalyzer();
        var model = analyzer.AnalyzeProjection(projectionDecl, semanticModel, entities);
        var diagnostics = analyzer.Diagnostics
            .Where(d => ignoreDiagnostics == null || !ignoreDiagnostics.Contains(d.Id))
            .ToList();
        return new AnalysisResult(model, diagnostics);
    }

    private static GeneratorResult RunGenerator(string source)
    {
        var compilation = CreateCompilation(source);
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        var run = driver.RunGenerators(compilation).GetRunResult();
        var names = run.Results.SelectMany(r => r.GeneratedSources).Select(s => s.HintName).ToList();
        return new GeneratorResult(run.Diagnostics, names);
    }

    #endregion
}
