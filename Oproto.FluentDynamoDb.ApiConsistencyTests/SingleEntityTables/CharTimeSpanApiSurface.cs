using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

public class CharTimeSpanApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task AllCharAndTimeSpanPatterns_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        CharTimeSpanTable table = new CharTimeSpanTable(client, "charTimeSpan", options: null);
        var span = TimeSpan.FromMinutes(5);

        // === Get and Put with a char partition key and a TimeSpan sort key ===
        var item = await table.CharTimeSpanEntitys.Get('a', span).GetItemAsync();
        await table.CharTimeSpanEntitys.Put(new CharTimeSpanEntity { Kind = 'a', At = span, C = 'z', Ts = span }).PutAsync();

        // === Query: TimeSpan sort-key ranges, char and TimeSpan filters ===
        var results = await table.CharTimeSpanEntitys.Query(x => x.Kind == 'a' && x.At > span).ToListAsync();
        results = await table.CharTimeSpanEntitys.Query(x => x.Kind == 'a' && x.At.Between(TimeSpan.Zero, span)).ToListAsync();
        results = await table.CharTimeSpanEntitys.Query(x => x.Kind == 'a')
            .WithFilter(x => x.C == 'z' && x.Ts <= span)
            .ToListAsync();
        results = await table.CharTimeSpanEntitys.Query(x => x.Kind == 'a')
            .WithFilter(x => x.CN == 'y' || x.TsN > span)
            .ToListAsync();

        // === Update ===
        await table.CharTimeSpanEntitys.Update('a', span)
            .Set(x => new CharTimeSpanEntityUpdateModel
            {
                C = 'q',
                CN = null,
                Ts = x.Ts + span,
                TsN = TimeSpan.FromDays(1),
                CList = new List<char> { 'a', 'b' },
                TsList = new List<TimeSpan> { span },
            })
            .Where(x => x.C == 'z')
            .UpdateAsync();
    }
}
