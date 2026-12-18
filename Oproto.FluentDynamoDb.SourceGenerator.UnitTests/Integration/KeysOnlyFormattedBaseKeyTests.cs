// The tests load the generated assembly and call it through reflection.
#pragma warning disable IL2077, IL2080
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration.KeysOnlyFormattedKeyTests;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Review finding on issue #293: the static <c>GetPartitionKey(item)</c> of a keys-only record reads a base table
/// partition key that has <c>DynamoDbAttribute.Format</c> from its formatted text, as the entity mapper does, and returns
/// the canonical key text of the value. Before the fix it read the attribute without the format (a formatted number from
/// <c>N</c>, a custom date format without <c>ParseExact</c>).
/// </summary>
[Trait("Category", "Unit")]
public class KeysOnlyFormattedBaseKeyTests
{
    private const string Attr = KeysOnlyFormattedKeyTests.Attributes;
    private const string KeysOnlyType = KeysOnlyFormattedKeyTests.KeysOnly;

    /// <summary>The formatted types that a partition key can have (a nullable key part is error DYNDB132, issue #329).</summary>
    public static TheoryData<string> FormattedTypes() => new(Cases.Keys.Where(k => !k.EndsWith("?")));

    [Theory]
    [MemberData(nameof(FormattedTypes))]
    public void FormattedBasePartitionKey_IsReadByTheStaticGetPartitionKeyLikeTheEntityMapperReadsIt(string type)
    {
        var c = Cases[type];
        var table = Build(BasePartitionKeySource(c));
        var entity = table.NewEntity();
        table.Set(entity, "Pk", c.Value);
        table.Set(entity, "Group", "g1");
        foreach (var culture in Cultures)
        {
            using var _ = new CultureScope(culture);
            var item = table.ToDynamoDb(entity);
            var entityRead = table.EntityFromDynamoDb(item);
            table.Get(entityRead, "Pk").Should().Be(c.Value, $"the entity mapper reads the formatted key ({culture})");
            var record = table.FromDynamoDb(item);
            table.Get(record, "Pk").Should().Be(c.Value, culture);
            table.InstancePartitionKey(record).Should().Be(c.KeyText, culture);
            table.StaticPartitionKey(item).Should().Be(c.KeyText, culture);
        }
    }

    private static string BasePartitionKeySource(FormatCase c) => $@"using System;
namespace MyApp
{{
    [{Attr}.DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [{Attr}.PartitionKey]
        [{Attr}.DynamoDbAttribute(""pk"", Format = ""{c.Format}"")]
        public {c.Type} Pk {{ get; set; }}
        [{Attr}.GsiPartitionKey(""key-index"", Name = ""KeyIndex"", ProjectionType = {KeysOnlyType})]
        [{Attr}.DynamoDbAttribute(""grp"")]
        public string Group {{ get; set; }} = """";
    }}
}}";
}
