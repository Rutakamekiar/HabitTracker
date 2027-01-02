using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace HabitTracker.Tests.Infrastructure;

/// <summary>Collects the errors that the bot logs: it catches most exceptions, so a test would not notice them.</summary>
public sealed class ErrorLog : ILoggerProvider, ILogger
{
    private readonly ConcurrentQueue<string> _errors = new();
    private readonly ConcurrentQueue<string> _expected = new();

    public string[] Unexpected => _errors.Where(error => !_expected.Any(error.Contains)).ToArray();

    public bool Contains(string text) => _errors.Any(x => x.Contains(text));

    public void Expect(string text) => _expected.Enqueue(text);

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            _errors.Enqueue($"{formatter(state, exception)}\n{exception}");
        }
    }

    public void Dispose()
    {
    }
}
