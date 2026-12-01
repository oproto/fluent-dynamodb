namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
public class DocMeta
{
    public string Author { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
    public Dictionary<string, string> Extra { get; set; } = new();
}
