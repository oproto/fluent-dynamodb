using System.Text;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.UnitTests.TestHelpers;
/// <summary>
/// Helpers of the leak tests of GitHub issue #349: every string that an exception chain and the calls of a logger can
/// hold, and the check that none of them holds the marker.
/// </summary>
internal static class LeakChain
{
    /// <summary>A distinctive value: it is not a valid value of any property type, and every part of it is easy to find.</summary>
    public const string Secret = "SECRET-12/28/1990-9f3";
    public static readonly string[] Markers = { Secret, "SECRET-", "12/28/1990", "9f3" };
    /// <summary>
    /// Every string the exception chain can hold: <c>Message</c>, <c>ToString()</c>, <c>Data</c>, <c>Source</c>,
    /// <c>HelpLink</c>, the reference key of a <see cref="BlobStorageException"/>, the context and the raw item of a mapping
    /// exception, then the same for every inner exception and every member of an <see cref="AggregateException"/>.
    /// </summary>
    public static IEnumerable<(string Where, string Text)> ChainStrings(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(string Path, Exception Ex)>();
        pending.Push((root.GetType().Name, root));
        while (pending.Count > 0)
        {
            var (path, ex) = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ($"{path}.Message", ex.Message);
            yield return ($"{path}.ToString()", ex.ToString());
            if (ex.Source != null) yield return ($"{path}.Source", ex.Source);
            if (ex.HelpLink != null) yield return ($"{path}.HelpLink", ex.HelpLink);
            foreach (System.Collections.DictionaryEntry entry in ex.Data)
            {
                yield return ($"{path}.Data[{entry.Key}]", $"{entry.Key}={entry.Value}");
            }
            if (ex is BlobStorageException blob && blob.ReferenceKey != null)
            {
                yield return ($"{path}.ReferenceKey", blob.ReferenceKey);
            }
            if (ex is DynamoDbMappingException mapping)
            {
                foreach (var kvp in mapping.Context)
                {
                    yield return ($"{path}.Context[{kvp.Key}]", $"{kvp.Key}={kvp.Value}");
                }
                foreach (var kvp in mapping.DynamoDbItem ?? new Dictionary<string, AttributeValue>())
                {
                    var stored = kvp.Value.B != null
                        ? Encoding.UTF8.GetString(kvp.Value.B.ToArray())
                        : kvp.Value.S ?? kvp.Value.N ?? string.Empty;
                    yield return ($"{path}.DynamoDbItem[{kvp.Key}]", stored);
                }
            }
            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Push(($"{path}.InnerExceptions[{inner.GetType().Name}]", inner));
                }
            }
            if (ex.InnerException != null)
            {
                pending.Push(($"{path}.InnerException[{ex.InnerException.GetType().Name}]", ex.InnerException));
            }
        }
    }
    /// <summary>Every exception of the chain: the exception, its inner exceptions and the members of every aggregate exception.</summary>
    public static IEnumerable<Exception> ChainOf(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Exception>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var ex = pending.Pop();
            if (!seen.Add(ex)) continue;
            yield return ex;
            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions) pending.Push(inner);
            }
            if (ex.InnerException != null) pending.Push(ex.InnerException);
        }
    }
    /// <summary>
    /// Requires that no string of the exception (when there is one) and no call of the logger (message, arguments, exception
    /// chain) holds the marker, in any case.
    /// </summary>
    public static void AssertNoMarker(Exception? caught, RecordingLogger? logger, params string[] extraMarkers)
    {
        var strings = new List<(string Where, string Text)>();
        if (caught != null)
        {
            strings.AddRange(ChainStrings(caught));
        }
        if (logger != null)
        {
            strings.AddRange(logger.Strings());
        }
        var markers = Markers.Concat(extraMarkers).ToArray();
        var leaks = strings
            .Where(s => markers.Any(m => s.Text.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(s => $"{s.Where}: {Shorten(s.Text)}")
            .ToList();
        leaks.Should().BeEmpty("no string of the exception chain or of a log call may hold the value");
    }
    public static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "...";
}
/// <summary>A logger that records every call with its message, its arguments and its exception.</summary>
internal sealed class RecordingLogger : IDynamoDbLogger
{
    private readonly List<Entry> _entries = new();
    public IReadOnlyList<Entry> Entries => _entries;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void LogTrace(int eventId, string message, params object[] args) => Add(LogLevel.Trace, eventId, null, message, args);
    public void LogDebug(int eventId, string message, params object[] args) => Add(LogLevel.Debug, eventId, null, message, args);
    public void LogInformation(int eventId, string message, params object[] args) => Add(LogLevel.Information, eventId, null, message, args);
    public void LogWarning(int eventId, string message, params object[] args) => Add(LogLevel.Warning, eventId, null, message, args);
    public void LogError(int eventId, string message, params object[] args) => Add(LogLevel.Error, eventId, null, message, args);
    public void LogError(int eventId, Exception exception, string message, params object[] args) => Add(LogLevel.Error, eventId, exception, message, args);
    public void LogCritical(int eventId, Exception exception, string message, params object[] args) => Add(LogLevel.Critical, eventId, exception, message, args);
    private void Add(LogLevel level, int eventId, Exception? exception, string message, object[] args) =>
        _entries.Add(new Entry(level, eventId, message, args, exception));
    /// <summary>Every string of every call: the message, each argument, and the whole chain of the exception.</summary>
    public IEnumerable<(string Where, string Text)> Strings()
    {
        foreach (var entry in _entries)
        {
            yield return ($"log {entry.EventId} message", entry.Message);
            for (var i = 0; i < entry.Args.Length; i++)
            {
                yield return ($"log {entry.EventId} arg[{i}]", entry.Args[i]?.ToString() ?? string.Empty);
            }
            if (entry.Exception != null)
            {
                foreach (var s in LeakChain.ChainStrings(entry.Exception))
                {
                    yield return ($"log {entry.EventId} exception: {s.Where}", s.Text);
                }
            }
        }
    }
    public sealed record Entry(LogLevel Level, int EventId, string Message, object[] Args, Exception? Exception);
}
