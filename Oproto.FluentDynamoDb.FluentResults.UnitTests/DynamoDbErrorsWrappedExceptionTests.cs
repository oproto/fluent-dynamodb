using System.Net;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using FluentResults;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;
/// <summary>
/// GitHub issue #460: <see cref="DynamoDbErrors.FromException"/> receives the <see cref="DynamoDbMappingException"/> that the typed
/// terminals throw around every failure. A failure of the DynamoDB service inside it is mapped like the direct exception, and
/// every other cause stays a <see cref="MappingError"/> exactly as before.
/// </summary>
public class DynamoDbErrorsWrappedExceptionTests
{
    // The constructor is internal: the boundary of the library creates the exception
    internal static Exception BlindIndex(string message) => (Exception)Activator.CreateInstance(
        typeof(BlindIndexException), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new object[] { message }, null)!;
    private const string WrapperMessage = "Failed to execute UpdateItem operation. Error: The conditional request failed";
    [Fact]
    public void AConditionalCheckFailure_InTheWrapper_IsAnOptimisticLockingError_WithTheTextOfTheDirectException()
    {
        var cause = new ConditionalCheckFailedException("The conditional request failed");
        var wrapped = DynamoDbErrors.FromException(new DynamoDbMappingException(WrapperMessage, cause));
        var direct = DynamoDbErrors.FromException(cause);
        wrapped.Should().BeOfType<OptimisticLockingError>();
        wrapped.Message.Should().Be(direct.Message).And.Be("Concurrent modification detected");
        wrapped.ErrorCode.Should().Be(direct.ErrorCode).And.Be("OPTIMISTIC_LOCKING_FAILED");
        wrapped.InnerException.Should().BeSameAs(cause);
    }
    [Fact]
    public void TheWrapper_IsKeptAsAReasonOfTheError()
    {
        var cause = new ConditionalCheckFailedException("The conditional request failed");
        var wrapper = new DynamoDbMappingException(WrapperMessage, cause);
        var error = DynamoDbErrors.FromException(wrapper);
        var exceptions = error.Reasons.OfType<ExceptionalError>().Select(r => r.Exception).ToList();
        exceptions.Should().Equal(cause, wrapper);
        exceptions[1]!.Message.Should().Be(WrapperMessage);
    }
    [Fact]
    public void ATransactionCancelledFailure_InTheWrapper_KeepsItsReasons()
    {
        var cause = new TransactionCanceledException("cancelled")
        {
            CancellationReasons = new List<CancellationReason> { new() { Code = "ConditionalCheckFailed", Message = "The conditional request failed" } },
        };
        var error = DynamoDbErrors.FromException(new DynamoDbMappingException("wrapper", cause));
        error.Should().BeOfType<TransactionCancelledError>().Which.CancellationReasons.Should().Equal("The conditional request failed");
    }
    [Fact]
    public void AnUnmatchedDynamoDbException_InTheWrapper_GetsTheDefaultOfTheDirectException()
    {
        // A 400 that the switch has no case for is an UnexpectedError when it comes alone (the batch, transaction and statement terminals)
        var cause = new AmazonDynamoDBException("One or more parameter values were invalid", ErrorType.Sender, "ValidationException", "req", HttpStatusCode.BadRequest);
        var direct = DynamoDbErrors.FromException(cause);
        direct.Should().BeOfType<UnexpectedError>();
        var wrapped = DynamoDbErrors.FromException(new DynamoDbMappingException("Failed to execute PutItem operation. Error: " + cause.Message, cause));
        wrapped.Should().BeOfType<UnexpectedError>();
        wrapped.Message.Should().Be(direct.Message);
        wrapped.InnerException.Should().BeSameAs(cause);
    }
    // ---- what stays a MappingError -----------------------------------------------------------------------------------------

