using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// Blind index in the native binary: a Put, an Update (a value, null) and a search by the index property through the generated
/// mapper, the generated update model and the expression translator, with the local hasher. Each stored index text is compared
/// with <see cref="SpecVector"/> (linked from the integration test project), an independent recomputation of the specified
/// algorithm. The scenario runs against an in-memory client always. When <c>DYNAMODB_LOCAL_PORT</c> is set it runs a second time
/// against DynamoDB Local on that port, through the real AWS SDK client in the native binary.
/// </summary>
public static class AotBlindIndexTests
{
    // Vector V08 of docs/reference/BlindIndexSpecification.md (label ssn_idx, DigitsOnly) for the SSN used here
    private const string V08 = "4dfd469eff1a42f1fc3b0dc9fdfe6a541537f6249720dc75d23f75002d5f21dd";
    private const string Ssn = "123-45-6789";

    public static int Run()
    {
        Console.WriteLine("Running AotBlindIndexTests...");
        try
        {
            var fake = new AotFakeDynamoDb();
            ScenarioAsync(fake, "aot-blind-index", fake).GetAwaiter().GetResult();
            Console.WriteLine("  ✓ Put, Update and search with the local hasher match the specification texts (in-memory client)");

            var port = Environment.GetEnvironmentVariable("DYNAMODB_LOCAL_PORT");
            if (!string.IsNullOrEmpty(port))
            {
                RunAgainstDynamoDbLocalAsync(port).GetAwaiter().GetResult();
                Console.WriteLine($"  ✓ the same scenario against DynamoDB Local on port {port}");
            }
            else
            {
                Console.WriteLine("  - DynamoDB Local scenario skipped (DYNAMODB_LOCAL_PORT is not set)");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  ✗ Blind index failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static async Task RunAgainstDynamoDbLocalAsync(string port)
    {
        var client = new AmazonDynamoDBClient(
            new BasicAWSCredentials("dummy", "dummy"),
            new AmazonDynamoDBConfig { ServiceURL = "http://localhost:" + port, AuthenticationRegion = "us-east-1" });
        var tableName = "aot-blind-index-" + Guid.NewGuid().ToString("N");
        await AotBlindIndexTable.CreateTableAsync(client, tableName, new TableCreationOptions { WaitForActive = true }).ConfigureAwait(false);
        try
        {
            await ScenarioAsync(client, tableName, null).ConfigureAwait(false);
        }
        finally
        {
            await client.DeleteTableAsync(tableName).ConfigureAwait(false);
        }
    }

    /// <param name="client">The client the table uses.</param>
    /// <param name="tableName">The DynamoDB table.</param>
    /// <param name="fake">The in-memory client, whose update request is inspected; <c>null</c> for a real service, whose item is read back.</param>
    private static async Task ScenarioAsync(IAmazonDynamoDB client, string tableName, AotFakeDynamoDb? fake)
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        try
        {
            var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = SpecVector.Mk1, [2] = SpecVector.Mk2 });
            var options = new FluentDynamoDbOptions().WithEncryption(new XorEncryptor()).WithBlindIndex(hasher);
            var table = new AotBlindIndexTable(client, tableName, options);
            var items = table.AotBlindIndexItems;

            // Put: the source is ciphertext, both indexes are the specification texts
            await items.Put(new AotBlindIndexItem { Pk = "p1", Label = "Alice", Ssn = Ssn }).PutAsync().ConfigureAwait(false);
            var raw = await RawAsync(client, tableName, "p1").ConfigureAwait(false);
            Check(raw["ssn"].B != null && raw["ssn"].S == null, "the source is stored as ciphertext");
            Check(raw["ssn_idx"].S == V08, "ssn_idx is vector V08");
            Check(raw["ssn_idx"].S == Old(Ssn, null), "ssn_idx equals the independent recomputation");
            Check(raw["ssn_idx_v2"].S == New(Ssn, null), "ssn_idx_v2 equals the independent recomputation (master key 2)");
            Check(raw["ssn_idx"].S != raw["ssn_idx_v2"].S, "two key versions give two texts");

            // Update with a value: the request sets the source and both indexes
            await items.Update("p1").Set(x => new AotBlindIndexItemUpdateModel { Ssn = "987-65-4321" }).UpdateAsync().ConfigureAwait(false);
            if (fake != null)
            {
                var request = fake.LastUpdate!;
                Check(request.UpdateExpression.Contains("SET"), "the update sets");
                Check(HasStringValue(request, Old("987-65-4321", null)!), "the update carries the new ssn_idx");
                Check(HasStringValue(request, New("987-65-4321", null)!), "the update carries the new ssn_idx_v2");
                Check(HasBinaryValue(request), "the update carries the encrypted source");
            }
            else
            {
                var updated = await RawAsync(client, tableName, "p1").ConfigureAwait(false);
                Check(updated["ssn_idx"].S == Old("987-65-4321", null), "the stored ssn_idx follows the update");
                Check(updated["ssn_idx_v2"].S == New("987-65-4321", null), "the stored ssn_idx_v2 follows the update");
            }

            // Update with null: both index attributes are removed
            await items.Update("p1").Set(x => new AotBlindIndexItemUpdateModel { Ssn = null }).UpdateAsync().ConfigureAwait(false);
            if (fake != null)
            {
                var request = fake.LastUpdate!;
                Check(request.UpdateExpression.Contains("REMOVE"), "a null source removes the index attributes");
                var names = new List<string>(request.ExpressionAttributeNames.Values);
                Check(names.Contains("ssn_idx") && names.Contains("ssn_idx_v2"), "both index attributes are named in the removal");
            }
            else
            {
                var cleared = await RawAsync(client, tableName, "p1").ConfigureAwait(false);
                Check(!cleared.ContainsKey("ssn_idx") && !cleared.ContainsKey("ssn_idx_v2"), "both index attributes are gone");
            }

            // Search by the index property: one request, the item decrypts
            await items.Put(new AotBlindIndexItem { Pk = "s1", Ssn = Ssn }).PutAsync().ConfigureAwait(false);
            await items.Put(new AotBlindIndexItem { Pk = "s2", Ssn = "555-55-5555" }).PutAsync().ConfigureAwait(false);
            var before = fake?.RequestCount ?? 0;
            var found = await items.Query(x => x.Pk == "s1").WithFilter(x => x.SsnIndexV2 == "123456789").ToListAsync().ConfigureAwait(false);
            Check(found.Count == 1 && found[0].Pk == "s1" && found[0].Ssn == Ssn, "the search finds the item and decrypts its source");
            Check(found[0].SsnIndexV2 == null, "the index property reads null");
            if (fake != null)
            {
                Check(fake.RequestCount - before == 1, "one search is one request");
            }
            var other = await items.Query(x => x.Pk == "s2").WithFilter(x => x.SsnIndexV2 == "123456789").ToListAsync().ConfigureAwait(false);
            Check(other.Count == 0, "another value is not found");

            // A stale item: its index is the one of the searched value, its source another value. The re-check drops it.
            var donor = await RawAsync(client, tableName, "s2").ConfigureAwait(false);
            await client.PutItemAsync(new PutItemRequest
            {
                TableName = tableName,
                Item = new Dictionary<string, AttributeValue>
                {
                    ["pk"] = new AttributeValue { S = "stale1" },
                    ["ssn"] = new AttributeValue { B = new MemoryStream(donor["ssn"].B.ToArray()) },
                    ["ssn_idx_v2"] = new AttributeValue { S = New(Ssn, null)! },
                },
            }).ConfigureAwait(false);
            var stale = await items.Query(x => x.Pk == "stale1").WithFilter(x => x.SsnIndexV2 == "123456789").ToListAsync().ConfigureAwait(false);
            Check(stale.Count == 0, "the re-check drops an item whose decrypted source is another value");

            // The source of two bound indexes is ambiguous: an error that names the properties and holds no value
            UnsupportedExpressionException? ambiguous = null;
            try
            {
                items.Query(x => x.Pk == "s1").WithFilter(x => x.Ssn == Ssn);
            }
            catch (UnsupportedExpressionException ex)
            {
                ambiguous = ex;
            }
            Check(ambiguous != null, "x.Ssn == v is ambiguous while two indexes are bound to Ssn");
            Check(ambiguous!.Message.Contains("SsnIndexV2") && !ambiguous.Message.Contains(Ssn) && !ambiguous.Message.Contains("123456789"), "the message names the index properties and no value");

            // A tenant gives another text, and a search under another tenant finds nothing
            DynamoDbOperationContext.EncryptionContextId = "tenant-a";
            await items.Put(new AotBlindIndexItem { Pk = "t1", Ssn = Ssn }).PutAsync().ConfigureAwait(false);
            var tenantRaw = await RawAsync(client, tableName, "t1").ConfigureAwait(false);
            Check(tenantRaw["ssn_idx"].S == Old(Ssn, "tenant-a"), "the tenant's index equals the independent recomputation");
            Check(tenantRaw["ssn_idx"].S != V08, "the tenant's text is not the tenant-less text");
            var asTenant = await items.Query(x => x.Pk == "t1").WithFilter(x => x.SsnIndex == Ssn).ToListAsync().ConfigureAwait(false);
            DynamoDbOperationContext.EncryptionContextId = null;
            var withoutTenant = await items.Query(x => x.Pk == "t1").WithFilter(x => x.SsnIndex == Ssn).ToListAsync().ConfigureAwait(false);
            Check(asTenant.Count == 1, "the tenant finds its item");
            Check(withoutTenant.Count == 0, "another tenant context does not");
        }
        finally
        {
            DynamoDbOperationContext.Clear();
        }
    }

