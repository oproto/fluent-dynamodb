#pragma warning disable CS8629 // the patterns read .Value of a nullable property on purpose
using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

public class NullableBetweenApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task AllNullableBetweenPatterns_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        NullableBetweenTable table = new NullableBetweenTable(client, "nullableBetween", options: null);
        var from = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Utc);

        // === Between on a nullable value type property: DateTime?, int?, decimal? (one BETWEEN) ===
        var results = await table.NullableBetweenEntitys.Query(x => x.Pk == "p")
            .WithFilter(x => x.SeenMaybe.Between(from, to))
            .ToListAsync();
        results = await table.NullableBetweenEntitys.Query(x => x.Pk == "p")
            .WithFilter(x => x.AgeMaybe.Between(18, 65) && x.PriceMaybe.Between(1m, 9.99m))
            .ToListAsync();

        // === The call on a property that is not nullable keeps binding to the same overload ===
        results = await table.NullableBetweenEntitys.Query(x => x.Pk == "p")
            .WithFilter(x => x.Age.Between(18, 65))
            .ToListAsync();

        // === Conditions of the write builders ===
        await table.NullableBetweenEntitys.Put(new NullableBetweenEntity { Pk = "p" }).Where(x => x.AgeMaybe.Between(1, 5)).PutAsync();
    }

    [Fact(Skip = "API Surface Validation")]
    public async Task HasValueAndValueOfNullableProperties_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        NullableBetweenTable table = new NullableBetweenTable(client, "nullableBetween", options: null);
        var from = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // === HasValue is attribute_exists, !HasValue is attribute_not_exists ===
        var results = await table.NullableBetweenEntitys.Query(x => x.Pk == "p")
            .WithFilter(x => x.AgeMaybe.HasValue)
            .ToListAsync();
        results = await table.NullableBetweenEntitys.Query(x => x.Pk == "p")
            .WithFilter(x => !x.AgeMaybe.HasValue || x.PriceMaybe.HasValue == false)
            .ToListAsync();
        results = await table.NullableBetweenEntitys.Query(x => x.Pk == "p", x => x.SeenMaybe.HasValue)
            .ToListAsync();

        // === .Value is the property itself ===
        results = await table.NullableBetweenEntitys.Query(x => x.Pk == "p")
            .WithFilter(x => x.AgeMaybe.HasValue && x.AgeMaybe.Value > 18 && x.SeenMaybe.Value >= from)
            .ToListAsync();

        // === Conditions of the write builders ===
        await table.NullableBetweenEntitys.Put(new NullableBetweenEntity { Pk = "p" }).Where(x => !x.AgeMaybe.HasValue).PutAsync();
        await table.NullableBetweenEntitys.Delete("p").Where(x => x.AgeMaybe.HasValue && x.AgeMaybe.Value < 5).DeleteAsync();
    }
}
