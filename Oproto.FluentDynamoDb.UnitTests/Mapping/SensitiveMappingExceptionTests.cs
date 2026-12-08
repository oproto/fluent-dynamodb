using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.UnitTests.MappingExceptions;

/// <summary>
/// The exception of a failed conversion of a <c>[Sensitive]</c> property (issue #344) holds neither the stored value
/// nor the message of the BCL exception that the parse raised, in any string it can show.
/// </summary>
[Trait("Category", "Unit")]
public class SensitiveMappingExceptionTests
{
    private const string Secret = "SECRET-12/28/1990-9f3";

    private static DynamoDbMappingException Failed()
    {
        var bcl = Assert.Throws<FormatException>(() => DateOnly.ParseExact(Secret, "O", System.Globalization.CultureInfo.InvariantCulture));
        bcl.Message.Should().Contain(Secret, because: "the BCL message is what the factory must drop");
        return DynamoDbMappingException.SensitivePropertyConversionFailed(
            typeof(SensitiveMappingExceptionTests), "BirthDate", new AttributeValue { S = Secret }, typeof(DateOnly), bcl);
    }

    [Fact]
    public void SensitivePropertyConversionFailed_HoldsTheValueNowhere()
    {
        var ex = Failed();

        var strings = new List<string> { ex.Message, ex.ToString() };
        strings.AddRange(ex.Context.Select(kvp => $"{kvp.Key}={kvp.Value}"));
        for (var inner = ex.InnerException; inner != null; inner = inner.InnerException)
        {
            strings.Add(inner.Message);
            strings.Add(inner.ToString());
        }

        strings.Should().NotContain(s => s.Contains("SECRET") || s.Contains("12/28/1990") || s.Contains("9f3"));
    }

    [Fact]
    public void SensitivePropertyConversionFailed_KeepsTheShapeOfPropertyConversionFailed()
    {
        var ex = Failed();

        ex.Message.Should().Be("Failed to convert DynamoDB attribute 'BirthDate' to DateOnly. Attribute type: String, Attribute value: [redacted]");
        ex.PropertyName.Should().Be("BirthDate");
        ex.EntityType.Should().Be(typeof(SensitiveMappingExceptionTests));
        ex.Operation.Should().Be(MappingOperation.FromDynamoDb);
        ex.Context.Should().ContainKey("TargetType").And.ContainKey("AttributeType").And.ContainKey("AttributeValue");
        ex.Context["AttributeValue"].Should().Be("[redacted]");
    }

    [Fact]
    public void TheInnerException_IsAFormatExceptionThatNamesThePropertyAndTheType()
    {
        var inner = Failed().InnerException!;

        inner.Should().BeAssignableTo<FormatException>();
        inner.InnerException.Should().BeNull();
        inner.Data.Count.Should().Be(0);
        inner.Message.Should().Contain("'BirthDate'").And.Contain("DateOnly");
    }

    [Fact]
    public void SanitizeSensitiveFailure_ReturnsTheSanitizedExceptionAsItIs()
    {
        var once = DynamoDbMappingException.SanitizeSensitiveFailure("BirthDate", typeof(DateOnly), new FormatException(Secret));

        DynamoDbMappingException.SanitizeSensitiveFailure("BirthDate", typeof(DateOnly), once).Should().BeSameAs(once);
        once.Message.Should().NotContain("SECRET");
    }

    // The cause of a failed decrypt is not kept: only the property and the type name of the exception of the encryptor.
    [Fact]
    public void DecryptionFailed_NamesThePropertyAndTheTypeOfTheCauseOnly()
    {
        var cause = new AggregateException($"decrypted {Secret}", new InvalidOperationException(Secret));
        cause.Data["plaintext"] = Secret;

        var ex = DynamoDbMappingException.DecryptionFailed("BirthDate", cause);

        ex.Should().BeAssignableTo<FormatException>();
        ex.Message.Should().Be("Decryption of 'BirthDate' failed (AggregateException). The cause message is not shown because the property is [Encrypted].");
        ex.InnerException.Should().BeNull();
        ex.Data.Count.Should().Be(0);
        ex.ToString().Should().NotContain("SECRET");
    }
    // Issue #349: a cancelled decrypt keeps its type, so that a caller that tests for OperationCanceledException still matches,
    // and the same token, but not its message, its Data or its inner exceptions.
    [Fact]
    public void DecryptionFailed_ForACancellation_KeepsTheTypeAndDropsTheContent()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var cause = new OperationCanceledException($"cancelled {Secret}", new InvalidOperationException(Secret), source.Token);
        cause.Data["plaintext"] = Secret;
        var ex = DynamoDbMappingException.DecryptionFailed("BirthDate", cause);
        ex.Should().BeAssignableTo<OperationCanceledException>();
        ((OperationCanceledException)ex).CancellationToken.Should().Be(source.Token);
        ex.Message.Should().Contain("'BirthDate'").And.Contain("cancelled");
        ex.InnerException.Should().BeNull();
        ex.Data.Count.Should().Be(0);
        (ex.Message + ex.ToString()).Should().NotContain("SECRET").And.NotContain("12/28/1990").And.NotContain("9f3");
    }
    // Issue #349: a failed encrypt names the property and the type of the exception of the encryptor, as a failed decrypt does.
    [Fact]
    public void EncryptionFailed_NamesThePropertyAndTheTypeOnly()
    {
        var cause = new AggregateException($"encrypting {Secret}", new InvalidOperationException(Secret));
        cause.Data["plaintext"] = Secret;
        var ex = DynamoDbMappingException.EncryptionFailed("BirthDate", cause);
        ex.Should().BeOfType<FieldEncryptionException>();
        ex.Message.Should().Be("Encryption of 'BirthDate' failed (AggregateException). The cause message is not shown because the property is [Encrypted].");
        ex.InnerException.Should().BeNull();
        ex.Data.Count.Should().Be(0);
        ex.ToString().Should().NotContain("SECRET");
    }
    // Issue #349: a cancelled encrypt stays an OperationCanceledException without the content.
    [Fact]
    public void EncryptionFailed_ForACancellation_KeepsTheTypeAndDropsTheContent()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var cause = new OperationCanceledException($"cancelled {Secret}", new InvalidOperationException(Secret), source.Token);
        cause.Data["plaintext"] = Secret;
        var ex = DynamoDbMappingException.EncryptionFailed("BirthDate", cause);
        ex.Should().BeAssignableTo<OperationCanceledException>();
        ((OperationCanceledException)ex).CancellationToken.Should().Be(source.Token);
        ex.Message.Should().Contain("'BirthDate'");
        ex.InnerException.Should().BeNull();
        ex.Data.Count.Should().Be(0);
        ex.ToString().Should().NotContain("SECRET");
    }
    [Fact]
    public void PropertyConversionFailed_IsUnchangedForAPropertyThatIsNotSensitive()
    {
        var bcl = new FormatException("plain BCL message");
        var ex = DynamoDbMappingException.PropertyConversionFailed(
            typeof(SensitiveMappingExceptionTests), "Name", new AttributeValue { S = "visible" }, typeof(DateOnly), bcl);

        ex.Message.Should().Contain("Attribute value: \"visible\"");
        ex.InnerException.Should().BeSameAs(bcl);
    }
}
