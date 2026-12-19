using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The update path of the specification (5.5): W5 (<c>Update(...).Set(x => new M { Ssn = ... })</c> keeps the index of every bound
/// index of the source), W7 (the same in a transaction) and the contract of the source that stays as it was (<c>null</c> stores
/// NULL, <c>Remove()</c> removes, <c>NoUpdate()</c> skips). The stored index text of each case is the specification's vector for
/// the same input; the source is still stored encrypted.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexUpdatePathTests : BlindIndexUpdateTestBase
{
    // ----- W5: assigning a value to the source -----

    [Theory]
    [InlineData("V01")]
    [InlineData("V02")]
    [InlineData("V03")]
    [InlineData("V19")]
    [InlineData("V23")]
    public async Task W5_AssigningTheSource_SetsTheSourceAndTheIndex_ForEachTenant(string vector)
    {
        UseTenantOf(vector);
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Input(vector) }).UpdateAsync();

        OneUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored(vector)}>");
        var values = Updates[0].ExpressionAttributeValues.Values;
        Decrypt(values.Single(v => v.B != null)).Should().Be(Input(vector), "the source is still stored encrypted and decrypts");
        values.Where(v => v.S != null).Select(v => v.S).Should().Equal(Stored(vector));
    }

    [Theory]
    [InlineData("V08", "BiDigits")]
    [InlineData("V04", "BiBits64")]
    [InlineData("V05", "BiBits20")]
    [InlineData("V06", "BiBits13")]
    [InlineData("V16", "BiKeyVersion2")]
    public async Task W5_AssigningTheSource_WritesTheVectorValue_ForEachNormalizerTruncationAndKeyVersion(string vector, string entity)
    {
        UseTenantOf(vector);
        var options = Options();
        switch (entity)
        {
            case "BiDigits":
                await new BiDigitsTable(Client, "t", options).BiDigits.Update("p1").Set(x => new BiDigitUpdateModel { Ssn = Input(vector) }).UpdateAsync();
                break;
            case "BiBits64":
                await new BiBits64Table(Client, "t", options).BiBits64s.Update("p1").Set(x => new BiBits64UpdateModel { Ssn = Input(vector) }).UpdateAsync();
                break;
            case "BiBits20":
                await new BiBits20Table(Client, "t", options).BiBits20s.Update("p1").Set(x => new BiBits20UpdateModel { Ssn = Input(vector) }).UpdateAsync();
                break;
            case "BiBits13":
                await new BiBits13Table(Client, "t", options).BiBits13s.Update("p1").Set(x => new BiBits13UpdateModel { Ssn = Input(vector) }).UpdateAsync();
                break;
            default:
                await new BiKeyVersion2Table(Client, "t", options).BiKeyVersion2s.Update("p1").Set(x => new BiKeyVersion2UpdateModel { Ssn = Input(vector) }).UpdateAsync();
                break;
        }

        OneUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored(vector)}>");
    }

    [Fact]
    public async Task W5_TheFourTypeArgumentSetOverload_EncryptsTheSourceAndStoresTheHash_NeverThePlaintext()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1");

        builder.Set<UpdateItemRequestBuilder<BiPlain>, BiPlain, BiPlainUpdateExpressions, BiPlainUpdateModel>(
            x => new BiPlainUpdateModel { Ssn = Ssn });
        await builder.UpdateAsync();

        OneUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored("V01")}>");
        Updates[0].ExpressionAttributeValues.Values.Where(v => v.S != null).Select(v => v.S).Should().Equal(Stored("V01"));
        Decrypt(Updates[0].ExpressionAttributeValues.Values.Single(v => v.B != null)).Should().Be(Ssn);
    }

    [Fact]
    public async Task W5_TheIndexOfAnEmailSource_UsesItsLabelAndNormalizer_V10()
    {
        var table = new BiEmailTable(Client, "t", Options());

        await table.BiEmails.Update("p1").Set(x => new BiEmailUpdateModel { Email = Input("V10") }).UpdateAsync();

        OneUpdate().Should().Be($"SET email = <B>, email_idx = <S:{Stored("V10")}>");
    }

    [Fact]
    public async Task W5_AssigningTheSourceAndOtherProperties_KeepsTheOtherAssignmentsAsTheyWere()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Label = "new", Ssn = Ssn }).UpdateAsync();

        OneUpdate().Should().Be($"SET label = <S:new>, ssn = <B>, ssn_idx = <S:{Stored("V01")}>");
    }

    [Fact]
    public async Task W5_AnUpdateThatDoesNotMentionTheSource_LeavesTheIndexAlone_AndCallsNoHasher()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var table = new BiPlainTable(Client, "t", Options(recorder));

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Label = "only" }).UpdateAsync();

        OneUpdate().Should().Be("SET label = <S:only>");
        recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task W5_TheIndexValueComesFromTheCapturedValueAtExecution_OneHasherCallPerIndex()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var table = new BiPlainTable(Client, "t", Options(recorder));
        var captured = Ssn;

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = captured }).UpdateAsync();

        recorder.Calls.Should().ContainSingle();
        recorder.Calls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", Ssn));
        recorder.Calls[0].KeyVersion.Should().Be(1);
    }

    // ----- null, empty after normalization, Remove, NoUpdate -----

    [Fact]
    public async Task W5_AssigningNull_StoresNullInTheSource_AndRemovesOnlyTheIndexAttribute_WithoutAHasherCall()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var table = new BiPlainTable(Client, "t", Options(recorder));

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = null }).UpdateAsync();

        OneUpdate().Should().Be("SET ssn = <NULL> REMOVE ssn_idx");
        recorder.Calls.Should().BeEmpty();
        Encryptor.EncryptedFields.Should().BeEmpty("a NULL needs no encryption");
    }

    [Fact]
    public async Task W5_AValueThatIsEmptyAfterNormalization_SetsTheSource_AndRemovesTheIndexAttribute_V20()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var table = new BiDigitsTable(Client, "t", Options(recorder));

        await table.BiDigits.Update("p1").Set(x => new BiDigitUpdateModel { Ssn = Input("V20") }).UpdateAsync();

        OneUpdate().Should().Be("SET ssn = <B> REMOVE ssn_idx");
        recorder.Calls.Should().BeEmpty("a value with no index needs no hasher (vector V20)");
    }

    [Fact]
    public async Task W5_AnEmptyString_SetsTheSourceAsItDoesToday_AndRemovesTheIndexAttribute()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = "" }).UpdateAsync();

        OneUpdate().Should().Be("SET ssn = <S:> REMOVE ssn_idx", "an empty string has no index (vector V18) and the source keeps its documented behavior");
    }

    [Fact]
    public async Task W5_Remove_RemovesTheSourceAndTheIndexAttribute()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();

        OneUpdate().Should().Be("REMOVE ssn, ssn_idx");
    }

    [Fact]
    public async Task W5_NoUpdate_TouchesNeitherTheSourceNorTheIndexAttribute()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var table = new BiPlainTable(Client, "t", Options(recorder));

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Label = "kept", Ssn = x.Ssn.NoUpdate() }).UpdateAsync();

        OneUpdate().Should().Be("SET label = <S:kept>");
        recorder.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task W5_AConditionalAssignment_FollowsTheBranchThatIsTaken(bool update)
    {
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Label = "l", Ssn = update ? Ssn : x.Ssn.NoUpdate() }).UpdateAsync();

        OneUpdate().Should().Be(update
            ? $"SET label = <S:l>, ssn = <B>, ssn_idx = <S:{Stored("V01")}>"
            : "SET label = <S:l>");
    }

    [Fact]
    public async Task W5_AConditionalNull_StoresNullAndRemovesTheIndexAttribute()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var clear = true;

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = clear ? null : Ssn }).UpdateAsync();

        OneUpdate().Should().Be("SET ssn = <NULL> REMOVE ssn_idx");
    }

    // ----- a rotation window: every index of the source -----

    [Fact]
    public async Task W5_Rotation_AssigningTheSource_SetsBothIndexes_EachWithItsProviderKeyVersionAndNormalizer()
    {
        var defaultHasher = new RecordingBlindIndexHasher(LocalWith(1));
        var localHasher = new RecordingBlindIndexHasher(LocalWith(2));
        var table = new BiRotationTable(Client, "t", RotationOptions(defaultHasher, localHasher));

        await table.BiRotations.Update("p1").Set(x => new BiRotationUpdateModel { Ssn = Ssn }).UpdateAsync();

        var second = await BlindIndexAlgorithm.ComputeStoredValueAsync(LocalWith(2), null, "ssn_idx2", BlindIndexNormalization.DigitsOnly, 64, 2, Ssn);
        OneUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored("V01")}>, ssn_idx2 = <S:{second}>");
        defaultHasher.Calls.Should().ContainSingle().Which.KeyVersion.Should().Be(1);
        localHasher.Calls.Should().ContainSingle().Which.KeyVersion.Should().Be(2);
        localHasher.Calls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "ssn_idx2", "123456789"));
    }

    [Fact]
    public async Task W5_Rotation_Null_RemovesBothIndexes_AndRemove_RemovesTheSourceAndBoth()
    {
        var table = new BiRotationTable(Client, "t", RotationOptions());

        await table.BiRotations.Update("p1").Set(x => new BiRotationUpdateModel { Ssn = null }).UpdateAsync();
        await table.BiRotations.Update("p1").Set(x => new BiRotationUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();
        await table.BiRotations.Update("p1").Set(x => new BiRotationUpdateModel { Ssn = x.Ssn.NoUpdate(), Label = "k" }).UpdateAsync();

        Updates.Select(Render).Should().Equal(
            "SET ssn = <NULL> REMOVE ssn_idx, ssn_idx2",
            "REMOVE ssn, ssn_idx, ssn_idx2",
            "SET label = <S:k>");
    }

    [Fact]
    public async Task W5_Rotation_AValueThatOneNormalizerEmpties_RemovesOnlyThatIndex()
    {
        var table = new BiRotationTable(Client, "t", RotationOptions());

        await table.BiRotations.Update("p1").Set(x => new BiRotationUpdateModel { Ssn = "n/a" }).UpdateAsync();

        OneUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{await BlindIndexAlgorithm.ComputeStoredValueAsync(LocalWith(1), null, "ssn_idx", BlindIndexNormalization.None, 256, 1, "n/a")}> REMOVE ssn_idx2");
    }

    [Fact]
    public async Task W5_ThreeIndexesOfOneSource_AreAllSet_AndAllRemoved()
    {
        var options = Options(ThreeVersions());
        var table = new BiThreeTable(Client, "t", options);
        var text = "  123-45-6789 ";
        var hasher = options.GetBlindIndexHasher(null)!;

        await table.BiThrees.Update("p1").Set(x => new BiThreeUpdateModel { Ssn = text }).UpdateAsync();
        await table.BiThrees.Update("p1").Set(x => new BiThreeUpdateModel { Ssn = null }).UpdateAsync();
        await table.BiThrees.Update("p1").Set(x => new BiThreeUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();

        var t1 = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, text);
        var t2 = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx2", BlindIndexNormalization.DigitsOnly, 256, 2, text);
        var t3 = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx3", BlindIndexNormalization.Trim, 128, 3, text);
        Updates.Select(Render).Should().Equal(
            $"SET ssn = <B>, ssn_idx = <S:{t1}>, ssn_idx2 = <S:{t2}>, ssn_idx3 = <S:{t3}>",
            "SET ssn = <NULL> REMOVE ssn_idx, ssn_idx2, ssn_idx3",
            "REMOVE ssn, ssn_idx, ssn_idx2, ssn_idx3");
    }

    // ----- the tenant context -----

    [Fact]
    public async Task W5_ATenantContextChange_ChangesTheTagOfTheNextUpdate()
    {
        var table = new BiPlainTable(Client, "t", Options());

        UseTenantOf("V02");
        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).UpdateAsync();
        UseTenantOf("V03");
        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).UpdateAsync();
        DynamoDbOperationContext.EncryptionContextId = null;
        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).UpdateAsync();

        Updates.Select(Render).Should().Equal(
            $"SET ssn = <B>, ssn_idx = <S:{Stored("V02")}>",
            $"SET ssn = <B>, ssn_idx = <S:{Stored("V03")}>",
            $"SET ssn = <B>, ssn_idx = <S:{Stored("V01")}>");
    }

    [Fact]
    public async Task W5_TheTenantIsReadWhenTheUpdateRuns_NotWhenTheLambdaIsWritten()
    {
        var table = new BiPlainTable(Client, "t", Options());
        UseTenantOf("V02");
        var builder = table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn });

        UseTenantOf("V03");
        await builder.UpdateAsync();

        OneUpdate().Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored("V03")}>");
    }

    [Fact]
    public async Task W5_ABuilderThatRunsTwice_HashesAgainWithTheTenantOfThatMoment()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var table = new BiPlainTable(Client, "t", Options(recorder));
        var builder = table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn });

        UseTenantOf("V02");
        await builder.ToDynamoDbResponseAsync();
        UseTenantOf("V03");
        await builder.ToDynamoDbResponseAsync();

        Updates.Select(Render).Should().Equal(
            $"SET ssn = <B>, ssn_idx = <S:{Stored("V02")}>",
            $"SET ssn = <B>, ssn_idx = <S:{Stored("V03")}>");
        recorder.Calls.Should().HaveCount(2);
        Decrypt(Updates[1].ExpressionAttributeValues.Values.Single(v => v.B != null)).Should().Be(Ssn, "the second run encrypts the plaintext, not the first ciphertext");
    }

    [Fact]
    public async Task W5_TheBuilderKeepsThePlaintextOfTheSourceAndNoTag_AfterTheRun()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn });

        await builder.ToDynamoDbResponseAsync();

        var values = builder.GetAttributeValueHelper().AttributeValues.Values;
        values.Select(v => v.S).Should().Equal(new[] { Ssn, Ssn }, "both parameters of the builder hold the caller's own text");
        values.Should().NotContain(v => v.S == Stored("V01"));
    }

    // ----- failures of the library, before the SDK call -----

    [Fact]
    public async Task W5_NoHasherRegistered_ThrowsBeforeTheSdkCall_AndNamesTheIndexNotTheValue()
    {
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor);
        var table = new BiPlainTable(Client, "t", options);

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<InvalidOperationException>();
        caught.Message.Should().Contain("ssn_idx").And.NotContain(Ssn);
        Updates.Should().BeEmpty();
    }

    [Fact]
    public async Task W5_NoHasherIsNeeded_WhenTheSourceIsNullOrRemoved()
    {
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor);
        var table = new BiPlainTable(Client, "t", options);

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = null }).UpdateAsync();
        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();

        Updates.Should().HaveCount(2);
    }

    [Fact]
    public async Task W5_AnUnregisteredProvider_AndAnUnknownKeyVersion_FailBeforeTheSdkCall()
    {
        var provider = new BiProviderTable(Client, "t", Options());
        var version = new BiUnknownVersionTable(Client, "t", Options());

        var first = await Capture(() => provider.BiProviders.Update("p1").Set(x => new BiProviderUpdateModel { Ssn = Ssn }).ToDynamoDbResponseAsync());
        var second = await Capture(() => version.BiUnknownVersions.Update("p1").Set(x => new BiUnknownVersionUpdateModel { Ssn = Ssn }).ToDynamoDbResponseAsync());

        first.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("unregistered").And.NotContain(Ssn);
        second.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("9").And.NotContain(Ssn);
        Updates.Should().BeEmpty();
    }

    [Fact]
    public async Task W5_ASourceWithoutAnEncryptor_KeepsTheExistingEncryptionError()
    {
        var options = new FluentDynamoDbOptions().WithBlindIndex(LocalWith(1));
        var table = new BiPlainTable(Client, "t", options);

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("Field encryption is required");
        Updates.Should().BeEmpty();
    }

    // ----- the other forms of update stay as they were -----

    [Fact]
    public async Task W8_AManualExpression_IsSentAsTheCallerWroteIt_WithNoIndexAttribute()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var table = new BiPlainTable(Client, "t", Options(recorder));

        await table.BiPlains.Update("p1").Set("SET #l = {0}", "manual").WithAttribute("#l", "label").UpdateAsync();

        OneUpdate().Should().Be("SET label = <S:manual>");
        recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEntityWithoutABlindIndex_IsUpdatedAsBefore_WithItsOwnIndexNamedAttribute()
    {
        var table = new BiControlTable(Client, "t", Options());

        await table.BiControls.Update("p1").Set(x => new BiControlUpdateModel { Ssn = Ssn, SsnIndex = "caller" }).UpdateAsync();

        OneUpdate().Should().Be("SET ssn = <B>, ssn_idx = <S:caller>");
    }

    // ----- the metadata object -----

    [Fact]
    public void ParameterMetadata_HasTheHashFlag_OffByDefault()
    {
        var parameter = new Oproto.FluentDynamoDb.Expressions.ParameterMetadata();

        parameter.RequiresBlindIndexHash.Should().BeFalse();
        parameter.BlindIndex.Should().BeNull();
    }

    // ----- W7: the same rules in a transaction -----

    [Fact]
    public async Task W7_TransactionUpdate_SetsTheSourceAndTheIndex()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await DynamoDbTransactions.Write.Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn })).ExecuteAsync();

        var update = Transactions.Should().ContainSingle().Which.TransactItems.Single().Update;
        Render(update.UpdateExpression, update.ExpressionAttributeNames, update.ExpressionAttributeValues)
            .Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored("V01")}>");
        Decrypt(update.ExpressionAttributeValues.Values.Single(v => v.B != null)).Should().Be(Ssn);
    }

    [Fact]
    public async Task W7_TransactionUpdate_NullRemoveAndNoUpdate()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await DynamoDbTransactions.Write
            .Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = null }))
            .Add(table.BiPlains.Update("p2").Set(x => new BiPlainUpdateModel { Ssn = x.Ssn.Remove() }))
            .Add(table.BiPlains.Update("p3").Set(x => new BiPlainUpdateModel { Label = "k", Ssn = x.Ssn.NoUpdate() }))
            .ExecuteAsync();

        Transactions.Single().TransactItems
            .Select(i => Render(i.Update.UpdateExpression, i.Update.ExpressionAttributeNames, i.Update.ExpressionAttributeValues))
            .Should().Equal("SET ssn = <NULL> REMOVE ssn_idx", "REMOVE ssn, ssn_idx", "SET label = <S:k>");
    }

    [Fact]
    public async Task W7_TransactionUpdate_OfARotationWindow_UsesEachProviderAndTheTenantOfTheExecution()
    {
        var table = new BiRotationTable(Client, "t", RotationOptions());
        var builder = DynamoDbTransactions.Write.Add(table.BiRotations.Update("p1").Set(x => new BiRotationUpdateModel { Ssn = Ssn }));

        UseTenantOf("V02");
        await builder.ExecuteAsync();

        var update = Transactions.Single().TransactItems.Single().Update;
        var rendered = Render(update.UpdateExpression, update.ExpressionAttributeNames, update.ExpressionAttributeValues);
        rendered.Should().Contain($"ssn_idx = <S:{Stored("V02")}>").And.Contain("ssn_idx2 = <S:");
        rendered.Should().NotContain(Ssn);
    }

    [Fact]
    public async Task W7_ATransactionThatRunsTwice_HashesAndEncryptsThePlaintextEachTime()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var builder = DynamoDbTransactions.Write.Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }));
        var renders = new List<string>();
        var decrypted = new List<string>();

        foreach (var vector in new[] { "V02", "V03" })
        {
            UseTenantOf(vector);
            await builder.ExecuteAsync();
            // the request object is the same list of items on each run, so each run is read when it is done
            var update = Transactions.Last().TransactItems.Single().Update;
            renders.Add(Render(update.UpdateExpression, update.ExpressionAttributeNames, update.ExpressionAttributeValues));
            decrypted.Add(Decrypt(update.ExpressionAttributeValues.Values.Single(v => v.B != null)));
        }

        renders[0].Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored("V02")}>");
        renders[1].Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored("V03")}>");
        decrypted.Should().Equal(Ssn, Ssn);
    }

    // ----- a builder or transaction that runs again, whether or not the value has an index text (review B-1) -----
    [Fact]
    public async Task ABuilderThatRunsTwice_WithAValueThatHasNoIndexText_EncryptsTheCallersTextEachTime()
    {
        // "n/a" has no digit, so the DigitsOnly index of BiDigit is removed and no hash parameter exists
        var table = new BiDigitsTable(Client, "t", Options());
        var builder = table.BiDigits.Update("p1").Set(x => new BiDigitUpdateModel { Ssn = "n/a" });
        var decrypted = new List<string>();
        for (var run = 0; run < 3; run++)
        {
            await builder.ToDynamoDbResponseAsync();
            var sent = Updates.Last();
            Render(sent).Should().Be("SET ssn = <B> REMOVE ssn_idx");
            decrypted.Add(Decrypt(sent.ExpressionAttributeValues.Values.Single(v => v.B != null)));
        }
        decrypted.Should().Equal("n/a", "n/a", "n/a");
    }
    [Fact]
    public async Task ATransactionThatRunsTwice_WithAValueThatHasNoIndexText_EncryptsTheCallersTextEachTime()
    {
        var table = new BiDigitsTable(Client, "t", Options());
        var builder = DynamoDbTransactions.Write.Add(table.BiDigits.Update("p1").Set(x => new BiDigitUpdateModel { Ssn = "n/a" }));
        var decrypted = new List<string>();
        for (var run = 0; run < 3; run++)
        {
            await builder.ExecuteAsync();
            var update = Transactions.Last().TransactItems.Single().Update;
            Render(update.UpdateExpression, update.ExpressionAttributeNames, update.ExpressionAttributeValues)
                .Should().Be("SET ssn = <B> REMOVE ssn_idx");
            decrypted.Add(Decrypt(update.ExpressionAttributeValues.Values.Single(v => v.B != null)));
        }
        decrypted.Should().Equal("n/a", "n/a", "n/a");
    }
    [Fact]
    public async Task ABuilderThatRunsTwice_WithAValueThatHasAnIndexText_KeepsTheCallersText()
    {
        var table = new BiDigitsTable(Client, "t", Options());
        var withText = table.BiDigits.Update("p1").Set(x => new BiDigitUpdateModel { Ssn = Ssn });
        var decrypted = new List<string>();
        for (var run = 0; run < 2; run++)
        {
            await withText.ToDynamoDbResponseAsync();
            decrypted.Add(Decrypt(Updates.Last().ExpressionAttributeValues.Values.Single(v => v.B != null)));
        }
        decrypted.Should().Equal(Ssn, Ssn);
    }
    [Fact]
    public async Task W7_ATransactionWithAPutAndAnUpdateOfTheSameEntity_WritesTheIndexInBoth()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await DynamoDbTransactions.Write
            .Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }))
            .Add(table.BiPlains.Update("p2").Set(x => new BiPlainUpdateModel { Ssn = Ssn }))
            .ExecuteAsync();

        var items = Transactions.Single().TransactItems;
        items[0].Put.Item["ssn_idx"].S.Should().Be(Stored("V01"));
        Render(items[1].Update.UpdateExpression, items[1].Update.ExpressionAttributeNames, items[1].Update.ExpressionAttributeValues)
            .Should().Be($"SET ssn = <B>, ssn_idx = <S:{Stored("V01")}>");
    }
}
