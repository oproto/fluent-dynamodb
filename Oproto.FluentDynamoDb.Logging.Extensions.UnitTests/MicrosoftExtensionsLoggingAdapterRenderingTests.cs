using System.Globalization;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Logging.Extensions;
using MelLogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Oproto.FluentDynamoDb.Logging.Extensions.UnitTests;

/// <summary>
/// Asserts the rendered text and the structured properties that a real <see cref="ILogger"/> receives
/// from <see cref="MicrosoftExtensionsLoggingAdapter"/> (issue #444).
/// </summary>
public class MicrosoftExtensionsLoggingAdapterRenderingTests
{
    private const string OriginalFormatKey = "{OriginalFormat}";

    #region Call shapes of the library

    [Fact]
    public void Named_TwoPlaceholders_RendersTextAndKeepsStructuredProperties()
    {
        // The call of LoggingCodeGenerator.GenerateToDynamoDbExitLogging
        var capture = Capture();

        capture.Adapter.LogTrace(LogEventIds.MappingToDynamoDbComplete,
            "Completed ToDynamoDb mapping for {EntityType} with {AttributeCount} attributes", "Order", 5);

        var entry = capture.Single();
        entry.Rendered.Should().Be("Completed ToDynamoDb mapping for Order with 5 attributes");
        entry.Properties.Should().Equal(Properties(
            ("EntityType", "Order"),
            ("AttributeCount", 5),
            (OriginalFormatKey, "Completed ToDynamoDb mapping for {EntityType} with {AttributeCount} attributes")));
    }

    [Fact]
    public void Named_FourPlaceholdersWithNullFallbacks_AsTheQueryBuilderLogsThem()
    {
        // The call of QueryRequestBuilder: "None" stands in for a missing value
        var capture = Capture();

        capture.Adapter.LogInformation(LogEventIds.ExecutingQuery,
            "Executing Query on table {TableName}. Index: {IndexName}, KeyCondition: {KeyCondition}, Filter: {FilterExpression}",
            "Orders", "None", "#pk = :p0", "None");

        var entry = capture.Single();
        entry.Rendered.Should().Be("Executing Query on table Orders. Index: None, KeyCondition: #pk = :p0, Filter: None");
        entry.Value("TableName").Should().Be("Orders");
        entry.Value("KeyCondition").Should().Be("#pk = :p0");
    }

    [Fact]
    public void Named_BoxedValueTypesInOneObjectArray_AsTheQueryBuilderPassesThem()
    {
        // QueryRequestBuilder passes `new object[] { response.Count, capacity }` as the single params argument
        var capture = Capture();

        capture.Adapter.LogInformation(LogEventIds.OperationComplete,
            "Query completed. ItemCount: {ItemCount}, ConsumedCapacity: {ConsumedCapacity}",
            new object[] { 3, 1.5 });

        var entry = capture.Single();
        entry.Rendered.Should().Be("Query completed. ItemCount: 3, ConsumedCapacity: 1.5");
        entry.Value("ItemCount").Should().Be(3);
        entry.Value("ConsumedCapacity").Should().Be(1.5);
    }

    [Fact]
    public void Named_ErrorWithException_RendersTextAndPassesTheException()
    {
        // The call of LoggingCodeGenerator.GenerateConversionErrorLogging
        var capture = Capture();
        var exception = new InvalidOperationException("boom");

        capture.Adapter.LogError(LogEventIds.ConversionError, exception,
            "Failed to convert {PropertyName} from {SourceType} to {TargetType}", "Total", "String", "Decimal");

        var entry = capture.Single();
        entry.Level.Should().Be(MelLogLevel.Error);
        entry.EventId.Id.Should().Be(LogEventIds.ConversionError);
        entry.Exception.Should().BeSameAs(exception);
        entry.Rendered.Should().Be("Failed to convert Total from String to Decimal");
        entry.Value("PropertyName").Should().Be("Total");
        entry.Value("TargetType").Should().Be("Decimal");
    }

    [Fact]
    public void Positional_RendersTextAndKeepsTheIndexesAsPropertyNames()
    {
        var capture = Capture();

        capture.Adapter.LogDebug(1, "Value {0} and {1}", "a", 2);

        var entry = capture.Single();
        entry.Rendered.Should().Be("Value a and 2");
        entry.Properties.Should().Equal(Properties(("0", "a"), ("1", 2), (OriginalFormatKey, "Value {0} and {1}")));
    }

