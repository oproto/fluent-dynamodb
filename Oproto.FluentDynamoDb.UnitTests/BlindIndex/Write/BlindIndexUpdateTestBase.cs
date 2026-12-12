using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The base of the update path tests (specification 5.5, W5 to W7 and W26): a substitute client that records the UpdateItem
/// requests, and a renderer that shows an update expression with its names and values in place, so that a test reads
/// <c>SET ssn = &lt;B&gt;, ssn_idx = &lt;S:hex&gt;</c> instead of <c>#attr0</c> and <c>:p0</c>.
/// </summary>
public abstract class BlindIndexUpdateTestBase : BlindIndexWriteTestBase
{
    protected List<UpdateItemRequest> Updates { get; } = new();

    protected BlindIndexUpdateTestBase()
    {
        // A snapshot taken when the SDK is called: the builder hands the same request object out again later
        Client.UpdateItemAsync(Arg.Do<UpdateItemRequest>(r => Updates.Add(Snapshot(r))), Arg.Any<CancellationToken>()).Returns(new UpdateItemResponse());
    }

    private static UpdateItemRequest Snapshot(UpdateItemRequest request) => new()
    {
        TableName = request.TableName,
        Key = request.Key == null ? null : new Dictionary<string, AttributeValue>(request.Key),
        UpdateExpression = request.UpdateExpression,
        ConditionExpression = request.ConditionExpression,
        ExpressionAttributeNames = request.ExpressionAttributeNames == null ? null : new Dictionary<string, string>(request.ExpressionAttributeNames),
        ExpressionAttributeValues = request.ExpressionAttributeValues == null ? null : new Dictionary<string, AttributeValue>(request.ExpressionAttributeValues),
    };

    /// <summary>The expression of an update with its names and values in place. A value is <c>&lt;B&gt;</c> (binary), <c>&lt;NULL&gt;</c> or <c>&lt;S:text&gt;</c>.</summary>
    protected static string Render(string expression, Dictionary<string, string>? names, Dictionary<string, AttributeValue>? values)
    {
        foreach (var (placeholder, name) in (names ?? new()).OrderByDescending(p => p.Key.Length))
        {
            expression = expression.Replace(placeholder, name, StringComparison.Ordinal);
        }
        foreach (var (placeholder, value) in (values ?? new()).OrderByDescending(p => p.Key.Length))
        {
            expression = expression.Replace(placeholder, Describe(value), StringComparison.Ordinal);
        }
        return expression;
    }

    protected static string Render(UpdateItemRequest request) =>
        Render(request.UpdateExpression, request.ExpressionAttributeNames, request.ExpressionAttributeValues);

    protected static string Describe(AttributeValue value) =>
        value.NULL == true ? "<NULL>" : value.B != null ? "<B>" : value.S != null ? $"<S:{value.S}>" : "<other>";

    /// <summary>The item written by the one UpdateItem request, as the expression says.</summary>
    protected string OneUpdate()
    {
        Updates.Should().ContainSingle();
        return Render(Updates[0]);
    }

    /// <summary>The decrypted text of the source value that an update sent (the in-memory encryptor is a XOR).</summary>
    protected static string Decrypt(AttributeValue value) =>
        System.Text.Encoding.UTF8.GetString(value.B.ToArray().Select(b => (byte)(b ^ 0x5A)).ToArray());

    protected static async Task<Exception> Capture(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new Xunit.Sdk.XunitException("The operation did not fail.");
    }

    protected static Exception CaptureSync(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new Xunit.Sdk.XunitException("The operation did not fail.");
    }

    /// <summary>Two key versions for the rotation entity: the default hasher has version 1, the named one "local" has version 2.</summary>
    protected FluentDynamoDbOptions RotationOptions(IBlindIndexHasher? defaultHasher = null, IBlindIndexHasher? localHasher = null) =>
        new FluentDynamoDbOptions().WithEncryption(Encryptor)
            .WithBlindIndex(defaultHasher ?? LocalWith(1))
            .WithBlindIndex("local", localHasher ?? LocalWith(2));

    /// <summary>The three key versions of <see cref="BiThree"/> (1 and 2 under master key 1 and 2, 3 under master key 2).</summary>
    protected static LocalBlindIndexHasher ThreeVersions() =>
        new(new Dictionary<int, byte[]> { [1] = BlindIndexVectors.MasterKey(1), [2] = BlindIndexVectors.MasterKey(2), [3] = BlindIndexVectors.MasterKey(2) });
}
