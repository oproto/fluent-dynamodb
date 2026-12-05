using System.Linq.Expressions;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// Maps one item through the generated async mapper of a projection with an encrypted and a blob property,
/// in the native binary (projection stage 3a). Checks that the static virtual interface member, the generated
/// override and the blob and decrypt paths survive AOT compilation and trimming.
/// </summary>
public static class AotProjectionTests
{
    public static int Run()
    {
        Console.WriteLine("Running AotProjectionTests...");
        try
        {
            RunAsync().GetAwaiter().GetResult();
            Console.WriteLine("  ✓ Projection with encrypted and blob properties maps through FromDynamoDbAsync");
            RunLambdaMetadata();
            Console.WriteLine("  ✓ Lambda key condition on a projection validates against its generated metadata");
            RunEncryptedExpressions();
            Console.WriteLine("  ✓ A comparison with an [Encrypted] property is rejected, an existence check is not (#251)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  ✗ Projection async mapping failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static async Task RunAsync()
    {
        var encryptor = new ReversingEncryptor();
        var blobs = new FixedBlobProvider(new byte[] { 1, 2, 3 });
        var options = new FluentDynamoDbOptions().WithEncryption(encryptor).WithBlobStorage(blobs);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["label"] = new AttributeValue { S = "l1" },
            ["secret"] = new AttributeValue { B = new MemoryStream(new byte[] { (byte)'t', (byte)'e', (byte)'r', (byte)'c', (byte)'e', (byte)'s' }) },
            ["doc"] = new AttributeValue { S = "k1" },
        };

        // Reached through the interface, as the Query executor calls it
        var summary = await MapAsync<AotIoSummary>(item, options);

        Check(summary.Label == "l1", "label");
        Check(summary.Secret == "secret", "decrypted secret");
        Check(summary.Document is { IsLoaded: true } && summary.Document.Value.SequenceEqual(new byte[] { 1, 2, 3 }), "eager blob");

        // A projection without I/O properties uses the static virtual default over the sync mapper
        var plain = await MapAsync<AotIoPlainSummary>(item, options);
        Check(plain.Label == "l1", "default async mapper");
    }

    // Stage 5 (#259): the translator validates a lambda on a projection against the generated metadata of the
    // projection (key flags and supported operations of the source entity).
    private static void RunLambdaMetadata()
    {
        var context = new ExpressionContext(
            new AttributeValueInternal(),
            new AttributeNameInternal(),
            AotIoPlainSummary.GetEntityMetadata(),
            ExpressionValidationMode.KeysOnly);
        Expression<Func<AotIoPlainSummary, bool>> keyCondition = x => x.Pk == "p1";
        var translated = new ExpressionTranslator().Translate(keyCondition, context);
        Check(translated == "#attr0 = :p0", "lambda key condition on a projection");
        Check(context.AttributeNames.AttributeNames["#attr0"] == "pk", "attribute name of the projection property");
    }

    // #251: a value compared with an [Encrypted] property is rejected, on a projection property (flag from the generated
    // metadata) and on a nested map member (attribute read from the member), in the native binary.
    private static void RunEncryptedExpressions()
    {
        ExpressionContext NewContext(EntityMetadata metadata) => new(
            new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
        var translator = new ExpressionTranslator();

        Expression<Func<AotIoSummary, bool>> projectionFilter = x => x.Secret == "123-45-6789";
        ExpectRejected(() => translator.Translate(projectionFilter, NewContext(AotIoSummary.GetEntityMetadata())), "'Secret'");

        Expression<Func<AotIoItem, bool>> nestedFilter = x => x.Profile!.TaxId == "T-1";
        ExpectRejected(() => translator.Translate(nestedFilter, NewContext(AotIoItem.GetEntityMetadata())), "'Profile.TaxId'");

        // Default deny: another property on the other side, a null argument and an encrypted property as the argument
        Expression<Func<AotIoItem, bool>> propertyToProperty = x => x.Secret == x.Label;
        ExpectRejected(() => translator.Translate(propertyToProperty, NewContext(AotIoItem.GetEntityMetadata())), "'Secret'");
        Expression<Func<AotIoItem, bool>> nullArgument = x => x.Secret!.StartsWith(null!);
        ExpectRejected(() => translator.Translate(nullArgument, NewContext(AotIoItem.GetEntityMetadata())), "'Secret'");
        Expression<Func<AotIoItem, bool>> asArgument = x => x.Label.Contains(x.Secret!);
        ExpectRejected(() => translator.Translate(asArgument, NewContext(AotIoItem.GetEntityMetadata())), "'Secret'");
        // A rejected expression leaves the values it captured before the rejection out of the (reused) context
        var reused = NewContext(AotIoItem.GetEntityMetadata());
        Expression<Func<AotIoItem, bool>> valueOnTheLeft = x => x.Label == "first" && "123-45-6789" == x.Secret;
        ExpectRejected(() => translator.Translate(valueOnTheLeft, reused), "'Secret'");
        Check(reused.AttributeValues.AttributeValues.Count == 0 && reused.AttributeNames.AttributeNames.Count == 0, "a rejected expression leaves nothing in the context");
        Expression<Func<AotIoItem, bool>> nullComparison = x => x.Secret == null;
        Check(translator.Translate(nullComparison, NewContext(AotIoItem.GetEntityMetadata())) == "#attr0 = :p0", "comparison of an encrypted property with null");
        // A stateful operand is evaluated once: it returns null first and the plaintext afterwards
        var calls = 0;
        Func<string?> next = () => ++calls == 1 ? null : "123-45-6789";
        var stateful = NewContext(AotIoItem.GetEntityMetadata());
        Expression<Func<AotIoItem, bool>> statefulComparison = x => x.Secret == next();
        translator.Translate(statefulComparison, stateful);
        Check(calls == 1 && !stateful.AttributeValues.AttributeValues.Values.Any(v => v.S == "123-45-6789"), "a stateful null operand is evaluated once and sends no plaintext");
        Expression<Func<AotIoItem, bool>> existence = x => x.Secret.AttributeExists() && x.Profile!.City == "Oslo";
        Check(translator.Translate(existence, NewContext(AotIoItem.GetEntityMetadata())).Contains("attribute_exists("), "existence check on an encrypted property");
    }

    private static void ExpectRejected(Action translate, string propertyName)
    {
        try
        {
            translate();
        }
        catch (UnsupportedExpressionException ex)
        {
            Check(ex.Message.Contains(propertyName) && !ex.Message.Contains("123-45-6789"), $"message names {propertyName} without the value");
            return;
        }

        throw new InvalidOperationException($"Unexpected value: no UnsupportedExpressionException for {propertyName}");
    }

    private static Task<T> MapAsync<T>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
        where T : IReadOnlyEntity
        => T.FromDynamoDbAsync<T>(item, options, CancellationToken.None);

    private static void Check(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Unexpected value: {what}");
        }
    }

    private sealed class ReversingEncryptor : IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext.Reverse().ToArray());

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(ciphertext.Reverse().ToArray());
    }

    private sealed class FixedBlobProvider : IBlobStorageProvider
    {
        private readonly byte[] _data;

        public FixedBlobProvider(byte[] data) => _data = data;

        public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default)
            => Task.FromResult(suggestedKey ?? "k1");

        public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default)
            => Task.FromResult(suggestedKey ?? "k1");

        public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default)
            => Task.FromResult<Stream>(new MemoryStream(_data));

        public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
