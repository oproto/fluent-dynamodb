using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

[Trait("Category", "Unit")]
public class StreamMapperGeneratorTests
{
    [Fact]
    public void GenerateStreamConversion_WithoutAttribute_ReturnsEmptyString()
    {
        // Arrange
        var entity = new EntityModel
        {
            ClassName = "TestEntity",
            Namespace = "TestNamespace",
            TableName = "test-table",
            GenerateStreamConversion = false,
            Properties = new[]
            {
                new PropertyModel
                {
                    PropertyName = "Id",
                    AttributeName = "pk",
                    PropertyType = "string",
                    IsPartitionKey = true
                }
            }
        };

        // Act
        var result = StreamMapperGenerator.GenerateStreamConversion(entity);

        // Assert
        result.Should().BeEmpty("stream conversion should not be generated without the attribute");
    }

    [Fact]
    public void GenerateStreamConversion_WithAttribute_GeneratesFromDynamoDbStreamMethod()
    {
        // Arrange
        var entity = new EntityModel
        {
            ClassName = "TestEntity",
            Namespace = "TestNamespace",
            TableName = "test-table",
            GenerateStreamConversion = true,
            Properties = new[]
            {
                new PropertyModel
                {
                    PropertyName = "Id",
                    AttributeName = "pk",
                    PropertyType = "string",
                    IsPartitionKey = true
                },
                new PropertyModel
                {
                    PropertyName = "Name",
                    AttributeName = "name",
                    PropertyType = "string"
                }
            }
        };

        // Act
        var result = StreamMapperGenerator.GenerateStreamConversion(entity);

        // Assert
        result.Should().Contain("namespace TestNamespace", "should generate code in the correct namespace");
        result.Should().Contain("public partial class TestEntity", "should generate partial class");
        result.Should().Contain("FromDynamoDbStream", "should generate FromDynamoDbStream method");
        result.Should().Contain("FromStreamImage", "should generate FromStreamImage helper method");
        result.Should().Contain("Amazon.Lambda.DynamoDBEvents", "should use Lambda AttributeValue types");
        result.Should().Contain("DynamoDBEvent.AttributeValue", "should use Lambda AttributeValue type");
    }

    [Fact]
    public void GenerateStreamConversion_WithEncryptedProperty_IncludesEncryptionSupport()
    {
        // Arrange
        var entity = new EntityModel
        {
            ClassName = "SecureEntity",
            Namespace = "TestNamespace",
            TableName = "secure-table",
            GenerateStreamConversion = true,
            Properties = new[]
            {
                new PropertyModel
                {
                    PropertyName = "Id",
                    AttributeName = "pk",
                    PropertyType = "string",
                    IsPartitionKey = true
                },
                new PropertyModel
                {
                    PropertyName = "SecretData",
                    AttributeName = "secret",
                    PropertyType = "string",
                    Security = new SecurityInfo { IsEncrypted = true }
                }
            }
        };

        // Act
        var result = StreamMapperGenerator.GenerateStreamConversion(entity);

        // Assert
        result.Should().Contain("IFieldEncryptor", "should include field encryptor parameter");
        result.Should().Contain("fieldEncryptor", "should use field encryptor for decryption");
        result.Should().Contain("DynamoDbOperationContext.EncryptionContextId", "should use encryption context");
    }

    [Fact]
    public void GenerateStreamConversion_WithDiscriminator_IncludesValidation()
    {
        // Arrange
        var entity = new EntityModel
        {
            ClassName = "UserEntity",
            Namespace = "TestNamespace",
            TableName = "multi-table",
            GenerateStreamConversion = true,
            Discriminator = new DiscriminatorConfig
            {
                PropertyName = "entity_type",
                ExactValue = "USER",
                Strategy = DiscriminatorStrategy.ExactMatch
            },
            Properties = new[]
            {
                new PropertyModel
                {
                    PropertyName = "Id",
                    AttributeName = "pk",
                    PropertyType = "string",
                    IsPartitionKey = true
                },
                new PropertyModel
                {
                    PropertyName = "EntityType",
                    AttributeName = "entity_type",
                    PropertyType = "string"
                }
            }
        };

        // Act
        var result = StreamMapperGenerator.GenerateStreamConversion(entity);

        // Assert
        result.Should().Contain("Validate discriminator", "should include discriminator validation");
        result.Should().Contain("DiscriminatorMismatchException", "should throw exception on mismatch");
        result.Should().Contain("entity_type", "should check discriminator property");
    }

