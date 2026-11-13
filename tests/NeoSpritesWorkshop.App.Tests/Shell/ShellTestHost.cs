using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Settings;
using NeoSpritesWorkshop.App.ViewModels;
using NeoSpritesWorkshop.App.Views;

namespace NeoSpritesWorkshop.App.Tests.Shell;

/// <summary>Scripted <see cref="IDialogService"/> for tests.</summary>
internal sealed class FakeDialogService : IDialogService
{
    public Queue<int> Answers { get; } = new();

    public Queue<string?> SavePaths { get; } = new();

    public Queue<string?> OpenPaths { get; } = new();

    public List<(string Title, string Message)> Messages { get; } = [];

    public List<string> Questions { get; } = [];

    /// <summary>Choices offered by each <see cref="AskAsync"/> call.</summary>
    public List<IReadOnlyList<string>> Choices { get; } = [];

    /// <summary>Titles of the save pickers shown.</summary>
    public List<string> SavePickerTitles { get; } = [];

    public Task<string?> PickProjectToOpenAsync() => Task.FromResult(OpenPaths.Count > 0 ? OpenPaths.Dequeue() : null);

    public Task<string?> PickProjectToSaveAsync(string title, string? suggestedPath)
    {
        SavePickerTitles.Add(title);
        return Task.FromResult(SavePaths.Count > 0 ? SavePaths.Dequeue() : null);
    }

    public Task<string?> PickFolderAsync(string title, string? startDirectory) => Task.FromResult<string?>(null);

    public Task ShowMessageAsync(string title, string message, DialogSeverity severity = DialogSeverity.Information)
    {
        Messages.Add((title, message));
        return Task.CompletedTask;
    }

    public Task<int> AskAsync(string title, string message, IReadOnlyList<string> choices, int cancelIndex, DialogSeverity severity = DialogSeverity.Information)
    {
        Questions.Add(message);
        Choices.Add(choices);
        return Task.FromResult(Answers.Count > 0 ? Answers.Dequeue() : cancelIndex);
    }
}

/// <summary>Builds the real container with a temporary configuration directory and a fake dialog service.</summary>
internal sealed class ShellTestHost : IDisposable
{
    public ShellTestHost(
        bool firstRunCompleted = true,
        StartupOptions? startup = null,
        IReadOnlyList<IShellModule>? modules = null,
        Action<AppSettings>? configureSettings = null,
        string? configDirectory = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ConfigDirectory = configDirectory ?? Path.Combine(Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));
        var settings = new JsonSettingsService(ConfigDirectory);
        settings.Current.FirstRunCompleted = firstRunCompleted;
        configureSettings?.Invoke(settings.Current);
        Services = AppServices.Build(new AppServicesOptions
        {
            ConfigDirectory = ConfigDirectory,
            Settings = settings,
            Startup = startup ?? StartupOptions.Empty,
            Modules = modules ?? [],
            Configure = s =>
            {
                s.AddSingleton<IDialogService>(Dialogs);
                configureServices?.Invoke(s);
            },
        });
    }

    public string ConfigDirectory { get; }

    public ServiceProvider Services { get; }

    public FakeDialogService Dialogs { get; } = new();

    public MainWindowViewModel ViewModel => Services.GetRequiredService<MainWindowViewModel>();

    public ISettingsService Settings => Services.GetRequiredService<ISettingsService>();

    /// <summary>Creates, shows and initializes the main window.</summary>
    public MainWindow ShowWindow()
    {
        var window = App.CreateMainWindow(Services);
        _windows.Add(window);
        window.Show();
        Pump();
        return window;
    }

    private readonly List<Window> _windows = [];

    /// <summary>Runs pending dispatcher jobs and a layout/render pass.</summary>
    public static void Pump()
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Pumps the dispatcher until <paramref name="condition"/> holds, or fails after 10 s (background work may be slow
    /// on a loaded CI runner).
    /// </summary>
    public static void PumpUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }

        Assert.True(condition(), "Condition not reached");
        Pump();
    }

    public void Dispose()
    {
        // Hide (not Close: no confirmation) so no layout pass touches the disposed container.
        foreach (var window in _windows)
        {
            window.Hide();
        }

        Services.Dispose();
        try
        {
            Directory.Delete(ConfigDirectory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal static class TreeExtensions
{
    public static T? FindDescendant<T>(this Visual root, Func<T, bool>? predicate = null)
        where T : Visual =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => predicate?.Invoke(c) ?? true);

    public static T? FindLogical<T>(this ILogical root, Func<T, bool>? predicate = null)
        where T : class, ILogical =>
        root.GetLogicalDescendants().OfType<T>().FirstOrDefault(c => predicate?.Invoke(c) ?? true);

    public static T Named<T>(this Window window, string name)
        where T : Control =>
        window.FindControl<T>(name) ?? throw new InvalidOperationException($"Control {name} not found");
}
