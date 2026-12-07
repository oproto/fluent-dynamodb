using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>
/// Generated table class for the tests of GitHub issue #349 (no decrypted or sensitive value in the exceptions and the log
/// calls of the failure paths that come after the decrypt and of the write path).
/// </summary>
public partial class EncryptedFailurePathTable;
/// <summary>
/// Makes the property setter of the test entities throw. <see cref="ThrowOn"/> names the property whose setter throws, for the
/// current async flow; an exception holds the value that the mapper assigned in its message, its <c>Data</c> and its inner
/// exception, as the setter of a user class that validates its input can.
/// </summary>
public static class SetterFailure
{
    public static readonly AsyncLocal<string?> ThrowOn = new();
    public static void Check(string property, string value)
    {
        if (ThrowOn.Value != property)
        {
            return;
        }
        Exception failure = property switch
        {
            "EncTextAgg" => new AggregateException($"setter saw {value}", new InvalidOperationException($"inner saw {value}")),
            "SenTextMapping" => new DynamoDbMappingException($"setter saw {value}"),
            _ => new InvalidOperationException($"setter saw {value}", new ArgumentException($"inner saw {value}")),
        };
        failure.Data["value"] = value;
        throw failure;
    }
}
/// <summary>
/// Entity whose <c>[Encrypted]</c> and <c>[Sensitive]</c> string properties have a setter that throws (see
/// <see cref="SetterFailure"/>), and an encrypted property for the write tests.
/// </summary>
[DynamoDbTable(typeof(EncryptedFailurePathTable))]
[Scannable]
[GenerateStreamConversion]
public partial class EncryptedSetterLeakItem
{
    private string _encText = string.Empty;
    private string _encTextAgg = string.Empty;
    private string _senText = string.Empty;
    private string _senTextMapping = string.Empty;
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("enc_text")]
    public string EncText
    {
        get => _encText;
        set { SetterFailure.Check("EncText", value); _encText = value; }
    }
    [Encrypted]
    [DynamoDbAttribute("enc_text_agg")]
    public string EncTextAgg
    {
        get => _encTextAgg;
        set { SetterFailure.Check("EncTextAgg", value); _encTextAgg = value; }
    }
    [Sensitive]
    [DynamoDbAttribute("sen_text")]
    public string SenText
    {
        get => _senText;
        set { SetterFailure.Check("SenText", value); _senText = value; }
    }
    [Sensitive]
    [DynamoDbAttribute("sen_text_mapping")]
    public string SenTextMapping
    {
        get => _senTextMapping;
        set { SetterFailure.Check("SenTextMapping", value); _senTextMapping = value; }
    }
    [Encrypted]
    [DynamoDbAttribute("enc_write")]
    public string EncWrite { get; set; } = string.Empty;
}
#pragma warning disable PROJ101, PROJ102
/// <summary>Projection of <see cref="EncryptedSetterLeakItem"/> whose setters throw as well.</summary>
[DynamoDbProjection(typeof(EncryptedSetterLeakItem))]
public partial class EncryptedSetterLeakView
{
    private string _encText = string.Empty;
    private string _senText = string.Empty;
    public string Pk { get; set; } = string.Empty;
    public string EncText
    {
        get => _encText;
        set { SetterFailure.Check("EncText", value); _encText = value; }
    }
    public string SenText
    {
        get => _senText;
        set { SetterFailure.Check("SenText", value); _senText = value; }
    }
}
#pragma warning restore PROJ101, PROJ102
