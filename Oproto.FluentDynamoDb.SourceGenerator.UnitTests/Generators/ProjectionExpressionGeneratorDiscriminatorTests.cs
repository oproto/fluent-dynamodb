using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

public class ProjectionExpressionGeneratorDiscriminatorTests
{
    [Fact]
    public void GenerateProjectionExpression_WithEntityDiscriminator_IncludesDiscriminatorProperty()
    {
        // Arrange
        var projection = ProjectionModelFactory.Create(
            "UserProjection",
            "User",
            new[]
            {
                ProjectionModelFactory.Property("Id", "pk"),
                ProjectionModelFactory.Property("Name", "name")
            },
            discriminator: new DiscriminatorConfig
            {
                PropertyName = "entity_type",
                ExactValue = "USER",
                Strategy = DiscriminatorStrategy.ExactMatch
            });

        // Act
        var result = ProjectionExpressionGenerator.GenerateProjectionExpression(projection);

        // Assert
        result.Should().Contain("pk");
        result.Should().Contain("name");
        result.Should().Contain("entity_type");
    }


    [Fact]
    public void GenerateProjectionExpression_WithSameDiscriminatorInProperties_DoesNotDuplicate()
    {
        // Arrange
        var projection = ProjectionModelFactory.Create(
            "UserProjection",
            "User",
            new[]
            {
                ProjectionModelFactory.Property("Id", "pk"),
                ProjectionModelFactory.Property("EntityType", "entity_type")
            },
            discriminator: new DiscriminatorConfig
            {
                PropertyName = "entity_type",
                ExactValue = "USER",
                Strategy = DiscriminatorStrategy.ExactMatch
            });

        // Act
        var result = ProjectionExpressionGenerator.GenerateProjectionExpression(projection);

        // Assert
        var parts = result.Split(',').Select(p => p.Trim()).ToList();
        parts.Count(p => p == "entity_type").Should().Be(1);
    }


    [Fact]
    public void GenerateProjectionExpression_WithNoDiscriminator_DoesNotIncludeDiscriminator()
    {
        // Arrange
        var projection = ProjectionModelFactory.Create(
            "UserProjection",
            "User",
            new[]
            {
                ProjectionModelFactory.Property("Id", "pk"),
                ProjectionModelFactory.Property("Name", "name")
            });

        // Act
        var result = ProjectionExpressionGenerator.GenerateProjectionExpression(projection);

        // Assert
        result.Should().Be("pk, name");
        result.Should().NotContain("entity_type");
    }

    [Fact]
    public void GenerateFromDynamoDbMethod_WithDiscriminator_IncludesValidation()
    {
        // Arrange
        var projection = ProjectionModelFactory.Create(
            "UserProjection",
            "User",
            new[]
            {
                ProjectionModelFactory.Property("Id", "pk", "string")
            },
            discriminator: new DiscriminatorConfig
            {
                PropertyName = "entity_type",
                ExactValue = "USER",
                Strategy = DiscriminatorStrategy.ExactMatch
            });

        // Act
        var result = ProjectionExpressionGenerator.GenerateFromDynamoDbMethod(projection);

        // Assert
        result.Should().Contain("Validate discriminator value");
        result.Should().Contain("item.TryGetValue(\"entity_type\", out var discriminatorAttr)");
        result.Should().Contain("actualDiscriminator == \"USER\"");
        result.Should().Contain("DiscriminatorMismatchException.Create");
    }

    [Fact]
    public void GenerateFromDynamoDbMethod_WithNoDiscriminator_SkipsValidation()
    {
        // Arrange
        var projection = ProjectionModelFactory.Create(
            "UserProjection",
            "User",
            new[]
            {
                ProjectionModelFactory.Property("Id", "pk", "string")
            });

        // Act
        var result = ProjectionExpressionGenerator.GenerateFromDynamoDbMethod(projection);

        // Assert
        result.Should().NotContain("Validate discriminator");
        result.Should().NotContain("DiscriminatorMismatchException");
    }

    [Fact]
    public void GenerateFromDynamoDbMethod_WithStartsWithPattern_GeneratesStartsWithCheck()
    {
        // Arrange
        var projection = ProjectionModelFactory.Create(
            "UserProjection",
            "User",
            new[]
            {
                ProjectionModelFactory.Property("Id", "pk", "string")
            },
            discriminator: new DiscriminatorConfig
            {
                PropertyName = "SK",
                Pattern = "USER#*",
                Strategy = DiscriminatorStrategy.StartsWith
            });

        // Act
        var result = ProjectionExpressionGenerator.GenerateFromDynamoDbMethod(projection);

        // Assert
        result.Should().Contain("item.TryGetValue(\"SK\", out var discriminatorAttr)");
        result.Should().Contain("actualDiscriminator.StartsWith(\"USER#\")");
    }
}
