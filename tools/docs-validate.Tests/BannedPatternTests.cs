using DocsValidate.Banned;
using DocsValidate.Cli;
using DocsValidate.Markdown;
namespace DocsValidate.Tests;
public sealed class BannedPatternTests : IDisposable
{
    static readonly string RepoRoot = FindRoot();
    static readonly List<BannedRule> Rules = BannedPatternCheck.LoadRules(BannedPatternCheck.DefaultRulesPath(RepoRoot));
    readonly string _dir = Directory.CreateTempSubdirectory("docs-validate-banned").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Oproto.FluentDynamoDb.sln"))) return d.FullName;
        throw new InvalidOperationException("repository root not found");
    }
    static List<BannedHit> Scan(string code, string lang = "csharp", string fenceFlags = "", string file = "docs/x.md") =>
        BannedPatternCheck.Scan(FenceExtractor.Extract(file, $"```{lang} {fenceFlags}\n{code}\n```\n"), Rules);
    static string[] RuleIds(List<BannedHit> hits) => hits.Select(h => h.RuleId).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
    [Theory]
    [InlineData("var u = await table.Users.Get(userId).ExecuteAsync();")]
    [InlineData("var u = await table.Users.Get(userId)\n    .UsingConsistentRead()\n    .ExecuteAsync();")]
    [InlineData("var u = await table.Get<User>().WithKey(\"pk\", userId).ExecuteAsync();")]
    [InlineData("var u = await table.Users.Get(User.Keys.Pk(userId)).ExecuteAsync();")]
    public void GetBuilderExecuteAsync_IsFlagged(string code) =>
        Assert.Equal(new[] { "get-builder-execute-async" }, RuleIds(Scan(code)));
    [Theory]
    [InlineData("var r = await DynamoDbBatch.Get.Add(table.Users.Get(userId1)).Add(table.Users.Get(userId2)).ExecuteAsync();")]
    [InlineData("var (user, order) = await DynamoDbBatch.Get\n    .Add(table.Users.Get(userId))\n    .Add(table.Orders.Get(customerId, orderId))\n    .ExecuteAndMapAsync<User, Order>();")]
    [InlineData("var r = await DynamoDbTransactions.Get.Add(table.Users.Get(userId)).Add(table.Accounts.Get(accountId)).ExecuteAsync();")]
    [InlineData("await DynamoDbBatch.Write.Add(table.Users.Put(user1)).Add(table.Users.Delete(oldUserId)).ExecuteAsync();")]
    [InlineData("var u = await table.Users.Get(userId).GetItemAsync();")]
    public void LegitimateBatchAndTransactionExecuteAsync_IsNotFlagged(string code) => Assert.Empty(Scan(code));
    [Fact]
    public void KeysBuildAndKeyMethods_AreFlagged()
    {
        var hits = Scan("var a = Event.Keys.BuildPk(2024, 12, 25);\nvar b = Keys.BuildSk(d, \"x\");\nvar (pk, sk) = Order.Keys.Key(id, line);\nvar ok = Order.Keys.Pk(id);");
        Assert.Equal(new[] { "keys-build-pk-sk", "keys-composite-key" }, RuleIds(hits));
        Assert.Equal(new[] { 1, 2 }, hits.Where(h => h.RuleId == "keys-build-pk-sk").Select(h => h.Line - 1).ToArray());
        Assert.Equal(3, hits.Single(h => h.RuleId == "keys-composite-key").Line - 1);
    }
    [Fact]
    public void RemovedIndexAttributes_AreFlagged()
    {
        var hits = Scan("[GlobalSecondaryIndex(\"a\", IsPartitionKey = true)]\n[LocalSecondaryIndex(\"b\")]\n[GsiPartitionKey(\"a\")]\n[GsiSortKey(\"a\")]\n[LsiSortKey(\"b\")]");
        Assert.Equal(new[] { "global-secondary-index-attribute", "local-secondary-index-attribute" }, RuleIds(hits));
        Assert.Equal(2, hits.Count);
    }
    [Theory]
    [InlineData("[DynamoDbEntity]\n[DynamoDbTable(\"Orders\")]\npublic partial class Order { }")]
    [InlineData("[DynamoDbTable(\"Orders\")]\n[DynamoDbEntity]\npublic partial class Order { }")]
    [InlineData("[DynamoDbEntity]\n[Scannable]\n[DynamoDbTable(\"Orders\")]\npublic partial class Order { }")]
    public void EntityAttributeCombinedWithTable_IsFlagged(string code) =>
        Assert.Equal(new[] { "entity-attribute-with-table-attribute" }, RuleIds(Scan(code)));
    [Fact]
    public void EntityAttributeOnNestedType_IsNotFlagged() =>
        Assert.Empty(Scan("[DynamoDbEntity]\npublic partial class Address { }\n\n[DynamoDbTable(\"Customers\")]\npublic partial class Customer { }"));
    [Theory]
    [InlineData("public partial class Order : IDynamoDbEntity\n{\n}")]
    [InlineData("public partial class Order : BaseEntity, IDynamoDbEntity\n{\n}")]
    [InlineData("public record Order(string Pk) : IDynamoDbEntity;")]
    public void ManualInterface_IsFlagged(string code) =>
        Assert.Equal(new[] { "manual-idynamodbentity" }, RuleIds(Scan(code)));
    [Theory]
    [InlineData("public static Task<T?> Load<T>(string id) where T : IDynamoDbEntity { }")]
    [InlineData("public interface IMyEntity : IDynamoDbEntity { }")]
    [InlineData("public partial class Order\n{\n    IDynamoDbEntity Entity { get; }\n}")]
    public void InterfaceUsedAsConstraintOrType_IsNotFlagged(string code) => Assert.Empty(Scan(code));
    [Fact]
    public void ManualCreatePkSk_IsFlagged() =>
        Assert.Equal(new[] { "manual-create-pk-sk" }, RuleIds(Scan("var a = Order.CreatePk(id);\npublic static string CreateSk() => MetaSk;")));
    [Theory]
    [InlineData("var u = await table.Users.Query().Where(x => x.TenantId == tenantId)\n    .UseConsistentRead(false)\n    .ToListAsync();")]
    [InlineData("var u = await table.Users.Query(x => x.TenantId == tenantId).UseConsistentRead().ToListAsync();")]
    [InlineData("var u = await table.Users.Get(userId).UseConsistentRead().GetItemAsync();")]
    [InlineData("var l = await table.Logs.Scan().WithFilter(x => x.Level == \"ERROR\").UseConsistentRead(true).ToListAsync();")]
    public void UseConsistentReadOnBuilder_IsFlagged(string code) =>
        Assert.Equal(new[] { "builder-use-consistent-read" }, RuleIds(Scan(code)));
    [Theory]
    [InlineData("var options = new FluentDynamoDbOptions().UseConsistentRead(true);")]
    [InlineData("var options = new FluentDynamoDbOptions()\n    .WithLogger(logger)\n    .WithBlobStorage(new S3BlobProvider(client))\n    .UseConsistentRead(true);")]
    [InlineData("var u = await table.Users.Query().Where(x => x.TenantId == tenantId).UsingConsistentRead(false).ToListAsync();")]
    public void UseConsistentReadOnOptions_AndUsingConsistentRead_AreNotFlagged(string code) => Assert.Empty(Scan(code));
    [Fact]
    public void WithConsistentRead_IsFlagged() =>
        Assert.Equal(new[] { "with-consistent-read" }, RuleIds(Scan("builder.WithConsistentRead(true);")));
    [Theory]
    [InlineData("var u = await table.ExecutePartiQL<User>(\"SELECT * FROM Users WHERE pk = ?\", userId).ToListAsync();")]
    [InlineData("await table.ExecutePartiQL(\"INSERT INTO Users VALUE {'pk': ?, 'name': ?}\", userId, name).ExecuteAsync();")]
    [InlineData("await table.ExecutePartiQL(\"UPDATE Users SET name = ? WHERE pk = ?\", newName, userId).ExecuteAsync();")]
    [InlineData("var r = await table.ExecutePartiQL<Order>(\n    \"SELECT * FROM Orders WHERE pk = ? AND created > ?\",\n    id, DateTime.UtcNow).ToListAsync();")]
    [InlineData("var b = new PartiQLRequestBuilder<User>(client).WithStatement(\"SELECT * FROM Users WHERE pk = ?\", userId);")]
    public void PartiQLQuestionMarkPlaceholder_IsFlagged(string code) =>
        Assert.Equal(new[] { "partiql-question-mark-placeholder" }, RuleIds(Scan(code)));

    [Theory]
    [InlineData("var u = await table.ExecutePartiQL<User>(\"SELECT * FROM Users WHERE pk = {0}\", userId).ToListAsync();")]
    [InlineData("await table.ExecutePartiQL(\"INSERT INTO Users VALUE {'pk': {0}, 'name': {1}}\", userId, name).ExecuteAsync();")]
    [InlineData("var u = await table.ExecutePartiQL<User>(\"SELECT * FROM Users WHERE pk = {0} AND note = 'why?'\", userId).ToListAsync();")]
    [InlineData("var u = await table.ExecutePartiQL<User>(\"SELECT * FROM Users WHERE note = 'why?'\").ToListAsync();")]
    [InlineData("var u = await table.ExecutePartiQL<User>(statement, userId).ToListAsync();")]
    [InlineData("var r = await table.ExecutePartiQL<Order>(\n    \"SELECT * FROM Orders WHERE pk = {0} AND created > {1:o}\",\n    id, DateTime.UtcNow).ToListAsync();")]
    public void PartiQLBracePlaceholder_IsNotFlagged(string code) => Assert.Empty(Scan(code));

    [Fact]
    public void KmsSyncResolverAndRemovedCacheOptions_AreFlagged()
    {
        var hits = Scan("public string ResolveKeyId(string? contextId) => x;\nvar o = new AwsEncryptionSdkOptions { EnableCaching = true, DefaultCacheTtlSeconds = 300 };\npublic Task<string> ResolveKeyIdAsync(string? c) => x;");
        Assert.Equal(new[] { "aws-encryption-removed-cache-options", "kms-key-resolver-sync" }, RuleIds(hits));
        Assert.Equal(2, hits.Count);
    }
    [Fact]
    public void LineWithCrossMark_IsExempt()
    {
        var code = "// \u274C WRONG\nvar a = Order.CreatePk(id); // \u274C removed\nvar b = Order.CreatePk(id);";
        var hit = Assert.Single(Scan(code));
        Assert.Equal(4, hit.Line);
    }
    [Fact]
    public void CrossMarkInsideAMultiLineMatch_IsExempt() =>
        Assert.Empty(Scan("[DynamoDbEntity]  // \u274C remove this\n[DynamoDbTable(\"Orders\")]\npublic partial class Order { }"));
    [Fact]
    public void SkipFence_IsExempt()
    {
        Assert.Empty(Scan("var a = Order.CreatePk(id);", fenceFlags: "skip"));
        var withComment = BannedPatternCheck.Scan(FenceExtractor.Extract("docs/x.md", "<!-- docs-test: skip -->\n```csharp\nvar a = Order.CreatePk(id);\n```\n"), Rules);
        Assert.Empty(withComment);
    }
    [Fact]
    public void DocumentationChangelog_IsExempt() =>
        Assert.Empty(Scan("var a = Order.CreatePk(id);", file: "docs/DOCUMENTATION_CHANGELOG.md"));
    [Fact]
    public void ProseOutsideFences_IsNotScanned()
    {
        var blocks = FenceExtractor.Extract("docs/x.md", "Do not call `Order.CreatePk(id)` or use [GlobalSecondaryIndex].\n\n```csharp\nvar a = 1;\n```\n");
        Assert.Empty(BannedPatternCheck.Scan(blocks, Rules));
    }
    [Fact]
    public void HitLine_IsTheMarkdownLine()
    {
        var blocks = FenceExtractor.Extract("docs/x.md", "# T\n\ntext\n\n```csharp\nvar a = 1;\nvar b = Order.CreatePk(id);\n```\n");
        var hit = Assert.Single(BannedPatternCheck.Scan(blocks, Rules));
        Assert.Equal(7, hit.Line);
        Assert.Equal("var b = Order.CreatePk(id);", hit.MatchedLine);
    }
    [Fact]
    public void Key_DoesNotDependOnLineNumber()
    {
        var a = Scan("var b = Order.CreatePk(id);").Single();
        var blocks = FenceExtractor.Extract("docs/x.md", "# A new heading\n\n\n```csharp\n\nvar b = Order.CreatePk(id);\n```\n");
        var b = Assert.Single(BannedPatternCheck.Scan(blocks, Rules));
        Assert.NotEqual(a.Line, b.Line);
        Assert.Equal(a.Key, b.Key);
    }
    [Fact]
    public void ReferenceSteeringDocument_HasNoHits()
    {
        var path = Path.Combine(RepoRoot, ".kiro", "steering", "fluentdynamodb.md");
        var blocks = FenceExtractor.ExtractFiles(RepoRoot, new[] { path });
        Assert.NotEmpty(blocks);
        Assert.Empty(BannedPatternCheck.Scan(blocks, Rules));
    }
    [Fact]
    public void EveryRule_HasEvidenceAndAUsableRegex()
    {
        foreach (var r in Rules)
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Evidence), r.Id);
            Assert.False(string.IsNullOrWhiteSpace(r.Replacement), r.Id);
            Assert.False(string.IsNullOrWhiteSpace(r.Description), r.Id);
        }
        foreach (var required in new[]
        {
            "get-builder-execute-async", "keys-build-pk-sk", "keys-composite-key", "global-secondary-index-attribute", "local-secondary-index-attribute",
            "entity-attribute-with-table-attribute", "manual-idynamodbentity", "manual-create-pk-sk", "builder-use-consistent-read", "with-consistent-read",
        })
            Assert.Contains(Rules, r => r.Id == required);
    }
    // ---- command and ratchet ----
    string Write(string name, string content)
    {
        var full = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }
    BannedRequest Request(IEnumerable<string> files, bool update = false) => new()
    {
        Root = _dir,
        Paths = files.Select(f => Path.Combine(_dir, f)).ToList(),
        RulesPath = BannedPatternCheck.DefaultRulesPath(RepoRoot),
        AllowlistPath = Path.Combine(_dir, "banned-allow.json"),
        ResultsPath = Path.Combine(_dir, "banned-results.json"),
        UpdateAllowlist = update,
    };
    (int Exit, string Output) Run(BannedRequest req)
    {
        var output = new StringWriter();
        return (BannedCommand.Run(req, output), output.ToString());
    }
    const string Bad = "```csharp\nvar a = Order.CreatePk(id);\n```\n";
    [Fact]
    public void Command_ListsHitsPerRule_AndFailsWithAnEmptyAllowlist()
    {
        Write("a.md", "# A\n\n" + Bad);
        var (exit, output) = Run(Request(new[] { "a.md" }));
        Assert.Equal(1, exit);
        Assert.Contains("manual-create-pk-sk: 1 hit(s)", output);
        Assert.Contains("keys-composite-key: 0 hit(s)", output);
        Assert.Contains("NEW a.md:4", output);
    }
    [Fact]
    public void Command_KnownHitPasses_NewHitFails_FixedHitIsStale()
    {
        Write("a.md", Bad);
        Assert.Equal(0, Run(Request(new[] { "a.md" }, update: true)).Exit);
        Assert.Equal(0, Run(Request(new[] { "a.md" })).Exit);
        Write("a.md", "intro\n\n" + Bad + "\n```csharp\nvar k = Order.Keys.Key(a, b);\n```\n");
        var (exit, output) = Run(Request(new[] { "a.md" }));
        Assert.Equal(1, exit);
        Assert.Contains("keys-composite-key", output);
        Write("a.md", "```csharp\nvar a = Order.Keys.Pk(id);\n```\n");
        var (exit2, output2) = Run(Request(new[] { "a.md" }));
        Assert.Equal(0, exit2);
        Assert.Contains("1 stale", output2);
    }
    [Fact]
    public void Command_HitsInTheReferenceDocument_AreNeverAllowlisted()
    {
        var rel = Path.Combine(".kiro", "steering", "fluentdynamodb.md");
        Write(rel, Bad);
        Assert.Equal(1, Run(Request(new[] { rel }, update: true)).Exit);
        Assert.False(File.Exists(Path.Combine(_dir, "banned-allow.json")));
        Assert.Equal(1, Run(Request(new[] { rel })).Exit);
    }
}
