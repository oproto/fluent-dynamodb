using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// <c>FromDynamoDbStream</c> reads a <c>char</c> from a string attribute and a <c>TimeSpan</c> from its tick
/// count, for scalar and nullable properties (GitHub issue #285). Before, both types fell through to a JSON
/// deserialization of the string attribute. A <c>List&lt;T&gt;</c> property is not covered: the generated list
/// conversion does not compile for any element type because its loop variable shadows the <c>item</c> parameter.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class CharAndTimeSpanStreamTests
{
    [Fact]
    public void FromDynamoDbStream_ReadsCharAndTimeSpanShapes()
    {
        var ns = NextNamespace("Cstream");
        var source = $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""s"")]
    [GenerateStreamConversion]
    public partial class Event
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""c"")] public char C {{ get; set; }}
        [DynamoDbAttribute(""cN"")] public char? CN {{ get; set; }}
        [DynamoDbAttribute(""ts"")] public TimeSpan Ts {{ get; set; }}
        [DynamoDbAttribute(""tsN"")] public TimeSpan? TsN {{ get; set; }}
    }}
}}";
        var references = DynamicCompilationHelper.GetLambdaReferences()
            .Append(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.Streams.Processing.StreamRecordProcessorBuilder)));
        var result = DynamicCompilationHelper.CompileAndLoad(source, references, new DynamoDbSourceGenerator());
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        var type = result.Assembly.GetType($"{ns}.Event", throwOnError: true)!;
        var span = new TimeSpan(-3, -4, -5, -6, -789);
        var ticks = span.Ticks.ToString(CultureInfo.InvariantCulture);
        var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
        {
            ["pk"] = new() { S = "p" },
            ["c"] = new() { S = "x" },
            ["cN"] = new() { S = "y" },
            ["ts"] = new() { N = ticks },
            ["tsN"] = new() { N = ticks },
        };

        var entity = type.GetMethod("FromDynamoDbStream", BindingFlags.Public | BindingFlags.Static,
            new[] { typeof(Dictionary<string, DynamoDBEvent.AttributeValue>) })!.Invoke(null, new object[] { image })!;

        Get(entity, "C").Should().Be('x');
        Get(entity, "CN").Should().Be('y');
        Get(entity, "Ts").Should().Be(span);
        Get(entity, "TsN").Should().Be(span);
    }
}
