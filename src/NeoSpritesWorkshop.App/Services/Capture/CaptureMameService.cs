using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using NeoGeo.Mame;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Mame;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>State of the MAME session driven by the application.</summary>
public enum MameRunState
{
    /// <summary>No MAME launched by the application.</summary>
    Stopped,

    /// <summary>MAME started, the plugin has not answered yet.</summary>
    Starting,

    /// <summary>The <c>nsworkshop</c> plugin is alive: captures and commands work.</summary>
    Running,
}

/// <summary>A capture file arrived from MAME (UI thread).</summary>
public sealed class CaptureArrivedUiEventArgs(string path, string game) : EventArgs
{
    public string Path { get; } = path;

    public string Game { get; } = game;
}

/// <summary>
/// Drives MAME for the capture workflow and implements the toolbar actions of the shell (<see cref="IMameActions"/>:
/// "Launch MAME" F5, "Capture" F9): launches the game of the project with the <c>nsworkshop</c> plugin, follows the
/// plugin state, sends capture commands, and dumps the ROM cache of the game the first time (with progress).
/// Every property and event is updated on the UI thread.
/// </summary>
public sealed partial class CaptureMameService : ObservableObject, IMameActions, IDisposable
{
    private readonly IProjectSession _session;
    private readonly MameLocation _location;
    private readonly CapturePaths _paths;
    private readonly ICaptureLibrary _library;
    private readonly ICaptureRomProvider _roms;
    private readonly IDialogService _dialogs;
    private readonly IStatusService _status;
    private readonly ILogger<CaptureMameService> _logger;
    private MameLauncher? _launcher;
    private string? _launcherExecutable;
    private MameSession? _mameSession;
    private bool _dumpRequested;

    public CaptureMameService(
        IProjectSession session,
        MameLocation location,
        CapturePaths paths,
        ICaptureLibrary library,
        ICaptureRomProvider roms,
        IDialogService dialogs,
        IStatusService status,
        ILogger<CaptureMameService> logger)
    {
        _session = session;
        _location = location;
        _paths = paths;
        _library = library;
        _roms = roms;
        _dialogs = dialogs;
        _status = status;
        _logger = logger;
        _session.PropertyChanged += OnSessionPropertyChanged;
        UpdateStateText();
    }

    /// <summary>Launch MAME in a window (default) rather than full screen.</summary>
    [ObservableProperty]
    public partial bool LaunchWindowed { get; set; } = true;

