namespace Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;

/// <summary>
/// Tests for the DYNAMODB_LOCAL_PORT parsing of <see cref="DynamoDbLocalFixture"/>. They need no DynamoDB Local.
/// </summary>
[Trait("Category", "Integration")]
public class DynamoDbLocalPortTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolvePortNotSetUsesDefault(string? value)
    {
        DynamoDbLocalFixture.ResolvePort(value).Should().Be(8000);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("8123", 8123)]
    [InlineData(" 8124 ", 8124)]
    [InlineData("65535", 65535)]
    public void ResolvePortValidValue(string value, int expected)
    {
        DynamoDbLocalFixture.ResolvePort(value).Should().Be(expected);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("+8123")]
    [InlineData("abc")]
    [InlineData("8123.5")]
    [InlineData("http://localhost:8123")]
    [InlineData("99999999999999999999")]
    public void ResolvePortInvalidValueThrowsWithVariableNameAndValue(string value)
    {
        var act = () => DynamoDbLocalFixture.ResolvePort(value);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*DYNAMODB_LOCAL_PORT*1 to 65535*'" + value + "'*");
    }
}
