using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit.Abstractions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Measurement;

/// <summary>
/// A hand-run measurement of what a blind index costs on this machine: the local hasher per hash, a Put with no, one and two
/// indexes, and a search with no item and one item returned (the re-check). It does nothing unless <c>BLIND_INDEX_MEASURE=1</c>,
/// asserts no number, and its output is for a pull request description only: it is one machine, and a number from it is not a claim
/// for the documentation. Run it in Release:
/// <c>BLIND_INDEX_MEASURE=1 dotnet test Oproto.FluentDynamoDb.UnitTests -c Release --filter FullyQualifiedName~BlindIndexCostMeasurement --logger "console;verbosity=detailed"</c>.
/// </summary>
[Trait("Category", "Measurement")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexCostMeasurementTests
{
    private const string Ssn = "123-45-6789";
    private const int Samples = 15;
    private const int WarmUp = 2_000;
    private const int PerSample = 5_000;
    private const int PerSampleHash = 20_000;

    private static readonly byte[] Mk1 = Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");
    private static readonly byte[] Mk2 = Convert.FromHexString("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");

    private readonly ITestOutputHelper _output;

    public BlindIndexCostMeasurementTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task MeasureTheCostOfTheLocalHasher_APut_AndASearch()
    {
        if (Environment.GetEnvironmentVariable("BLIND_INDEX_MEASURE") != "1")
        {
            return;
        }

        _output.WriteLine($"Runtime {RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} logical processors");
        _output.WriteLine($"Samples {Samples}, calls per sample {PerSample} (hash level {PerSampleHash}), warm-up {WarmUp}. median / min / max of the samples in microseconds per call, bytes allocated per call.");

        // ----- the hash level -----
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = Mk1, [2] = Mk2 });
        var message = BlindIndexAlgorithm.BuildMessage(null, "ssn_idx", Ssn);
        var derivedKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, Mk1, 32, new byte[32], Info(null));
        var sink = 0;
        await MeasureAsync("HMAC-SHA-256 of the V01 message (a key given)", PerSampleHash, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= HMACSHA256.HashData(derivedKey, message)[0]; }
            await Task.CompletedTask;
        });
        await MeasureAsync("HKDF-SHA-256 derivation of the key (no tenant)", PerSampleHash, async n =>
        {
            var info = Info(null);
            for (var i = 0; i < n; i++) { sink ^= HKDF.DeriveKey(HashAlgorithmName.SHA256, Mk1, 32, new byte[32], info)[0]; }
            await Task.CompletedTask;
        });
        await MeasureAsync("LocalBlindIndexHasher.ComputeMacAsync (derive + MAC)", PerSampleHash, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= (await hasher.ComputeMacAsync(message, 1, null))[0]; }
        });
        await MeasureAsync("BlindIndexAlgorithm.ComputeStoredValueAsync (per hash, full path, no tenant)", PerSampleHash, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= (await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, Ssn))![0]; }
        });
        await MeasureAsync("BlindIndexAlgorithm.ComputeStoredValueAsync (per hash, full path, tenant-a)", PerSampleHash, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= (await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, Ssn))![0]; }
        });

        // ----- a Put -----
        var client = new CountingFakeDynamoDb();
        var options = new FluentDynamoDbOptions().WithEncryption(new XorEncryptor()).WithBlindIndex(hasher);
        var plain = new BiPerfPlainTable(client, "t", options);
        var one = new BiPerfOneTable(client, "t", options);
        var two = new BiPerfTwoTable(client, "t", options);
        var plainItem = new BiPerfPlain { Pk = "p1", Ssn = Ssn, Label = "x" };
        var oneItem = new BiPerfOne { Pk = "p1", Ssn = Ssn, Label = "x" };
        var twoItem = new BiPerfTwo { Pk = "p1", Ssn = Ssn, Label = "x" };
        await MeasureAsync("Put, encrypted source, no index (control)", PerSample, async n => { for (var i = 0; i < n; i++) { await plain.BiPerfPlains.Put(plainItem).PutAsync(); } });
        await MeasureAsync("Put, encrypted source, one blind index", PerSample, async n => { for (var i = 0; i < n; i++) { await one.BiPerfOnes.Put(oneItem).PutAsync(); } });
        await MeasureAsync("Put, encrypted source, two blind indexes (rotation window)", PerSample, async n => { for (var i = 0; i < n; i++) { await two.BiPerfTwos.Put(twoItem).PutAsync(); } });

        // ----- a search -----
        client.Items.Clear();
        await one.BiPerfOnes.Put(oneItem).PutAsync();
        var stored = client.LastPut!;
        await MeasureAsync("Query + filter on a plain attribute, 0 items returned (control)", PerSample, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= (await one.BiPerfOnes.Query(x => x.Pk == "p1").WithFilter(x => x.Label == "x").ToListAsync()).Count; }
        });
        await MeasureAsync("Query + filter on the blind-indexed source, 0 items returned", PerSample, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= (await one.BiPerfOnes.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToListAsync()).Count; }
        });
        client.Items.Add(stored);
        await MeasureAsync("Query + filter on a plain attribute, 1 item returned (control: map + decrypt)", PerSample, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= (await one.BiPerfOnes.Query(x => x.Pk == "p1").WithFilter(x => x.Label == "x").ToListAsync()).Count; }
        });
        await MeasureAsync("Query + filter on the blind-indexed source, 1 item returned (hash + map + decrypt + re-check)", PerSample, async n =>
        {
            for (var i = 0; i < n; i++) { sink ^= (await one.BiPerfOnes.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToListAsync()).Count; }
        });
        _output.WriteLine("(sink " + sink + ")");
    }

    private async Task MeasureAsync(string name, int callsPerSample, Func<int, Task> run)
    {
        await run(WarmUp);
        var perCall = new double[Samples];
        var bytes = new long[Samples];
        for (var s = 0; s < Samples; s++)
        {
            GC.Collect();
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            await run(callsPerSample);
            watch.Stop();
            bytes[s] = (GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / callsPerSample;
            perCall[s] = watch.Elapsed.TotalMilliseconds * 1000.0 / callsPerSample;
        }
        Array.Sort(perCall);
        Array.Sort(bytes);
        _output.WriteLine($"{name}: median {perCall[Samples / 2]:F2} us, min {perCall[0]:F2}, max {perCall[^1]:F2}; {bytes[Samples / 2]} bytes/call");
    }

    // info = field(DOMAIN_KEY) || field(UTF8(context or "")), as the specification defines it
    private static byte[] Info(string? context)
    {
        var domain = Encoding.ASCII.GetBytes("oproto.fluentdynamodb.blind-index.key.v1");
        var ctx = Encoding.UTF8.GetBytes(context ?? string.Empty);
        var info = new byte[4 + domain.Length + 4 + ctx.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(info, (uint)domain.Length);
        domain.CopyTo(info, 4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(info.AsSpan(4 + domain.Length), (uint)ctx.Length);
        ctx.CopyTo(info, 8 + domain.Length);
        return info;
    }

    private sealed class XorEncryptor : IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Xor(plaintext));

        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Xor(ciphertext));

        private static byte[] Xor(byte[] data)
        {
            var result = new byte[data.Length];
            for (var i = 0; i < data.Length; i++) { result[i] = (byte)(data[i] ^ 0x5A); }
            return result;
        }
    }

    /// <summary>A client that answers at once, so that the measurement is the library's cost and not a mocking library's.</summary>
    private sealed class CountingFakeDynamoDb : AmazonDynamoDBClient
    {
        public CountingFakeDynamoDb() : base(new AnonymousAWSCredentials(), new AmazonDynamoDBConfig { ServiceURL = "http://localhost:1", AuthenticationRegion = "us-east-1" })
        {
        }

        public List<Dictionary<string, AttributeValue>> Items { get; } = new();

        public Dictionary<string, AttributeValue>? LastPut { get; private set; }

        public override Task<PutItemResponse> PutItemAsync(PutItemRequest request, CancellationToken cancellationToken = default)
        {
            LastPut = Copy(request.Item);
            return Task.FromResult(new PutItemResponse { HttpStatusCode = System.Net.HttpStatusCode.OK });
        }

        // a binary value is a stream that a read consumes: every response gets its own
        private static Dictionary<string, AttributeValue> Copy(Dictionary<string, AttributeValue> item) =>
            item.ToDictionary(kv => kv.Key, kv => kv.Value.B != null
                ? new AttributeValue { B = new MemoryStream(kv.Value.B.ToArray()) }
                : new AttributeValue { S = kv.Value.S });

        public override Task<QueryResponse> QueryAsync(QueryRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new QueryResponse
            {
                Items = Items.Select(Copy).ToList(),
                Count = Items.Count,
                ScannedCount = Items.Count,
                HttpStatusCode = System.Net.HttpStatusCode.OK,
            });
    }
}
