using AwesomeAssertions;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// A substitute <see cref="IAmazonDynamoDB"/> that records the write requests, the encryptor and the options of the blind index
/// write tests. The ambient tenant id is cleared before and after each test.
/// </summary>
public abstract class BlindIndexWriteTestBase : IDisposable
{
    protected const string Ssn = "123-45-6789";

    protected IAmazonDynamoDB Client { get; } = Substitute.For<IAmazonDynamoDB>();
    protected List<PutItemRequest> Puts { get; } = new();
    protected List<BatchWriteItemRequest> Batches { get; } = new();
    protected List<TransactWriteItemsRequest> Transactions { get; } = new();
    protected List<DeleteItemRequest> Deletes { get; } = new();
    protected BiXorEncryptor Encryptor { get; } = new();

    protected BlindIndexWriteTestBase()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        Client.PutItemAsync(Arg.Do<PutItemRequest>(Puts.Add), Arg.Any<CancellationToken>()).Returns(new PutItemResponse());
        Client.BatchWriteItemAsync(Arg.Do<BatchWriteItemRequest>(Batches.Add), Arg.Any<CancellationToken>()).Returns(new BatchWriteItemResponse());
        Client.TransactWriteItemsAsync(Arg.Do<TransactWriteItemsRequest>(Transactions.Add), Arg.Any<CancellationToken>()).Returns(new TransactWriteItemsResponse());
        Client.DeleteItemAsync(Arg.Do<DeleteItemRequest>(Deletes.Add), Arg.Any<CancellationToken>()).Returns(new DeleteItemResponse());
    }

    public void Dispose()
    {
        DynamoDbOperationContext.EncryptionContextId = null;
        DynamoDbOperationContext.Clear();
        GC.SuppressFinalize(this);
    }

    /// <summary>The default options: the in-memory encryptor and a local hasher with the master keys 1 and 2 of the vectors.</summary>
    protected FluentDynamoDbOptions Options(IBlindIndexHasher? hasher = null) =>
        new FluentDynamoDbOptions()
            .WithEncryption(Encryptor)
            .WithBlindIndex(hasher ?? new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));

    /// <summary>The key versions that one test hasher offers: a local hasher over the given master keys.</summary>
    protected static LocalBlindIndexHasher LocalWith(params int[] keyVersions) =>
        new(keyVersions.ToDictionary(v => v, BlindIndexVectors.MasterKey));

    /// <summary>The stored text of a vector row.</summary>
    protected static string? Stored(string vectorId) => BlindIndexVectors.Text(BlindIndexVectors.ById("vectors", vectorId), "stored");

    protected static string? Input(string vectorId) => BlindIndexVectors.Text(BlindIndexVectors.ById("vectors", vectorId), "input");

    /// <summary>Sets the ambient tenant id of a vector row: <c>null</c>, empty and white space are the vector's own text.</summary>
    protected static void UseTenantOf(string vectorId) =>
        DynamoDbOperationContext.EncryptionContextId = BlindIndexVectors.Text(BlindIndexVectors.ById("vectors", vectorId), "contextId");

    /// <summary>The item that the one PutItem request carried.</summary>
    protected Dictionary<string, AttributeValue> OnePutItem()
    {
        Puts.Should().ContainSingle();
        return Puts[0].Item;
    }

    /// <summary>The item of the one put of the one TransactWriteItems request.</summary>
    protected Dictionary<string, AttributeValue> OneTransactionItem()
    {
        Transactions.Should().ContainSingle();
        return Transactions[0].TransactItems.Single().Put.Item;
    }

    /// <summary>The item of the one put of the one BatchWriteItem request.</summary>
    protected Dictionary<string, AttributeValue> OneBatchItem()
    {
        Batches.Should().ContainSingle();
        return Batches[0].RequestItems.Values.Single().Single().PutRequest.Item;
    }

    protected static void AssertIndexed(Dictionary<string, AttributeValue> item, string vectorId, string attribute = "ssn_idx")
    {
        item.Should().ContainKey(attribute);
        item[attribute].S.Should().Be(Stored(vectorId));
        item[attribute].B.Should().BeNull();
        item[attribute].N.Should().BeNull();
    }
}
