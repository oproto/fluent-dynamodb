using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;

namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// An in-memory DynamoDB client for the native binary: no network, no mocking library (Castle proxies are not AOT safe). It
/// stores the items of <c>PutItemAsync</c>, answers <c>GetItemAsync</c> and <c>QueryAsync</c>, and records the last
/// <c>UpdateItemAsync</c> request without applying it. A query returns every stored item for which each string value of
/// <c>ExpressionAttributeValues</c> occurs among the string values of the item: that is enough for a key condition on <c>pk</c>
/// and an equality filter, and it applies no expression language.
/// </summary>
public sealed class AotFakeDynamoDb : AmazonDynamoDBClient
{
    private readonly Dictionary<string, Dictionary<string, AttributeValue>> _items = new();

    public AotFakeDynamoDb() : base(new AnonymousAWSCredentials(), new AmazonDynamoDBConfig { ServiceURL = "http://localhost:1", AuthenticationRegion = "us-east-1" })
    {
    }

    public int RequestCount { get; private set; }

    public UpdateItemRequest? LastUpdate { get; private set; }

    public override Task<PutItemResponse> PutItemAsync(PutItemRequest request, CancellationToken cancellationToken = default)
    {
        RequestCount++;
        _items[request.Item["pk"].S] = new Dictionary<string, AttributeValue>(request.Item);
        return Task.FromResult(new PutItemResponse { HttpStatusCode = System.Net.HttpStatusCode.OK });
    }

    public override Task<UpdateItemResponse> UpdateItemAsync(UpdateItemRequest request, CancellationToken cancellationToken = default)
    {
        RequestCount++;
        // a snapshot: the library puts the caller's text back into the request object after the call
        LastUpdate = new UpdateItemRequest
        {
            TableName = request.TableName,
            UpdateExpression = request.UpdateExpression,
            ExpressionAttributeNames = new Dictionary<string, string>(request.ExpressionAttributeNames),
            ExpressionAttributeValues = request.ExpressionAttributeValues == null
                ? new Dictionary<string, AttributeValue>()
                : new Dictionary<string, AttributeValue>(request.ExpressionAttributeValues),
        };
        return Task.FromResult(new UpdateItemResponse { HttpStatusCode = System.Net.HttpStatusCode.OK });
    }

    public override Task<GetItemResponse> GetItemAsync(GetItemRequest request, CancellationToken cancellationToken = default)
    {
        RequestCount++;
        var response = new GetItemResponse { HttpStatusCode = System.Net.HttpStatusCode.OK };
        if (_items.TryGetValue(request.Key["pk"].S, out var item))
        {
            response.Item = new Dictionary<string, AttributeValue>(item);
        }
        return Task.FromResult(response);
    }

    public override Task<QueryResponse> QueryAsync(QueryRequest request, CancellationToken cancellationToken = default)
    {
        RequestCount++;
        var wanted = new List<string>();
        foreach (var value in request.ExpressionAttributeValues.Values)
        {
            if (value.S != null)
            {
                wanted.Add(value.S);
            }
        }
        var items = new List<Dictionary<string, AttributeValue>>();
        foreach (var item in _items.Values)
        {
            var all = true;
            foreach (var text in wanted)
            {
                var found = false;
                foreach (var attribute in item.Values)
                {
                    if (attribute.S == text)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    all = false;
                    break;
                }
            }
            if (all)
            {
                items.Add(new Dictionary<string, AttributeValue>(item));
            }
        }
        return Task.FromResult(new QueryResponse { Items = items, Count = items.Count, ScannedCount = _items.Count, HttpStatusCode = System.Net.HttpStatusCode.OK });
    }
}
