using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Logging;
using MelLogLevel = Microsoft.Extensions.Logging.LogLevel;
using DynamoDbLogLevel = Oproto.FluentDynamoDb.Logging.LogLevel;

namespace Oproto.FluentDynamoDb.Logging.Extensions;

/// <summary>
/// Adapter that bridges IDynamoDbLogger to Microsoft.Extensions.Logging.ILogger.
/// Provides seamless integration with the standard .NET logging infrastructure.
/// </summary>
public class MicrosoftExtensionsLoggingAdapter : IDynamoDbLogger
{
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MicrosoftExtensionsLoggingAdapter"/> class.
    /// </summary>
    /// <param name="logger">The underlying Microsoft.Extensions.Logging.ILogger instance.</param>
    /// <exception cref="ArgumentNullException">Thrown when logger is null.</exception>
    public MicrosoftExtensionsLoggingAdapter(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public bool IsEnabled(DynamoDbLogLevel logLevel)
    {
        return _logger.IsEnabled(MapLogLevel(logLevel));
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method automatically preserves any active ILogger scopes.
    /// Scopes created via ILogger.BeginScope will be included in the log output.
    /// </remarks>
    public void LogTrace(int eventId, string message, params object[] args)
    {
        if (_logger.IsEnabled(MelLogLevel.Trace))
        {
            _logger.Log(MelLogLevel.Trace, new EventId(eventId), message, PrepareArguments(message, args));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method automatically preserves any active ILogger scopes.
    /// Scopes created via ILogger.BeginScope will be included in the log output.
    /// </remarks>
    public void LogDebug(int eventId, string message, params object[] args)
    {
        if (_logger.IsEnabled(MelLogLevel.Debug))
        {
            _logger.Log(MelLogLevel.Debug, new EventId(eventId), message, PrepareArguments(message, args));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method automatically preserves any active ILogger scopes.
    /// Scopes created via ILogger.BeginScope will be included in the log output.
    /// </remarks>
    public void LogInformation(int eventId, string message, params object[] args)
    {
        if (_logger.IsEnabled(MelLogLevel.Information))
        {
            _logger.Log(MelLogLevel.Information, new EventId(eventId), message, PrepareArguments(message, args));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method automatically preserves any active ILogger scopes.
    /// Scopes created via ILogger.BeginScope will be included in the log output.
    /// </remarks>
    public void LogWarning(int eventId, string message, params object[] args)
    {
        if (_logger.IsEnabled(MelLogLevel.Warning))
        {
            _logger.Log(MelLogLevel.Warning, new EventId(eventId), message, PrepareArguments(message, args));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method automatically preserves any active ILogger scopes.
    /// Scopes created via ILogger.BeginScope will be included in the log output.
    /// </remarks>
    public void LogError(int eventId, string message, params object[] args)
    {
        if (_logger.IsEnabled(MelLogLevel.Error))
        {
            _logger.Log(MelLogLevel.Error, new EventId(eventId), message, PrepareArguments(message, args));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method automatically preserves any active ILogger scopes.
    /// Scopes created via ILogger.BeginScope will be included in the log output.
    /// </remarks>
    public void LogError(int eventId, Exception exception, string message, params object[] args)
    {
        if (_logger.IsEnabled(MelLogLevel.Error))
        {
            _logger.Log(MelLogLevel.Error, new EventId(eventId), exception, message, PrepareArguments(message, args));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// This method automatically preserves any active ILogger scopes.
    /// Scopes created via ILogger.BeginScope will be included in the log output.
    /// </remarks>
    public void LogCritical(int eventId, Exception exception, string message, params object[] args)
    {
        if (_logger.IsEnabled(MelLogLevel.Critical))
        {
            _logger.Log(MelLogLevel.Critical, new EventId(eventId), exception, message, PrepareArguments(message, args));
        }
    }

    /// <summary>
    /// Maps DynamoDB log level to Microsoft.Extensions.Logging log level.
    /// </summary>
    private static MelLogLevel MapLogLevel(DynamoDbLogLevel logLevel)
    {
        return logLevel switch
        {
            DynamoDbLogLevel.Trace => MelLogLevel.Trace,
            DynamoDbLogLevel.Debug => MelLogLevel.Debug,
            DynamoDbLogLevel.Information => MelLogLevel.Information,
            DynamoDbLogLevel.Warning => MelLogLevel.Warning,
            DynamoDbLogLevel.Error => MelLogLevel.Error,
            DynamoDbLogLevel.Critical => MelLogLevel.Critical,
            DynamoDbLogLevel.None => MelLogLevel.None,
            _ => MelLogLevel.None
        };
    }

    /// <summary>
    /// Matches the arguments to the placeholders of the template, as the <see cref="ILogger"/> message formatter
    /// reads them: one argument for each placeholder, in order. The arguments are returned as they are when they already match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The formatter takes the Nth argument for the Nth placeholder, and it fails or leaves a property without a name
    /// when the counts differ. A log call of the library must never throw, so the missing arguments are
    /// <c>null</c> and the extra arguments are dropped.
    /// </para>
    /// <para>
    /// A template of numbered placeholders only (<c>{1} {0}</c>, <c>{0} {0}</c>) is read as <see cref="string.Format(string, object[])"/>
    /// reads it: the number selects the argument.
    /// </para>
    /// </remarks>
    private static object?[] PrepareArguments(string? message, object?[]? args)
    {
        if (args == null)
        {
            return Array.Empty<object>();
        }

        if (args.Length == 0 || message == null)
        {
            return args;
        }

        var names = ReadPlaceholderNames(message);
        if (names.Count == 0)
        {
            // Nothing to bind: a message without placeholders is logged as it is
            return Array.Empty<object>();
        }

        var indexes = new int[names.Count];
        var numbered = true;
        var inOrder = true;
        for (var i = 0; i < names.Count; i++)
        {
            if (!TryReadIndex(names[i], out indexes[i]))
            {
                numbered = false;
                break;
            }

            inOrder &= indexes[i] == i;
        }

        if (args.Length == names.Count && (!numbered || inOrder))
        {
            return args;
        }

        var matched = new object?[names.Count];
        for (var i = 0; i < matched.Length; i++)
        {
            var position = numbered ? indexes[i] : i;
            matched[i] = position < args.Length ? args[position] : null;
        }

        return matched;
    }

    private static bool TryReadIndex(string name, out int index)
    {
        index = 0;
        if (name.Length == 0 || name.Length > 5)
        {
            return false;
        }

        foreach (var c in name)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }

            index = (index * 10) + (c - '0');
        }

        return true;
    }

    /// <summary>
    /// Reads the placeholder names of a message template, the way the <see cref="ILogger"/> formatter does:
    /// <c>{{</c> and <c>}}</c> are escaped braces, and the name ends at the first <c>,</c> or <c>:</c>.
    /// </summary>
    private static List<string> ReadPlaceholderNames(string format)
    {
        var names = new List<string>();
        var end = format.Length;
        var scan = 0;
        while (scan < end)
        {
            var open = FindBraceIndex(format, '{', scan, end);
            if (open == end)
            {
                break;
            }

            var close = FindBraceIndex(format, '}', open, end);
            if (close == end)
            {
                break;
            }

            var delimiter = format.IndexOfAny(new[] { ',', ':' }, open, close - open);
            var nameEnd = delimiter < 0 ? close : delimiter;
            names.Add(format.Substring(open + 1, nameEnd - open - 1));
            scan = close + 1;
        }

        return names;
    }

    /// <summary>
    /// Finds an unescaped brace: for <c>{</c> the last of an odd run, for <c>}</c> the first of the run.
    /// Returns <paramref name="end"/> when there is none.
    /// </summary>
    private static int FindBraceIndex(string format, char brace, int start, int end)
    {
        var braceIndex = end;
        var scan = start;
        var occurrences = 0;
        while (scan < end)
        {
            if (occurrences > 0 && format[scan] != brace)
            {
                if (occurrences % 2 == 0)
                {
                    occurrences = 0;
                    braceIndex = end;
                }
                else
                {
                    break;
                }
            }
            else if (format[scan] == brace)
            {
                if (brace == '}')
                {
                    if (occurrences == 0)
                    {
                        braceIndex = scan;
                    }
                }
                else
                {
                    braceIndex = scan;
                }

                occurrences++;
            }

            scan++;
        }

        return braceIndex;
    }
}
