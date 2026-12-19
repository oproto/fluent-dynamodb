using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// The expression table of the specification (5.6): <c>x.Ssn == value</c> and <c>x.SsnIndex == value</c> become an equality on
/// the index attribute, in a GSI key condition, a query filter and a scan filter; the shapes that cannot be re-checked or have
/// no meaning on a hash are rejected with a message that holds no value; a source with two bound indexes is ambiguous.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexQueryTranslationTests : BlindIndexQueryTestBase
{
    private const string Marker = "ZQ-marker-ssn/987";
    private BiqTable Table() => new(Client, "t", Options());

    // ----- the mapping -----

    [Fact]
    public async Task QueryFilter_BySource_SendsTheEqualityOnTheIndexAttribute()
    {
        await Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToListAsync();

        var search = Searches.Should().ContainSingle().Subject;
        search.Filter.Should().MatchRegex(@"^#attr\d+ = :p\d+$");
        ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"), "the stored text of the vector is what a Put writes and a search compares");
        search.AttributeNames.Should().NotContain("ssn", "the encrypted attribute is never in the expression");
    }

    [Fact]
    public async Task QueryFilter_ByIndexProperty_SendsTheSameEqualityWithThePlaintextOnTheRight()
    {
        await Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex == Ssn).ToListAsync();

        ValueSentFor(Searches.Should().ContainSingle().Subject, "ssn_idx").Should().Be(Stored("V01"));
    }

    [Fact]
    public async Task QueryFilter_WithTheValueOnTheLeft_IsTheSameSearch()
    {
        await Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => Ssn == x.Ssn).ToListAsync();

        ValueSentFor(Searches.Should().ContainSingle().Subject, "ssn_idx").Should().Be(Stored("V01"));
    }

    [Fact]
    public async Task QueryFilter_ANormalizedIndex_HashesTheNormalizedText()
    {
        // V10 of the specification: label email_idx, Email normalization
        var email = Input("V10");
        await Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Email == email).ToListAsync();

        ValueSentFor(Searches.Should().ContainSingle().Subject, "email_idx").Should().Be(Stored("V10"));
    }

    [Fact]
    public async Task GsiKeyCondition_BySource_IsAKeyConditionOfTheNamedIndex()
    {
        await Table().Biqs.Query().UsingIndex("ssn-index").Where(x => x.Ssn == Ssn).ToListAsync();

        var search = Searches.Should().ContainSingle().Subject;
        search.IndexName.Should().Be("ssn-index");
        search.KeyCondition.Should().MatchRegex(@"^#attr\d+ = :p\d+$");
        search.Filter.Should().BeNull();
        ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"));
    }

    [Fact]
    public async Task GsiKeyCondition_ByIndexProperty_IsAKeyConditionOfTheNamedIndex()
    {
        await Table().Biqs.Query().UsingIndex("ssn-index").Where(x => x.SsnIndex == Ssn).ToListAsync();

        var search = Searches.Should().ContainSingle().Subject;
        search.IndexName.Should().Be("ssn-index");
        ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"));
    }

    [Fact]
    public async Task TypedIndexAccessor_BySource_IsAKeyConditionOfThatIndex()
    {
        await Table().SsnIndex.Query<Biq>(x => x.Ssn == Ssn).ToListAsync();

        var search = Searches.Should().ContainSingle().Subject;
        search.IndexName.Should().Be("ssn-index");
        ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"));
    }

    [Fact]
    public async Task KeyCondition_OnTheBaseTable_ThatNamesABlindIndexedProperty_IsNotAKeyCondition()
    {
        // the index attribute is not a key of the base table: the search belongs in a GSI or a filter
        var failure = await Capture(() => Table().Biqs.Query(x => x.Ssn == Ssn).ToListAsync());

        failure.Should().BeOfType<InvalidKeyExpressionException>();
        failure.Message.Should().NotContain(Ssn);
        Searches.Should().BeEmpty();
    }

    [Fact]
    public async Task ScanFilter_BySourceAndByIndexProperty_SendsTheEqualityOnTheIndexAttribute()
    {
        await Table().Biqs.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();
        await Table().Biqs.Scan().WithFilter(x => x.SsnIndex == Ssn).ToListAsync();

        Searches.Should().HaveCount(2);
        Searches.Should().OnlyContain(s => s.Filter != null && s.KeyCondition == null);
        foreach (var search in Searches)
        {
            ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"));
        }
    }

    [Fact]
    public async Task SeveralFilters_EachWithABlindEquality_AreAllSentInOneRequest()
    {
        var email = Input("V10");
        await Table().Biqs.Query(x => x.Pk == "p1")
            .WithFilter(x => x.Ssn == Ssn)
            .WithFilter(x => x.Email == email)
            .ToListAsync();

        var search = Searches.Should().ContainSingle().Subject;
        ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"));
        ValueSentFor(search, "email_idx").Should().Be(Stored("V10"));
    }

    [Fact]
    public async Task OneLambda_WithTwoBlindEqualitiesJoinedByAnd_IsOneRequest()
    {
        var email = Input("V10");
        await Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn && x.Email == email).ToListAsync();

        var search = Searches.Should().ContainSingle().Subject;
        ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"));
        ValueSentFor(search, "email_idx").Should().Be(Stored("V10"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALocalConditionInAnOr_SkipsOrAppliesTheSearch(bool skip)
    {
        await Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => skip || x.Ssn == Ssn).ToListAsync();

        var search = Searches.Should().ContainSingle().Subject;
        if (skip)
        {
            search.Filter.Should().BeNull("a true local condition drops the whole filter, so no search is recorded");
        }
        else
        {
            ValueSentFor(search, "ssn_idx").Should().Be(Stored("V01"));
        }
    }

    [Fact]
    public async Task ASecondRun_OfTheSameTranslation_GivesTheSameRequest()
    {
        var builder = Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn);
        await builder.ToListAsync();
        await builder.ToListAsync();

        Searches.Should().HaveCount(2);
        ValueSentFor(Searches[1], "ssn_idx").Should().Be(ValueSentFor(Searches[0], "ssn_idx"));
        Searches[1].Filter.Should().Be(Searches[0].Filter);
    }

    // ----- unchanged since #317: the checks of the attributes themselves -----

    [Fact]
    public async Task NullAndExistenceChecks_OnTheSource_AreUnchangedAndRecordNoSearch()
    {
        var table = Table();
        await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == null).ToListAsync();
        await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn != null).ToListAsync();
        await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn.AttributeExists()).ToListAsync();
        await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn.AttributeNotExists()).ToListAsync();

        Searches.Should().HaveCount(4, "they are plain requests: no placeholder was recorded, so the builder can build its request");
        Searches.Should().OnlyContain(s => s.AttributeNames.Contains("ssn"), "the check is on the encrypted attribute itself");
    }

    [Fact]
    public async Task ExistenceChecks_OnTheIndexProperty_TestTheIndexAttribute()
    {
        var table = Table();
        await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex.AttributeExists()).ToListAsync();
        await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex.AttributeNotExists()).ToListAsync();
        await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.SsnIndex == null).ToListAsync();

        Searches.Should().HaveCount(3);
        Searches.Should().OnlyContain(s => s.AttributeNames.Contains("ssn_idx"));
    }

    // ----- the rejected shapes: a clear message, no value, nothing left in the builder -----

    public static IEnumerable<object[]> RejectedShapes() => new[]
    {
        "SourceNotEqual", "SourceNegatedEqual", "SourceLessThan", "SourceGreaterOrEqual", "SourceCompareTo", "SourceStartsWith",
        "SourceContains", "SourceBetween", "SourceSize", "SourceLength", "SourceEqualsOtherProperty", "SourceOr", "SourceOrInIndex",
        "IndexNotEqual", "IndexNegatedEqual", "IndexGreaterThan", "IndexStartsWith", "IndexContains", "IndexBetween", "IndexSize",
        "IndexEqualsOtherProperty", "IndexOr", "SourceEqualityUnderNegatedAnd",
    }.Select(name => new object[] { name });

    private static System.Linq.Expressions.Expression<Func<Biq, bool>> Shape(string name, string value) => name switch
    {
        "SourceNotEqual" => x => x.Ssn != value,
        "SourceNegatedEqual" => x => !(x.Ssn == value),
        "SourceLessThan" => x => x.Ssn.CompareTo(value) < 0,
        "SourceGreaterOrEqual" => x => x.Ssn.CompareTo(value) >= 0,
        "SourceCompareTo" => x => string.Compare(x.Ssn, value, StringComparison.Ordinal) > 0,
        "SourceStartsWith" => x => x.Ssn!.StartsWith(value),
        "SourceContains" => x => x.Ssn!.Contains(value),
        "SourceBetween" => x => x.Ssn!.Between(value, value + "9"),
        "SourceSize" => x => x.Ssn.Size() > 3,
        "SourceLength" => x => x.Ssn!.Length == value.Length,
        "SourceEqualsOtherProperty" => x => x.Ssn == x.Label,
        "SourceOr" => x => x.Ssn == value || x.Ssn == value + "x",
        "SourceOrInIndex" => x => x.SsnIndex == value || x.Label == "a",
        "IndexNotEqual" => x => x.SsnIndex != value,
        "IndexNegatedEqual" => x => !(x.SsnIndex == value),
        "IndexGreaterThan" => x => x.SsnIndex.CompareTo(value) > 0,
        "IndexStartsWith" => x => x.SsnIndex!.StartsWith(value),
        "IndexContains" => x => x.SsnIndex!.Contains(value),
        "IndexBetween" => x => x.SsnIndex!.Between(value, value + "9"),
        "IndexSize" => x => x.SsnIndex.Size() > 3,
        "IndexEqualsOtherProperty" => x => x.SsnIndex == x.Label,
        "IndexOr" => x => x.SsnIndex == value || x.SsnIndex == value + "x",
        "SourceEqualityUnderNegatedAnd" => x => !(x.Ssn == value && x.Label == "a"),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(RejectedShapes))]
    public async Task ARejectedShape_Throws_WithoutTheValue_AndLeavesTheBuilderUsable(string shape)
    {
        var builder = Table().Biqs.Query(x => x.Pk == "p1");
        var failure = await Capture(() => { builder.WithFilter(Shape(shape, Marker)); return Task.CompletedTask; });

        failure.Should().BeAssignableTo<ExpressionTranslationException>();
        failure.Message.Should().NotContain(Marker);
        failure.Message.Should().NotContain(Marker.ToLowerInvariant());
        failure.ToString().Should().NotContain(Marker);

        // nothing of the failed lambda is left: the builder still runs, and it sends no search and no filter
        await builder.ToListAsync();
        var search = Searches.Should().ContainSingle().Subject;
        search.Filter.Should().BeNull();
        search.Values.Values.Should().NotContain(v => v != null && v.Contains(Marker));
    }

    [Theory]
    [InlineData("SourceNotEqual")]
    [InlineData("SourceLessThan")]
    [InlineData("IndexNotEqual")]
    [InlineData("IndexStartsWith")]
    [InlineData("SourceOr")]
    [InlineData("IndexOr")]
    [InlineData("SourceEqualityUnderNegatedAnd")]
    public async Task ARejectedShape_NamesThePropertyAndTheEqualityRule(string shape)
    {
        var failure = await Capture(() =>
        {
            Table().Biqs.Query(x => x.Pk == "p1").WithFilter(Shape(shape, Marker));
            return Task.CompletedTask;
        });

        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure.Message.Should().Contain(shape.StartsWith("Source") ? "'Ssn'" : "'SsnIndex'").And.Contain("equality");
    }

    [Fact]
    public async Task AnEncryptedPropertyWithoutABlindIndex_IsStillRejectedAsBefore()
    {
        var table = new BiControlTable(Client, "t", Options());
        var failure = await Capture(() =>
        {
            table.BiControls.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Marker);
            return Task.CompletedTask;
        });

        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure.Message.Should().Contain("[Encrypted]").And.NotContain(Marker);
    }

    [Fact]
    public async Task ASearchValue_ThatIsEmptyAfterNormalization_Throws_AndNothingIsSent()
    {
        // DigitsOnly of "n/a" is empty: there is no index text for it, so there is nothing to search for
        var table = new BiqDualTable(Client, "t", Options());
        var failure = await Capture(() =>
        {
            table.BiqDuals.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == "n/a");
            return Task.CompletedTask;
        });

        failure.Should().BeOfType<BlindIndexException>();
        failure.Message.Should().Contain("ssn_idx").And.Contain("empty after normalization").And.NotContain("n/a");
        Searches.Should().BeEmpty();
    }

    [Fact]
    public async Task ASearchValue_ThatIsNotValidUnicode_Throws_WithoutTheValue()
    {
        var bad = "ab\ud800" + Marker;
        var failure = await Capture(() =>
        {
            Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == bad);
            return Task.CompletedTask;
        });

        failure.Should().BeOfType<BlindIndexException>();
        failure.Message.Should().Contain("ssn_idx").And.NotContain(Marker);
        Searches.Should().BeEmpty();
    }

    // ----- the write builders keep rejecting a condition on a blind-indexed property (decision 14) -----

    [Fact]
    public async Task APutCondition_OnABlindIndexedProperty_IsStillRejected()
    {
        var failure = await Capture(() =>
        {
            Table().Biqs.Put(new Biq { Pk = "p1", Ssn = Ssn }).Where(x => x.Ssn == Marker);
            return Task.CompletedTask;
        });

        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure.Message.Should().Contain("not supported in a write").And.NotContain(Marker);
    }

    // ----- two bound indexes on one source: the caller names one -----

    [Fact]
    public async Task ASourceWithTwoIndexes_IsAmbiguous_InAFilter_AKeyCondition_AndATypedIndexAccessor()
    {
        var table = new BiqRotationTable(Client, "t", Options());
        var cases = new Func<Task>[]
        {
            () => { table.BiqRotations.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Marker); return Task.CompletedTask; },
            () => { table.BiqRotations.Query().UsingIndex("ssn-index-v2").Where(x => x.Ssn == Marker); return Task.CompletedTask; },
            () => { table.SsnIndexV2.Query<BiqRotation>(x => x.Ssn == Marker); return Task.CompletedTask; },
            () => { table.BiqRotations.Scan().WithFilter(x => x.Ssn == Marker); return Task.CompletedTask; },
        };

        foreach (var attempt in cases)
        {
            var failure = await Capture(attempt);
            failure.Should().BeOfType<UnsupportedExpressionException>();
            failure.Message.Should().Contain("'Ssn'").And.Contain("'SsnIndex'").And.Contain("'SsnIndexV2'");
            failure.Message.Should().Contain("Search by an index property");
            failure.Message.Should().NotContain(Marker);
        }
        Searches.Should().BeEmpty();
    }

    [Fact]
    public async Task ASourceWithThreeIndexes_Ambiguity_NamesEveryIndexProperty()
    {
        var table = new BiqThreeTable(Client, "t", Options());
        var failure = await Capture(() =>
        {
            table.BiqThrees.Scan().WithFilter(x => x.Ssn == Marker);
            return Task.CompletedTask;
        });

        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure.Message.Should().Contain("'SsnIndex'").And.Contain("'SsnIndex2'").And.Contain("'SsnIndex3'").And.NotContain(Marker);
    }

    [Fact]
    public async Task EachIndexProperty_OfASourceWithTwoIndexes_IsOneSearchWithItsOwnKeyVersion()
    {
        var table = new BiqRotationTable(Client, "t", Options());
        await table.BiqRotations.Query().UsingIndex("ssn-index").Where(x => x.SsnIndex == Ssn).ToListAsync();
        await table.BiqRotations.Query().UsingIndex("ssn-index-v2").Where(x => x.SsnIndexV2 == Ssn).ToListAsync();

        Searches.Should().HaveCount(2, "one search is one request, whatever the number of declared indexes");
        // DigitsOnly of the SSN is a different text from the SSN itself, so the two indexes hash different messages
        ValueSentFor(Searches[0], "ssn_idx").Should().NotBe(ValueSentFor(Searches[1], "ssn_idx2"));
        ValueSentFor(Searches[1], "ssn_idx2").Should().HaveLength(64).And.MatchRegex("^[0-9a-f]{64}$");
    }

    // ----- the builder state -----

    [Fact]
    public async Task ToQueryRequest_WhileASearchIsPending_Throws_WithoutTheValue()
    {
        var builder = Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Marker);

        var failure = Record.Exception(() => builder.ToQueryRequest());

        failure.Should().BeOfType<InvalidOperationException>();
        failure!.Message.Should().NotContain(Marker);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task ToScanRequest_WhileASearchIsPending_Throws_WithoutTheValue()
    {
        var builder = Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker);

        var failure = Record.Exception(() => builder.ToScanRequest());

        failure.Should().BeOfType<InvalidOperationException>();
        failure!.Message.Should().NotContain(Marker);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task APlainQueryOnAnEntityWithABlindIndex_BuildsItsRequestAsBefore()
    {
        var request = Table().Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Label == "a").ToQueryRequest();

        request.FilterExpression.Should().NotBeNull();
        await Task.CompletedTask;
    }
}
