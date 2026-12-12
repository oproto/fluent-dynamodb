using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The path matrix of the specification (5.5) for the write paths that go through the generated mapper: W1 (Put and the
/// table PutAsync), W2 (ToDynamoDbResponseAsync), W3 (transaction put), W4 (batch put) and W13 (a related child). The stored
/// item holds the encrypted source (B) and the index text of the test vectors (S, lowercase hex, no prefix).
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexWritePathMatrixTests : BlindIndexWriteTestBase
{
    // ----- W1: Put(...).PutAsync() and table.Entities.PutAsync(entity) -----

    [Theory]
    [InlineData("V01")]
    [InlineData("V02")]
    [InlineData("V03")]
    [InlineData("V19")]
    [InlineData("V23")]
    public async Task W1_Put_WritesTheVectorValue_ForEachTenant(string vector)
    {
        UseTenantOf(vector);
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Input(vector) }).PutAsync();

        var item = OnePutItem();
        item["ssn"].B.Should().NotBeNull("the source is stored encrypted");
        item["ssn"].S.Should().BeNull();
        AssertIndexed(item, vector);
    }

    [Fact]
    public async Task W1_TableLevelPutAsync_WritesTheIndex()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.PutAsync(new BiPlain { Pk = "p1", Ssn = Ssn });

        AssertIndexed(OnePutItem(), "V01");
    }

    [Theory]
    [InlineData("V08", "BiDigits")]
    [InlineData("V04", "BiBits64")]
    [InlineData("V05", "BiBits20")]
    [InlineData("V06", "BiBits13")]
    [InlineData("V16", "BiKeyVersion2")]
    public async Task W1_Put_WritesTheVectorValue_ForEachNormalizerTruncationAndKeyVersion(string vector, string entity)
    {
        UseTenantOf(vector);
        var input = Input(vector);
        switch (entity)
        {
            case "BiDigits":
                await new BiDigitsTable(Client, "t", Options()).BiDigits.Put(new BiDigit { Pk = "p", Ssn = input }).PutAsync();
                break;
            case "BiBits64":
                await new BiBits64Table(Client, "t", Options()).BiBits64s.Put(new BiBits64 { Pk = "p", Ssn = input }).PutAsync();
                break;
            case "BiBits20":
                await new BiBits20Table(Client, "t", Options()).BiBits20s.Put(new BiBits20 { Pk = "p", Ssn = input }).PutAsync();
                break;
            case "BiBits13":
                await new BiBits13Table(Client, "t", Options()).BiBits13s.Put(new BiBits13 { Pk = "p", Ssn = input }).PutAsync();
                break;
            default:
                await new BiKeyVersion2Table(Client, "t", Options()).BiKeyVersion2s.Put(new BiKeyVersion2 { Pk = "p", Ssn = input }).PutAsync();
                break;
        }

        AssertIndexed(OnePutItem(), vector);
    }

    [Fact]
    public async Task W1_Put_WritesTheEmailAndTheNameIndexes()
    {
        await new BiEmailTable(Client, "t", Options()).BiEmails.Put(new BiEmail { Pk = "p", Email = Input("V10") }).PutAsync();
        AssertIndexed(OnePutItem(), "V10", "email_idx");
        Puts.Clear();

        await new BiTrimTable(Client, "t", Options()).BiTrims.Put(new BiTrim { Pk = "p", Name = Input("V15") }).PutAsync();
        AssertIndexed(OnePutItem(), "V15", "name_idx");
    }

    [Fact]
    public async Task W1_Put_IgnoresAValueThatTheCallerAssignedToTheIndexProperty()
    {
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn, SsnIndex = "caller-value" }).PutAsync();

        AssertIndexed(OnePutItem(), "V01");
    }

    [Fact]
    public async Task W1_Put_OfADynamicFieldNamedLikeTheIndexAttribute_KeepsTheLibraryValue()
    {
        var table = new BiDynamicTable(Client, "t", Options());
        var entity = new BiDynamic { Pk = "p1", Ssn = Ssn };
        entity.DynamicFields.SetString("ssn_idx", "from-a-dynamic-field");

        await table.BiDynamics.Put(entity).PutAsync();

        AssertIndexed(OnePutItem(), "V01");
    }

    [Fact]
    public async Task W1_Put_ThenRead_DecryptsTheSource_AndTheIndexPropertyReadsBackNull()
    {
        var options = Options();
        await new BiPlainTable(Client, "t", options).BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn, SsnIndex = "caller-value" }).PutAsync();

        var read = await BiPlain.FromDynamoDbAsync<BiPlain>(OnePutItem(), null, Encryptor, options, CancellationToken.None);

        read.Ssn.Should().Be(Ssn);
        read.SsnIndex.Should().BeNull("the hash is not the value");
    }

    // ----- null, empty and normalized-empty sources: no index attribute, the hasher is not called -----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task W1_Put_OfANullOrEmptySource_WritesNoIndexAttribute_AndNeverCallsTheHasher(string? ssn)
    {
        var recorder = new RecordingBlindIndexHasher(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));
        var table = new BiPlainTable(Client, "t", Options(recorder));

        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = ssn }).PutAsync();

        OnePutItem().Should().NotContainKey("ssn_idx");
        recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task W1_Put_OfASourceThatIsEmptyAfterNormalization_WritesNoIndexAttribute_AndNeverCallsTheHasher()
    {
        var recorder = new RecordingBlindIndexHasher(new LocalBlindIndexHasher(BlindIndexVectors.MasterKeys()));
        var table = new BiDigitsTable(Client, "t", Options(recorder));

        await table.BiDigits.Put(new BiDigit { Pk = "p1", Ssn = Input("V20") }).PutAsync();

        var item = OnePutItem();
        item.Should().ContainKey("ssn", "the source is written as it is");
        item.Should().NotContainKey("ssn_idx");
        recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task W1_Put_OfANullSource_NeedsNoHasher()
    {
        var table = new BiPlainTable(Client, "t", new FluentDynamoDbOptions().WithEncryption(Encryptor));

        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = null }).PutAsync();

        OnePutItem().Should().NotContainKey("ssn_idx");
    }

    // BI4-001: a value that has no index needs no registered hasher and no key version (specification 7.4 and 7.8, step 4 before step 5)
    [Fact]
    public async Task W1_Put_OfASourceThatIsEmptyAfterNormalization_NeedsNoHasherAtAll()
    {
        var table = new BiDigitsTable(Client, "t", new FluentDynamoDbOptions().WithEncryption(Encryptor));
        await table.BiDigits.Put(new BiDigit { Pk = "p1", Ssn = Input("V20") }).PutAsync();
        var item = OnePutItem();
        item.Should().ContainKey("ssn");
        item.Should().NotContainKey("ssn_idx");
    }
    [Fact]
    public async Task W1_Put_OfAnEmptySource_NeedsNoHasherAtAll()
    {
        var table = new BiPlainTable(Client, "t", new FluentDynamoDbOptions().WithEncryption(Encryptor));
        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = "" }).PutAsync();
        OnePutItem().Should().NotContainKey("ssn_idx");
    }
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task W1_Put_WithNoIndex_NeedsNoRegisteredProviderAndNoKeyVersion(string? ssn)
    {
        // the provider 'unregistered' and the key version 9 are not offered by any registered hasher
        var options = Options();
        await new BiProviderTable(Client, "t", options).BiProviders.Put(new BiProvider { Pk = "p1", Ssn = ssn }).PutAsync();
        await new BiUnknownVersionTable(Client, "t", options).BiUnknownVersions.Put(new BiUnknownVersion { Pk = "p2", Ssn = ssn }).PutAsync();
        Puts.Should().HaveCount(2);
        Puts.Should().OnlyContain(p => !p.Item.ContainsKey("ssn_idx"));
    }
    [Fact]
    public async Task W1_Put_OfASourceWithAnIndex_StillNeedsTheProviderAndTheKeyVersion()
    {
        var options = Options();
        var provider = async () => await new BiProviderTable(Client, "t", options).BiProviders.Put(new BiProvider { Pk = "p1", Ssn = Ssn }).PutAsync();
        var version = async () => await new BiUnknownVersionTable(Client, "t", options).BiUnknownVersions.Put(new BiUnknownVersion { Pk = "p2", Ssn = Ssn }).PutAsync();
        await provider.Should().ThrowAsync<Exception>();
        await version.Should().ThrowAsync<Exception>();
        Puts.Should().BeEmpty();
    }
    [Fact]
    public async Task W1_Put_OfAnInvalidUnicodeSource_FailsBeforeTheNormalizerAndBeforeTheHasherIsNeeded()
    {
        // E02: a lone surrogate is an error even when the normalizer would drop it; it is reported before step (5)
        var table = new BiDigitsTable(Client, "t", new FluentDynamoDbOptions().WithEncryption(Encryptor));
        var act = async () => await table.BiDigits.Put(new BiDigit { Pk = "p1", Ssn = "\ud800" }).PutAsync();
        var ex = (await act.Should().ThrowAsync<Exception>()).Which;
        for (Exception? e = ex; e != null; e = e.InnerException)
        {
            e.Should().NotBeOfType<InvalidOperationException>("the value is rejected before a hasher is looked for");
        }
        Puts.Should().BeEmpty();
    }
    // ----- W2 -----

    [Fact]
    public async Task W2_ToDynamoDbResponseAsync_WritesTheIndex()
    {
        UseTenantOf("V02");
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync();

        AssertIndexed(OnePutItem(), "V02");
    }

    // ----- W3: transaction put, W4: batch put -----

    [Theory]
    [InlineData("V01")]
    [InlineData("V02")]
    public async Task W3_TransactionPut_CarriesBothAttributesInOneRequest(string vector)
    {
        UseTenantOf(vector);
        var table = new BiPlainTable(Client, "t", Options());

        await DynamoDbTransactions.Write.Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync();

        var item = OneTransactionItem();
        item["ssn"].B.Should().NotBeNull();
        AssertIndexed(item, vector);
    }

    [Theory]
    [InlineData("V01")]
    [InlineData("V03")]
    public async Task W4_BatchPut_CarriesBothAttributesInOneRequest(string vector)
    {
        UseTenantOf(vector);
        var table = new BiPlainTable(Client, "t", Options());

        await DynamoDbBatch.Write.Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync();

        var item = OneBatchItem();
        item["ssn"].B.Should().NotBeNull();
        AssertIndexed(item, vector);
    }

    [Fact]
    public async Task W3_W4_TheDeferredResolverReadsTheAmbientTenantAtExecuteTime()
    {
        var table = new BiPlainTable(Client, "t", Options());
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        var transaction = DynamoDbTransactions.Write.Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }));
        var batch = DynamoDbBatch.Write.Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }));
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";

        await transaction.ExecuteAsync();
        await batch.ExecuteAsync();

        AssertIndexed(OneTransactionItem(), "V03");
        AssertIndexed(OneBatchItem(), "V03");
    }

    [Fact]
    public async Task TenantChange_GivesADifferentStoredText_AndAWhiteSpaceTenantEqualsNone()
    {
        var table = new BiPlainTable(Client, "t", Options());

        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync();
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync();
        UseTenantOf("V23");
        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync();
        DynamoDbOperationContext.EncryptionContextId = null;
        await table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync();

        Puts.Select(p => p.Item["ssn_idx"].S).Should().Equal(Stored("V02"), Stored("V03"), Stored("V01"), Stored("V01"));
    }

    // ----- rotation window: several indexes of one source -----

    [Fact]
    public async Task Rotation_WritesBothIndexes_EachWithItsOwnProviderAndKeyVersion_OneHashPerIndex()
    {
        var defaultHasher = new RecordingBlindIndexHasher(LocalWith(1));
        var localHasher = new RecordingBlindIndexHasher(LocalWith(2));
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor).WithBlindIndex(defaultHasher).WithBlindIndex("local", localHasher);
        var table = new BiRotationTable(Client, "t", options);

        await table.BiRotations.Put(new BiRotation { Pk = "p1", Ssn = Ssn }).PutAsync();

        var item = OnePutItem();
        AssertIndexed(item, "V01");
        var expectedSecond = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            LocalWith(2), null, "ssn_idx2", BlindIndexNormalization.DigitsOnly, 64, 2, Ssn);
        item["ssn_idx2"].S.Should().Be(expectedSecond).And.HaveLength(16);
        defaultHasher.Calls.Should().ContainSingle().Which.KeyVersion.Should().Be(1);
        localHasher.Calls.Should().ContainSingle().Which.KeyVersion.Should().Be(2);
        defaultHasher.Calls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", Ssn));
        localHasher.Calls[0].Message.Should().Equal(BlindIndexAlgorithm.BuildMessage(null, "ssn_idx2", "123456789"));
    }

    [Fact]
    public async Task Rotation_WithANormalizedEmptySource_WritesOnlyTheIndexThatHasAValue()
    {
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor)
            .WithBlindIndex(LocalWith(1)).WithBlindIndex("local", LocalWith(2));
        var table = new BiRotationTable(Client, "t", options);

        await table.BiRotations.Put(new BiRotation { Pk = "p1", Ssn = "n/a" }).PutAsync();

        var item = OnePutItem();
        item.Should().ContainKey("ssn_idx", "the first index does not normalize");
        item.Should().NotContainKey("ssn_idx2", "DigitsOnly of 'n/a' is empty");
    }

    [Fact]
    public async Task Rotation_WithANullSource_WritesNoIndex()
    {
        var recorder = new RecordingBlindIndexHasher(LocalWith(1));
        var options = new FluentDynamoDbOptions().WithEncryption(Encryptor).WithBlindIndex(recorder).WithBlindIndex("local", LocalWith(2));
        var table = new BiRotationTable(Client, "t", options);

        await table.BiRotations.Put(new BiRotation { Pk = "p1", Ssn = null }).PutAsync();

        OnePutItem().Keys.Should().NotContain(new[] { "ssn_idx", "ssn_idx2" });
        recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task ThreeIndexesOfOneSource_AreAllWritten_ByEveryPath()
    {
        var keys = new Dictionary<int, byte[]> { [1] = BlindIndexVectors.MasterKey(1), [2] = BlindIndexVectors.MasterKey(2), [3] = BlindIndexVectors.MasterKey(2) };
        var options = Options(new LocalBlindIndexHasher(keys));
        var table = new BiThreeTable(Client, "t", options);
        var text = "  123-45-6789 ";

        await table.BiThrees.Put(new BiThree { Pk = "p1", Ssn = text }).PutAsync();
        await DynamoDbTransactions.Write.Add(table.BiThrees.Put(new BiThree { Pk = "p1", Ssn = text })).ExecuteAsync();
        await DynamoDbBatch.Write.Add(table.BiThrees.Put(new BiThree { Pk = "p1", Ssn = text })).ExecuteAsync();

        var items = new[] { OnePutItem(), OneTransactionItem(), OneBatchItem() };
        var hasher = options.GetBlindIndexHasher(null)!;
        var expected1 = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, text);
        var expected2 = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx2", BlindIndexNormalization.DigitsOnly, 256, 2, text);
        var expected3 = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx3", BlindIndexNormalization.Trim, 128, 3, text);
        new[] { expected1, expected2, expected3 }.Distinct().Should().HaveCount(3);
        foreach (var item in items)
        {
            item["ssn_idx"].S.Should().Be(expected1);
            item["ssn_idx2"].S.Should().Be(expected2);
            item["ssn_idx3"].S.Should().Be(expected3).And.HaveLength(32);
        }
    }

    // ----- W13: related child entities -----

    [Fact]
    public async Task W13_AChildPut_WritesItsOwnIndex_AndAParentPutWritesNoChildren()
    {
        var table = new BiCompositeTable(Client, "t", Options());
        var parent = new BiParent
        {
            Pk = BiParent.Keys.Pk("c1"),
            Sk = BiParent.Keys.Sk("c1"),
            Ssn = Ssn,
            Notes = { new BiChild { Pk = BiChild.Keys.Pk("c1"), Sk = "CUSTOMER#c1#NOTE#n1", Ssn = Ssn } },
        };

        await table.BiParents.Put(parent).PutAsync();
        AssertIndexed(OnePutItem(), "V01");
        Puts.Should().ContainSingle("a parent put does not write its children");
        Puts.Clear();

        await table.BiChilds.Put(parent.Notes[0]).PutAsync();
        AssertIndexed(OnePutItem(), "V01");
    }

    [Fact]
    public async Task W13_AChildReadsItsIndexPropertyAsNull()
    {
        var options = Options();
        var table = new BiCompositeTable(Client, "t", options);
        await table.BiChilds.Put(new BiChild { Pk = BiChild.Keys.Pk("c1"), Sk = "CUSTOMER#c1#NOTE#n1", Ssn = Ssn }).PutAsync();

        var read = await BiChild.FromDynamoDbAsync<BiChild>(OnePutItem(), null, Encryptor, options, CancellationToken.None);

        read.Ssn.Should().Be(Ssn);
        read.SsnIndex.Should().BeNull();
    }

    // ----- generated members -----

    [Fact]
    public void TheEntityImplementsIBlindIndexSource_AndGivesTheUnNormalizedSourceText()
    {
        var entity = new BiRotation { Pk = "p", Ssn = " 123-45-6789 " };

        ((IBlindIndexSource)entity).GetBlindIndexSourceText("ssn_idx").Should().Be(" 123-45-6789 ");
        ((IBlindIndexSource)entity).GetBlindIndexSourceText("ssn_idx2").Should().Be(" 123-45-6789 ");
        ((IBlindIndexSource)new BiRotation()).GetBlindIndexSourceText("ssn_idx").Should().BeNull();
        FluentActions.Invoking(() => ((IBlindIndexSource)entity).GetBlindIndexSourceText("other"))
            .Should().Throw<ArgumentException>().Which.Message.Should().NotContain("123");
    }

    [Fact]
    public void AnEntityWithoutABlindIndex_DoesNotImplementIBlindIndexSource()
    {
        (new BiControl() is IBlindIndexSource).Should().BeFalse();
    }

    [Fact]
    public void TheMetadata_CarriesTheDeclarationOfTheIndexAndTheReverseLinkOfTheSource()
    {
        var properties = BiRotation.GetEntityMetadata().Properties.ToDictionary(p => p.PropertyName);

        var second = properties["SsnIndex2"].BlindIndex!;
        second.Label.Should().Be("ssn_idx2");
        second.SourcePropertyName.Should().Be("Ssn");
        second.KeyVersion.Should().Be(2);
        second.ProviderName.Should().Be("local");
        second.Normalization.Should().Be(BlindIndexNormalization.DigitsOnly);
        second.Bits.Should().Be(64);
        properties["SsnIndex"].BlindIndex!.ProviderName.Should().BeNull();
        properties["SsnIndex"].BlindIndex!.Bits.Should().Be(256);
        properties["Ssn"].BoundBlindIndexes!.Select(i => i.Label).Should().Equal("ssn_idx", "ssn_idx2");
        properties["Ssn"].BlindIndex.Should().BeNull();
        properties["Pk"].BoundBlindIndexes.Should().BeNull();
    }

    [Fact]
    public void TheIndexPropertyIsSensitive_InTheMetadataAndInTheSecurityMetadata()
    {
        BiRotation.GetEntityMetadata().Properties.Single(p => p.PropertyName == "SsnIndex").IsSensitive.Should().BeTrue();
        BiRotationSecurityMetadata.IsSensitiveField("ssn_idx").Should().BeTrue();
        BiRotationSecurityMetadata.IsSensitiveField("ssn_idx2").Should().BeTrue();
        BiRotationSecurityMetadata.IsSensitiveField("pk").Should().BeFalse();
    }

    [Fact]
    public void TheUpdateModelsHaveNoIndexProperty()
    {
        typeof(BiRotationUpdateModel).GetProperty("SsnIndex").Should().BeNull();
        typeof(BiRotationUpdateModel).GetProperty("SsnIndex2").Should().BeNull();
        typeof(BiRotationUpdateModel).GetProperty("Ssn").Should().NotBeNull();
        typeof(BiRotationUpdateExpressions).GetProperty("SsnIndex").Should().BeNull();
    }

    [Fact]
    public void TheSyncMapperStillThrowsNotSupported()
    {
        FluentActions.Invoking(() => BiPlain.ToDynamoDb(new BiPlain { Pk = "p", Ssn = Ssn }))
            .Should().Throw<NotSupportedException>();
    }

    [Fact]
    public async Task TheHydratorIsRegistered_AndSerializesLikeToDynamoDbAsync()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var hydrator = table.GetOptions()!.HydratorRegistry!.GetHydrator<BiPlain>();
        hydrator.Should().NotBeNull();

        var item = await hydrator!.SerializeAsync(new BiPlain { Pk = "p1", Ssn = Ssn }, null, table.GetOptions()!);

        AssertIndexed(item, "V01");
    }
}
