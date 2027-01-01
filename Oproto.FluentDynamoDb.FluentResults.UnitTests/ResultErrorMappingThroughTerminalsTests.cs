#pragma warning disable SEC001 // the tests use [Encrypted] with an in-memory encryptor, no KMS package
using System.Net;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using FluentResults;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;
public partial class FrMapTable;
[DynamoDbTable(typeof(FrMapTable))]
[UseFluentResults]
public partial class FrMapItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("qty")] public int Quantity { get; set; }
}
/// <summary>
/// GitHub issue #460. The typed terminals (<c>GetItemAsync</c>, <c>ToListAsync</c>, <c>PutAsync</c>, <c>UpdateAsync</c>, ...) wrap
/// every exception in a <see cref="DynamoDbMappingException"/> whose inner exception is the AWS exception, and the PartiQL select
/// does the same. The batch, transaction and PartiQL statement terminals throw the AWS exception itself. Every FluentResults
/// terminal must return the error type that belongs to the AWS exception in both cases, and what is a mapping failure stays a
/// <see cref="MappingError"/>.
/// </summary>
public class ResultErrorMappingThroughTerminalsTests
{
    private sealed record Terminal(string Name, bool Wrapped, Func<IAmazonDynamoDB, Task> Throwing, Func<IAmazonDynamoDB, Task<IResultBase>> Result);
    private sealed record Failure(string Name, Func<Exception> Create, Type Expected);
    private static async Task<IResultBase> Box(Task<Result> task) => await task;
    private static async Task<IResultBase> Box<T>(Task<Result<T>> task) => await task;
    private static TestEntity Entity() => new() { Id = "id1", Name = "n1" };
    private static GetItemRequestBuilder<TestEntity> Get(IAmazonDynamoDB c) => new GetItemRequestBuilder<TestEntity>(c).ForTable("t").WithKey("pk", "id1");
    private static PutItemRequestBuilder<TestEntity> Put(IAmazonDynamoDB c) => new PutItemRequestBuilder<TestEntity>(c).ForTable("t").WithItem(Entity());
    private static PartiQLRequestBuilder<TestEntity> PartiQL(IAmazonDynamoDB c) =>
        new PartiQLRequestBuilder<TestEntity>(c).WithStatement("SELECT * FROM \"t\" WHERE pk = ?", "id1");
    private static IDynamoDbTable GeoTable(IAmazonDynamoDB c)
    {
        var table = Substitute.For<IDynamoDbTable>();
        table.DynamoDbClient.Returns(c);
        table.Name.Returns("t");
        return table;
    }
    private static readonly GeoLocation Center = new(47.6, -122.3);
    private static readonly GeoBoundingBox Box1 = new(new GeoLocation(47.0, -123.0), new GeoLocation(48.0, -122.0));
    private static readonly Terminal[] Terminals =
    {
        new("GetItemAsyncResult", true, c => Get(c).GetItemAsync(), c => Box(Get(c).GetItemAsyncResult())),
        new("Query.ToListAsyncResult", true,
            c => new QueryRequestBuilder<TestEntity>(c).ForTable("t").ToListAsync(),
            c => Box(new QueryRequestBuilder<TestEntity>(c).ForTable("t").ToListAsyncResult())),
        new("Query.ToCompositeEntityListAsyncResult", true,
            c => new QueryRequestBuilder<TestEntity>(c).ForTable("t").ToCompositeEntityListAsync(),
            c => Box(new QueryRequestBuilder<TestEntity>(c).ForTable("t").ToCompositeEntityListAsyncResult())),
        new("Query.ToCompositeEntityAsyncResult", true,
            c => new QueryRequestBuilder<TestEntity>(c).ForTable("t").ToCompositeEntityAsync(),
            c => Box(new QueryRequestBuilder<TestEntity>(c).ForTable("t").ToCompositeEntityAsyncResult())),
        new("Scan.ToListAsyncResult", true,
            c => new ScanRequestBuilder<TestEntity>(c).ForTable("t").ToListAsync(),
            c => Box(new ScanRequestBuilder<TestEntity>(c).ForTable("t").ToListAsyncResult())),
        new("Scan.ToCompositeEntityListAsyncResult", true,
            c => new ScanRequestBuilder<TestEntity>(c).ForTable("t").ToCompositeEntityListAsync(),
            c => Box(new ScanRequestBuilder<TestEntity>(c).ForTable("t").ToCompositeEntityListAsyncResult())),
        new("PutAsyncResult", true, c => Put(c).PutAsync(), c => Box(Put(c).PutAsyncResult())),
        new("UpdateAsyncResult", true,
            c => new UpdateItemRequestBuilder<TestEntity>(c).ForTable("t").WithKey("pk", "id1").Set("SET #name = :name").UpdateAsync(),
            c => Box(new UpdateItemRequestBuilder<TestEntity>(c).ForTable("t").WithKey("pk", "id1").Set("SET #name = :name").UpdateAsyncResult())),
        new("DeleteAsyncResult", true,
            c => new DeleteItemRequestBuilder<TestEntity>(c).ForTable("t").WithKey("pk", "id1").DeleteAsync(),
            c => Box(new DeleteItemRequestBuilder<TestEntity>(c).ForTable("t").WithKey("pk", "id1").DeleteAsyncResult())),
        new("PartiQL.ToListAsyncResult", true, c => PartiQL(c).ToListAsync(), c => Box(PartiQL(c).ToListAsyncResult())),
        new("PartiQL.ExecuteAsyncResult", false, c => PartiQL(c).ExecuteAsync(), c => Box(PartiQL(c).ExecuteAsyncResult())),
        new("BatchGet.ExecuteAsyncResult", false,
            c => new BatchGetBuilder().Add(Get(c)).ExecuteAsync(c),
            c => Box(new BatchGetBuilder().Add(Get(c)).ExecuteAsyncResult(c))),
        new("BatchGet.ExecuteAndMapAsyncResult", false,
            c => new BatchGetBuilder().Add(Get(c)).ExecuteAndMapAsync<TestEntity>(c),
            c => Box(new BatchGetBuilder().Add(Get(c)).ExecuteAndMapAsyncResult<TestEntity>(c))),
        new("BatchWrite.ExecuteAsyncResult", false,
            c => new BatchWriteBuilder().Add(Put(c)).ExecuteAsync(c),
            c => Box(new BatchWriteBuilder().Add(Put(c)).ExecuteAsyncResult(c))),
        new("BatchPartiQL.ExecuteAsyncResult", false,
            c => new BatchPartiQLBuilder().Add(PartiQL(c)).ExecuteAsync(c),
            c => Box(new BatchPartiQLBuilder().Add(PartiQL(c)).ExecuteAsyncResult(c))),
        new("TransactionWrite.ExecuteAsyncResult", false,
            c => new TransactionWriteBuilder().Add(Put(c)).ExecuteAsync(c),
            c => Box(new TransactionWriteBuilder().Add(Put(c)).ExecuteAsyncResult(c))),
        new("TransactionGet.ExecuteAsyncResult", false,
            c => new TransactionGetBuilder().Add(Get(c)).ExecuteAsync(c),
            c => Box(new TransactionGetBuilder().Add(Get(c)).ExecuteAsyncResult(c))),
        new("TransactionGet.ExecuteAndMapAsyncResult", false,
            c => new TransactionGetBuilder().Add(Get(c)).ExecuteAndMapAsync<TestEntity>(c),
            c => Box(new TransactionGetBuilder().Add(Get(c)).ExecuteAndMapAsyncResult<TestEntity>(c))),
        new("Table.SpatialQueryAsyncResult (proximity)", true,
            c => GeoTable(c).SpatialQueryAsync<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Center, 1.0,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)),
            c => Box(GeoTable(c).SpatialQueryAsyncResult<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Center, 1.0,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)))),
        new("Table.SpatialQueryAsyncResult (bounding box)", true,
            c => GeoTable(c).SpatialQueryAsync<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Box1,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)),
            c => Box(GeoTable(c).SpatialQueryAsyncResult<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Box1,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)))),
        new("Index.SpatialQueryAsyncResult (proximity)", true,
            c => new DynamoDbIndex(GeoTable(c), "gsi1").SpatialQueryAsync<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Center, 1.0,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)),
            c => Box(new DynamoDbIndex(GeoTable(c), "gsi1").SpatialQueryAsyncResult<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Center, 1.0,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)))),
        new("Table.SpatialQueryAsyncResult (custom cells)", true,
            c => GeoTable(c).SpatialQueryAsync<GeoTestEntity>(e => e.Location, new[] { "9q8yy" },
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)),
            c => Box(GeoTable(c).SpatialQueryAsyncResult<GeoTestEntity>(e => e.Location, new[] { "9q8yy" },
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)))),
        new("Index.SpatialQueryAsyncResult (bounding box)", true,
            c => new DynamoDbIndex(GeoTable(c), "gsi1").SpatialQueryAsync<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Box1,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)),
            c => Box(new DynamoDbIndex(GeoTable(c), "gsi1").SpatialQueryAsyncResult<GeoTestEntity>(e => e.Location, SpatialIndexType.GeoHash, 5, Box1,
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)))),
        new("Index.SpatialQueryAsyncResult (custom cells)", true,
            c => new DynamoDbIndex(GeoTable(c), "gsi1").SpatialQueryAsync<GeoTestEntity>(e => e.Location, new[] { "9q8yy" },
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)),
            c => Box(new DynamoDbIndex(GeoTable(c), "gsi1").SpatialQueryAsyncResult<GeoTestEntity>(e => e.Location, new[] { "9q8yy" },
                (q, cell, p) => q.Where("pk = :pk").WithValue(":pk", cell)))),
    };
    private static readonly Failure[] Failures =
    {
        new("ConditionalCheckFailed", () => new ConditionalCheckFailedException("The conditional request failed"), typeof(OptimisticLockingError)),
        new("ResourceNotFound", () => new ResourceNotFoundException("Requested resource not found"), typeof(ResourceNotFoundError)),
        new("ProvisionedThroughputExceeded", () => new ProvisionedThroughputExceededException("slow down"), typeof(ProvisionedThroughputExceededError)),
        new("RequestLimitExceeded", () => new RequestLimitExceededException("too many requests"), typeof(RequestLimitExceededError)),
        new("TransactionCanceled", () => new TransactionCanceledException("Transaction cancelled")
        {
            CancellationReasons = new List<CancellationReason> { new() { Code = "ConditionalCheckFailed", Message = "The conditional request failed" } },
        }, typeof(TransactionCancelledError)),
        new("TransactionConflict", () => new TransactionConflictException("conflict"), typeof(TransactionConflictError)),
        new("TransactionInProgress", () => new TransactionInProgressException("in progress"), typeof(TransactionInProgressError)),
        new("IdempotentParameterMismatch", () => new IdempotentParameterMismatchException("mismatch"), typeof(IdempotencyError)),
        new("ItemCollectionSizeLimitExceeded", () => new ItemCollectionSizeLimitExceededException("too big"), typeof(CollectionSizeLimitError)),
        new("LimitExceeded", () => new LimitExceededException("limit"), typeof(LimitExceededError)),
        new("InternalServerError500", () => new AmazonDynamoDBException("boom", ErrorType.Receiver, "InternalServerError", "req-1", HttpStatusCode.InternalServerError), typeof(ServiceError)),
        new("ExpiredIterator", () => new AmazonDynamoDBException("expired", ErrorType.Sender, "ExpiredIterator", "req-2", HttpStatusCode.BadRequest), typeof(ExpiredIteratorError)),
        new("UnmatchedValidation400", () => new AmazonDynamoDBException("One or more parameter values were invalid", ErrorType.Sender, "ValidationException", "req-3", HttpStatusCode.BadRequest), typeof(UnexpectedError)),
    };
    public static IEnumerable<object[]> Matrix() =>
        from terminal in Terminals
        from failure in Failures
        select new object[] { terminal.Name, failure.Name };
    public static IEnumerable<object[]> WrappedTerminals() => Terminals.Where(t => t.Wrapped).Select(t => new object[] { t.Name });
    public static IEnumerable<object[]> RawTerminals() => Terminals.Where(t => !t.Wrapped).Select(t => new object[] { t.Name });
    private static Terminal TerminalOf(string name) => Terminals.Single(t => t.Name == name);
    private static Failure FailureOf(string name) => Failures.Single(f => f.Name == name);
    private static IAmazonDynamoDB ClientThrowing(Exception ex)
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<GetItemResponse>(ex));
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<QueryResponse>(ex));
        client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<ScanResponse>(ex));
        client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<PutItemResponse>(ex));
        client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<UpdateItemResponse>(ex));
        client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<DeleteItemResponse>(ex));
        client.ExecuteStatementAsync(Arg.Any<ExecuteStatementRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<ExecuteStatementResponse>(ex));
        client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<BatchGetItemResponse>(ex));
        client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<BatchWriteItemResponse>(ex));
        client.BatchExecuteStatementAsync(Arg.Any<BatchExecuteStatementRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<BatchExecuteStatementResponse>(ex));
        client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<TransactWriteItemsResponse>(ex));
        client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<TransactGetItemsResponse>(ex));
        return client;
    }
    // ---- the Result of every terminal --------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task EveryResultTerminal_ReturnsTheErrorTypeOfTheAwsException(string terminalName, string failureName)
    {
        var terminal = TerminalOf(terminalName);
        var failure = FailureOf(failureName);
        var thrown = failure.Create();
        var result = await terminal.Result(ClientThrowing(thrown));
        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Subject.Should().BeAssignableTo<DynamoDbError>().Subject;
        error.GetType().Should().Be(failure.Expected, $"{terminalName} with {failureName}");
        // The error is the one of the AWS exception: it is its cause, not the mapping wrapper of the terminal
        error.InnerException.Should().BeSameAs(thrown);
    }
    [Theory]
    [MemberData(nameof(WrappedTerminals))]
    public async Task TheThrowingTerminals_StillWrapTheAwsException_InADynamoDbMappingException(string terminalName)
    {
        var thrown = new ConditionalCheckFailedException("The conditional request failed");
        var act = () => TerminalOf(terminalName).Throwing(ClientThrowing(thrown));
        var caught = (await act.Should().ThrowAsync<DynamoDbMappingException>()).Which;
        caught.InnerException.Should().BeSameAs(thrown);
    }
    [Theory]
    [MemberData(nameof(RawTerminals))]
    public async Task TheThrowingBatchTransactionAndStatementTerminals_ThrowTheAwsExceptionItself(string terminalName)
    {
        var thrown = new ConditionalCheckFailedException("The conditional request failed");
        var act = () => TerminalOf(terminalName).Throwing(ClientThrowing(thrown));
        (await act.Should().ThrowAsync<ConditionalCheckFailedException>()).Which.Should().BeSameAs(thrown);
    }
    [Fact]
    public async Task TheMappingWrapper_StaysReachableOnTheError()
    {
        var thrown = new ConditionalCheckFailedException("The conditional request failed");
        var result = await Put(ClientThrowing(thrown)).PutAsyncResult();
        var error = result.Errors.Single().Should().BeOfType<OptimisticLockingError>().Subject;
        error.Message.Should().Be("Concurrent modification detected");
        error.InnerException.Should().BeSameAs(thrown);
        var wrapper = error.Reasons.OfType<ExceptionalError>().Select(r => r.Exception).OfType<DynamoDbMappingException>().Should().ContainSingle().Subject;
        wrapper.Message.Should().Be("Failed to execute PutItem operation. Error: The conditional request failed");
        wrapper.InnerException.Should().BeSameAs(thrown);
    }
    // ---- what stays a mapping failure ---------------------------------------------------------------------------------------

    [Fact]
    public async Task AFailedConversionOfAnItem_StaysAMappingError_WithTheMessageOfTheWrapper()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>()).Returns(new GetItemResponse
        {
            Item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" }, ["qty"] = new() { S = "not-a-number" } },
        });
        var table = new FrMapTable(client, "t");
        var viaBuilder = await table.FrMapItems.Get("p1").GetItemAsyncResult();
        var viaConvenience = await table.FrMapItems.GetAsyncResult("p1");
        foreach (var result in new[] { viaBuilder, viaConvenience })
        {
            var error = result.Errors.Single().Should().BeOfType<MappingError>().Subject;
            error.Message.Should().StartWith("Failed to execute GetItem operation and map to FrMapItem. Error: ");
            error.InnerException.Should().BeOfType<DynamoDbMappingException>();
            error.Reasons.OfType<ExceptionalError>().Should().ContainSingle();
        }
    }
    [Fact]
    public async Task AFailedEncryptInAPut_StaysAMappingError_WithoutTheSecret()
    {
        var failing = new FluentDynamoDbOptions().WithEncryption(new ThrowingEncryptor("SECRET-VALUE-77"));
        var table = new FrBiTable(Substitute.For<IAmazonDynamoDB>(), "t", failing);
        var result = await table.FrBis.Put(new FrBi { Pk = "p", Ssn = "123-45-6789" }).PutAsyncResult();
        var error = result.Errors.Single().Should().BeOfType<MappingError>().Subject;
        error.InnerException.Should().BeOfType<DynamoDbMappingException>();
        AllText(error).Should().NotContain("SECRET-VALUE-77");
    }
    [Fact]
    public async Task APartiQLSelect_WhoseStatementFails_IsMappedLikeTheOtherTerminals()
    {
        var thrown = new ProvisionedThroughputExceededException("slow down");
        var result = await PartiQL(ClientThrowing(thrown)).ToListAsyncResult();
        result.Errors.Single().Should().BeOfType<ProvisionedThroughputExceededError>();
    }
    // ---- the generated convenience methods ------------------------------------------------------------------------------------

    [Fact]
    public async Task TheGeneratedConvenienceResultMethods_ReturnTheErrorTypeOfTheAwsException()
    {
        var thrown = new ConditionalCheckFailedException("The conditional request failed");
        var table = new FrMapTable(ClientThrowing(thrown), "t");
        (await table.FrMapItems.PutAsyncResult(new FrMapItem { Pk = "p1" })).Errors.Single().Should().BeOfType<OptimisticLockingError>();
        (await table.FrMapItems.DeleteAsyncResult("p1")).Errors.Single().Should().BeOfType<OptimisticLockingError>();
        (await table.FrMapItems.GetAsyncResult("p1")).Errors.Single().Should().BeOfType<OptimisticLockingError>();
        (await table.FrMapItems.QueryAsyncResult(x => x.Pk == "p1")).Errors.Single().Should().BeOfType<OptimisticLockingError>();
    }
    // ---- security: the item of a failed condition ------------------------------------------------------------------------------

    private const string CipherMarker = "CIPHER-ITEM-VALUE-5c1e";
    private const string OtherMarker = "OTHER-ITEM-VALUE-9d7a";
    private const string OldTag = "ab12cd34ef56ab12cd34ef56ab12cd34ef56ab12cd34ef56ab12cd34ef56ab12";

    private static ConditionalCheckFailedException FailedConditionWithItem() => new("The conditional request failed")
    {
        Item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["ssn"] = new() { B = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(CipherMarker)) },
            ["other"] = new() { S = OtherMarker },
            ["ssn_idx"] = new() { S = OldTag },
        },
    };
    private static FrBiTable BlindIndexTable(IAmazonDynamoDB client)
    {
        var master = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        var options = new FluentDynamoDbOptions()
            .WithEncryption(new FrXorEncryptor())
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = master }));
        return new FrBiTable(client, "t", options);
    }
    private static string AllText(IReason reason)
    {
        var parts = new List<string>();
        void Collect(IReason r)
        {
            parts.Add(r.Message);
            parts.AddRange(r.Metadata.Select(m => $"{m.Key}={m.Value}"));
            if (r is IError e)
            {
                parts.Add(e.ToString() ?? string.Empty);
                e.Reasons.ToList().ForEach(Collect);
            }
            if (r is ExceptionalError x)
            {
                parts.Add(x.Exception?.Message ?? string.Empty);
            }
        }
        Collect(reason);
        return string.Join("\n", parts);
    }
    [Fact]
    public async Task AFailedCondition_OfAnEntityWithEncryptedValuesAndABlindIndex_IsAnOptimisticLockingError_WithoutTheItemInAnyText()
    {
        var thrown = FailedConditionWithItem();
        var table = BlindIndexTable(ClientThrowing(thrown));
        var result = await table.FrBis.Put(new FrBi { Pk = "p1", Ssn = "123-45-6789" }).Where("attribute_not_exists(pk)").PutAsyncResult();
        var error = result.Errors.Single().Should().BeOfType<OptimisticLockingError>().Subject;
        error.Message.Should().Be("Concurrent modification detected");
        var text = AllText(error);
        text.Should().NotContain(CipherMarker).And.NotContain(OtherMarker).And.NotContain(OldTag).And.NotContain("p1");
        // The blind index boundary has redacted the index attribute of the item in place and the mapping does not undo it
        error.InnerException.Should().BeSameAs(thrown);
        thrown.Item.Should().NotContainKey("ssn_idx");
        thrown.Item.Should().ContainKey("other");
    }
    [Fact]
    public async Task AFailedCondition_WhoseItemHoldsATagThatTheOperationSent_StaysAMappingError_AsTheBoundaryReplacesTheException()
    {
        // The boundary replaces an exception that carries a sent tag by a BlindIndexException: a cause that is not an AWS exception
        var client = Substitute.For<IAmazonDynamoDB>();
        client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var sent = call.Arg<PutItemRequest>().Item["ssn_idx"].S;
            return Task.FromException<PutItemResponse>(new ConditionalCheckFailedException("The conditional request failed")
            {
                Item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" }, ["leak"] = new() { S = sent } },
            });
        });
        var result = await BlindIndexTable(client).FrBis.Put(new FrBi { Pk = "p1", Ssn = "123-45-6789" }).PutAsyncResult();
        var error = result.Errors.Single().Should().BeOfType<MappingError>().Subject;
        error.InnerException.Should().BeOfType<DynamoDbMappingException>().Which.InnerException.Should().BeOfType<BlindIndexException>();
        var sentTag = client.ReceivedCalls().Select(c => c.GetArguments()[0]).OfType<PutItemRequest>().Single().Item["ssn_idx"].S;
        AllText(error).Should().NotContain(sentTag);
    }
    private sealed class ThrowingEncryptor : IFieldEncryptor
    {
        private readonly string _secret;
        public ThrowingEncryptor(string secret) => _secret = secret;
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException($"cannot encrypt {_secret}");
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException($"cannot decrypt {_secret}");
    }
}
