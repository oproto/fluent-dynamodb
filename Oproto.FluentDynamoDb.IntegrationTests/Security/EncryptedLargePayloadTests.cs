using System.Text;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;

namespace Oproto.FluentDynamoDb.IntegrationTests.Security;

/// <summary>
/// Tests of the mock field encryptor with large payloads: round trip, context validation and data integrity.
/// These tests do not use blob storage.
/// </summary>
[Collection("DynamoDB Local")]
public class EncryptedLargePayloadTests : IntegrationTestBase
{
    public EncryptedLargePayloadTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task EncryptedLargePayload_EncryptsAndDecrypts()
    {
        // Arrange
        var encryptor = new MockFieldEncryptor();
        var largeData = new byte[500 * 1024]; // 500KB - exceeds DynamoDB item limit
        Random.Shared.NextBytes(largeData);

        // Act - Encrypt the data first
        var encrypted = await encryptor.EncryptAsync(
            largeData,
            "large_document",
            new FieldEncryptionContext { ContextId = "tenant-123" },
            CancellationToken.None);

        // Assert - Encrypted data is different from plaintext
        encrypted.Should().NotEqual(largeData);
        encrypted.Length.Should().BeGreaterThan(largeData.Length, "encrypted data includes metadata");

        

        // Verify decryption works
        var decrypted = await encryptor.DecryptAsync(
            encrypted,
            "large_document",
            new FieldEncryptionContext { ContextId = "tenant-123" },
            CancellationToken.None);

        decrypted.Should().Equal(largeData);
    }

    [Fact]
    public async Task EncryptedLargePayload_ValidatesContextDuringDecryption()
    {
        // Arrange
        var encryptor = MockFieldEncryptor.CreateWithContextKeys("tenant-a", "tenant-b");
        var data = Encoding.UTF8.GetBytes("sensitive document content");

        // Act - Encrypt for tenant-a
        var encrypted = await encryptor.EncryptAsync(
            data,
            "document",
            new FieldEncryptionContext { ContextId = "tenant-a" },
            CancellationToken.None);

        // Assert - Decryption with wrong context should fail
        var decryptWithWrongContext = async () => await encryptor.DecryptAsync(
            encrypted,
            "document",
            new FieldEncryptionContext { ContextId = "tenant-b" },
            CancellationToken.None);

        await decryptWithWrongContext.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Encryption context mismatch*");
    }


    [Fact]
    public async Task EncryptedLargePayload_RoundTrips()
    {
        // Arrange
        var encryptor = new MockFieldEncryptor();
        var payloadSize = 350 * 1024; // 350KB
        var largeData = new byte[payloadSize + 1024];
        Random.Shared.NextBytes(largeData);

        // Act - Encrypt a large payload
        var encrypted = await encryptor.EncryptAsync(
            largeData,
            "large_field",
            new FieldEncryptionContext 
            { 
                ContextId = "tenant-123",
                EntityId = "entity-456"
            },
            CancellationToken.None);

        // Assert - Encrypted data can be decrypted
        var decrypted = await encryptor.DecryptAsync(
            encrypted,
            "large_field",
            new FieldEncryptionContext { ContextId = "tenant-123" },
            CancellationToken.None);

        decrypted.Should().Equal(largeData);
    }

    [Fact]
    public async Task EncryptedLargePayload_PreservesDataIntegrity()
    {
        // Arrange
        var encryptor = new MockFieldEncryptor();
        var originalData = new byte[100 * 1024]; // 100KB
        Random.Shared.NextBytes(originalData);

        // Act - Encrypt and decrypt multiple times
        var encrypted1 = await encryptor.EncryptAsync(
            originalData,
            "document",
            new FieldEncryptionContext { ContextId = null },
            CancellationToken.None);

        var decrypted1 = await encryptor.DecryptAsync(
            encrypted1,
            "document",
            new FieldEncryptionContext { ContextId = null },
            CancellationToken.None);

        var encrypted2 = await encryptor.EncryptAsync(
            decrypted1,
            "document",
            new FieldEncryptionContext { ContextId = null },
            CancellationToken.None);

        var decrypted2 = await encryptor.DecryptAsync(
            encrypted2,
            "document",
            new FieldEncryptionContext { ContextId = null },
            CancellationToken.None);

        // Assert - Data integrity is preserved
        decrypted1.Should().Equal(originalData);
        decrypted2.Should().Equal(originalData);
    }
}
