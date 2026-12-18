using Xunit;
namespace ConsumerApp;

/// <summary>
/// GitHub issue #330, PR 4. The real proof is that this project compiles with <see cref="StrictDateTimeItem"/> (the generated code of
/// a <c>Strict</c> entity needs no using of its own). These tests also run it.
/// </summary>
[Trait("Category", "Unit")]
public class StrictDateTimeTests
{
    private static readonly System.DateTime Utc = new System.DateTime(2025, 3, 4, 9, 30, 0, System.DateTimeKind.Utc);

    private static StrictDateTimeItem Valid() => new StrictDateTimeItem
    {
        Pk = "p",
        Day = Utc,
        CreatedAt = Utc,
        UpdatedAt = new System.DateTime(2025, 3, 4, 9, 30, 0, System.DateTimeKind.Local),
        Opens = new System.DateTime(2025, 3, 4, 9, 30, 0),
        Birth = Utc,
        Dates = new System.Collections.Generic.List<System.DateTime> { Utc },
        Inner = new StrictDateTimeInner { Moment = Utc },
    };

    [Fact]
    public void AValueWithTheDeclaredKind_IsWritten()
    {
        var item = StrictDateTimeItem.ToDynamoDb(Valid());
        Assert.Equal("2025-03-04T09:30:00.0000000Z", item["created"].S);
        Assert.Equal("2025-03-04T09:30:00.0000000Z", item["dates"].L[0].S);
        Assert.Equal("2025-03-04T09:30:00.0000000Z", item["nested_value"].M["moment"].S);
    }

    [Fact]
    public void AValueWithAnotherKind_IsRejected_WithAMessageThatNamesThePropertyAndHoldsNoValue()
    {
        var entity = Valid();
        entity.CreatedAt = new System.DateTime(1987, 6, 5, 4, 3, 2, System.DateTimeKind.Local);
        var ex = Assert.Throws<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>(() => StrictDateTimeItem.ToDynamoDb(entity));
        Assert.Equal("CreatedAt", ex.PropertyName);
        Assert.DoesNotContain("1987", ex.Message);

        entity = Valid();
        entity.Birth = new System.DateTime(1987, 6, 5, 4, 3, 2, System.DateTimeKind.Unspecified);
        ex = Assert.Throws<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>(() => StrictDateTimeItem.ToDynamoDb(entity));
        Assert.DoesNotContain("1987", ex.Message + ex.ToString());
    }

    [Fact]
    public void ATypedKey_IsChecked()
    {
        Assert.Throws<System.ArgumentException>(() =>
            new StrictDateTimeTable(null!, "t").StrictDateTimeItems.Get("p", new System.DateTime(2025, 3, 4, 9, 30, 0, System.DateTimeKind.Local)));
    }

    [Fact]
    public void ATimeToLiveValue_RejectsUnspecified()
    {
        var future = new System.DateTime(2030, 3, 4, 9, 30, 0);
        Assert.Throws<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>(() =>
            StrictDateTimeExpiringItem.ToDynamoDb(new StrictDateTimeExpiringItem { Pk = "p", Expires = future }));
        var ok = StrictDateTimeExpiringItem.ToDynamoDb(new StrictDateTimeExpiringItem { Pk = "p", Expires = System.DateTime.SpecifyKind(future, System.DateTimeKind.Utc) });
        Assert.Equal("1898847000", ok["expires"].N);
    }
    // GitHub issue #330, PR 6: the key components of a Strict entity (the generated key code needs no using either)
    [Fact]
    public void AKeyComponent_IsCheckedByTheKeyBuilderTheMapperAndTheTypedGet()
    {
        var local = new System.DateTime(2025, 3, 4, 9, 30, 0, System.DateTimeKind.Local);
        Assert.Equal("2025-03-04T09:30:00.000Z#m", StrictDateTimeKeyedItem.Keys.Pk(Utc, "m"));
        var ex = Assert.Throws<System.ArgumentException>(() => StrictDateTimeKeyedItem.Keys.Pk(local, "m"));
        Assert.Equal("day", ex.ParamName);
        Assert.Throws<System.ArgumentException>(() =>
            new StrictDateTimeKeyedTable(null!, "t").StrictDateTimeKeyedItems.Get(local, "m", local, "z"));
        var mapping = Assert.Throws<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>(() =>
            StrictDateTimeKeyedItem.ToDynamoDb(new StrictDateTimeKeyedItem { Day = local, Marker = "m", Stamp = local, Zone = "z" }));
        Assert.Equal("Day", mapping.PropertyName);
        var item = StrictDateTimeKeyedItem.ToDynamoDb(new StrictDateTimeKeyedItem { Day = Utc, Marker = "m", Stamp = local, Zone = "z" });
        Assert.Equal("2025-03-04T09:30:00.000Z#m", item["pk"].S);
    }
}
