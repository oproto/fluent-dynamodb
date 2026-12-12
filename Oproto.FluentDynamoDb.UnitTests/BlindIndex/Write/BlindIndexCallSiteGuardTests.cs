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
/// W26); <c>NA</c> writes no index data (delete, plumbing, declarations, nested types); <c>READ</c> is not a write.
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

    // List A: the SDK write calls. List B: the serializers. List C: the assembly of an item or a request through a builder or a
    // table. List D: the places that create, replace or mutate the item of a write request, or the item of a put, or that declare
    // a method that does (an assignment such as "request.Item = item" is a write path as much as a call of the serializer is).
    // The token of a list D entry is fixed, so that the table names the kind of site.
    private static readonly (string List, Regex Pattern, string? FixedToken)[] Lists =
    {
        ("A", new Regex(@"\b(PutItemAsync|UpdateItemAsync|DeleteItemAsync|BatchWriteItemAsync|TransactWriteItemsAsync|ExecuteStatementAsync|BatchExecuteStatementAsync|ExecuteTransactionAsync)\s*\("), null),
        ("B", new Regex(@"\b(ToDynamoDb|ToDynamoDbAsync|SerializeAsync)\s*(?:<[^>(]*>)?\s*\("), null),
        ("C", new Regex(@"(new PutItemRequest\b|new PutRequest\b|new Put\b|\bTransactWriteItem\b|\.WithItem\(|\.WithRequest\()"), null),
        ("D", new Regex(@"(?<![\w}])Item\s*=(?![=>])"), "Item = (assignment or initializer)"),
        ("D", new Regex(@"(?<![\w}])Item\s*(\[|\.(Add|Remove|Clear|TryAdd)\b)"), "Item mutation (index or Add/Remove/Clear)"),
        ("D", new Regex(@"\bPutRequest\s*=(?!=)"), "PutRequest = (assignment or initializer)"),
        ("D", new Regex(@"\bSetResolvedItem\s*\("), "SetResolvedItem (declaration or call)"),
        ("D", new Regex(@"\b(public|internal|private|protected)\b[^;=(]*\bWithItem\s*(?:<[^>(]*>)?\s*\("), "WithItem (declaration)"),
        ("D", new Regex(@"\b(public|internal|private|protected)\b[^;=(]*\bWithRequest\s*(?:<[^>(]*>)?\s*\("), "WithRequest (declaration)"),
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
        ("D", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "Item = (assignment or initializer)", 1, "OUT", "W12: the dynamic table puts a DynamicEntity item; it has no entity metadata and no blind index"),
        ("D", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "SetResolvedItem (declaration or call)", 1, "W0", "W3: the deferred resolver hands the serialized entity to the put builder"),
        ("D", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "Item = (assignment or initializer)", 2, "W0", "W3: the item of the transact put, from the builder or from the deferred resolver"),
        ("D", "Oproto.FluentDynamoDb/Requests/QueryRequestBuilder.cs", "WithRequest (declaration)", 1, "READ", "a prebuilt query request: not a write"),
        ("D", "Oproto.FluentDynamoDb/Requests/ScanRequestBuilder.cs", "WithRequest (declaration)", 1, "READ", "a prebuilt scan request: not a write"),
        ("D", "Oproto.FluentDynamoDb/Requests/GetItemRequestBuilder.cs", "WithRequest (declaration)", 1, "READ", "a prebuilt get request: not a write"),
        ("D", "Oproto.FluentDynamoDb/Requests/DeleteItemRequestBuilder.cs", "WithRequest (declaration)", 1, "NA", "W10: a prebuilt delete request carries a key and writes no index"),
        ("D", "Oproto.FluentDynamoDb/Requests/UpdateItemRequestBuilder.cs", "WithRequest (declaration)", 1, "PR5", "W22: a prebuilt update request is sent unchanged; the update path is not part of this change"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "SetResolvedItem (declaration or call)", 2, "W0", "W1 to W4: the declaration, and the deferred serialization of the entity inside the builder"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "Item = (assignment or initializer)", 4, "W0", "SetResolvedItem (W0), WithItem(entity) with a sync mapper (W0), WithItem(Dictionary) (BYPASS, W9), WithItem(item, mapper) (BYPASS, W9)"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "WithRequest (declaration)", 1, "BYPASS", "W21: the prebuilt put request is sent unchanged, with the error boundary"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "WithItem (declaration)", 3, "W0", "WithItem(entity) is W0, WithItem(Dictionary) and WithItem(item, mapper) are BYPASS (W9)"),
        ("D", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "PutRequest = (assignment or initializer)", 2, "W0", "W4: the put request of the batch, filled from the builder (deferred or not)"),
        ("D", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "SetResolvedItem (declaration or call)", 1, "W0", "W4: the deferred resolver hands the serialized entity to the put builder"),
        ("D", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "Item = (assignment or initializer)", 2, "W0", "W4: the item of the batch put, from the builder or from the deferred resolver"),
        ("D", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "WithItem (declaration)", 1, "W0", "WithItem(entity) of the typed put delegates to the builder (W1)"),
        ("D", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "SetResolvedItem (declaration or call)", 1, "W0", "W1: the typed PutAsync hands the serialized entity to the put builder"),
        ("D", "Oproto.FluentDynamoDb.Geospatial/SpatialQueryExtensions.cs", "Item = (assignment or initializer)", 2, "READ", "an anonymous type that pairs a query result item with its distance: not a write"),
    };

    private static readonly HashSet<string> Allowed = new() { "W0", "BYPASS", "OUT", "PR5", "NA", "READ" };

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Oproto.FluentDynamoDb.sln")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    private static void ScanText(string relative, IEnumerable<string> lines, Dictionary<(string, string, string), int> found)
    {
        foreach (var line in lines)
        {
            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (var (list, pattern, fixedToken) in Lists)
            {
                foreach (Match match in pattern.Matches(line))
                {
                    var key = (list, relative, fixedToken ?? match.Groups[1].Value);
                    found[key] = found.GetValueOrDefault(key) + 1;
                }
            }
        }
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
                ScanText(relative, File.ReadLines(file), found);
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

        string.Join("\n", unclassified).Should().BeEmpty("a new or changed site must be classified here, and given a test, before it ships (specification 5.5)");
        string.Join("\n", stale).Should().BeEmpty("the classified site moved or was removed: update the table");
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

    // The negative fixtures: a new writer of a request item must fail the guard until someone classifies it.
    [Theory]
    [InlineData("        request.Item = item;", "Item = (assignment or initializer)")]
    [InlineData("        var request = new PutItemRequest { TableName = t, Item = item };", "Item = (assignment or initializer)")]
    [InlineData("        request.Item[\"ssn_idx\"] = value;", "Item mutation (index or Add/Remove/Clear)")]
    [InlineData("        request.Item.Remove(\"ssn_idx\");", "Item mutation (index or Add/Remove/Clear)")]
    [InlineData("        new WriteRequest { PutRequest = new PutRequest { Item = item } };", "PutRequest = (assignment or initializer)")]
    [InlineData("    public void SetResolvedItem(Dictionary<string, AttributeValue> item)", "SetResolvedItem (declaration or call)")]
    [InlineData("    public MyBuilder<T> WithItem(Dictionary<string, AttributeValue> item)", "WithItem (declaration)")]
    [InlineData("    internal MyBuilder<T> WithRequest(PutItemRequest request)", "WithRequest (declaration)")]
    [InlineData("        await client.PutItemAsync(request, ct);", "PutItemAsync")]
    [InlineData("        var item = TEntity.ToDynamoDb(entity, options);", "ToDynamoDb")]
    public void ANewEntityWriter_InAnUnclassifiedFile_IsFoundByTheScannerAndIsNotClassified(string line, string token)
    {
        var found = new Dictionary<(string, string, string), int>();
        ScanText("Oproto.FluentDynamoDb/Requests/ANewEntityWriter.cs", new[] { line }, found);
        found.Keys.Should().Contain(k => k.Item3 == token, "the scanner must recognize this kind of site");
        var classified = Classified.Select(c => (c.List, c.File, c.Token)).ToHashSet();
        found.Keys.Should().OnlyContain(k => !classified.Contains(k), "an unlisted file has no classification, so the guard fails until one is added");
    }
    [Theory]
    [InlineData("        if (a.Item == b) { }")]
    [InlineData("        Func<int, int> f = Item => Item;")]
    public void TheScanner_DoesNotTreatAComparisonOrALambdaAsAnAssignment(string line)
    {
        var found = new Dictionary<(string, string, string), int>();
        ScanText("X.cs", new[] { line }, found);
        found.Keys.Should().NotContain(k => k.Item3 == "Item = (assignment or initializer)");
    }
}
