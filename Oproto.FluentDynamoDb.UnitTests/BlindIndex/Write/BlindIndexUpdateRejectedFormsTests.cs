using Oproto.FluentDynamoDb.Attributes;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// What an update of a blind index does not accept (specification 5.5, decisions 14, 15 and 32): <c>IfNotExists</c>, arithmetic
/// and collection helpers on the source, an assignment of the index property itself, a typed dynamic-field update that names the
/// index attribute or the source attribute (W26), and a write condition on a blind-indexed property. Every rejection throws
/// <see cref="UnsupportedExpressionException"/>, names the property or the attribute and never a value, and leaves nothing in the
/// builder (names, values and parameter metadata are the same as before the call).
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexUpdateRejectedFormsTests : BlindIndexUpdateTestBase
{
    private const string Marker = LeakChain.Secret;

    private static void AssertNothingLeft(UpdateItemRequestBuilder<BiPlain> builder)
    {
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty("a rejected lambda leaves no value in the builder");
        builder.GetAttributeNameHelper().AttributeNames.Should().BeEmpty("a rejected lambda leaves no name in the builder");
        builder.ToUpdateItemRequest().UpdateExpression.Should().BeNull();
    }

    private static void AssertRejection(Exception caught, string property, params string[] mustContain)
    {
        caught.Should().BeOfType<UnsupportedExpressionException>();
        caught.Message.Should().Contain("blind index").And.Contain(property);
        foreach (var text in mustContain)
        {
            caught.Message.Should().Contain(text);
        }
        LeakChain.AssertNoMarker(caught, null);
    }

    // ----- decision 15: IfNotExists, arithmetic, collection helpers on the source -----

    [Fact]
    public void IfNotExists_OnTheSource_IsRejected_AndNamesTheProperty()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");

        var caught = CaptureSync(() => builder.Set(x => new BiPlainUpdateModel { Ssn = x.Ssn.IfNotExists(Marker) }));

        AssertRejection(caught, "Ssn", "IfNotExists");
        AssertNothingLeft(builder);
    }

    [Fact]
    public void Arithmetic_OnTheSource_IsRejected_AndNamesTheProperty()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");

        var plus = CaptureSync(() => builder.Set(x => new BiPlainUpdateModel { Ssn = x.Ssn + Marker }));
        AssertRejection(plus, "Ssn");
        AssertNothingLeft(builder);

        var minus = CaptureSync(() => builder.Set(x => new BiPlainUpdateModel { Ssn = x.Ssn - Marker }));
        AssertRejection(minus, "Ssn");
        AssertNothingLeft(builder);

        var combined = CaptureSync(() => builder.Set(x => new BiPlainUpdateModel { Ssn = x.Ssn.IfNotExists(Marker) + Marker }));
        AssertRejection(combined, "Ssn");
        AssertNothingLeft(builder);
    }

    [Fact]
    public void ARejectedAssignment_AfterAnAcceptedOne_LeavesNothingOfTheAcceptedOneInTheBuilder()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");

        var caught = CaptureSync(() => builder.Set(x => new BiPlainUpdateModel { Label = Marker, Ssn = x.Ssn.IfNotExists(Marker) }));

        AssertRejection(caught, "Ssn");
        AssertNothingLeft(builder);
    }

    [Fact]
    public void ARejectedLambda_DoesNotDisturbValuesThatTheBuilderAlreadyHeld()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");
        builder.WithAttribute("#x", "label");
        builder.Where("attribute_exists(pk) AND #x = {0}", "kept");
        var valuesBefore = builder.GetAttributeValueHelper().AttributeValues.Keys.OrderBy(k => k).ToList();
        var namesBefore = builder.GetAttributeNameHelper().AttributeNames.Keys.OrderBy(k => k).ToList();

        CaptureSync(() => builder.Set(x => new BiPlainUpdateModel { Label = "x", Ssn = x.Ssn + Marker }));

        builder.GetAttributeValueHelper().AttributeValues.Keys.OrderBy(k => k).Should().Equal(valuesBefore);
        builder.GetAttributeNameHelper().AttributeNames.Keys.OrderBy(k => k).Should().Equal(namesBefore);
    }

    [Fact]
    public void ACollectionHelper_OnTheSource_IsRejected_InTheObjectInitializerAndInTheBareForm()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var list = table.BiPlains.Update("p1");
        var set = table.BiPlains.Update("p1");
        var bare = table.BiPlains.Update("p1");

        var append = CaptureSync(() => list.Set<BiPlain, BiRawListExpressions, BiRawListModel>(x => new BiRawListModel { Ssn = x.Ssn.Append(Marker) }));
        var setAdd = CaptureSync(() => set.Set<BiPlain, BiRawSetExpressions, BiRawSetModel>(x => new BiRawSetModel { Ssn = x.Ssn.Add(Marker) }));
        var bareSetAt = CaptureSync(() => bare.Set<BiPlain, BiRawListExpressions, List<string>>(x => x.Ssn.SetAt(0, Marker)));

        AssertRejection(append, "Ssn");
        AssertRejection(setAdd, "Ssn");
        AssertRejection(bareSetAt, "Ssn");
        AssertNothingLeft(list);
        AssertNothingLeft(set);
        AssertNothingLeft(bare);
    }

    [Fact]
    public void ARejectedForm_OfARotationWindow_NamesTheSourceAndLeavesNothing()
    {
        var table = new BiRotationTable(Client, "t", RotationOptions());
        var builder = table.BiRotations.Update("p1");

        var caught = CaptureSync(() => builder.Set(x => new BiRotationUpdateModel { Label = "x", Ssn = x.Ssn.IfNotExists(Marker) }));

        AssertRejection(caught, "Ssn", "SsnIndex");
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty();
        builder.GetAttributeNameHelper().AttributeNames.Should().BeEmpty();
    }

    [Fact]
    public void AnEntityWithoutABlindIndex_KeepsItsExistingUpdateErrors()
    {
        var table = new BiControlTable(Client, "t", Options());
        var builder = table.BiControls.Update("p1");

        var caught = CaptureSync(() => builder.Set(x => new BiControlUpdateModel { Ssn = x.Ssn.IfNotExists(Marker) }));

        caught.Message.Should().NotContain("blind index", "the entity declares none");
    }

    // ----- the index property is never assigned -----

    [Theory]
    [InlineData("value")]
    [InlineData("null")]
    [InlineData("remove")]
    [InlineData("noupdate")]
    public void AssigningTheIndexProperty_IsRejected_WhateverTheValue(string form)
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");

        var caught = CaptureSync(() =>
        {
            _ = form switch
            {
                "value" => builder.Set<BiPlain, BiRawExpressions, BiRawModel>(x => new BiRawModel { SsnIndex = Marker }),
                "null" => builder.Set<BiPlain, BiRawExpressions, BiRawModel>(x => new BiRawModel { SsnIndex = null }),
                "remove" => builder.Set<BiPlain, BiRawExpressions, BiRawModel>(x => new BiRawModel { SsnIndex = x.SsnIndex.Remove() }),
                _ => builder.Set<BiPlain, BiRawExpressions, BiRawModel>(x => new BiRawModel { Label = "l", SsnIndex = x.SsnIndex.NoUpdate() }),
            };
        });

        AssertRejection(caught, "SsnIndex", "Ssn");
        AssertNothingLeft(builder);
    }

    [Fact]
    public void AssigningTheIndexProperty_OfARotationWindow_NamesThatIndex()
    {
        var table = new BiRotationTable(Client, "t", RotationOptions());
        var builder = table.BiRotations.Update("p1");

        var caught = CaptureSync(() => builder.Set<BiRotation, BiRotationRawExpressions, BiRotationRawModel>(
            x => new BiRotationRawModel { Label = "l", SsnIndex2 = Marker }));

        AssertRejection(caught, "SsnIndex2");
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty();
    }

    [Fact]
    public void AnInvalidSourceText_ThrowsABlindIndexExceptionAtTranslation_AndLeavesNothing()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");
        var lone = "ab\ud800cd";

        var caught = CaptureSync(() => builder.Set(x => new BiPlainUpdateModel { Label = "x", Ssn = lone }));

        caught.Should().BeOfType<Oproto.FluentDynamoDb.Mapping.BlindIndexException>();
        caught.Message.Should().Contain("ssn_idx").And.Contain("not valid Unicode").And.NotContain("ab");
        AssertNothingLeft(builder);
    }

    // ----- W26: typed dynamic-field updates -----

    private static DynamicFieldCollection Collection(params (string Name, string Value)[] fields)
    {
        var collection = new DynamicFieldCollection();
        foreach (var (name, value) in fields)
        {
            collection.SetString(name, value);
        }
        return collection;
    }

    private static void AssertDynamicRejection(Exception caught, string attribute)
    {
        caught.Should().BeOfType<UnsupportedExpressionException>();
        caught.Message.Should().Contain($"'{attribute}'").And.Contain("blind index");
        LeakChain.AssertNoMarker(caught, null);
    }

    [Theory]
    [InlineData("ssn_idx")]
    [InlineData("ssn")]
    public void W26_AnAssignedCollectionWithAKeyOfTheIndexOrTheSource_IsRejected_BeforeAnyValueIsCaptured(string attribute)
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var builder = table.BiDynamics.Update("p1");
        var collection = Collection(("harmless", "a"), (attribute, Marker));

        var caught = CaptureSync(() => builder.Set(x => new BiDynamicUpdateModel { DynamicFields = collection }));

        AssertDynamicRejection(caught, attribute);
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty();
        builder.GetAttributeNameHelper().AttributeNames.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ssn_idx")]
    [InlineData("ssn")]
    public void W26_ARemovedFieldNamedLikeTheIndexOrTheSource_IsRejected(string attribute)
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var builder = table.BiDynamics.Update("p1");
        var loaded = Collection(("harmless", "a"), (attribute, "old"));
        loaded.StartTrackingChanges();
        loaded.Remove(attribute);
        var collection = loaded.ChangesOnly();
        collection.RemovedFields.Should().Contain(attribute);

        var caught = CaptureSync(() => builder.Set(x => new BiDynamicUpdateModel { DynamicFields = collection }));

        AssertDynamicRejection(caught, attribute);
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty();
        builder.GetAttributeNameHelper().AttributeNames.Should().BeEmpty();
    }

    [Fact]
    public void W26_ChangesOnly_ThatHoldsTheIndexAttribute_IsRejected()
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var builder = table.BiDynamics.Update("p1");
        var collection = Collection(("other", "a"));
        collection.StartTrackingChanges();
        collection.SetString("ssn_idx", Marker);
        var changes = collection.ChangesOnly();
        changes.FieldNames.Should().Contain("ssn_idx");

        var caught = CaptureSync(() => builder.Set(x => new BiDynamicUpdateModel { DynamicFields = changes }));

        AssertDynamicRejection(caught, "ssn_idx");
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty();
    }

    [Theory]
    [InlineData("set", "ssn_idx")]
    [InlineData("set", "ssn")]
    [InlineData("remove", "ssn_idx")]
    [InlineData("remove", "ssn")]
    public void W26_SetDynamicFieldAndRemoveDynamicField_OfTheIndexOrTheSource_AreRejected_AfterAnEarlierAssignmentSucceeded(string form, string attribute)
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var builder = table.BiDynamics.Update("p1");

        var caught = CaptureSync(() =>
        {
            _ = form == "set"
                ? builder.Set<BiDynamic, BiDynRawExpressions, BiDynRawModel>(x => new BiDynRawModel { Label = "kept?", First = x.DynamicFields.SetDynamicField(attribute, Marker) })
                : builder.Set<BiDynamic, BiDynRawExpressions, BiDynRawModel>(x => new BiDynRawModel { Label = "kept?", First = x.DynamicFields.RemoveDynamicField(attribute) });
        });

        AssertDynamicRejection(caught, attribute);
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty("the first assignment of the lambda is removed again");
        builder.GetAttributeNameHelper().AttributeNames.Should().BeEmpty();
        builder.ToUpdateItemRequest().UpdateExpression.Should().BeNull();
    }

    [Fact]
    public void W26_ADynamicFieldWithAnotherName_StillWorks_InEveryForm()
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var assigned = table.BiDynamics.Update("p1");
        var set = table.BiDynamics.Update("p1");
        var removed = table.BiDynamics.Update("p1");
        var loaded = Collection(("color", "red"), ("old", "x"));
        loaded.StartTrackingChanges();
        loaded.SetString("color", "red");
        loaded.Remove("old");
        var collection = loaded.ChangesOnly();

        assigned.Set(x => new BiDynamicUpdateModel { DynamicFields = collection });
        set.Set<BiDynamic, BiDynRawExpressions, BiDynRawModel>(x => new BiDynRawModel { First = x.DynamicFields.SetDynamicField("ssn_note", "v") });
        removed.Set<BiDynamic, BiDynRawExpressions, BiDynRawModel>(x => new BiDynRawModel { First = x.DynamicFields.RemoveDynamicField("ssn_idx2") });

        Render(assigned.ToUpdateItemRequest()).Should().Be("SET color = <S:red> REMOVE old");
        Render(set.ToUpdateItemRequest()).Should().Be("SET ssn_note = <S:v>");
        Render(removed.ToUpdateItemRequest()).Should().Be("REMOVE ssn_idx2");
    }

    [Fact]
    public void W26_TheNameIsComparedAsTheAttributeName_NotAsThePropertyName()
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var builder = table.BiDynamics.Update("p1");

        // "SsnIndex" and "Ssn" are property names; only the attribute names ssn_idx and ssn are reserved
        var names = Collection(("SsnIndex", "a"), ("Ssn", "b"));
        builder.Set(x => new BiDynamicUpdateModel { DynamicFields = names });

        Render(builder.ToUpdateItemRequest()).Should().Be("SET SsnIndex = <S:a>, Ssn = <S:b>");
    }

    [Fact]
    public async Task W26_ARejectedUpdate_NeverReachesATransaction_AndAnAcceptedOneDoes()
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var rejected = table.BiDynamics.Update("p1");

        var bad = Collection(("ssn_idx", Marker));
        var good = Collection(("color", "red"));
        var caught = CaptureSync(() => rejected.Set(x => new BiDynamicUpdateModel { DynamicFields = bad }));
        AssertDynamicRejection(caught, "ssn_idx");

        await DynamoDbTransactions.Write
            .Add(table.BiDynamics.Update("p2").Set(x => new BiDynamicUpdateModel { DynamicFields = good }))
            .ExecuteAsync();
        Transactions.Should().ContainSingle();
    }

    [Fact]
    public void W26_AnEntityWithoutABlindIndex_KeepsTodaysBehavior_ADynamicFieldMayNameAnyAttribute()
    {
        var table = new BiDynamicPlainTable(Client, "t", Options());
        var builder = table.BiDynamicPlains.Update("p1");

        var names = Collection(("ssn_idx", "a"), ("ssn", "b"));
        builder.Set(x => new BiDynamicPlainUpdateModel { DynamicFields = names });

        Render(builder.ToUpdateItemRequest()).Should().Be("SET ssn_idx = <S:a>, ssn = <S:b>");
    }

    // ----- decision 14: conditions on a blind-indexed property in a write -----

    [Fact]
    public void AConditionOnTheSource_OfAnUpdate_IsRejected_WithTheBlindIndexSentence_AndNoValue()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");

        var caught = CaptureSync(() => builder.Where(x => x.Ssn == Marker));
        var reversed = CaptureSync(() => builder.Where(x => Marker == x.Ssn));

        AssertRejection(caught, "Ssn", "not supported");
        AssertRejection(reversed, "Ssn", "not supported");
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty();
    }

    [Fact]
    public void AConditionOnTheIndexProperty_OfAnUpdate_IsRejected()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");

        var equal = CaptureSync(() => builder.Where(x => x.SsnIndex == Marker));
        var starts = CaptureSync(() => builder.Where(x => x.SsnIndex!.StartsWith(Marker)));

        AssertRejection(equal, "SsnIndex", "not supported");
        AssertRejection(starts, "SsnIndex", "not supported");
        builder.GetAttributeValueHelper().AttributeValues.Should().BeEmpty();
    }

    [Fact]
    public void AConditionOnABlindIndexedProperty_IsRejectedInEveryWriteBuilder()
    {
        var table = new BiPlainTable(Client, "t", Options());

        var put = CaptureSync(() => table.BiPlains.Put(new BiPlain { Pk = "p1" }).Where(x => x.Ssn == Marker));
        var delete = CaptureSync(() => table.BiPlains.Delete("p1").Where(x => x.SsnIndex == Marker));
        var check = CaptureSync(() => table.BiPlains.ConditionCheck("p1").Where(x => x.Ssn == Marker));
        var combined = CaptureSync(() => table.BiPlains.Update("p1").Where(x => x.Label == "a" && x.SsnIndex == Marker));

        AssertRejection(put, "Ssn", "not supported");
        AssertRejection(delete, "SsnIndex", "not supported");
        AssertRejection(check, "Ssn", "not supported");
        AssertRejection(combined, "SsnIndex", "not supported");
    }

    [Fact]
    public void ExistenceChecks_AndANullComparisonOfTheSource_AreStillAllowed_InAWriteCondition()
    {
        var table = new BiPlainTable(Client, "t", Options());

        var sourceExists = table.BiPlains.Update("p1").Where(x => x.Ssn.AttributeExists());
        var indexMissing = table.BiPlains.Update("p1").Where(x => x.SsnIndex.AttributeNotExists());
        var sourceNull = table.BiPlains.Update("p1").Where(x => x.Ssn == null);
        var plain = table.BiPlains.Update("p1").Where(x => x.Label == "a");

        Render(sourceExists.ToUpdateItemRequest().ConditionExpression, sourceExists.GetAttributeNameHelper().AttributeNames, sourceExists.GetAttributeValueHelper().AttributeValues)
            .Should().Contain("attribute_exists(ssn)");
        Render(indexMissing.ToUpdateItemRequest().ConditionExpression, indexMissing.GetAttributeNameHelper().AttributeNames, indexMissing.GetAttributeValueHelper().AttributeValues)
            .Should().Contain("attribute_not_exists(ssn_idx)");
        sourceNull.ToUpdateItemRequest().ConditionExpression.Should().NotBeNullOrEmpty();
        plain.ToUpdateItemRequest().ConditionExpression.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void AnEntityWithoutABlindIndex_KeepsTheEncryptedPropertyMessage_InAWriteCondition()
    {
        var table = new BiControlTable(Client, "t", Options());

        var caught = CaptureSync(() => table.BiControls.Update("p1").Where(x => x.Ssn == Marker));

        caught.Should().BeOfType<UnsupportedExpressionException>();
        caught.Message.Should().Contain("[Encrypted]").And.NotContain("blind index");
        table.BiControls.Update("p1").Where(x => x.SsnIndex == "plain").ToUpdateItemRequest().ConditionExpression.Should().NotBeNullOrEmpty();
    }
}
