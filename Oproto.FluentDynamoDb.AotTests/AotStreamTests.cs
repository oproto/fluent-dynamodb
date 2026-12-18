using System.Globalization;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// Reads a Lambda stream image through the generated stream mapper in the native binary (GitHub issue #292 and #310):
/// the scalar, list, set, discriminator and encrypted forms.
/// </summary>
public static class AotStreamTests
{
    public static int Run()
    {
        Console.WriteLine("Running AotStreamTests...");
        try
        {
            RunImage();
            Console.WriteLine("  ✓ scalar, list, set and discriminator properties read from a Lambda stream image");
            RunEncrypted();
            Console.WriteLine("  ✓ encrypted properties are decrypted by FromDynamoDbStreamAsync");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  ✗ stream conversion failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static void RunImage()
    {
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "ITEM#1" },
            ["cnt"] = new() { N = "-5" },
            ["wide"] = new() { N = "18446744073709551615" },
            ["price"] = new() { N = "1234567.891" },
            ["stamp"] = new() { S = "2024-12-28T14:30:45.1234567" },
            ["zoned"] = new() { S = "2024-12-28T14:30:45.1230000+02:00" },
            ["dayval"] = new() { S = "2024-12-28" },
            ["id"] = new() { S = "11111111-2222-3333-4444-555555555555" },
            ["color"] = new() { S = "Blue" },
            ["tags"] = new() { L = new List<DynamoDBEvent.AttributeValue> { new() { S = "a" }, new() { S = "b" } } },
            ["moments"] = new() { L = new List<DynamoDBEvent.AttributeValue> { new() { S = "2024-12-28T14:30:45.0000000Z" } } },
            ["scores"] = new() { NS = new List<string> { "1", "22" } },
        };

        var item = AotStreamItem.FromDynamoDbStream(image)!;
        Check(item.Pk == "ITEM#1", "string key");
        Check(item.Qty == -5 && item.Wide == ulong.MaxValue, "int and ulong");
        Check(item.Price == 1234567.891m, "decimal");
        Check(item.Stamp.Ticks == new DateTime(2024, 12, 28, 14, 30, 45).AddTicks(1234567).Ticks, "DateTime");
        Check(item.Zoned == new DateTimeOffset(2024, 12, 28, 14, 30, 45, 123, TimeSpan.FromHours(2)), "DateTimeOffset");
        Check(item.Dayval == new DateOnly(2024, 12, 28), "DateOnly");
        Check(item.Id == Guid.Parse("11111111-2222-3333-4444-555555555555"), "Guid");
        Check(item.Color == AotStreamColor.Blue, "enum");
        Check(item.Tags.SequenceEqual(new[] { "a", "b" }), "List<string>");
        Check(item.Moments.Count == 1, "List<DateTime>");
        Check(item.Scores.SetEquals(new[] { 1, 22 }), "HashSet<int>");

        var mismatch = false;
        try
        {
            AotStreamItem.FromDynamoDbStream(new Dictionary<string, DynamoDBEvent.AttributeValue> { ["pk"] = new() { S = "OTHER#1" } });
        }
        catch (Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException ex)
        {
            mismatch = ex.ProjectionType == typeof(AotStreamItem);
        }

        Check(mismatch, "the discriminator rejects an item of another entity");
    }

    private static void RunEncrypted()
    {
        var encryptor = new XorEncryptor();
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["secret"] = new() { B = new MemoryStream(XorEncryptor.Xor(System.Text.Encoding.UTF8.GetBytes("hidden"))) },
            ["amount"] = new() { B = new MemoryStream(XorEncryptor.Xor(System.Text.Encoding.UTF8.GetBytes("12.5"))) },
        };

        var secret = AotStreamSecret.FromDynamoDbStreamAsync(image, encryptor).GetAwaiter().GetResult()!;
        Check(secret.Secret == "hidden", "encrypted string");
        Check(secret.Amount == 12.5m, "encrypted decimal");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException(what);
        }
    }

    private sealed class XorEncryptor : IFieldEncryptor
    {
        public static byte[] Xor(byte[] bytes) => bytes.Select(b => (byte)(b ^ 0x5A)).ToArray();

        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Xor(plaintext));

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Xor(ciphertext));
    }
}