    private static string? Old(string? input, string? tenant) => SpecVector.Stored(SpecVector.Mk1, tenant, "ssn_idx", "DigitsOnly", 256, input);

    private static string? New(string? input, string? tenant) => SpecVector.Stored(SpecVector.Mk2, tenant, "ssn_idx_v2", "DigitsOnly", 256, input);

    private static async Task<Dictionary<string, AttributeValue>> RawAsync(IAmazonDynamoDB client, string tableName, string pk)
    {
        var response = await client.GetItemAsync(new GetItemRequest
        {
            TableName = tableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = pk } },
            ConsistentRead = true,
        }).ConfigureAwait(false);
        return response.Item;
    }

    private static bool HasStringValue(UpdateItemRequest request, string text)
    {
        foreach (var value in request.ExpressionAttributeValues.Values)
        {
            if (value.S == text)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasBinaryValue(UpdateItemRequest request)
    {
        foreach (var value in request.ExpressionAttributeValues.Values)
        {
            if (value.B != null)
            {
                return true;
            }
        }
        return false;
    }

    private static void Check(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Unexpected value: {what}");
        }
    }

    private sealed class XorEncryptor : IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Xor(plaintext));

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Xor(ciphertext));

        private static byte[] Xor(byte[] data)
        {
            var result = new byte[data.Length];
            for (var i = 0; i < data.Length; i++)
            {
                result[i] = (byte)(data[i] ^ 0x5A);
            }
            return result;
        }
    }
}
