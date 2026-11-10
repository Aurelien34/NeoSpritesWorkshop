using System.Collections.ObjectModel;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace NeoSpritesWorkshop.App.Services.Logging;

/// <summary>One line of the Journal panel.</summary>
public sealed record JournalEntry(DateTime Time, LogLevel Level, string Category, string Message)
{
    public string TimeText => Time.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    public string LevelText => RollingFileLoggerProvider.LevelTag(Level);

    public bool IsWarning => Level == LogLevel.Warning;

    public bool IsError => Level >= LogLevel.Error;
}

/// <summary>
/// In-memory journal shown by the Journal panel. Entries may be added from any thread; the
/// observable collection is only modified on the UI thread.
/// </summary>
public sealed class JournalSink
{
    public const int Capacity = 2000;

    public ObservableCollection<JournalEntry> Entries { get; } = [];

    public void Add(JournalEntry entry)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            AddCore(entry);
        }
        else
        {
            Dispatcher.UIThread.Post(() => AddCore(entry));
        }
    }

    public void Clear() => Entries.Clear();

    private void AddCore(JournalEntry entry)
    {
        Entries.Add(entry);
        while (Entries.Count > Capacity)
        {
            Entries.RemoveAt(0);
        }
    }
}

/// <summary>Logger provider that feeds the <see cref="JournalSink"/>.</summary>
public sealed class JournalLoggerProvider(JournalSink sink, LogLevel minimumLevel = LogLevel.Information) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new JournalLogger(sink, ShortCategory(categoryName), minimumLevel);

    public void Dispose()
    {
    }

    private static string ShortCategory(string category)
    {
        var dot = category.LastIndexOf('.');
        return dot >= 0 ? category[(dot + 1)..] : category;
    }

    private sealed class JournalLogger(JournalSink sink, string category, LogLevel minimumLevel) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (exception is not null)
            {
                message += " — " + exception.Message;
            }

            sink.Add(new JournalEntry(DateTime.Now, logLevel, category, message));
        }
    }
}
