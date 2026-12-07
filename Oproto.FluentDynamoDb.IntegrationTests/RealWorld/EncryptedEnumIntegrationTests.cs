using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// An <c>[Encrypted]</c> enum and nullable enum compile and round-trip (GitHub issue #314 lists them as supported
/// shapes). The enum is encrypted as its member name. Runs against DynamoDB Local with an in-memory encryptor.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "Encryption")]
public class EncryptedEnumIntegrationTests : IntegrationTestBase
{
    private MockFieldEncryptor _encryptor = null!;
    private EncryptedEnumE2eTable _table = null!;
    public EncryptedEnumIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await EncryptedEnumE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _encryptor = new MockFieldEncryptor();
        _table = new EncryptedEnumE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(_encryptor));
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    [Theory]
    [InlineData(EncryptedShade.Red)]
    [InlineData(EncryptedShade.Blue)]
    public async Task EncryptedEnum_RoundTrips_AsItsName(EncryptedShade shade)
    {
        await _table.EncryptedEnumE2eItems.Put(new EncryptedEnumE2eItem { Pk = "e", Shade = shade, ShadeOptional = shade }).PutAsync();

        var raw = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "e" } })).Item;
        raw["shade"].B.Should().NotBeNull("the stored attribute is ciphertext");
        raw["shade"].S.Should().BeNull();
        System.Text.Encoding.UTF8.GetString(_encryptor.EncryptCalls.First(c => c.FieldName == "Shade").Plaintext).Should().Be(shade.ToString());
        var read = await _table.EncryptedEnumE2eItems.Get("e").GetItemAsync();
        read!.Shade.Should().Be(shade);
        read.ShadeOptional.Should().Be(shade);
    }
    [Fact]
    public async Task EncryptedNullableEnum_Null_IsNotWritten_AndReadsAsNull()
    {
        await _table.EncryptedEnumE2eItems.Put(new EncryptedEnumE2eItem { Pk = "n", Shade = EncryptedShade.Green, ShadeOptional = null }).PutAsync();

        var raw = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "n" } })).Item;
        raw.Should().NotContainKey("shade_opt");
        var read = await _table.EncryptedEnumE2eItems.Get("n").GetItemAsync();
        read!.Shade.Should().Be(EncryptedShade.Green);
        read.ShadeOptional.Should().BeNull();
    }
}
