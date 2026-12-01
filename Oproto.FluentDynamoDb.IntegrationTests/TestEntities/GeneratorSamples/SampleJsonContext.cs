using System.Text.Json.Serialization;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[JsonSerializable(typeof(DocMeta))]
public partial class SampleJsonContext : JsonSerializerContext { }
