using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The call-site guard of the specification (5.5): every place in the library projects, and in the generator that emits
/// code into the consumer's assembly, that sends a write to DynamoDB, serializes an entity, or assembles an item or a request
/// is classified. A new site fails this test until someone decides how it treats a blind index. A classified site that moved
/// or disappeared fails too, so the table cannot go stale.
///
/// Classes: <c>W0</c> the index is computed by the generated ToDynamoDbAsync (W1 to W4, W13); <c>BYPASS</c> the library neither
/// adds nor changes the index and a test pins it (W9, W21 to W24); <c>OUT</c> no entity metadata, the exception passes
/// through unchanged (W11, W12, W25); <c>PR5</c> the update path, not part of the write path of this change (W5, W7, W8, W22,
/// W26); <c>NA</c> writes no index data (delete, plumbing, declarations, nested types).
/// </summary>
[Trait("Category", "BlindIndex")]
public class BlindIndexCallSiteGuardTests
{
    private static readonly string[] Projects =
    {
        "Oproto.FluentDynamoDb", "Oproto.FluentDynamoDb.FluentResults", "Oproto.FluentDynamoDb.Streams",
        "Oproto.FluentDynamoDb.Geospatial", "Oproto.FluentDynamoDb.Encryption.Kms", "Oproto.FluentDynamoDb.BlobStorage.S3",
        "Oproto.FluentDynamoDb.Logging.Extensions", "Oproto.FluentDynamoDb.SystemTextJson", "Oproto.FluentDynamoDb.NewtonsoftJson",
        "Oproto.FluentDynamoDb.SourceGenerator",
    };

    // List A: the SDK write calls. List B: the serializers. List C: the assembly of an item or a request.
    private static readonly (string List, Regex Pattern)[] Lists =
    {
        ("A", new Regex(@"\b(PutItemAsync|UpdateItemAsync|DeleteItemAsync|BatchWriteItemAsync|TransactWriteItemsAsync|ExecuteStatementAsync|BatchExecuteStatementAsync|ExecuteTransactionAsync)\s*\(")),
        ("B", new Regex(@"\b(ToDynamoDb|ToDynamoDbAsync|SerializeAsync)\s*(?:<[^>(]*>)?\s*\(")),
        ("C", new Regex(@"(new PutItemRequest\b|new PutRequest\b|new Put\b|\bTransactWriteItem\b|\.WithItem\(|\.WithRequest\()")),
    };