    [Fact]
    public void GenerateStreamConversion_WithNullableProperties_HandlesNullCorrectly()
    {
        // Arrange
        var entity = new EntityModel
        {
            ClassName = "TestEntity",
            Namespace = "TestNamespace",
            TableName = "test-table",
            GenerateStreamConversion = true,
            Properties = new[]
            {
                new PropertyModel
                {
                    PropertyName = "Id",
                    AttributeName = "pk",
                    PropertyType = "string",
                    IsPartitionKey = true
                },
                new PropertyModel
                {
                    PropertyName = "OptionalField",
                    AttributeName = "optional",
                    PropertyType = "string?",
                    IsNullable = true
                }
            }
        };

        // Act
        var result = StreamMapperGenerator.GenerateStreamConversion(entity);

        // Assert
        result.Should().Contain("if (item == null) return null", "should handle null input");
        result.Should().Contain("TryGetValue", "should check for property existence");
    }
    // ---- GitHub issues #292 and #310: the shapes that a hand-built model reaches ------------------------------------

    private static EntityModel EntityWith(params PropertyModel[] properties) => new()
    {
        ClassName = "ShapeEntity",
        Namespace = "TestNamespace",
        TableName = "shapes",
        GenerateStreamConversion = true,
        Properties = new[] { new PropertyModel { PropertyName = "Id", AttributeName = "pk", PropertyType = "string", IsPartitionKey = true } }
            .Concat(properties).ToArray()
    };

    private static PropertyModel Prop(string type, Action<PropertyModel>? configure = null)
    {
        var property = new PropertyModel { PropertyName = "Probe", AttributeName = "probe", PropertyType = type };
        configure?.Invoke(property);
        return property;
    }

