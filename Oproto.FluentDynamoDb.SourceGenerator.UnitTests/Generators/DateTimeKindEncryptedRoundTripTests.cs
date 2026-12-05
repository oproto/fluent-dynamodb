using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Providers.Encryption;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #299, encrypted path: an <c>[Encrypted]</c> <see cref="DateTime"/> was read back with
/// <c>DateTime.Parse(text)</c>, which ignored <c>DateTimeKind</c> and converted a text that carries a zone
/// (<c>Z</c> or an offset, as an encrypted update stores) to local time. The writer of a put stores
/// <c>ToString()</c> (current culture, no zone), which must keep reading as it did.
/// </summary>
[Collection("LocalTimeZone")]
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DateTimeKindEncryptedRoundTripTests
{
    private const string Utc = "new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc)";
    private const string Enc = "[Encrypted]";
    private static readonly string Ns = NextNamespace("DtEnc");
    private static readonly MatrixProperty[] Properties =
    {
        new("DateTime", "EncUtc", Utc, Enc, ", DateTimeKind = DateTimeKind.Utc"),
        new("DateTime?", "EncUtcNullable", Utc, Enc, ", DateTimeKind = DateTimeKind.Utc"),
        new("DateTime", "EncUtcFormat", Utc, Enc, ", DateTimeKind = DateTimeKind.Utc, Format = \"o\""),
        new("DateTime", "EncLocal", Utc, Enc, ", DateTimeKind = DateTimeKind.Local"),
        new("DateTime", "EncUnspecified", Utc, Enc, ", DateTimeKind = DateTimeKind.Unspecified"),
        new("DateTime", "EncNoKind", Utc, Enc),
    };
    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(BuildMatrixSource(Ns, Properties), Ns));
    public static IEnumerable<object[]> Zones() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.Select(zone => new object[] { zone });
    [Theory]
    [MemberData(nameof(Zones))]
    public void EncryptedUtc_ReadsEveryStoredShapeOfTheSameInstantAsUtc(string zone)
    {
        var expected = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
        foreach (var property in new[] { "EncUtc", "EncUtcNullable", "EncUtcFormat" })
        {
            foreach (var plaintext in new[] { "2025-03-04T09:30:00.0000000Z", "2025-03-04T11:30:00.0000000+02:00", "2025-03-04T09:30:00.0000000+00:00", ClockText() })
                AssertRead(zone, property, plaintext, expected.Ticks, DateTimeKind.Utc);
        }
    }
    [Theory]
    [MemberData(nameof(Zones))]
    public void EncryptedLocal_ConvertsAnInstantToLocalTime_AndReadsAClockTimeAsLocal(string zone)
    {
        foreach (var plaintext in new[] { "2025-03-04T09:30:00.0000000Z", "2025-03-04T11:30:00.0000000+02:00" })
            AssertRead(zone, "EncLocal", plaintext, null, DateTimeKind.Local, expectLocalConversionOfUtc930: true);
        AssertRead(zone, "EncLocal", ClockText(), new DateTime(2025, 3, 4, 9, 30, 0).Ticks, DateTimeKind.Local);
    }
    [Theory]
    [MemberData(nameof(Zones))]
    public void EncryptedUnspecifiedAndNoKind_ReadTheClockTimeWithNoKind(string zone)
    {
        var clock = new DateTime(2025, 3, 4, 9, 30, 0).Ticks;
        AssertRead(zone, "EncUnspecified", ClockText(), clock, DateTimeKind.Unspecified);
        AssertRead(zone, "EncUnspecified", "2025-03-04T09:30:00.0000000Z", clock, DateTimeKind.Unspecified);
        AssertRead(zone, "EncUnspecified", "2025-03-04T11:30:00.0000000+02:00", clock, DateTimeKind.Unspecified);
        AssertRead(zone, "EncNoKind", ClockText(), clock, DateTimeKind.Unspecified);
        AssertRead(zone, "EncNoKind", "2025-03-04T09:30:00.0000000Z", clock, DateTimeKind.Unspecified);
    }
    /// <summary>The text a put stores for a value of kind Unspecified: <c>ToString("O", InvariantCulture)</c>, which has no zone (issue #305).</summary>
    private static string ClockText() =>
        new DateTime(2025, 3, 4, 9, 30, 0).ToString("O", CultureInfo.InvariantCulture);
    private static void AssertRead(
        string zone, string property, string plaintext, long? expectedTicks, DateTimeKind expectedKind,
        bool expectLocalConversionOfUtc930 = false)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var expected = expectLocalConversionOfUtc930
                ? new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc).ToLocalTime().Ticks
                : expectedTicks!.Value;
            var encryptor = new XorEncryptor();
            var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" } };
            foreach (var p in Properties)
                item[p.AttributeName] = new AttributeValue { B = new MemoryStream(encryptor.Encrypt(ClockText())) };
            item[$"m_{property.ToLowerInvariant()}"] = new AttributeValue { B = new MemoryStream(encryptor.Encrypt(plaintext)) };
            var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
            var entity = ReadEntityAsync(sample.EntityType, item, options).GetAwaiter().GetResult();
            var projection = ReadProjectionAsync(sample.ProjectionType, item, options).GetAwaiter().GetResult();
            foreach (var (label, read) in new[] { ("entity", entity), ("projection", projection) })
            {
                var value = Get(read, property);
                var dateTime = (DateTime)value!;
                dateTime.Kind.Should().Be(expectedKind, $"{label} {property} from '{plaintext}' under {zone}");
                dateTime.Ticks.Should().Be(expected, $"{label} {property} from '{plaintext}' under {zone}");
            }
        });
    }
    private static async Task<object> ReadEntityAsync(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return await AwaitResult(method.Invoke(null, new object?[] { item, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None })!);
    }
    private static async Task<object> ReadProjectionAsync(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod
                && m.GetParameters().Length == 3
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return await AwaitResult(method.Invoke(null, new object?[] { item, options, CancellationToken.None })!);
    }
    private static async Task<object> AwaitResult(object task)
    {
        await (Task)task;
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }
    private sealed class XorEncryptor : IFieldEncryptor
    {
        public byte[] Encrypt(string plaintext) => System.Text.Encoding.UTF8.GetBytes(plaintext).Select(b => (byte)(b ^ 0x5A)).ToArray();
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext.Select(b => (byte)(b ^ 0x5A)).ToArray());
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(ciphertext.Select(b => (byte)(b ^ 0x5A)).ToArray());
    }
}
