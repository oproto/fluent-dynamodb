using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Analysis;

/// <summary>
/// Tests for GitHub issue #369: attribute arguments are read as constant values (named constants, <c>nameof</c>,
/// concatenations and static imports work like a literal), and an argument that cannot be read is reported
/// with DYNDB159 instead of being ignored. <c>Format</c> and <c>DateTimeKind</c> on <c>[DynamoDbAttribute]</c>
/// belong to issue #379 and are not covered here.
/// </summary>
[Trait("Category", "Unit")]
public class AttributeArgumentConstantTests
{
    private const string DefaultPk = @"[PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;";

    // ---- Entity level -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("C.TableName", "const-table")]
    [InlineData("TableName", "const-table")]
    [InlineData("TableName + \"-v2\"", "const-table-v2")]
    [InlineData("nameof(E)", "E")]
    public void DynamoDbTable_TableName_ReadsConstant(string expression, string expected)
    {
        var (model, analyzer) = Analyze($"[DynamoDbTable({expression})]", "", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.TableName.Should().Be(expected);
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Fact]
    public void DynamoDbTable_IsDefaultAndNamespace_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\", IsDefault = True, Namespace = Ns)]", "", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.IsDefault.Should().BeTrue();
        model.TableNamespace.Should().Be("Const.Ns");
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Fact]
    public void DynamoDbTable_Discriminator_ReadsConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\", DiscriminatorProperty = DiscProp, DiscriminatorValue = DiscValue)]", "", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.Discriminator.Should().NotBeNull();
        model.Discriminator!.PropertyName.Should().Be("entity_type");
        model.Discriminator.ExactValue.Should().Be("ORDER");
        model.Discriminator.Strategy.Should().Be(DiscriminatorStrategy.ExactMatch);
    }

    [Fact]
    public void DynamoDbTable_DiscriminatorPattern_ReadsConstant()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\", DiscriminatorProperty = DiscProp, DiscriminatorPattern = DiscPattern)]", "", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.Discriminator.Should().NotBeNull();
        model.Discriminator!.Pattern.Should().Be("ORDER#*");
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Fact]
    public void EnableDynamicFields_SensitiveLogging_ReadsConstant()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[EnableDynamicFields(SensitiveLogging = False)]", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.EnableDynamicFields.Should().BeTrue();
        model.DynamicFieldsSensitiveLogging.Should().BeFalse();
    }

    [Fact]
    public void UseFluentResults_HideGeneratedAsyncMethods_ReadsConstant()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[UseFluentResults(HideGeneratedAsyncMethods = False)]", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.UseFluentResults.Should().BeTrue();
        model.HideGeneratedAsyncMethods.Should().BeFalse();
    }

    [Theory]
    [InlineData("Name = Plural")]
    [InlineData("Name = C.Plural")]
    [InlineData("Name = \"Peo\" + \"ple\"")]
    [InlineData("Name = nameof(E.People)")]
    public void GenerateEntityProperty_Name_ReadsConstant(string argument)
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", $"[GenerateEntityProperty({argument})]", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.EntityPropertyConfig.Name.Should().Be("People");
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Fact]
    public void GenerateEntityProperty_Generate_ReadsConstant()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[GenerateEntityProperty(Generate = False)]", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.EntityPropertyConfig.Generate.Should().BeFalse();
    }

    [Fact]
    public void GenerateAccessors_Generate_ReadsConstant()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[Scannable]\n[GenerateAccessors(Operations = TableOperation.Scan, Generate = False)]", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        model!.AccessorConfigs.Should().ContainSingle().Which.Generate.Should().BeFalse();
    }

    // ---- Properties ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Text", "const-text")]
    [InlineData("C.Text", "const-text")]
    [InlineData("Text + \"-2\"", "const-text-2")]
    [InlineData("nameof(Other)", "Other")]
    public void DynamoDbAttribute_AttributeName_ReadsConstant(string expression, string expected)
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "",
            DefaultPk + $" [DynamoDbAttribute({expression})] public string Other {{ get; set; }} = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        model!.Properties.Single(p => p.PropertyName == "Other").AttributeName.Should().Be(expected);
    }

    [Fact]
    public void DynamoDbAttribute_SpatialArguments_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", DefaultPk + @"
            [DynamoDbAttribute(""a"", SpatialIndexType = S2, S2Level = Five)] public GeoLocation A { get; set; }
            [DynamoDbAttribute(""b"", SpatialIndexType = (SpatialIndexType)2, H3Resolution = Five)] public GeoLocation B { get; set; }
            [DynamoDbAttribute(""c"", GeoHashPrecision = Five)] public GeoLocation Cc { get; set; }");

        model.Should().NotBeNull(Describe(analyzer));
        var a = model!.Properties.Single(p => p.PropertyName == "A");
        a.SpatialIndexType.Should().Be("S2");
        a.S2Level.Should().Be(5);
        var b = model.Properties.Single(p => p.PropertyName == "B");
        b.SpatialIndexType.Should().Be("H3");
        b.H3Resolution.Should().Be(5);
        model.Properties.Single(p => p.PropertyName == "Cc").GeoHashPrecision.Should().Be(5);
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Fact]
    public void KeyAttributes_PrefixAndSeparator_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "",
            @"[PartitionKey(Prefix = Text, Separator = Sep)] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
              [SortKey(Prefix = Text + ""-sk"", Separator = Sep)] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        var pk = model!.Properties.Single(p => p.PropertyName == "Pk");
        pk.KeyFormat!.Prefix.Should().Be("const-text");
        pk.KeyFormat.Separator.Should().Be("_");
        var sk = model.Properties.Single(p => p.PropertyName == "Sk");
        sk.KeyFormat!.Prefix.Should().Be("const-text-sk");
        sk.KeyFormat.Separator.Should().Be("_");
    }

    [Fact]
    public void KeyAttributes_NullPrefix_IsNoPrefix()
    {
        // `Prefix = null` is the attribute default. It was read as the text "null".
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "",
            @"[PartitionKey(Prefix = null)] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        model!.Properties.Single().KeyFormat!.Prefix.Should().BeNull();
    }

    [Fact]
    public void GsiPartitionKey_Arguments_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", DefaultPk + @"
            [GsiPartitionKey(IndexName, Name = CustomName, ProjectionType = KeysOnly, DiscriminatorProperty = DiscProp, DiscriminatorValue = DiscValue)]
            [DynamoDbAttribute(""g1"")] public string G1 { get; set; } = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        var gsi = model!.Properties.Single(p => p.PropertyName == "G1").GsiPartitionKeys.Should().ContainSingle().Subject;
        gsi.IndexName.Should().Be("const-index");
        gsi.CustomName.Should().Be("ConstName");
        gsi.ProjectionType.Should().Be(ProjectionType.KeysOnly);
        gsi.Discriminator.Should().NotBeNull();
        gsi.Discriminator!.PropertyName.Should().Be("entity_type");
        gsi.Discriminator.ExactValue.Should().Be("ORDER");
    }

    [Theory]
    [InlineData("Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly")]
    [InlineData("KeysOnly")]
    [InlineData("KeysOnlyAlias")]
    [InlineData("(Oproto.FluentDynamoDb.Metadata.ProjectionType)1")]
    public void IndexAttributes_ProjectionType_ReadsConstant(string expression)
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", DefaultPk + $@"
            [GsiPartitionKey(""p"", ProjectionType = {expression})] [DynamoDbAttribute(""g1"")] public string G1 {{ get; set; }} = string.Empty;
            [GsiSortKey(IndexName, Name = CustomName, ProjectionType = {expression})] [DynamoDbAttribute(""g2"")] public string G2 {{ get; set; }} = string.Empty;
            [LsiSortKey(""lsi-const"", Name = CustomName, ProjectionType = {expression})] [DynamoDbAttribute(""l1"")] public string L1 {{ get; set; }} = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        model!.Properties.Single(p => p.PropertyName == "G1").GsiPartitionKeys.Single().ProjectionType
            .Should().Be(ProjectionType.KeysOnly);
        var gsiSk = model.Properties.Single(p => p.PropertyName == "G2").GsiSortKeys.Single();
        gsiSk.IndexName.Should().Be("const-index");
        gsiSk.CustomName.Should().Be("ConstName");
        gsiSk.ProjectionType.Should().Be(ProjectionType.KeysOnly);
        var lsi = model.Properties.Single(p => p.PropertyName == "L1").LsiSortKeys.Single();
        lsi.CustomName.Should().Be("ConstName");
        lsi.ProjectionType.Should().Be(ProjectionType.KeysOnly);
    }

    [Fact]
    public void Computed_FormatAndSeparator_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", @"
            [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""A"", ""B"", Separator = Sep)] public string Pk { get; set; } = string.Empty;
            [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""A"", Format = Fmt)] public string Sk { get; set; } = string.Empty;
            [DynamoDbAttribute(""a"")] public string A { get; set; } = string.Empty;
            [DynamoDbAttribute(""b"")] public string B { get; set; } = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        model!.Properties.Single(p => p.PropertyName == "Pk").ComputedKey!.Separator.Should().Be("_");
        model.Properties.Single(p => p.PropertyName == "Sk").ComputedKey!.Format.Should().Be("PFX#{0}");
    }

    [Fact]
    public void Extracted_Arguments_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", @"
            [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""A"", ""B"", Separator = Sep)] public string Pk { get; set; } = string.Empty;
            [Extracted(nameof(Pk), Zero, Separator = Sep)] public string A { get; set; } = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        var extracted = model!.Properties.Single(p => p.PropertyName == "A").ExtractedKey!;
        extracted.SourceProperty.Should().Be("Pk");
        extracted.Index.Should().Be(0);
        extracted.Separator.Should().Be("_");
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Fact]
    public void StoreCoordinates_AttributeNames_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", DefaultPk + @"
            [DynamoDbAttribute(""loc"")] [StoreCoordinates(LatitudeAttributeName = LatName, LongitudeAttributeName = LonName)] public GeoLocation Loc { get; set; }");

        model.Should().NotBeNull(Describe(analyzer));
        var loc = model!.Properties.Single(p => p.PropertyName == "Loc");
        loc.LatitudeAttributeName.Should().Be("lat");
        loc.LongitudeAttributeName.Should().Be("lon");
    }

    [Fact]
    public void RelatedEntity_SortKeyPattern_ReadsConstant()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", DefaultPk + @"
            [RelatedEntity(ChildPattern, EntityType = typeof(Child))] public System.Collections.Generic.List<Child> Children { get; set; } = new();");

        model.Should().NotBeNull(Describe(analyzer));
        model!.Relationships.Should().ContainSingle().Which.SortKeyPattern.Should().Be("CHILD#*");
    }

    [Fact]
    public void Encrypted_KeyAliasAndCacheTtl_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", DefaultPk + @"
            [DynamoDbAttribute(""s"")] [Encrypted(KeyAlias = Text, CacheTtlSeconds = Five)] public string Secret { get; set; } = string.Empty;");

        model.Should().NotBeNull(Describe(analyzer));
        var config = model!.Properties.Single(p => p.PropertyName == "Secret").Security!.EncryptionConfig!;
        config.KeyAlias.Should().Be("const-text");
        config.CacheTtlSeconds.Should().Be(5);
    }

    [Fact]
    public void BlobStorage_LazyLoadAndProvider_ReadConstants()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "", DefaultPk + @"
            [DynamoDbAttribute(""d"")] [BlobStorage(LazyLoad = True, Provider = Text)] public Oproto.FluentDynamoDb.Providers.BlobStorage.BlobData<byte[]>? Doc { get; set; }");

        model.Should().NotBeNull(Describe(analyzer));
        var complex = model!.Properties.Single(p => p.PropertyName == "Doc").ComplexType!;
        complex.IsBlobStorage.Should().BeTrue();
        complex.BlobStorageLazyLoad.Should().BeTrue();
        complex.BlobStorageProviderName.Should().Be("const-text");
    }

    // ---- Enum-valued arguments that were ignored ----------------------------------------------------------

    [Fact]
    public void GenerateEntityProperty_UndefinedModifierValue_ReportsDyndb159()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "[GenerateEntityProperty(Modifier = (AccessModifier)99)]", DefaultPk);

        model.Should().NotBeNull(Describe(analyzer));
        analyzer.Diagnostics.Should().ContainSingle(d => d.Id == "DYNDB159")
            .Which.GetMessage().Should().Contain("'Modifier'").And.Contain("[GenerateEntityProperty]");
    }

    // ---- Unresolved names are reported, not guessed from the syntax (review of #369) -----------------------
    [Theory]
    [InlineData("[GenerateEntityProperty(Modifier = Missing.Private)]", "Modifier", "GenerateEntityProperty")]
    [InlineData("[GenerateAccessors(Modifier = Missing.Private)]", "Modifier", "GenerateAccessors")]
    [InlineData("[GenerateAccessors(Operations = Missing.Scan)]", "Operations", "GenerateAccessors")]
    [InlineData("[GenerateAccessors(Operations = Missing.Get | Missing.Scan)]", "Operations", "GenerateAccessors")]
    public void UnresolvedEnumMemberAccess_ReportsDyndb159_AndIsNotApplied(string entityAttribute, string argument, string attribute)
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", entityAttribute, DefaultPk);
        model.Should().NotBeNull(Describe(analyzer));
        analyzer.Diagnostics.Should().ContainSingle(d => d.Id == "DYNDB159")
            .Which.GetMessage().Should().Contain($"'{argument}'").And.Contain($"[{attribute}]");
        model!.EntityPropertyConfig.Modifier.Should().Be(AccessModifier.Public);
        model.AccessorConfigs.Should().OnlyContain(c => c.Operations == TableOperation.All && c.Modifier == AccessModifier.Public);
    }
    [Theory]
    [InlineData("[GsiPartitionKey(\"i\", ProjectionType = Include, ProjectedProperties = new[] { NotConst })]", "GsiPartitionKey")]
    [InlineData("[GsiSortKey(\"i\", ProjectionType = Include, ProjectedProperties = new[] { \"Pk\", NotConst })]", "GsiSortKey")]
    [InlineData("[LsiSortKey(\"i\", ProjectionType = Include, ProjectedProperties = new[] { Missing.Name })]", "LsiSortKey")]
    public void ProjectedProperties_UnresolvedElement_ReportsDyndb159(string propertyAttribute, string attribute)
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "",
            DefaultPk + " " + propertyAttribute + " [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;");
        model.Should().NotBeNull(Describe(analyzer));
        analyzer.Diagnostics.Should().ContainSingle(d => d.Id == "DYNDB159")
            .Which.GetMessage().Should().Contain("'ProjectedProperties'").And.Contain($"[{attribute}]");
    }
    [Fact]
    public void ProjectedProperties_ConstantElements_ReportNothing()
    {
        var (model, analyzer) = Analyze("[DynamoDbTable(\"e\")]", "",
            DefaultPk + " [GsiPartitionKey(\"i\", ProjectionType = Include, ProjectedProperties = new[] { nameof(Total), \"Cou\" + \"nt\" })] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;"
            + " [DynamoDbAttribute(\"total\")] public int Total { get; set; } [DynamoDbAttribute(\"count\")] public int Count { get; set; }");
        model.Should().NotBeNull(Describe(analyzer));
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
        model!.Properties.Single(p => p.PropertyName == "Other").GsiPartitionKeys[0].ProjectedProperties
            .Should().Equal("Total", "Count");
    }
    // ---- Arguments that cannot be read are reported -------------------------------------------------------

    [Theory]
    [InlineData("[DynamoDbTable(NotConst)]", "", "", "tableName", "DynamoDbTable")]
    [InlineData("[DynamoDbTable(\"e\", IsDefault = NotConstBool)]", "", "", "IsDefault", "DynamoDbTable")]
    [InlineData("[DynamoDbTable(\"e\", Namespace = NotConst)]", "", "", "Namespace", "DynamoDbTable")]
    [InlineData("[DynamoDbTable(\"e\", DiscriminatorProperty = NotConst)]", "", "", "DiscriminatorProperty", "DynamoDbTable")]
    [InlineData("[DynamoDbTable(\"e\", DiscriminatorValue = NotConst)]", "", "", "DiscriminatorValue", "DynamoDbTable")]
    [InlineData("[DynamoDbTable(\"e\", DiscriminatorPattern = NotConst)]", "", "", "DiscriminatorPattern", "DynamoDbTable")]
    [InlineData("[DynamoDbTable(\"e\")]", "[EnableDynamicFields(SensitiveLogging = NotConstBool)]", "", "SensitiveLogging", "EnableDynamicFields")]
    [InlineData("[DynamoDbTable(\"e\")]", "[UseFluentResults(HideGeneratedAsyncMethods = NotConstBool)]", "", "HideGeneratedAsyncMethods", "UseFluentResults")]
    [InlineData("[DynamoDbTable(\"e\")]", "[GenerateEntityProperty(Name = NotConst)]", "", "Name", "GenerateEntityProperty")]
    [InlineData("[DynamoDbTable(\"e\")]", "[GenerateEntityProperty(Generate = NotConstBool)]", "", "Generate", "GenerateEntityProperty")]
    [InlineData("[DynamoDbTable(\"e\")]", "[GenerateEntityProperty(Modifier = NotConstModifier)]", "", "Modifier", "GenerateEntityProperty")]
    [InlineData("[DynamoDbTable(\"e\")]", "[GenerateAccessors(Generate = NotConstBool)]", "", "Generate", "GenerateAccessors")]
    [InlineData("[DynamoDbTable(\"e\")]", "[GenerateAccessors(Modifier = NotConstModifier)]", "", "Modifier", "GenerateAccessors")]
    [InlineData("[DynamoDbTable(\"e\")]", "[GenerateAccessors(Operations = NotConstOperations)]", "", "Operations", "GenerateAccessors")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(NotConst)] public string Other { get; set; } = string.Empty;", "attributeName", "DynamoDbAttribute")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"x\", GeoHashPrecision = NotConstInt)] public GeoLocation Other { get; set; }", "GeoHashPrecision", "DynamoDbAttribute")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"x\", S2Level = NotConstInt)] public GeoLocation Other { get; set; }", "S2Level", "DynamoDbAttribute")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"x\", H3Resolution = NotConstInt)] public GeoLocation Other { get; set; }", "H3Resolution", "DynamoDbAttribute")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"x\", SpatialIndexType = NotConstSpatial)] public GeoLocation Other { get; set; }", "SpatialIndexType", "DynamoDbAttribute")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[PartitionKey(Prefix = NotConst)] [DynamoDbAttribute(\"pk2\")] public string Other { get; set; } = string.Empty;", "Prefix", "PartitionKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[SortKey(Separator = NotConst)] [DynamoDbAttribute(\"sk\")] public string Other { get; set; } = string.Empty;", "Separator", "SortKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[GsiPartitionKey(NotConst)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "indexName", "GsiPartitionKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[GsiPartitionKey(\"i\", Name = NotConst)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "Name", "GsiPartitionKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[GsiPartitionKey(\"i\", ProjectionType = NotConstProjection)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "ProjectionType", "GsiPartitionKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[GsiPartitionKey(\"i\", DiscriminatorProperty = NotConst)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "DiscriminatorProperty", "GsiPartitionKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[GsiSortKey(NotConst)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "indexName", "GsiSortKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[GsiSortKey(\"i\", ProjectionType = NotConstProjection)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "ProjectionType", "GsiSortKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[LsiSortKey(NotConst)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "indexName", "LsiSortKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[LsiSortKey(\"i\", Name = NotConst)] [DynamoDbAttribute(\"g\")] public string Other { get; set; } = string.Empty;", "Name", "LsiSortKey")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[Computed(\"Pk\", Separator = NotConst)] [DynamoDbAttribute(\"c\")] public string Other { get; set; } = string.Empty;", "Separator", "Computed")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[Computed(\"Pk\", Format = NotConst)] [DynamoDbAttribute(\"c\")] public string Other { get; set; } = string.Empty;", "Format", "Computed")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[Extracted(NotConst, 0)] public string Other { get; set; } = string.Empty;", "sourceProperty", "Extracted")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[Extracted(\"Pk\", NotConstInt)] public string Other { get; set; } = string.Empty;", "index", "Extracted")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[Extracted(\"Pk\", 0, Separator = NotConst)] public string Other { get; set; } = string.Empty;", "Separator", "Extracted")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"loc\")] [StoreCoordinates(LatitudeAttributeName = NotConst)] public GeoLocation Other { get; set; }", "LatitudeAttributeName", "StoreCoordinates")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"loc\")] [StoreCoordinates(LongitudeAttributeName = NotConst)] public GeoLocation Other { get; set; }", "LongitudeAttributeName", "StoreCoordinates")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[RelatedEntity(NotConst, EntityType = typeof(Child))] public System.Collections.Generic.List<Child> Other { get; set; } = new();", "sortKeyPattern", "RelatedEntity")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"s\")] [Encrypted(KeyAlias = NotConst)] public string Other { get; set; } = string.Empty;", "KeyAlias", "Encrypted")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"s\")] [Encrypted(CacheTtlSeconds = NotConstInt)] public string Other { get; set; } = string.Empty;", "CacheTtlSeconds", "Encrypted")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"d\")] [BlobStorage(LazyLoad = NotConstBool)] public Oproto.FluentDynamoDb.Providers.BlobStorage.BlobData<byte[]>? Other { get; set; }", "LazyLoad", "BlobStorage")]
    [InlineData("[DynamoDbTable(\"e\")]", "", "[DynamoDbAttribute(\"d\")] [BlobStorage(Provider = NotConst)] public Oproto.FluentDynamoDb.Providers.BlobStorage.BlobData<byte[]>? Other { get; set; }", "Provider", "BlobStorage")]
    public void ArgumentThatIsNotAConstant_ReportsDyndb159(
        string tableAttribute, string entityAttributes, string members, string argument, string attribute)
    {
        var (_, analyzer) = Analyze(tableAttribute, entityAttributes, DefaultPk + " " + members);

        var diagnostic = analyzer.Diagnostics.Where(d => d.Id == "DYNDB159").ToArray();
        diagnostic.Should().NotBeEmpty($"the argument '{argument}' of [{attribute}] is not a constant; reported: {Describe(analyzer)}");
        diagnostic.Should().Contain(d => Message(d).Contains($"'{argument}'") && Message(d).Contains($"[{attribute}]"));
        diagnostic.Should().OnlyContain(d => d.Severity == DiagnosticSeverity.Warning);
    }

    // ---- End to end -----------------------------------------------------------------------------------------

    [Fact]
    public void Generator_EntityPropertyNameFromConstant_NamesTheAccessor()
    {
        var result = RunGenerator(@"
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""people"", IsDefault = true)]
    [GenerateEntityProperty(Name = Person.Plural)]
    public partial class Person
    {
        public const string Plural = ""People"";
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Id { get; set; } = string.Empty;
    }
}");
        result.TableSource.Should().Contain("PersonAccessor People { get; }");
    }

    [Fact]
    public void Generator_TableNameFromConstant_GeneratesTheEntity()
    {
        var result = RunGenerator(@"
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    public static class TableNames { public const string Users = ""users""; }
    [DynamoDbTable(TableNames.Users)]
    public partial class User
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Id { get; set; } = string.Empty;
    }
}");
        result.AllSource.Should().Contain("\"users\"");
        result.GeneratedFileNames.Should().Contain(n => n.Contains("User"));
        result.CompilationErrors.Should().BeEmpty();
    }

    [Fact]
    public void Generator_NonConstantArgument_ReportsDyndb159()
    {
        var result = RunGenerator(@"
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""people"", IsDefault = true)]
    [GenerateEntityProperty(Name = Person.Plural)]
    public partial class Person
    {
        public static readonly string Plural = ""People"";
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Id { get; set; } = string.Empty;
    }
}");
        result.GeneratorDiagnostics.Should().Contain(d => d.Id == "DYNDB159");
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private static string Message(Diagnostic diagnostic) => diagnostic.GetMessage();

    private static string Describe(EntityAnalyzer analyzer) =>
        string.Join("; ", analyzer.Diagnostics.Select(d => $"{d.Id}: {d.GetMessage()}"));

    private static (EntityModel? Model, EntityAnalyzer Analyzer) Analyze(
        string tableAttribute, string entityAttributes, string members)
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
using static TestNamespace.C;
using static Oproto.FluentDynamoDb.Metadata.ProjectionType;
namespace TestNamespace
{{
    public static class C
    {{
        public const string TableName = ""const-table"";
        public const string Ns = ""Const.Ns"";
        public const string Text = ""const-text"";
        public const string Sep = ""_"";
        public const string Fmt = ""PFX#{{0}}"";
        public const string Plural = ""People"";
        public const string IndexName = ""const-index"";
        public const string CustomName = ""ConstName"";
        public const string DiscProp = ""entity_type"";
        public const string DiscValue = ""ORDER"";
        public const string DiscPattern = ""ORDER#*"";
        public const string ChildPattern = ""CHILD#*"";
        public const string LatName = ""lat"";
        public const string LonName = ""lon"";
        public const bool True = true;
        public const bool False = false;
        public const int Five = 5;
        public const int Zero = 0;
        public const SpatialIndexType S2 = SpatialIndexType.S2;
        public const ProjectionType KeysOnlyAlias = ProjectionType.KeysOnly;

        public static readonly string NotConst = ""x"";
        public static readonly bool NotConstBool = true;
        public static readonly int NotConstInt = 5;
        public static readonly AccessModifier NotConstModifier = AccessModifier.Internal;
        public static readonly TableOperation NotConstOperations = TableOperation.Scan;
        public static readonly SpatialIndexType NotConstSpatial = SpatialIndexType.S2;
        public static readonly ProjectionType NotConstProjection = ProjectionType.KeysOnly;
    }}

    [DynamoDbTable(""child"")]
    public partial class Child
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}

    {tableAttribute}
    {entityAttributes}
    public partial class E
    {{
        public const string People = ""People"";
        {members}
    }}
}}";
        var syntaxTree = CSharpSyntaxTree.ParseText(source);
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[] { syntaxTree },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var semanticModel = compilation.GetSemanticModel(syntaxTree);
        var classDecl = syntaxTree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "E");
        var analyzer = new EntityAnalyzer();
        var model = analyzer.AnalyzeEntity(classDecl, semanticModel);
        return (model, analyzer);
    }

    private sealed record GeneratorRun(
        ImmutableArray<Diagnostic> GeneratorDiagnostics, Diagnostic[] CompilationErrors, string TableSource, string AllSource, string[] GeneratedFileNames);

    private static GeneratorRun RunGenerator(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(source),
                CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]")
            },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        var driverResult = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        var trees = driverResult.GetRunResult().GeneratedTrees;
        return new GeneratorRun(
            diagnostics,
            outputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray(),
            string.Join("\n", trees.Where(t => t.FilePath.Contains("Table")).Select(t => t.GetText().ToString())),
            string.Join("\n", trees.Select(t => t.GetText().ToString())),
            trees.Select(t => t.FilePath).ToArray());
    }
}