    /// <summary>Launch MAME with its debugger (it then starts paused).</summary>
    [ObservableProperty]
    public partial bool LaunchDebug { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(IsPluginAlive), nameof(IsStarting))]
    public partial MameRunState State { get; private set; }

    /// <summary>Game running in MAME, or null.</summary>
    [ObservableProperty]
    public partial string? RunningGame { get; private set; }

    /// <summary>Short state text ("MAME not running", "Plugin active (pbobblen)"…).</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDumping { get; private set; }

    /// <summary>Progress of the ROM dump, 0–1.</summary>
    [ObservableProperty]
    public partial double DumpProgress { get; private set; }

    [ObservableProperty]
    public partial string? DumpText { get; private set; }

    public bool IsRunning => State != MameRunState.Stopped;

    public bool IsPluginAlive => State == MameRunState.Running;

    public bool IsStarting => State == MameRunState.Starting;

    public bool CanLaunch => true;

    public bool CanCapture => true;

    /// <summary>A capture file arrived from MAME (shortcut, plugin menu or <see cref="CaptureAsync"/>).</summary>
    public event EventHandler<CaptureArrivedUiEventArgs>? CaptureArrived;

    /// <summary>Game of the open project (lower case), or null.</summary>
    public string? ProjectGame =>
        string.IsNullOrWhiteSpace(_session.Project?.GameCode) ? null : _session.Project!.GameCode.Trim().ToLowerInvariant();

    public async Task LaunchAsync(CancellationToken cancellationToken = default)
    {
        if (_mameSession is { HasExited: false })
        {
            _status.Message = Loc.Format("Capture_MameAlreadyRunning", _mameSession.Game);
            return;
        }

        var game = ProjectGame;
        if (game is null)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_LaunchTitle"), Loc.Get("Capture_NoProjectGame"), DialogSeverity.Warning);
            return;
        }

        var mame = string.IsNullOrWhiteSpace(_location.Directory) || !Directory.Exists(_location.Directory)
            ? null
            : MameInstallation.FromDirectory(_location.Directory, _location.Executable);
        if (mame is null)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_LaunchTitle"), Loc.Get("Capture_NoMame"), DialogSeverity.Warning);
            return;
        }

        try
        {
            if (_launcher is null || !string.Equals(_launcherExecutable, mame.ExecutablePath, StringComparison.Ordinal))
            {
                _launcher?.Dispose();
                _launcher = new MameLauncher(mame);
                _launcherExecutable = mame.ExecutablePath;
            }

            var options = new MameLaunchOptions
            {
                ExchangeDirectory = _paths.GetExchangeDirectory(game),
                RomCacheDirectory = _location.RomCacheDirectory,
                Window = LaunchWindowed,
                Debug = LaunchDebug,
            };
            DetachSession();
            var session = _launcher.Launch(game, options);
            AttachSession(session);
            _library.SetGame(game);
            _logger.LogInformation("MAME launched: {Game} (pid {Pid})", game, session.ProcessId);
            _status.Message = Loc.Format("Capture_MameLaunched", game);
        }
        catch (Exception ex) when (ex is MameException or InvalidOperationException or IOException
                                       or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _logger.LogError(ex, "Cannot launch MAME for {Game}", game);
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_LaunchTitle"), Loc.Format("Capture_LaunchFailed", ex.Message), DialogSeverity.Error);
        }
    }

    public async Task CaptureAsync(CancellationToken cancellationToken = default)
    {
        var session = _mameSession;
        if (session is null || session.HasExited)
        {
            _status.Message = Loc.Get("Capture_LaunchMameFirst");
            return;
        }

        try
        {
            _status.Message = Loc.Get("Capture_Capturing");
            var path = await session.Channel.CaptureAsync(ct: cancellationToken);
            _status.Message = Loc.Format("Capture_Captured", Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is PluginChannelException or TimeoutException or IOException)
        {
            _logger.LogError(ex, "Capture failed");
            _status.Message = Loc.Format("Capture_CaptureFailed", ex.Message);
        }
    }

    /// <summary>Asks MAME to quit (exit command, then kill if it does not answer).</summary>
    public async Task StopAsync()
    {
        if (_mameSession is { HasExited: false } session)
        {
            await session.StopAsync();
        }
    }

    public void Dispose()
    {
        _session.PropertyChanged -= OnSessionPropertyChanged;
        DetachSession();
        _launcher?.Dispose();
        _launcher = null;
    }

    private void AttachSession(MameSession session)
    {
        _mameSession = session;
        _dumpRequested = false;
        RunningGame = session.Game;
        State = MameRunState.Starting;
        session.Channel.StatusChanged += OnStatusChanged;
        session.Channel.CaptureArrived += OnCaptureArrived;
        session.Exited += OnExited;
        UpdateStateText();
        if (session.Channel.Status is { } status)
        {
            OnStatusChanged(session.Channel, status);
        }
    }

    private void DetachSession()
    {
        if (_mameSession is { } session)
        {
            session.Channel.StatusChanged -= OnStatusChanged;
            session.Channel.CaptureArrived -= OnCaptureArrived;
            session.Exited -= OnExited;
            session.Dispose();
            _mameSession = null;
        }
    }

    private void OnStatusChanged(object? sender, PluginStatus status) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_mameSession is not { } session || session.Channel != sender)
            {
                return;
            }

            State = status.Alive ? MameRunState.Running : MameRunState.Starting;
            UpdateStateText();
            if (status.Alive && !_dumpRequested)
            {
                _dumpRequested = true;
                _ = EnsureRomCacheAsync(session, status.MameVersion);
            }
        });

    private void OnCaptureArrived(object? sender, CaptureArrivedEventArgs e)
    {
        var game = (sender as PluginChannel) == _mameSession?.Channel ? _mameSession?.Game : null;
        _library.Refresh();
        Dispatcher.UIThread.Post(() =>
        {
            _logger.LogInformation("Capture arrived: {Path}", e.Path);
            CaptureArrived?.Invoke(this, new CaptureArrivedUiEventArgs(e.Path, game ?? RunningGame ?? string.Empty));
        });
    }

    private void OnExited(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_mameSession is not { } session || !ReferenceEquals(sender, session))
            {
                return;
            }

            var code = session.ExitCode;
            _logger.LogInformation("MAME exited (code {Code})", code);
            DetachSession();
            State = MameRunState.Stopped;
            RunningGame = null;
            IsDumping = false;
            UpdateStateText();
            _status.Message = Loc.Format("Capture_MameExited", code?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?");
        });

    /// <summary>Dumps the ROM regions of the running game the first time (or when the cache was made by another MAME version).</summary>
    private async Task EnsureRomCacheAsync(MameSession session, string? mameVersion)
    {
        var cache = _roms.Cache;
        try
        {
            var state = await Task.Run(() => cache.GetState(session.Game, mameVersion));
            if (state == RomCacheState.Valid)
            {
                return;
            }

            IsDumping = true;
            DumpProgress = 0;
            DumpText = Loc.Get("Capture_DumpStarting");
            var progress = new Progress<RomCacheProgress>(p =>
            {
                DumpProgress = p.Fraction;
                DumpText = Loc.Format("Capture_DumpProgress", p.Region ?? string.Empty, (int)Math.Round(p.Fraction * 100));
            });
            var result = await cache.EnsureAsync(session.Channel, session.Game, mameVersion, progress);
            _logger.LogInformation("ROM cache of {Game} ready in {Directory} (dumped: {Dumped})", result.Game, result.Directory, result.Dumped);
            _status.Message = Loc.Format("Capture_DumpDone", session.Game);
            _roms.Invalidate(session.Game);
        }
        catch (Exception ex) when (ex is PluginChannelException or NeoGeo.Core.Rom.Sources.RomLoadException or IOException
                                       or UnauthorizedAccessException or TimeoutException or OperationCanceledException)
        {
            _logger.LogError(ex, "ROM dump failed for {Game}", session.Game);
            _status.Message = Loc.Format("Capture_DumpFailed", ex.Message);
        }
        finally
        {
            IsDumping = false;
            DumpText = null;
        }
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ProjectGame));
        UpdateStateText();
    }

    private void UpdateStateText() =>
        StateText = State switch
        {
            MameRunState.Running => Loc.Format("Capture_StatePluginAlive", RunningGame ?? string.Empty),
            MameRunState.Starting => Loc.Format("Capture_StateStarting", RunningGame ?? string.Empty),
            _ => Loc.Get("Capture_StateStopped"),
        };
}
