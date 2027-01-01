using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace GuidanceAssistant.IntegrationTests.Asking;

/// <summary>Keeps every line a host writes to its log, with the scopes it is written in.</summary>
internal sealed class LogLines : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<string> _lines = [];
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public IReadOnlyCollection<string> Lines => _lines;

    public ILogger CreateLogger(string categoryName) => new Logger(this);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    private string Scopes()
    {
        StringBuilder text = new();
        _scopes.ForEachScope(
            static (scope, text) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object>> pairs)
                    text.AppendJoin("", pairs.Select(pair => $" [{pair.Key}={pair.Value}]"));
            },
            text);
        return text.ToString();
    }

    private sealed class Logger(LogLines log) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => log._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            log._lines.Enqueue($"{logLevel}: {formatter(state, exception)}{log.Scopes()} {exception}");
    }
}