    [Fact]
    public void Positional_ReusedAndReorderedIndexes_RenderAsStringFormatDoes()
    {
        var capture = Capture();

        capture.Adapter.LogDebug(1, "{0} and {0}", "a");
        capture.Adapter.LogDebug(2, "{1} before {0}", "a", "b");

        capture.Entries[0].Rendered.Should().Be("a and a");
        capture.Entries[0].Properties.Should().HaveCount(3);
        capture.Entries[0].Properties.Take(2).Should().OnlyContain(p => p.Key == "0" && (string?)p.Value == "a");
        capture.Entries[1].Rendered.Should().Be("b before a");
        capture.Entries[1].Properties.Select(p => p.Key).Should().Equal("1", "0", OriginalFormatKey);
    }

    [Fact]
    public void NoPlaceholders_NoArguments_LogsTheMessage()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Plain message");

        var entry = capture.Single();
        entry.Rendered.Should().Be("Plain message");
        entry.Properties.Should().Equal(Properties((OriginalFormatKey, "Plain message")));
    }

    [Fact]
    public void NoArguments_TemplateWithPlaceholders_LogsTheTemplateAsItIs()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Completed {EntityType}");

        capture.Single().Rendered.Should().Be("Completed {EntityType}");
    }

    [Fact]
    public void NoArguments_EscapedBraces_LogsTheTemplateAsItIs()
    {
        // Same as before the fix: without arguments nothing is formatted
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Literal {{braces}}");

        capture.Single().Rendered.Should().Be("Literal {{braces}}");
    }

    [Fact]
    public void NullArgumentsArray_LogsTheTemplateAsItIs()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Completed {EntityType}", (object[])null!);

        capture.Single().Rendered.Should().Be("Completed {EntityType}");
    }

    [Fact]
    public void Named_FormatSpecifierAndAlignment_AreApplied()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Seq {Sequence:D4}, amount {Amount:F2}, name [{Name,6}]", 7, 3.5m, "ab");

        var entry = capture.Single();
        entry.Rendered.Should().Be("Seq 0007, amount 3.50, name [    ab]");
        // The property keeps the value, not the formatted text
        entry.Value("Sequence").Should().Be(7);
        entry.Value("Amount").Should().Be(3.5m);
        entry.Value("Name").Should().Be("ab");
    }

    [Fact]
    public void Positional_FormatSpecifier_IsApplied()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Seq {0:D4}", 7);

        capture.Single().Rendered.Should().Be("Seq 0007");
    }

    [Fact]
    public void Named_FormatSpecifier_UsesTheInvariantCultureLikeEveryILoggerMessage()
    {
        var capture = Capture();
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            capture.Adapter.LogInformation(1, "Amount {Amount:F2}", 3.5m);
            capture.Adapter.LogInformation(2, "Amount {0:F2}", 3.5m);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        capture.Entries[0].Rendered.Should().Be("Amount 3.50");
        capture.Entries[1].Rendered.Should().Be("Amount 3.50");
    }

    [Fact]
    public void EscapedBraces_NextToAPlaceholder_RenderAsLiteralBraces()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Literal {{braces}} and {Name}", "x");
        capture.Adapter.LogInformation(2, "Literal {{braces}} and {0}", "y");

        capture.Entries[0].Rendered.Should().Be("Literal {braces} and x");
        capture.Entries[0].Value("Name").Should().Be("x");
        capture.Entries[1].Rendered.Should().Be("Literal {braces} and y");
    }

    [Fact]
    public void EscapedBraces_AroundAPlaceholder_RenderTheValueInBraces()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Wrapped {{{Name}}}", "x");

        var entry = capture.Single();
        entry.Rendered.Should().Be("Wrapped {x}");
        entry.Value("Name").Should().Be("x");
    }

    [Fact]
    public void UnterminatedBrace_DoesNotThrowAndLogsTheTemplate()
    {
        var capture = Capture();

        var act = () => capture.Adapter.LogInformation(1, "Open {Name", "x");

        act.Should().NotThrow();
        capture.Single().Rendered.Should().Be("Open {Name");
        capture.Single().Properties.Should().OnlyContain(p => p.Key != null);
    }

    [Fact]
    public void NullArgument_RendersLikeAnyILoggerMessageAndKeepsTheNullProperty()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Value {Value} of {Name}", new object[] { null!, "n" });

        var entry = capture.Single();
        entry.Rendered.Should().Be("Value (null) of n");
        entry.Properties.Select(p => p.Key).Should().Equal("Value", "Name", OriginalFormatKey);
        entry.Value("Value").Should().BeNull();
    }

    [Fact]
    public void FewerArgumentsThanPlaceholders_DoesNotThrowAndRendersTheMissingOnesAsNull()
    {
        var capture = Capture();

        var act = () => capture.Adapter.LogInformation(1, "{First} and {Second}", "x");

        act.Should().NotThrow();
        var entry = capture.Single();
        entry.Rendered.Should().Be("x and (null)");
        entry.Properties.Select(p => p.Key).Should().Equal("First", "Second", OriginalFormatKey);
        entry.Value("First").Should().Be("x");
        entry.Value("Second").Should().BeNull();
    }

    [Fact]
    public void MoreArgumentsThanPlaceholders_IgnoresTheExtrasAndLeavesNoEntryWithoutAKey()
    {
        var capture = Capture();

        var act = () => capture.Adapter.LogInformation(1, "Only {First}", "x", "extra1", "extra2");

        act.Should().NotThrow();
        var entry = capture.Single();
        entry.Rendered.Should().Be("Only x");
        entry.Properties.Should().OnlyContain(p => p.Key != null);
        entry.Properties.Select(p => p.Key).Should().Equal("First", OriginalFormatKey);
    }

    [Fact]
    public void ArgumentsWithoutAnyPlaceholder_LogTheMessageWithoutKeylessProperties()
    {
        var capture = Capture();

        var act = () => capture.Adapter.LogInformation(1, "Plain message", "unused");

        act.Should().NotThrow();
        var entry = capture.Single();
        entry.Rendered.Should().Be("Plain message");
        entry.Properties.Should().OnlyContain(p => p.Key != null);
    }

    #endregion

    #region Level, event id, exception

    [Theory]
    [InlineData("Trace", MelLogLevel.Trace)]
    [InlineData("Debug", MelLogLevel.Debug)]
    [InlineData("Information", MelLogLevel.Information)]
    [InlineData("Warning", MelLogLevel.Warning)]
    [InlineData("Error", MelLogLevel.Error)]
    [InlineData("ErrorWithException", MelLogLevel.Error)]
    [InlineData("Critical", MelLogLevel.Critical)]
    public void EveryMethod_RendersNamedPlaceholdersWithLevelEventIdAndException(string method, MelLogLevel expectedLevel)
    {
        var capture = Capture();
        var exception = new InvalidOperationException("boom");
        const string template = "Property {PropertyName} of {EntityType}";

        switch (method)
        {
            case "Trace": capture.Adapter.LogTrace(1234, template, "Total", "Order"); break;
            case "Debug": capture.Adapter.LogDebug(1234, template, "Total", "Order"); break;
            case "Information": capture.Adapter.LogInformation(1234, template, "Total", "Order"); break;
            case "Warning": capture.Adapter.LogWarning(1234, template, "Total", "Order"); break;
            case "Error": capture.Adapter.LogError(1234, template, "Total", "Order"); break;
            case "ErrorWithException": capture.Adapter.LogError(1234, exception, template, "Total", "Order"); break;
            case "Critical": capture.Adapter.LogCritical(1234, exception, template, "Total", "Order"); break;
            default: throw new ArgumentOutOfRangeException(nameof(method));
        }

        var entry = capture.Single();
        entry.Level.Should().Be(expectedLevel);
        entry.EventId.Id.Should().Be(1234);
        entry.Exception.Should().BeSameAs(method is "ErrorWithException" or "Critical" ? exception : null);
        entry.Rendered.Should().Be("Property Total of Order");
        entry.Value("PropertyName").Should().Be("Total");
        entry.Value("EntityType").Should().Be("Order");
    }

    [Fact]
    public void DisabledLevel_DoesNotLogAndDoesNotTouchTheArguments()
    {
        var capture = Capture(MelLogLevel.Warning);
        var argument = new CountingArgument();

        capture.Adapter.LogDebug(1, "Value {Value}", argument);

        capture.Entries.Should().BeEmpty();
        argument.ToStringCalls.Should().Be(0);
    }

    #endregion

    #region Security: arguments are passed through unchanged

    [Theory]
    [InlineData("{0}")]
    [InlineData("{Secret}")]
    [InlineData("a{b}c")]
    [InlineData("}{")]
    [InlineData("{{x}}")]
    [InlineData("{0:D4}")]
    public void BracesInAnArgument_AreNotInterpretedAsATemplate(string argument)
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Name {Name} of {EntityType}", argument, "Order");

        var entry = capture.Single();
        entry.Rendered.Should().Be($"Name {argument} of Order");
        entry.Value("Name").Should().BeSameAs(argument);
        entry.Value("EntityType").Should().Be("Order");
    }

    [Fact]
    public void BracesInAnArgument_OfAPositionalTemplate_AreNotInterpretedAsATemplate()
    {
        var capture = Capture();

        capture.Adapter.LogInformation(1, "Name {0} of {1}", "{1}", "Order");

        capture.Single().Rendered.Should().Be("Name {1} of Order");
    }

    [Fact]
    public void Arguments_ArePassedToTheLoggerAsTheSameObjectsAndTheAdapterDoesNotFormatThem()
    {
        // The logger never renders the message: the adapter itself must not call ToString or format the values
        var capture = Capture();
        var first = new CountingArgument();
        var second = new CountingArgument();

        capture.Adapter.LogInformation(1, "First {First} second {Second}", first, second);

        var entry = capture.Single();
        entry.Value("First").Should().BeSameAs(first);
        entry.Value("Second").Should().BeSameAs(second);
        first.ToStringCalls.Should().Be(0);
        second.ToStringCalls.Should().Be(0);
    }

    [Fact]
    public void ARedactedItem_ShowsNoSecretInTheTextOrInTheProperties()
    {
        // The generated code redacts before it logs (GenerateItemLoggingWithRedaction)
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "USER#1" },
            ["ssn"] = new() { S = "123-45-6789" },
        };
        var redacted = SensitiveDataRedactor.RedactSensitiveFields(item, new HashSet<string> { "ssn" });
        var capture = Capture();

        capture.Adapter.LogDebug(LogEventIds.ExecutingPutItem, "Executing PutItem with item {Item}", redacted!);

        var entry = capture.Single();
        entry.Rendered.Should().NotContain("123-45-6789");
        entry.Value("Item").Should().BeSameAs(redacted);
        ((Dictionary<string, AttributeValue>)entry.Value("Item")!)["ssn"].S.Should().Be("[REDACTED]");
    }

    #endregion

    #region Helpers

    private static IEnumerable<KeyValuePair<string, object?>> Properties(params (string Key, object? Value)[] values) =>
        values.Select(v => new KeyValuePair<string, object?>(v.Key, v.Value)).ToArray();

    private static CaptureContext Capture(MelLogLevel minimumLevel = MelLogLevel.Trace)
    {
        var provider = new CapturingLoggerProvider();
        var factory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(minimumLevel);
            builder.AddProvider(provider);
        });
        return new CaptureContext(provider, new MicrosoftExtensionsLoggingAdapter(factory.CreateLogger("Test")));
    }

    private sealed class CaptureContext
    {
        private readonly CapturingLoggerProvider _provider;

        public CaptureContext(CapturingLoggerProvider provider, MicrosoftExtensionsLoggingAdapter adapter)
        {
            _provider = provider;
            Adapter = adapter;
        }

        public MicrosoftExtensionsLoggingAdapter Adapter { get; }

        public IReadOnlyList<CapturedEntry> Entries => _provider.Entries;

        public CapturedEntry Single()
        {
            Entries.Should().ContainSingle();
            return Entries[0];
        }
    }

    private sealed class CapturedEntry
    {
        private readonly Func<string> _render;

        public CapturedEntry(MelLogLevel level, EventId eventId, Exception? exception, object? state, Func<string> render)
        {
            Level = level;
            EventId = eventId;
            Exception = exception;
            State = state;
            _render = render;
        }

        public MelLogLevel Level { get; }
        public EventId EventId { get; }
        public Exception? Exception { get; }
        public object? State { get; }

        /// <summary>The text a console or file sink writes: the formatter applied to the state.</summary>
        public string Rendered => _render();

        /// <summary>The structured properties of the state, as a structured sink reads them. Empty for an unstructured state.</summary>
        public IReadOnlyList<KeyValuePair<string, object?>> Properties =>
            State is IReadOnlyList<KeyValuePair<string, object?>> list ? list.ToArray() : Array.Empty<KeyValuePair<string, object?>>();

        public object? Value(string key)
        {
            var match = Properties.Where(p => p.Key == key).ToArray();
            match.Should().ContainSingle($"the structured properties should hold '{key}' once");
            return match[0].Value;
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<CapturedEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Entries);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger : ILogger
    {
        private readonly List<CapturedEntry> _entries;

        public CapturingLogger(List<CapturedEntry> entries) => _entries = entries;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(MelLogLevel logLevel) => logLevel != MelLogLevel.None;

        public void Log<TState>(MelLogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _entries.Add(new CapturedEntry(logLevel, eventId, exception, state, () => formatter(state, exception)));
        }
    }

    private sealed class CountingArgument
    {
        public int ToStringCalls { get; private set; }

        public override string ToString()
        {
            ToStringCalls++;
            return "counting";
        }
    }

    #endregion
}
