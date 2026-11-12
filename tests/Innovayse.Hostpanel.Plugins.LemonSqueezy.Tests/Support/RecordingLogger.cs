using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.LemonSqueezy.Tests.Support;

/// <summary>
/// A logger that keeps every formatted line with its level, so a test can assert both what a log line says and what it
/// must never carry, such as a key or a body.
/// </summary>
/// <typeparam name="T">The category type, as in <see cref="ILogger{TCategoryName}"/>.</typeparam>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    /// <summary>The recorded lines, oldest first.</summary>
    private readonly List<(LogLevel Level, string Message)> _entries = [];

    /// <summary>Gets every line written so far, oldest first.</summary>
    public IReadOnlyList<(LogLevel Level, string Message)> Entries => _entries;

    /// <summary>Gets the lines written at the warning level, oldest first.</summary>
    public IReadOnlyList<string> Warnings =>
        _entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message).ToList();

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        _entries.Add((logLevel, formatter(state, exception)));
    }
}
