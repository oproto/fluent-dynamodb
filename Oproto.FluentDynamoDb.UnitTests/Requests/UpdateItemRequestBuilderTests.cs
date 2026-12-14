using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using AwesomeAssertions;
using NSubstitute;

using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.Requests;

[Collection("OperationContext")]
public class UpdateItemRequestBuilderTests
{
    private class TestEntity : IDynamoDbEntity
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity
        {
            var testEntity = entity as TestEntity;
            return new Dictionary<string, AttributeValue>
            {
                ["pk"] = new AttributeValue { S = testEntity?.Id ?? string.Empty },
                ["name"] = new AttributeValue { S = testEntity?.Name ?? string.Empty }
            };
        }

        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options, KeyInputMode keyInputMode)
            where TSelf : IDynamoDbEntity => ToDynamoDb(entity, options);

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null) where TSelf : IReadOnlyEntity
        {
            var entity = new TestEntity
            {
                Id = item.TryGetValue("pk", out var pk) ? pk.S : string.Empty,
                Name = item.TryGetValue("name", out var name) ? name.S : string.Empty
            };
            return (TSelf)(object)entity;
        }

        public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity
        {
            return FromDynamoDb<TSelf>(items.First(), options);
        }

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item)
        {
            return item.TryGetValue("pk", out var pk) ? pk.S : string.Empty;
        }

        public static bool MatchesEntity(Dictionary<string, AttributeValue> item)
        {
            return item.ContainsKey("pk");
        }

        public static EntityMetadata GetEntityMetadata()
        {
            return new EntityMetadata
            {
                TableName = "test-table",
                Properties = Array.Empty<PropertyMetadata>(),
                Indexes = Array.Empty<IndexMetadata>(),
                Relationships = Array.Empty<RelationshipMetadata>()
            };
        }
    

        public static bool RequiresWriteTransaction => false;
        public static Task<TSelf> FromDynamoDbAsync<TSelf>(IList<Dictionary<string, AttributeValue>> items, IBlobStorageProvider? blobProvider, IFieldEncryptor? fieldEncryptor, FluentDynamoDbOptions? options, CancellationToken cancellationToken) where TSelf : IDynamoDbEntity => Task.FromResult(FromDynamoDb<TSelf>(items, options));
    }
    [Fact]
    public void ForTableSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ForTable("TestTable");
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.TableName.Should().Be("TestTable");
    }

    #region Keys

    [Fact]
    public void WithKeyPkStringValueSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithKey("pk", "1");
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.Key.Should().NotBeNull();
        req.Key.Should().ContainKey("pk");
        req.Key.Keys.Should().HaveCount(1);
        req.Key["pk"].S.Should().Be("1");
    }

    [Fact]
    public void WithKeyPkSkStringValueSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithKey("pk", "1", "sk", "abcd");
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.Key.Should().NotBeNull();
        req.Key.Should().ContainKey("pk");
        req.Key.Should().ContainKey("sk");
        req.Key.Keys.Should().HaveCount(2);
        req.Key["pk"].S.Should().Be("1");
        req.Key["sk"].S.Should().Be("abcd");
    }

    [Fact]
    public void WithKeyPkSkAttributeValueSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithKey("pk", new AttributeValue() { S = "1" }, "sk", new AttributeValue() { S = "abcd" });
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.Key.Should().NotBeNull();
        req.Key.Should().ContainKey("pk");
        req.Key.Should().ContainKey("sk");
        req.Key.Keys.Should().HaveCount(2);
        req.Key["pk"].S.Should().Be("1");
        req.Key["sk"].S.Should().Be("abcd");
    }

    #endregion Keys

    #region Attributes

    [Fact]
    public void UsingExpressionAttributeNamesSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithAttributes(new Dictionary<string, string>() { { "#pk", "pk" } });
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ExpressionAttributeNames.Should().NotBeNull();
        req.ExpressionAttributeNames.Should().HaveCount(1);
        req.ExpressionAttributeNames["#pk"].Should().Be("pk");
    }

    [Fact]
    public void UsingExpressionAttributeNamesUsingLambdaSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithAttributes((attributes) => attributes.Add("#pk", "pk"));
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ExpressionAttributeNames.Should().NotBeNull();
        req.ExpressionAttributeNames.Should().HaveCount(1);
        req.ExpressionAttributeNames["#pk"].Should().Be("pk");
    }

    [Fact]
    public void UsingExpressionAttributeNameSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithAttribute("#pk", "pk");
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ExpressionAttributeNames.Should().NotBeNull();
        req.ExpressionAttributeNames.Should().HaveCount(1);
        req.ExpressionAttributeNames["#pk"].Should().Be("pk");
    }
    [Fact]
    public void UsingExpressionAttributeValuesSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithValues(new Dictionary<string, AttributeValue>() { { ":pk", new AttributeValue { S = "1" } } });
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().HaveCount(1);
        req.ExpressionAttributeValues[":pk"].S.Should().Be("1");

    }

    [Fact]
    public void UsingExpressionAttributeValuesLambdaSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithValues((attributes) => attributes.Add(":pk", new AttributeValue { S = "1" }));
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().HaveCount(1);
        req.ExpressionAttributeValues[":pk"].S.Should().Be("1");

    }

    [Fact]
    public void UsingExpressionAttributeStringValueSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithValue(":pk", "1");
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().HaveCount(1);
        req.ExpressionAttributeValues[":pk"].S.Should().Be("1");
    }

    [Fact]
    public void UsingExpressionAttributeBooleanValueSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.WithValue(":pk", true);
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().NotBeNull();
        req.ExpressionAttributeValues.Should().HaveCount(1);
        req.ExpressionAttributeValues[":pk"].BOOL.Should().BeTrue();
    }

    #endregion Attributes

    [Fact]
    public void WhereSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.Where("#pk = :pk");
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ConditionExpression.Should().Be("#pk = :pk");
    }

    [Fact]
    public void SetSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.Set("SET #pk = :pk");
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.UpdateExpression.Should().Be("SET #pk = :pk");
    }

    #region ConsumedCapacity

    [Fact]
    public void ReturnConsumedCapacitySuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL);
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnConsumedCapacity.Should().Be(ReturnConsumedCapacity.TOTAL);
    }

    [Fact]
    public void ReturnTotalConsumedCapacitySuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnTotalConsumedCapacity();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnConsumedCapacity.Should().Be(ReturnConsumedCapacity.TOTAL);
    }

    [Fact]
    public void ReturnItemCollectionMetricsSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnItemCollectionMetrics();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnItemCollectionMetrics.Should().Be(ReturnItemCollectionMetrics.SIZE);
    }

    #endregion ConsumedCapacity

    #region ReturnValues

    [Fact]
    public void ReturnValuesNoneSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnNone();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnValues.Should().Be(ReturnValue.NONE);
    }

    [Fact]
    public void ReturnAllNewValuesSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnAllNewValues();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnValues.Should().Be(ReturnValue.ALL_NEW);
    }

    [Fact]
    public void ReturnAllOldValuesSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnAllOldValues();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnValues.Should().Be(ReturnValue.ALL_OLD);
    }

    [Fact]
    public void ReturnUpdatedNewValuesSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnUpdatedNewValues();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnValues.Should().Be(ReturnValue.UPDATED_NEW);
    }

    [Fact]
    public void ReturnUpdatedOldValuesSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnUpdatedOldValues();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnValues.Should().Be(ReturnValue.UPDATED_OLD);
    }

    [Fact]
    public void ReturnOldValuesOnConditionCheckFailureSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        builder.ReturnOldValuesOnConditionCheckFailure();
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnValuesOnConditionCheckFailure.Should().Be(ReturnValuesOnConditionCheckFailure.ALL_OLD);
    }

    [Fact]
    public void ReturnNoValuesOnConditionCheckFailureSuccess()
    {
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        var req = builder.ToUpdateItemRequest();
        req.Should().NotBeNull();
        req.ReturnValuesOnConditionCheckFailure.Should().BeNull();
    }

    #endregion ReturnValues

    #region UpdateAsync Tests

    [Fact]
    public async Task UpdateAsync_Success_CompletesWithoutError()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name")
            .WithAttribute("#name", "name")
            .WithValue(":name", "new-name");

        var mockResponse = new UpdateItemResponse
        {
            ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.0 }
        };

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act
        await builder.UpdateAsync();

        // Assert
        await mockClient.Received(1).UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_WithCancellationToken_PassesTokenToClient()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        var cancellationToken = new CancellationToken();
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name");

        var mockResponse = new UpdateItemResponse();

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), cancellationToken)
            .Returns(Task.FromResult(mockResponse));

        // Act
        await builder.UpdateAsync(cancellationToken);

        // Assert
        await mockClient.Received(1).UpdateItemAsync(Arg.Any<UpdateItemRequest>(), cancellationToken);
    }

    #endregion UpdateAsync Tests

    #region Context Population Tests

    [Fact]
    public async Task UpdateAsync_PopulatesContext_WithResponseMetadata()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name");

        var mockResponse = new UpdateItemResponse
        {
            ConsumedCapacity = new ConsumedCapacity
            {
                TableName = "TestTable",
                CapacityUnits = 2.5
            },
            ItemCollectionMetrics = new ItemCollectionMetrics
            {
                ItemCollectionKey = new Dictionary<string, AttributeValue>
                {
                    ["pk"] = new AttributeValue { S = "test-id" }
                }
            },
            ResponseMetadata = new ResponseMetadata
            {
                RequestId = "test-request-id"
            }
        };

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act - Call helper that returns context from within async flow
        var context = await ExecuteUpdateAndGetContextAsync(builder);

        // Assert
        context.Should().NotBeNull();
        context!.OperationType.Should().Be("UpdateItem");
        context.TableName.Should().Be("TestTable");
        context.ConsumedCapacity.Should().NotBeNull();
        context.ConsumedCapacity!.CapacityUnits.Should().Be(2.5);
        context.ItemCollectionMetrics.Should().NotBeNull();
        context.ResponseMetadata.Should().NotBeNull();
        context.ResponseMetadata!.RequestId.Should().Be("test-request-id");
    }

    [Fact]
    public async Task UpdateAsync_WithReturnAllOld_PopulatesPreOperationValues()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name")
            .ReturnAllOldValues();

        var oldAttributes = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "test-id" },
            ["name"] = new AttributeValue { S = "old-name" }
        };

        var mockResponse = new UpdateItemResponse
        {
            Attributes = oldAttributes,
            ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.0 }
        };

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act - Call helper that returns context from within async flow
        var context = await ExecuteUpdateAndGetContextAsync(builder);

        // Assert
        context.Should().NotBeNull();
        context!.PreOperationValues.Should().NotBeNull();
        context.PreOperationValues.Should().BeSameAs(oldAttributes);
        context.PreOperationValues!["pk"].S.Should().Be("test-id");
        context.PreOperationValues["name"].S.Should().Be("old-name");
        context.PostOperationValues.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_WithReturnAllNew_PopulatesPostOperationValues()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name")
            .ReturnAllNewValues();

        var newAttributes = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "test-id" },
            ["name"] = new AttributeValue { S = "new-name" }
        };

        var mockResponse = new UpdateItemResponse
        {
            Attributes = newAttributes,
            ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.0 }
        };

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act - Call helper that returns context from within async flow
        var context = await ExecuteUpdateAndGetContextAsync(builder);

        // Assert
        context.Should().NotBeNull();
        context!.PostOperationValues.Should().NotBeNull();
        context.PostOperationValues.Should().BeSameAs(newAttributes);
        context.PostOperationValues!["pk"].S.Should().Be("test-id");
        context.PostOperationValues["name"].S.Should().Be("new-name");
        context.PreOperationValues.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_WithReturnUpdatedOld_PopulatesPreOperationValues()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name")
            .ReturnUpdatedOldValues();

        var updatedOldAttributes = new Dictionary<string, AttributeValue>
        {
            ["name"] = new AttributeValue { S = "old-name" }
        };

        var mockResponse = new UpdateItemResponse
        {
            Attributes = updatedOldAttributes,
            ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.0 }
        };

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act - Call helper that returns context from within async flow
        var context = await ExecuteUpdateAndGetContextAsync(builder);

        // Assert
        context.Should().NotBeNull();
        context!.PreOperationValues.Should().NotBeNull();
        context.PreOperationValues.Should().BeSameAs(updatedOldAttributes);
        context.PreOperationValues!["name"].S.Should().Be("old-name");
    }

    [Fact]
    public async Task UpdateAsync_WithReturnUpdatedNew_PopulatesPostOperationValues()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name")
            .ReturnUpdatedNewValues();

        var updatedNewAttributes = new Dictionary<string, AttributeValue>
        {
            ["name"] = new AttributeValue { S = "new-name" }
        };

        var mockResponse = new UpdateItemResponse
        {
            Attributes = updatedNewAttributes,
            ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.0 }
        };

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act - Call helper that returns context from within async flow
        var context = await ExecuteUpdateAndGetContextAsync(builder);

        // Assert
        context.Should().NotBeNull();
        context!.PostOperationValues.Should().NotBeNull();
        context.PostOperationValues.Should().BeSameAs(updatedNewAttributes);
        context.PostOperationValues!["name"].S.Should().Be("new-name");
    }

    [Fact]
    public async Task UpdateAsync_WithoutReturnValues_PopulatesNullPreAndPostOperationValues()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name");

        var mockResponse = new UpdateItemResponse
        {
            Attributes = null,
            ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.0 }
        };

        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act - Call helper that returns context from within async flow
        var context = await ExecuteUpdateAndGetContextAsync(builder);

        // Assert
        context.Should().NotBeNull();
        context!.PreOperationValues.Should().BeNull();
        context.PostOperationValues.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_Exception_DoesNotPopulateContext()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient);
        
        builder.ForTable("TestTable")
            .WithKey("pk", "test-id")
            .Set("SET #name = :name");

        // Clear any existing context
        DynamoDbOperationContext.Clear();

        var originalException = new Exception("Test exception");
        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<UpdateItemResponse>(originalException));

        // Act & Assert
        var exception = await Assert.ThrowsAsync<DynamoDbMappingException>(() => builder.UpdateAsync());

        // Verify inner exception is preserved
        exception.InnerException.Should().BeSameAs(originalException);

        // Context should remain null
        DynamoDbOperationContext.Current.Should().BeNull();
    }

    #endregion Context Population Tests

    #region Helper Methods

    /// <summary>
    /// Helper method to execute UpdateAsync and return the context from within the async flow.
    /// This reads the context through the internal ContextAssigned event, at the moment the terminal assigns it.
    /// Before issue 418 this was the only way to see it: a terminal assigned Current inside its async method, and an
    /// AsyncLocal assigned inside an async method does not flow back to the caller (xUnit's synchronization context is
    /// not the cause). The terminals now install the holder in the caller's flow, so Current is readable after the await
    /// too. The event still returns the object of one call when several calls run in parallel from one flow.
    /// </summary>
    private static async Task<OperationContextData?> ExecuteUpdateAndGetContextAsync(UpdateItemRequestBuilder<TestEntity> builder)
    {
        return await OperationContextCapture.CaptureAsync(() => builder.UpdateAsync<TestEntity>());
    }

    #endregion Helper Methods


    #region Encryption Tests

    [Fact]
    public async Task EncryptParametersAsync_WithEncryptedParameter_EncryptsValue()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var mockEncryptor = Substitute.For<IFieldEncryptor>();
        
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient)
            .ForTable("TestTable")
            .WithKey("pk", "test-id")
            .SetFieldEncryptor(mockEncryptor);

        // Create expression context with encrypted parameter
        var context = new Oproto.FluentDynamoDb.Expressions.ExpressionContext(
            builder.GetAttributeValueHelper(),
            builder.GetAttributeNameHelper(),
            null,
            Oproto.FluentDynamoDb.Expressions.ExpressionValidationMode.None);

        context.ParameterMetadata.Add(new Oproto.FluentDynamoDb.Expressions.ParameterMetadata
        {
            ParameterName = ":p0",
            Value = new AttributeValue { S = "sensitive-data" },
            RequiresEncryption = true,
            PropertyName = "SensitiveField",
            AttributeName = "sensitive_field"
        });

        builder.SetExpressionContext(context);
        builder.Set("SET #field = :p0")
            .WithAttribute("#field", "sensitive_field")
            .WithValue(":p0", "sensitive-data");

        // Setup mock encryptor to return encrypted bytes
        var encryptedBytes = System.Text.Encoding.UTF8.GetBytes("encrypted-value");
        mockEncryptor.EncryptAsync(
            Arg.Any<byte[]>(),
            Arg.Any<string>(),
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(encryptedBytes));

        var mockResponse = new UpdateItemResponse();
        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act
        await builder.ToDynamoDbResponseAsync();

        // Assert
        await mockEncryptor.Received(1).EncryptAsync(
            Arg.Any<byte[]>(),
            "SensitiveField",
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>());

        // Verify the request was sent with encrypted value (as binary)
        await mockClient.Received(1).UpdateItemAsync(
            Arg.Is<UpdateItemRequest>(req =>
                req.ExpressionAttributeValues[":p0"].B != null &&
                req.ExpressionAttributeValues[":p0"].B.ToArray().SequenceEqual(encryptedBytes)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EncryptParametersAsync_WithoutEncryptor_ThrowsException()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient)
            .ForTable("TestTable")
            .WithKey("pk", "test-id");

        // Create expression context with encrypted parameter but no encryptor
        var context = new Oproto.FluentDynamoDb.Expressions.ExpressionContext(
            builder.GetAttributeValueHelper(),
            builder.GetAttributeNameHelper(),
            null,
            Oproto.FluentDynamoDb.Expressions.ExpressionValidationMode.None);

        context.ParameterMetadata.Add(new Oproto.FluentDynamoDb.Expressions.ParameterMetadata
        {
            ParameterName = ":p0",
            Value = new AttributeValue { S = "sensitive-data" },
            RequiresEncryption = true,
            PropertyName = "SensitiveField",
            AttributeName = "sensitive_field"
        });

        builder.SetExpressionContext(context);
        builder.Set("SET #field = :p0")
            .WithAttribute("#field", "sensitive_field")
            .WithValue(":p0", "sensitive-data");

        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => builder.ToDynamoDbResponseAsync());

        exception.Message.Should().Contain("IFieldEncryptor");
        exception.Message.Should().Contain("SensitiveField");
    }

    [Fact]
    public async Task EncryptParametersAsync_WithMultipleEncryptedParameters_EncryptsAll()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var mockEncryptor = Substitute.For<IFieldEncryptor>();
        
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient)
            .ForTable("TestTable")
            .WithKey("pk", "test-id")
            .SetFieldEncryptor(mockEncryptor);

        // Create expression context with multiple encrypted parameters
        var context = new Oproto.FluentDynamoDb.Expressions.ExpressionContext(
            builder.GetAttributeValueHelper(),
            builder.GetAttributeNameHelper(),
            null,
            Oproto.FluentDynamoDb.Expressions.ExpressionValidationMode.None);

        context.ParameterMetadata.Add(new Oproto.FluentDynamoDb.Expressions.ParameterMetadata
        {
            ParameterName = ":p0",
            Value = new AttributeValue { S = "sensitive-data-1" },
            RequiresEncryption = true,
            PropertyName = "Field1",
            AttributeName = "field1"
        });

        context.ParameterMetadata.Add(new Oproto.FluentDynamoDb.Expressions.ParameterMetadata
        {
            ParameterName = ":p1",
            Value = new AttributeValue { S = "sensitive-data-2" },
            RequiresEncryption = true,
            PropertyName = "Field2",
            AttributeName = "field2"
        });

        builder.SetExpressionContext(context);
        builder.Set("SET #field1 = :p0, #field2 = :p1")
            .WithAttribute("#field1", "field1")
            .WithAttribute("#field2", "field2")
            .WithValue(":p0", "sensitive-data-1")
            .WithValue(":p1", "sensitive-data-2");

        // Setup mock encryptor
        var encryptedBytes1 = System.Text.Encoding.UTF8.GetBytes("encrypted-1");
        var encryptedBytes2 = System.Text.Encoding.UTF8.GetBytes("encrypted-2");
        
        mockEncryptor.EncryptAsync(
            Arg.Is<byte[]>(b => System.Text.Encoding.UTF8.GetString(b) == "sensitive-data-1"),
            "Field1",
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(encryptedBytes1));

        mockEncryptor.EncryptAsync(
            Arg.Is<byte[]>(b => System.Text.Encoding.UTF8.GetString(b) == "sensitive-data-2"),
            "Field2",
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(encryptedBytes2));

        var mockResponse = new UpdateItemResponse();
        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act
        await builder.ToDynamoDbResponseAsync();

        // Assert
        await mockEncryptor.Received(1).EncryptAsync(
            Arg.Any<byte[]>(),
            "Field1",
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>());

        await mockEncryptor.Received(1).EncryptAsync(
            Arg.Any<byte[]>(),
            "Field2",
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EncryptParametersAsync_WithEncryptionFailure_ThrowsFieldEncryptionException()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var mockEncryptor = Substitute.For<IFieldEncryptor>();
        
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient)
            .ForTable("TestTable")
            .WithKey("pk", "test-id")
            .SetFieldEncryptor(mockEncryptor);

        // Create expression context with encrypted parameter
        var context = new Oproto.FluentDynamoDb.Expressions.ExpressionContext(
            builder.GetAttributeValueHelper(),
            builder.GetAttributeNameHelper(),
            null,
            Oproto.FluentDynamoDb.Expressions.ExpressionValidationMode.None);

        context.ParameterMetadata.Add(new Oproto.FluentDynamoDb.Expressions.ParameterMetadata
        {
            ParameterName = ":p0",
            Value = new AttributeValue { S = "sensitive-data" },
            RequiresEncryption = true,
            PropertyName = "SensitiveField",
            AttributeName = "sensitive_field"
        });

        builder.SetExpressionContext(context);
        builder.Set("SET #field = :p0")
            .WithAttribute("#field", "sensitive_field")
            .WithValue(":p0", "sensitive-data");

        // Setup mock encryptor to throw exception
        mockEncryptor.EncryptAsync(
            Arg.Any<byte[]>(),
            Arg.Any<string>(),
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromException<byte[]>(new Exception("KMS error")));

        // Act & Assert
        var exception = await Assert.ThrowsAsync<FieldEncryptionException>(
            () => builder.ToDynamoDbResponseAsync());

        exception.Message.Should().Contain("SensitiveField");
        // Issue #349: the exception of an encryptor can hold the plaintext, so neither its message nor the exception itself is kept
        exception.InnerException.Should().BeNull();
        exception.Message.Should().NotContain("KMS error");
        exception.Message.Should().Contain("(Exception)");
    }

    [Fact]
    public async Task EncryptParametersAsync_WithNoEncryptedParameters_DoesNotCallEncryptor()
    {
        // Arrange
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var mockEncryptor = Substitute.For<IFieldEncryptor>();
        
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient)
            .ForTable("TestTable")
            .WithKey("pk", "test-id")
            .SetFieldEncryptor(mockEncryptor);

        // Create expression context with non-encrypted parameter
        var context = new Oproto.FluentDynamoDb.Expressions.ExpressionContext(
            builder.GetAttributeValueHelper(),
            builder.GetAttributeNameHelper(),
            null,
            Oproto.FluentDynamoDb.Expressions.ExpressionValidationMode.None);

        context.ParameterMetadata.Add(new Oproto.FluentDynamoDb.Expressions.ParameterMetadata
        {
            ParameterName = ":p0",
            Value = new AttributeValue { S = "normal-data" },
            RequiresEncryption = false,
            PropertyName = "NormalField",
            AttributeName = "normal_field"
        });

        builder.SetExpressionContext(context);
        builder.Set("SET #field = :p0")
            .WithAttribute("#field", "normal_field")
            .WithValue(":p0", "normal-data");

        var mockResponse = new UpdateItemResponse();
        mockClient.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(mockResponse));

        // Act
        await builder.ToDynamoDbResponseAsync();

        // Assert
        await mockEncryptor.DidNotReceive().EncryptAsync(
            Arg.Any<byte[]>(),
            Arg.Any<string>(),
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>());
    }

    // #365: an [Encrypted] byte[] is encrypted as its raw bytes and sent as B, like Put
    private static async Task<(IFieldEncryptor Encryptor, UpdateItemRequest Sent)> RunEncryptedByteArrayUpdateAsync(
        AttributeValue value, byte[] ciphertext)
    {
        var mockClient = Substitute.For<IAmazonDynamoDB>();
        var mockEncryptor = Substitute.For<IFieldEncryptor>();
        var builder = new UpdateItemRequestBuilder<TestEntity>(mockClient)
            .ForTable("TestTable")
            .WithKey("pk", "test-id")
            .SetFieldEncryptor(mockEncryptor);
        var context = new Oproto.FluentDynamoDb.Expressions.ExpressionContext(
            builder.GetAttributeValueHelper(),
            builder.GetAttributeNameHelper(),
            null,
            Oproto.FluentDynamoDb.Expressions.ExpressionValidationMode.None);
        context.ParameterMetadata.Add(new Oproto.FluentDynamoDb.Expressions.ParameterMetadata
        {
            ParameterName = ":p0",
            Value = value,
            RequiresEncryption = true,
            PropertyName = "SecretBytes",
            AttributeName = "secret_bytes"
        });
        builder.SetExpressionContext(context);
        builder.Set("SET #field = :p0").WithAttribute("#field", "secret_bytes");
        builder.WithValues(new Dictionary<string, AttributeValue> { [":p0"] = value });
        mockEncryptor.EncryptAsync(
            Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<FieldEncryptionContext>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ciphertext));
        UpdateItemRequest? sent = null;
        mockClient.UpdateItemAsync(Arg.Do<UpdateItemRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new UpdateItemResponse()));
        await builder.ToDynamoDbResponseAsync();
        return (mockEncryptor, sent!);
    }
    [Fact]
    public async Task EncryptParametersAsync_WithByteArrayParameter_EncryptsTheRawBytes()
    {
        var plaintext = new byte[] { 0xFF, 0xFE, 0x00, 0x80 }; // not valid UTF-8
        var ciphertext = new byte[] { 9, 8, 7 };
        var (encryptor, sent) = await RunEncryptedByteArrayUpdateAsync(
            new AttributeValue { B = new MemoryStream(plaintext) }, ciphertext);
        await encryptor.Received(1).EncryptAsync(
            Arg.Is<byte[]>(b => b.SequenceEqual(plaintext)),
            "SecretBytes",
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>());
        sent.ExpressionAttributeValues[":p0"].B.ToArray().Should().Equal(ciphertext);
        sent.ExpressionAttributeValues[":p0"].S.Should().BeNull();
    }
    [Fact]
    public async Task EncryptParametersAsync_WithAnEmptyByteArray_EncryptsZeroBytes()
    {
        var ciphertext = new byte[] { 1, 2, 3 };
        var (encryptor, sent) = await RunEncryptedByteArrayUpdateAsync(
            new AttributeValue { B = new MemoryStream(Array.Empty<byte>()) }, ciphertext);
        await encryptor.Received(1).EncryptAsync(
            Arg.Is<byte[]>(b => b.Length == 0),
            "SecretBytes",
            Arg.Any<FieldEncryptionContext>(),
            Arg.Any<CancellationToken>());
        sent.ExpressionAttributeValues[":p0"].B.ToArray().Should().Equal(ciphertext);
    }
    [Fact]
    public async Task EncryptParametersAsync_WithANullByteArray_DoesNotCallTheEncryptor()
    {
        var (encryptor, sent) = await RunEncryptedByteArrayUpdateAsync(
            new AttributeValue { NULL = true }, new byte[] { 1 });
        await encryptor.DidNotReceive().EncryptAsync(
            Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<FieldEncryptionContext>(), Arg.Any<CancellationToken>());
        sent.ExpressionAttributeValues[":p0"].NULL.Should().BeTrue();
    }
    #endregion Encryption Tests

    #region Empty Condition Expression Handling

    [Fact]
    public void SetConditionExpression_EmptyString_DoesNotSetConditionExpression()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act
        builder.SetConditionExpression(string.Empty);
        var req = builder.ToUpdateItemRequest();
        
        // Assert
        req.Should().NotBeNull();
        req.ConditionExpression.Should().BeNull();
    }

    [Fact]
    public void SetConditionExpression_WhitespaceOnly_DoesNotSetConditionExpression()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act
        builder.SetConditionExpression("   ");
        var req = builder.ToUpdateItemRequest();
        
        // Assert
        req.Should().NotBeNull();
        req.ConditionExpression.Should().BeNull();
    }

    [Fact]
    public void SetConditionExpression_Null_DoesNotSetConditionExpression()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act
        builder.SetConditionExpression(null!);
        var req = builder.ToUpdateItemRequest();
        
        // Assert
        req.Should().NotBeNull();
        req.ConditionExpression.Should().BeNull();
    }

    [Fact]
    public void SetConditionExpression_ValidExpression_SetsConditionExpression()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act
        builder.SetConditionExpression("attribute_exists(pk)");
        var req = builder.ToUpdateItemRequest();
        
        // Assert
        req.Should().NotBeNull();
        req.ConditionExpression.Should().Be("attribute_exists(pk)");
    }

    [Fact]
    public void SetConditionExpression_EmptyAfterValid_PreservesExistingCondition()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act - Set a valid condition first, then try to set an empty one
        builder.SetConditionExpression("attribute_exists(pk)");
        builder.SetConditionExpression(string.Empty);
        var req = builder.ToUpdateItemRequest();
        
        // Assert - The original condition should be preserved
        req.Should().NotBeNull();
        req.ConditionExpression.Should().Be("attribute_exists(pk)");
    }

    [Fact]
    public void SetConditionExpression_ValidAfterEmpty_SetsConditionExpression()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act - Try to set an empty condition first, then set a valid one
        builder.SetConditionExpression(string.Empty);
        builder.SetConditionExpression("attribute_exists(pk)");
        var req = builder.ToUpdateItemRequest();
        
        // Assert - The valid condition should be set
        req.Should().NotBeNull();
        req.ConditionExpression.Should().Be("attribute_exists(pk)");
    }

    [Fact]
    public void SetConditionExpression_MultipleValidExpressions_CombinesWithAnd()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act
        builder.SetConditionExpression("attribute_exists(pk)");
        builder.SetConditionExpression("#version = :version");
        var req = builder.ToUpdateItemRequest();
        
        // Assert
        req.Should().NotBeNull();
        req.ConditionExpression.Should().Be("(attribute_exists(pk)) AND (#version = :version)");
    }

    [Fact]
    public void SetConditionExpression_ValidThenEmptyThenValid_CombinesOnlyValidExpressions()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntity>(Substitute.For<IAmazonDynamoDB>());
        
        // Act - Set valid, then empty (should be skipped), then valid again
        builder.SetConditionExpression("attribute_exists(pk)");
        builder.SetConditionExpression("   "); // whitespace - should be skipped
        builder.SetConditionExpression("#version = :version");
        var req = builder.ToUpdateItemRequest();
        
        // Assert - Only the two valid expressions should be combined
        req.Should().NotBeNull();
        req.ConditionExpression.Should().Be("(attribute_exists(pk)) AND (#version = :version)");
    }

    #endregion Empty Condition Expression Handling

    #region Where Lambda Expression Validation Mode Tests

    /// <summary>
    /// Verifies that Update().Where() with a lambda expression allows non-key properties.
    /// This test ensures the fix for the issue where the generated wrapper was calling
    /// the generic Where<T, TEntity> method (which uses KeysOnly validation) instead of
    /// the specific Where<TEntity>(UpdateItemRequestBuilder<TEntity>) method (which uses None validation).
    /// </summary>
    [Fact]
    public void Where_WithLambdaExpression_AllowsNonKeyProperties()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntityWithMetadata>(Substitute.For<IAmazonDynamoDB>());
        builder.ForTable("TestTable");
        builder.WithKey("pk", "test-id");
        
        // Act - This should NOT throw InvalidKeyExpressionException
        // because Update().Where() should use ExpressionValidationMode.None
        var act = () => builder.Where(x => x.Status == "pending");
        
        // Assert
        act.Should().NotThrow<Oproto.FluentDynamoDb.Expressions.InvalidKeyExpressionException>(
            "Update().Where() should allow non-key properties in condition expressions");
    }

    /// <summary>
    /// Verifies that Update().Where() with a lambda expression correctly sets the condition expression.
    /// </summary>
    [Fact]
    public void Where_WithLambdaExpression_SetsConditionExpression()
    {
        // Arrange
        var builder = new UpdateItemRequestBuilder<TestEntityWithMetadata>(Substitute.For<IAmazonDynamoDB>());
        builder.ForTable("TestTable");
        builder.WithKey("pk", "test-id");
        
        // Act
        builder.Where(x => x.Status == "pending");
        var req = builder.ToUpdateItemRequest();
        
        // Assert
        req.ConditionExpression.Should().NotBeNullOrEmpty();
        req.ConditionExpression.Should().Contain("="); // Should contain equality comparison
    }

    /// <summary>
    /// Test entity with proper metadata for validation mode testing.
    /// </summary>
    private class TestEntityWithMetadata : IDynamoDbEntity, IEntityMetadataProvider
    {
        public string Id { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;

        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity
        {
            var testEntity = entity as TestEntityWithMetadata;
            return new Dictionary<string, AttributeValue>
            {
                ["pk"] = new AttributeValue { S = testEntity?.Id ?? string.Empty },
                ["status"] = new AttributeValue { S = testEntity?.Status ?? string.Empty }
            };
        }

        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options, KeyInputMode keyInputMode)
            where TSelf : IDynamoDbEntity => ToDynamoDb(entity, options);

        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null) where TSelf : IReadOnlyEntity
        {
            var entity = new TestEntityWithMetadata
            {
                Id = item.TryGetValue("pk", out var pk) ? pk.S : string.Empty,
                Status = item.TryGetValue("status", out var status) ? status.S : string.Empty
            };
            return (TSelf)(object)entity;
        }

        public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null) where TSelf : IDynamoDbEntity
        {
            return FromDynamoDb<TSelf>(items.First(), options);
        }

        public static string GetPartitionKey(Dictionary<string, AttributeValue> item)
        {
            return item.TryGetValue("pk", out var pk) ? pk.S : string.Empty;
        }

        public static bool MatchesEntity(Dictionary<string, AttributeValue> item)
        {
            return item.ContainsKey("pk");
        }

        public static EntityMetadata GetEntityMetadata()
        {
            return new EntityMetadata
            {
                TableName = "test-table",
                PartitionKeyAttributeName = "pk",
                Properties = new[]
                {
                    new PropertyMetadata
                    {
                        PropertyName = "Id",
                        AttributeName = "pk",
                        PropertyType = typeof(string),
                        IsPartitionKey = true,
                        IsSortKey = false,
                        SupportedOperations = new[] { DynamoDbOperation.Equals }
                    },
                    new PropertyMetadata
                    {
                        PropertyName = "Status",
                        AttributeName = "status",
                        PropertyType = typeof(string),
                        IsPartitionKey = false,
                        IsSortKey = false,
                        SupportedOperations = new[] { DynamoDbOperation.Equals, DynamoDbOperation.Contains }
                    }
                },
                Indexes = Array.Empty<IndexMetadata>(),
                Relationships = Array.Empty<RelationshipMetadata>()
            };
        }

        public static bool RequiresWriteTransaction => false;
        public static Task<TSelf> FromDynamoDbAsync<TSelf>(IList<Dictionary<string, AttributeValue>> items, IBlobStorageProvider? blobProvider, IFieldEncryptor? fieldEncryptor, FluentDynamoDbOptions? options, CancellationToken cancellationToken) where TSelf : IDynamoDbEntity => Task.FromResult(FromDynamoDb<TSelf>(items, options));
    }

    #endregion Where Lambda Expression Validation Mode Tests

}