    [Fact]
    public void AFailedConversion_StaysAMappingError_WithItsMessageEntityAndProperty()
    {
        var wrapper = DynamoDbMappingException.PropertyConversionFailed(
            typeof(TestEntity), "Name", new AttributeValue { S = "abc" }, typeof(int), new FormatException("bad int"));
        var error = DynamoDbErrors.FromException(wrapper).Should().BeOfType<MappingError>().Subject;
        error.Message.Should().Be(wrapper.Message);
        error.EntityType.Should().Be(typeof(TestEntity).FullName);
        error.FieldName.Should().Be("Name");
        error.InnerException.Should().BeSameAs(wrapper);
    }
    [Fact]
    public void ASanitizedConversionFailure_StaysAMappingError_WithoutTheValue()
    {
        var wrapper = DynamoDbMappingException.SensitivePropertyConversionFailed(
            typeof(TestEntity), "Name", new AttributeValue { S = "SECRET-12/28/1990" }, typeof(DateOnly), new FormatException("String 'SECRET-12/28/1990' was not recognized"));
        var error = DynamoDbErrors.FromException(wrapper).Should().BeOfType<MappingError>().Subject;
        error.Message.Should().Be(wrapper.Message).And.NotContain("SECRET");
        error.InnerException.Should().BeSameAs(wrapper);
        error.Reasons.OfType<ExceptionalError>().Select(r => r.Exception).Should().Equal(wrapper);
    }
    [Fact]
    public void ASanitizedEncryptionFailure_StaysAMappingError()
    {
        var cause = new InvalidOperationException("SECRET-plaintext");
        var wrapper = new DynamoDbMappingException("Failed to execute PutItem operation. Error: x", DynamoDbMappingException.EncryptionFailed("Ssn", cause));
        var error = DynamoDbErrors.FromException(wrapper).Should().BeOfType<MappingError>().Subject;
        error.InnerException.Should().BeSameAs(wrapper);
    }
    public static IEnumerable<object[]> OtherCauses()
    {
        yield return new object[] { "FormatException", new FormatException("bad format") };
        yield return new object[] { "InvalidOperationException", new InvalidOperationException("Something else") };
        yield return new object[] { "InvalidOperationException (batch limit text)", new InvalidOperationException("maximum of 25") };
        yield return new object[] { "DiscriminatorMismatchException", new DiscriminatorMismatchException("expected A, found B") };
        yield return new object[] { "BlobStorageException", new BlobStorageException("blob failed") };
        yield return new object[] { "FieldEncryptionException", new FieldEncryptionException("encryption failed") };
        yield return new object[] { "BlindIndexException", BlindIndex("DynamoDB PutItem failed for index 'ssn_idx'") };
        yield return new object[] { "Exception", new Exception("generic") };
        // A service exception of another AWS service (S3 for a blob, KMS for a key) is not a DynamoDB failure
        yield return new object[] { "AmazonServiceException", new AmazonServiceException("bucket gone", ErrorType.Sender, "NoSuchBucket", "req", HttpStatusCode.NotFound) };
        yield return new object[] { "AmazonClientException", new AmazonClientException("no credentials") };
    }
    [Theory]
    [MemberData(nameof(OtherCauses))]
    public void AnyOtherCause_StaysAMappingError_AsItWasBefore(string _, Exception cause)
    {
        var wrapper = new DynamoDbMappingException("Failed to execute GetItem operation and map to X. Error: " + cause.Message, cause);
        var error = DynamoDbErrors.FromException(wrapper).Should().BeOfType<MappingError>().Subject;
        error.Message.Should().Be(wrapper.Message);
        error.InnerException.Should().BeSameAs(wrapper);
        error.Reasons.OfType<ExceptionalError>().Select(r => r.Exception).Should().Equal(wrapper);
    }
    [Fact]
    public void AWrapperWithoutACause_StaysAMappingError()
    {
        var wrapper = new DynamoDbMappingException("Statement at index 0 failed: ConditionalCheckFailed - The conditional request failed");
        DynamoDbErrors.FromException(wrapper).Should().BeOfType<MappingError>().Which.InnerException.Should().BeSameAs(wrapper);
    }
    [Fact]
    public void ADirectSdkException_IsMappedAsBefore()
    {
        var cause = new ConditionalCheckFailedException("The conditional request failed");
        var error = DynamoDbErrors.FromException(cause);
        error.Should().BeOfType<OptimisticLockingError>();
        error.Reasons.OfType<ExceptionalError>().Select(r => r.Exception).Should().Equal(cause);
    }
}
