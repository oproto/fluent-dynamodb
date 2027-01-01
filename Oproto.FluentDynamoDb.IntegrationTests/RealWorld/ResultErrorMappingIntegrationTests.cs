using Amazon.DynamoDBv2.Model;
using FluentResults;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// GitHub issue #460: a failed condition through the real terminals (DynamoDB Local) is an <see cref="OptimisticLockingError"/> in
/// <c>UpdateAsyncResult</c>, <c>PutAsyncResult</c> and <c>DeleteAsyncResult</c>, and the throwing API keeps throwing the
/// <see cref="DynamoDbMappingException"/> with the AWS exception as its inner exception.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "FluentResults")]
public class ResultErrorMappingIntegrationTests : IntegrationTestBase
{
    private ResultErrorE2eTable _table = null!;
    public ResultErrorMappingIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await CreateTableAsync<ResultErrorE2eItem>();
        _table = new ResultErrorE2eTable(DynamoDb, TableName);
    }
    private async Task<ResultErrorE2eItem> SeedAsync(string id)
    {
        var item = new ResultErrorE2eItem { Id = id, Name = "original", Version = 1 };
        await _table.ResultErrorE2eItems.Put(item).PutAsync();
        return item;
    }
    private static void ShouldBeOptimisticLocking(IResultBase result)
    {
        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Subject.Should().BeOfType<OptimisticLockingError>().Subject;
        error.ErrorCode.Should().Be("OPTIMISTIC_LOCKING_FAILED");
        error.InnerException.Should().BeOfType<ConditionalCheckFailedException>();
    }
    [Fact]
    public async Task UpdateAsyncResult_WithAWrongVersion_IsAnOptimisticLockingError()
    {
        await SeedAsync("u1");
        var result = await _table.ResultErrorE2eItems.Update("u1")
            .Set(x => new ResultErrorE2eItemUpdateModel { Name = "changed", Version = x.Version + 1 })
            .Where(x => x.Version == 99)
            .UpdateAsyncResult();
        ShouldBeOptimisticLocking(result);
        (await _table.ResultErrorE2eItems.Get("u1").GetItemAsync())!.Name.Should().Be("original");
    }
    [Fact]
    public async Task UpdateAsyncResult_WithTheCurrentVersion_Succeeds()
    {
        await SeedAsync("u2");
        var result = await _table.ResultErrorE2eItems.Update("u2")
            .Set(x => new ResultErrorE2eItemUpdateModel { Name = "changed", Version = x.Version + 1 })
            .Where(x => x.Version == 1)
            .UpdateAsyncResult();
        result.IsSuccess.Should().BeTrue();
        (await _table.ResultErrorE2eItems.Get("u2").GetItemAsync())!.Version.Should().Be(2);
    }
    [Fact]
    public async Task UpdateAsyncResult_IfExists_OnAMissingItem_IsAnOptimisticLockingError()
    {
        var result = await _table.ResultErrorE2eItems.Update("missing-update").IfExists()
            .Set(x => new ResultErrorE2eItemUpdateModel { Name = "changed" })
            .UpdateAsyncResult();
        ShouldBeOptimisticLocking(result);
    }
    [Fact]
    public async Task PutAsyncResult_IfNotExists_OnAnExistingItem_IsAnOptimisticLockingError()
    {
        await SeedAsync("p1");
        var result = await _table.ResultErrorE2eItems
            .Put(new ResultErrorE2eItem { Id = "p1", Name = "second", Version = 2 }).IfNotExists().PutAsyncResult();
        ShouldBeOptimisticLocking(result);
        (await _table.ResultErrorE2eItems.Get("p1").GetItemAsync())!.Name.Should().Be("original");
    }
    [Fact]
    public async Task PutAsyncResult_WithAnAttributeNotExistsCondition_OnAnExistingItem_IsAnOptimisticLockingError()
    {
        // The sample of docs/core-features/FluentResults.md
        await SeedAsync("p2");
        var result = await _table.ResultErrorE2eItems
            .Put(new ResultErrorE2eItem { Id = "p2", Name = "second", Version = 2 }).Where(x => x.Id.AttributeNotExists()).PutAsyncResult();
        ShouldBeOptimisticLocking(result);
    }
    [Fact]
    public async Task DeleteAsyncResult_IfExists_OnAMissingItem_IsAnOptimisticLockingError()
    {
        var result = await _table.ResultErrorE2eItems.Delete("missing-delete").IfExists().DeleteAsyncResult();
        ShouldBeOptimisticLocking(result);
    }
    [Fact]
    public async Task TheGeneratedConvenienceResultMethods_ReturnAnOptimisticLockingError()
    {
        await SeedAsync("c1");
        ShouldBeOptimisticLocking(await _table.ResultErrorE2eItems.PutAsyncResult(
            new ResultErrorE2eItem { Id = "c1", Name = "second", Version = 2 }, KeyCondition.MustNotExist));
        ShouldBeOptimisticLocking(await _table.ResultErrorE2eItems.DeleteAsyncResult("missing-convenience", KeyCondition.MustExist));
    }
    [Fact]
    public async Task AFailedConditionInATransaction_IsATransactionCancelledError()
    {
        await SeedAsync("t1");
        var result = await DynamoDbTransactions.Write
            .Add(_table.ResultErrorE2eItems.Put(new ResultErrorE2eItem { Id = "t1", Name = "second", Version = 2 }).IfNotExists())
            .ExecuteAsyncResult(DynamoDb);
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<TransactionCancelledError>();
    }
    [Fact]
    public async Task AMissingTable_IsAResourceNotFoundError_InTheTypedTerminals()
    {
        var missing = new ResultErrorE2eTable(DynamoDb, "missing_" + Guid.NewGuid().ToString("N"));
        (await missing.ResultErrorE2eItems.Get("x").GetItemAsyncResult()).Errors.Should().ContainSingle().Which.Should().BeOfType<ResourceNotFoundError>();
        (await missing.ResultErrorE2eItems.Query(x => x.Id == "x").ToListAsyncResult()).Errors.Should().ContainSingle().Which.Should().BeOfType<ResourceNotFoundError>();
        (await missing.ResultErrorE2eItems.Put(new ResultErrorE2eItem { Id = "x" }).PutAsyncResult()).Errors.Should().ContainSingle().Which.Should().BeOfType<ResourceNotFoundError>();
    }
    // ---- the throwing API is unchanged -------------------------------------------------------------------------------------

    [Fact]
    public async Task TheThrowingTerminals_StillThrowTheMappingException_WithTheAwsExceptionInside()
    {
        await SeedAsync("w1");
        var update = await Assert.ThrowsAsync<DynamoDbMappingException>(() => _table.ResultErrorE2eItems.Update("w1")
            .Set(x => new ResultErrorE2eItemUpdateModel { Name = "changed" }).Where(x => x.Version == 99).UpdateAsync());
        update.InnerException.Should().BeOfType<ConditionalCheckFailedException>();
        update.Message.Should().StartWith("Failed to execute UpdateItem operation. Error: ");
        var put = await Assert.ThrowsAsync<DynamoDbMappingException>(() => _table.ResultErrorE2eItems
            .Put(new ResultErrorE2eItem { Id = "w1" }).IfNotExists().PutAsync());
        put.InnerException.Should().BeOfType<ConditionalCheckFailedException>();
        var delete = await Assert.ThrowsAsync<DynamoDbMappingException>(() => _table.ResultErrorE2eItems.Delete("missing-w").IfExists().DeleteAsync());
        delete.InnerException.Should().BeOfType<ConditionalCheckFailedException>();
    }
}
