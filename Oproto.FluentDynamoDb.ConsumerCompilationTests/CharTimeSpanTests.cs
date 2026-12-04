using System.Collections.Generic;
using Amazon.DynamoDBv2.Model;
using Xunit;

namespace ConsumerApp;

/// <summary>
/// Regression tests for GitHub issue #285. The real proof is that this project compiles: it has no global
/// usings and no implicit usings, and <see cref="TimingItem"/> in Samples.cs has char, TimeSpan, their nullable
/// forms, lists and a keys-only index with a TimeSpan sort key. These tests also run the code.
/// </summary>
[Trait("Category", "Unit")]
public class CharTimeSpanTests
{
    private static readonly System.Globalization.CultureInfo German = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

    [Fact]
    public void Entity_RoundTripsCharAndTimeSpan_UnderGermanCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = German;
        try
        {
            var negative = -(System.TimeSpan.FromDays(2) + System.TimeSpan.FromTicks(7));
            var entity = new TimingItem
            {
                Pk = "p",
                Sk = "s",
                C = '\0',
                CN = ' ',
                Ts = System.TimeSpan.MaxValue,
                TsN = System.TimeSpan.MinValue,
                CList = new List<char> { 'a', 'ä' },
                TsList = new List<System.TimeSpan> { System.TimeSpan.FromTicks(1), negative },
            };

            var item = TimingItem.ToDynamoDb(entity);
            var loaded = TimingItem.FromDynamoDb<TimingItem>(item);

            Assert.Equal("\0", item["c"].S);
            Assert.Equal(" ", item["cN"].S);
            Assert.Equal("9223372036854775807", item["ts"].N);
            Assert.Equal("-9223372036854775808", item["tsN"].N);
            Assert.Equal('\0', loaded.C);
            Assert.Equal(' ', loaded.CN);
            Assert.Equal(System.TimeSpan.MaxValue, loaded.Ts);
            Assert.Equal(System.TimeSpan.MinValue, loaded.TsN);
            Assert.Equal(new[] { 'a', 'ä' }, loaded.CList);
            Assert.Equal(new[] { System.TimeSpan.FromTicks(1), negative }, loaded.TsList);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Entity_NullNullables_AreOmittedAndReadBackAsNull()
    {
        var item = TimingItem.ToDynamoDb(new TimingItem { Pk = "p", C = 'x' });
        var loaded = TimingItem.FromDynamoDb<TimingItem>(item);

        Assert.False(item.ContainsKey("cN"));
        Assert.False(item.ContainsKey("tsN"));
        Assert.Null(loaded.CN);
        Assert.Null(loaded.TsN);
    }

    [Fact]
    public void Projection_MapsCharAndTimeSpan()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["c"] = new AttributeValue { S = "q" },
            ["ts"] = new AttributeValue { N = "600000000" },
            ["cList"] = new AttributeValue { L = new List<AttributeValue> { new AttributeValue { S = "a" }, new AttributeValue { S = "b" } } },
        };

        var view = TimingView.FromDynamoDb(item);

        Assert.Equal('q', view.C);
        Assert.Equal(System.TimeSpan.FromMinutes(1), view.Ts);
        Assert.Null(view.TsN);
        Assert.Equal(new[] { 'a', 'b' }, view.CList);
    }

    [Fact]
    public void KeysOnlyRecord_MapsATimeSpanSortKey()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["grp"] = new AttributeValue { S = "g" },
            ["len"] = new AttributeValue { N = "-36000000000" },
            ["pk"] = new AttributeValue { S = "p" },
            ["sk"] = new AttributeValue { S = "s" },
        };

        var keys = TimingTable.ByGroupKeysProjection.FromDynamoDb(item);

        Assert.Equal("g", keys.Group);
        Assert.Equal(-System.TimeSpan.FromHours(1), keys.Length);
    }
}