    [Theory]
    [InlineData("GeoLocation", "geospatial")]
    [InlineData("System.Collections.Generic.List<Gold.Color>", "list element type")]
    [InlineData("System.Collections.Generic.List<int?>", "list element type")]
    [InlineData("System.Collections.Generic.HashSet<System.Guid>", "set element type")]
    [InlineData("string[]", "collection of this type")]
    [InlineData("System.Uri", "no stream conversion")]
    public void UnsupportedShape_IsReportedWithDyndb131AndNotRead(string type, string reasonPart)
    {
        var entity = EntityWith(Prop(type, p => p.IsCollection = type.Contains('[') || type.Contains('<')));
        var diagnostics = new List<Diagnostic>();

        var result = StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        var diagnostic = diagnostics.Should().ContainSingle().Which;
        diagnostic.Id.Should().Be("DYNDB131");
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Warning);
        diagnostic.GetMessage().Should().Contain("'Probe'").And.Contain("'ShapeEntity'").And.Contain(reasonPart);
        result.Should().Contain("// Probe is not read by the stream mapper");
        result.Should().NotContain("entity.Probe =");
    }

    [Theory]
    [InlineData("bool", "G")]
    [InlineData("byte[]", "X")]
    public void FormatOnATypeWithoutAFormatParse_IsReported(string type, string format)
    {
        var entity = EntityWith(Prop(type, p => p.Format = format));
        var diagnostics = new List<Diagnostic>();

        var result = StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain("format string");
        result.Should().NotContain("entity.Probe =");
    }

    [Fact]
    public void TimeToLiveOnAnotherType_IsReported()
    {
        var entity = EntityWith(Prop("int", p => p.ComplexType = new ComplexTypeInfo { IsTtl = true }));
        var diagnostics = new List<Diagnostic>();

        StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain("TimeToLive");
    }

    // #344, #314: an encrypted enum is stored as its name and read by the asynchronous method with Enum.TryParse.
    [Fact]
    public void EncryptedEnum_IsDecryptedByTheAsynchronousMethodWithEnumTryParse()
    {
        var entity = EntityWith(Prop("Gold.Color", p =>
        {
            p.IsEnum = true;
            p.Security = new SecurityInfo { IsEncrypted = true };
        }));
        var diagnostics = new List<Diagnostic>();

        var result = StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        diagnostics.Should().BeEmpty();
        result.Should().Contain("FromDynamoDbStreamAsync");
        result.Should().Contain("Enum.TryParse<Gold.Color>(ProbeString, out var ProbeParsed)");
        result.Should().NotContain("Gold.Color.Parse");
    }

    // #365: an encrypted byte[] is the decrypted bytes as they are (#279), read by the asynchronous method
    [Fact]
    public void EncryptedByteArray_IsDecryptedByTheAsynchronousMethodAsRawBytes()
    {
        var entity = EntityWith(Prop("byte[]", p => p.Security = new SecurityInfo { IsEncrypted = true }));
        var diagnostics = new List<Diagnostic>();
        var result = StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);
        diagnostics.Should().BeEmpty();
        result.Should().Contain("public static async Task<ShapeEntity?> FromDynamoDbStreamAsync(");
        result.Should().Contain("public static Task<ShapeEntity?> FromStreamImageAsync(");
        result.Should().Contain("fieldEncryptor.DecryptAsync(");
        result.Should().Contain("entity.Probe = ProbePlaintext;");
        result.Should().NotContain("Encoding.UTF8.GetString(ProbePlaintext)", "the bytes are not text");
        result.Should().Contain("throw new NotSupportedException(", "the synchronous methods of an entity that needs a decryptor are stubs");
    }
    [Fact]
    public void EncryptedCollection_IsStillReportedWithDyndb131AndNotRead()
    {
        var entity = EntityWith(Prop("System.Collections.Generic.List<string>", p =>
        {
            p.IsCollection = true;
            p.Security = new SecurityInfo { IsEncrypted = true };
        }));
        var diagnostics = new List<Diagnostic>();
        var result = StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);
        var diagnostic = diagnostics.Should().ContainSingle().Which;
        diagnostic.Id.Should().Be("DYNDB131");
        diagnostic.GetMessage().Should().Contain("[Encrypted]").And.Contain("byte[]");
        result.Should().Contain("// Probe is not read by the stream mapper");
        result.Should().NotContain("entity.Probe =");
    }
    [Fact]
    public void ConstantKey_IsNotAssignedAndNotReported()
    {
        var entity = EntityWith(Prop("string", p =>
        {
            p.IsSortKey = true;
            p.ConstantKeyValue = "PROFILE";
        }));
        var diagnostics = new List<Diagnostic>();

        var result = StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        diagnostics.Should().BeEmpty();
        result.Should().Contain("Probe is a constant key and has no setter").And.NotContain("entity.Probe =");
    }

    [Fact]
    public void ReadableShapes_AreNotReported()
    {
        var entity = EntityWith(
            Prop("System.DateTime"),
            new PropertyModel { PropertyName = "Tags", AttributeName = "tags", PropertyType = "System.Collections.Generic.List<string>", IsCollection = true },
            new PropertyModel { PropertyName = "Codes", AttributeName = "codes", PropertyType = "System.Collections.Generic.HashSet<int>", IsCollection = true },
            new PropertyModel { PropertyName = "Raw", AttributeName = "raw", PropertyType = "byte[]", IsCollection = true });
        var diagnostics = new List<Diagnostic>();

        var result = StreamMapperGenerator.GenerateStreamConversion(entity, diagnostics);

        diagnostics.Should().BeEmpty();
        result.Should().Contain("entity.Tags = new List<string>(").And.Contain("entity.Codes = new HashSet<int>(").And.Contain("entity.@Raw = rawValue.B.ToArray();");
    }

    [Fact]
    public void EncryptedProperty_GeneratesTheAsynchronousMethodsAndAStubForTheSynchronousOnes()
    {
        var entity = EntityWith(Prop("string", p => p.Security = new SecurityInfo
        {
            IsEncrypted = true,
            EncryptionConfig = new EncryptionConfig { KeyAlias = "alias/x", CacheTtlSeconds = 90 }
        }));

        var result = StreamMapperGenerator.GenerateStreamConversion(entity);

        result.Should().Contain("public static async Task<ShapeEntity?> FromDynamoDbStreamAsync(");
        result.Should().Contain("public static Task<ShapeEntity?> FromStreamImageAsync(");
        result.Should().Contain("fieldEncryptor.DecryptAsync(").And.Contain(".ConfigureAwait(false)");
        result.Should().Contain("ContextId = DynamoDbOperationContext.EncryptionContextId").And.Contain("KeyAlias = \"alias/x\"").And.Contain("CacheTtlSeconds = 90");
        result.Should().Contain("throw new NotSupportedException(").And.Contain("FromDynamoDbStreamAsync with an IFieldEncryptor");
        result.Should().NotContain("EntityType =").And.NotContain(".Decrypt(");
    }

    [Fact]
    public void Discriminator_ThrowsTheMismatchExceptionOfTheMapperWithTheEntityType()
    {
        var entity = EntityWith(new PropertyModel { PropertyName = "Sk", AttributeName = "sk", PropertyType = "string", IsSortKey = true });
        entity.Discriminator = new DiscriminatorConfig { PropertyName = "sk", Pattern = "INVOICE#*#LINE#*", Strategy = DiscriminatorStrategy.Complex };

        var result = StreamMapperGenerator.GenerateStreamConversion(entity);

        result.Should().Contain("global::Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException.Create(");
        result.Should().Contain("typeof(ShapeEntity)");
        result.Should().Contain("actualDiscriminator.StartsWith(\"INVOICE#\", global::System.StringComparison.Ordinal)", "a pattern with two wildcards is matched in parts, not as a literal asterisk");
    }
}
