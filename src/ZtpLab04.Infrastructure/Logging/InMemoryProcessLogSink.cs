using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using ZtpLab04.Application.Dtos;
using ZtpLab04.Application.Logging;

namespace ZtpLab04.Infrastructure.Logging;

/// <summary>
/// Thread-safe ring-buffer sink and <see cref="ILoggerProvider"/> that records all process log entries in English
/// both to memory (accessible via REST API) and to an optional log file on disk.
/// </summary>
public sealed class InMemoryProcessLogSink : IProcessLogSink, ILoggerProvider
{
    private readonly ConcurrentQueue<ProcessLogEntryDto> _entries = new();
    private readonly int _maxCapacity;
    private readonly string? _logFilePath;
    private readonly object _fileWriteLock = new();

    public InMemoryProcessLogSink(int maxCapacity = 1000, string? logFilePath = null)
    {
        _maxCapacity = maxCapacity;
        _logFilePath = logFilePath;

        if (!string.IsNullOrWhiteSpace(_logFilePath))
        {
            string? dir = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }

    public void Record(string level, string category, string message)
    {
        var entry = new ProcessLogEntryDto(
            TimestampUtc: DateTimeOffset.UtcNow,
            Level: level,
            Category: category,
            Message: message);

        _entries.Enqueue(entry);
        while (_entries.Count > _maxCapacity && _entries.TryDequeue(out _))
        {
        }

        if (!string.IsNullOrWhiteSpace(_logFilePath))
        {
            string line = $"[{entry.TimestampUtc:yyyy-MM-dd HH:mm:ss.fff} UTC] [{entry.Level}] [{entry.Category}] {entry.Message}{Environment.NewLine}";
            lock (_fileWriteLock)
            {
                try
                {
                    File.AppendAllText(_logFilePath, line);
                }
                catch
                {
                    // Ignore transient file contention during parallel unit tests
                }
            }
        }
    }

    public IReadOnlyList<ProcessLogEntryDto> GetEntries(int maxEntries = 200)
    {
        return _entries
            .Reverse()
            .Take(Math.Clamp(maxEntries, 1, _maxCapacity))
            .ToList();
    }

    public ILogger CreateLogger(string categoryName) => new ProcessSinkLogger(categoryName, this);

    public void Dispose()
    {
    }

    private sealed class ProcessSinkLogger(string categoryName, InMemoryProcessLogSink sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            // Capture application and infrastructure logs
            if (!categoryName.StartsWith("ZtpLab04", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string msg = formatter(state, exception);
            if (exception is not null)
            {
                msg = $"{msg} | Exception: {exception.Message}";
            }

            sink.Record(logLevel.ToString().ToUpperInvariant(), categoryName, msg);
        }
    }
}