    // (list, file, token) -> (count, class, why)
    private static readonly (string List, string File, string Token, int Count, string Class, string Why)[] Classified =
    {
        ("A", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "PutItemAsync", 1, "W0", "typed PutAsync: W1, with the error boundary; W9 and W21 when the builder holds a raw item or request (BYPASS)"),
        ("A", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "PutItemAsync", 1, "W0", "ToDynamoDbResponseAsync: W2, with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/UpdateItemRequestBuilder.cs", "UpdateItemAsync", 1, "PR5", "typed Update: W5, W8, W22; the update path and its boundary come with the update path change"),
        ("A", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "BatchWriteItemAsync", 1, "W0", "typed batch: W4 (a put), with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "TransactWriteItemsAsync", 1, "W0", "typed transaction: W3 (a put), PR5 for an update item, with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/DynamoDbBatch.cs", "BatchWriteItemAsync", 1, "BYPASS", "W23: the raw writer holds no entity"),
        ("A", "Oproto.FluentDynamoDb/DynamoDbTransactions.cs", "TransactWriteItemsAsync", 1, "BYPASS", "W24: the raw writer holds no entity"),
        ("A", "Oproto.FluentDynamoDb/Requests/DeleteItemRequestBuilder.cs", "DeleteItemAsync", 1, "NA", "W10: a delete writes no index, with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "DeleteItemAsync", 1, "NA", "W10: typed DeleteAsync, with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/PartiQLRequestBuilder.cs", "ExecuteStatementAsync", 3, "OUT", "W11: raw statement text, no entity"),
        ("A", "Oproto.FluentDynamoDb/Requests/BatchPartiQLBuilder.cs", "BatchExecuteStatementAsync", 1, "OUT", "W11: raw statement text, no entity"),
        ("A", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "DeleteItemAsync", 2, "OUT", "W12, W25: the dynamic table has no entity metadata"),
        ("A", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "PutItemAsync", 2, "OUT", "W12, W25: the dynamic table has no entity metadata"),
        ("A", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "UpdateItemAsync", 1, "OUT", "W25: the dynamic table has no entity metadata"),

        ("B", "Oproto.FluentDynamoDb/Hydration/IAsyncEntityHydrator.cs", "SerializeAsync", 1, "NA", "declaration of the hydrator method"),
        ("B", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "ToDynamoDb", 1, "W0", "sync serialization of an entity without a hydrator; an entity with a blind index has one (its source is [Encrypted]) and its sync ToDynamoDb throws NotSupportedException, so the builder defers"),
        ("B", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "SerializeAsync", 1, "W0", "W2: the deferred entity is serialized by the hydrator"),
        ("B", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "SerializeAsync", 1, "W0", "W1: the deferred entity is serialized by the hydrator"),
        ("B", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "SerializeAsync", 1, "W0", "W4: the deferred resolver"),
        ("B", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "SerializeAsync", 1, "W0", "W3: the deferred resolver"),
        ("B", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "ToDynamoDb", 1, "OUT", "W12: DynamicEntity.ToDynamoDb"),
        ("B", "Oproto.FluentDynamoDb/Entities/DynamicEntity.cs", "ToDynamoDb", 3, "OUT", "W12: the dynamic entity has no blind index"),
        ("B", "Oproto.FluentDynamoDb/Entities/IDynamoDbEntity.cs", "ToDynamoDb", 2, "NA", "declaration of the interface method"),
        ("B", "Oproto.FluentDynamoDb/Entities/DynamicFieldCollection.cs", "ToDynamoDb", 2, "NA", "W12: SetMap writes a nested [DynamoDbEntity] as a map; a nested type cannot have a blind index (BIDX008) and the sync mapper of an entity with an [Encrypted] source throws"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/HydratorGenerator.cs", "SerializeAsync", 1, "W0", "emitted hydrator method"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/HydratorGenerator.cs", "ToDynamoDbAsync", 1, "W0", "the emitted hydrator calls the generated ToDynamoDbAsync"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/MapperGenerator.cs", "ToDynamoDb", 7, "NA", "emitted sync mapper, stubs and nested [DynamoDbEntity] mappers (BIDX008: no blind index there)"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/MapperGenerator.cs", "ToDynamoDbAsync", 1, "W0", "the emitted async mapper: the one place the index is computed"),

        ("C", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "new PutItemRequest", 1, "W0", "the builder's own request"),
        ("C", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", ".WithItem(", 1, "W0", "WithItem(entity) delegates to the builder"),
        ("C", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "new PutRequest", 2, "W0", "W4: the put request of the batch, filled from the builder (deferred or not)"),
        ("C", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "TransactWriteItem", 6, "W0", "W3: the items of the transaction"),
        ("C", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "new Put", 2, "W0", "W3: the put of the transaction, filled from the builder (deferred or not)"),
        ("C", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "new PutItemRequest", 1, "OUT", "W12: the dynamic table"),
        ("C", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", ".WithRequest(", 2, "OUT", "W12, W25: the dynamic table"),
        ("C", "Oproto.FluentDynamoDb/Storage/GenericTable.cs", ".WithItem(", 1, "W0", "Put<T>(entity) delegates to the builder"),
        ("C", "Oproto.FluentDynamoDb/Storage/GenericTable.cs", ".WithRequest(", 6, "BYPASS", "W21, W22: the prebuilt request forms; the caller's request is sent unchanged"),
        ("C", "Oproto.FluentDynamoDb.SourceGenerator/Generators/TableGenerator.cs", ".WithItem(", 8, "W0", "the generated table's Put overloads: an entity (W0) or a raw dictionary (W9 BYPASS)"),
        ("C", "Oproto.FluentDynamoDb.SourceGenerator/Generators/TableGenerator.cs", ".WithRequest(", 6, "BYPASS", "W21, W22: the generated table's prebuilt request forms"),
    };

    private static readonly HashSet<string> Allowed = new() { "W0", "BYPASS", "OUT", "PR5", "NA" };

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Oproto.FluentDynamoDb.sln")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    private static Dictionary<(string List, string File, string Token), int> Scan()
    {
        var root = RepositoryRoot();
        var found = new Dictionary<(string, string, string), int>();
        foreach (var project in Projects)
        {
            var projectDirectory = Path.Combine(root, project);
            foreach (var file in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/obj/") || relative.Contains("/bin/"))
                {
                    continue;
                }
                foreach (var line in File.ReadLines(file))
                {
                    if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    foreach (var (list, pattern) in Lists)
                    {
                        foreach (Match match in pattern.Matches(line))
                        {
                            var key = (list, relative, match.Groups[1].Value);
                            found[key] = found.GetValueOrDefault(key) + 1;
                        }
                    }
                }
            }
        }
        return found;
    }

    [Fact]
    public void EverySiteThatWritesOrSerializesAnItem_IsClassified_AndTheTableHasNoStaleEntry()
    {
        var found = Scan();
        var expected = Classified.ToDictionary(c => (c.List, c.File, c.Token), c => c.Count);

        var unclassified = found
            .Where(f => !expected.TryGetValue(f.Key, out var count) || count != f.Value)
            .Select(f => $"{f.Key.Item1} {f.Key.Item2} '{f.Key.Item3}' x{f.Value} (classified: {(expected.TryGetValue(f.Key, out var c) ? c.ToString() : "none")})")
            .ToList();
        var stale = expected
            .Where(e => !found.TryGetValue(e.Key, out var count) || count != e.Value)
            .Select(e => $"{e.Key.List} {e.Key.File} '{e.Key.Token}' x{e.Value}")
            .ToList();

        unclassified.Should().BeEmpty("a new or changed site must be classified here, and given a test, before it ships (specification 5.5)");
        stale.Should().BeEmpty("the classified site moved or was removed: update the table");
    }

    [Fact]
    public void EveryClassificationIsOneOfTheKnownClasses_AndExplained()
    {
        Classified.Should().OnlyContain(c => Allowed.Contains(c.Class));
        Classified.Should().OnlyContain(c => c.Why.Length > 10);
        Classified.Select(c => (c.List, c.File, c.Token)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void ThePathsThatWriteTheIndex_AreTheOnlyW0Sites_OfTheGeneratedMapper()
    {
        // the generated ToDynamoDbAsync is the single place that computes an index
        Classified.Where(c => c.List == "B" && c.Class == "W0" && c.File.EndsWith("MapperGenerator.cs", StringComparison.Ordinal))
            .Should().ContainSingle(c => c.Token == "ToDynamoDbAsync");
    }
}
