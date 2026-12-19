using System.Collections.Generic;
using Amazon.DynamoDBv2.Model;
using Xunit;
namespace ConsumerApp;
/// <summary>
/// Regression test for GitHub issue #293. The real proof is that this project compiles: it has no global usings and no
/// implicit usings, and <see cref="TypedKeysItem"/> in Samples.cs has a Guid partition key, a DateTimeOffset sort key
/// and a keys-only index. The test also runs the record.
/// </summary>
[Trait("Category", "Unit")]
public class KeysOnlyBaseKeyTypeTests
{
    [Fact]
    public void KeysOnlyRecord_OfATableWithTypedKeys_ReturnsTheKeyText_UnderGermanCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        try
        {
            var item = TypedKeysItem.ToDynamoDb(new TypedKeysItem
            {
                Pk = new System.Guid("0f8fad5b-d9cb-469f-a165-70867728950e"),
                // 23:15:05 at +05:30 is 17:45:05 UTC
                Sk = new System.DateTimeOffset(2024, 12, 25, 23, 15, 5, 123, System.TimeSpan.FromHours(5.5)),
                Day = new System.DateTime(2024, 12, 25),
            });
            var keys = TypedKeysTable.ByDayKeysProjection.FromDynamoDb(item);
            Assert.Equal(new System.Guid("0f8fad5b-d9cb-469f-a165-70867728950e"), keys.Pk);
            Assert.Equal("0f8fad5b-d9cb-469f-a165-70867728950e", keys.GetPartitionKey());
            Assert.Equal("2024-12-25T17:45:05.123Z", keys.GetSortKey());
            Assert.Equal("0f8fad5b-d9cb-469f-a165-70867728950e", TypedKeysTable.ByDayKeysProjection.GetPartitionKey(item));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
