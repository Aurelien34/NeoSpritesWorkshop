using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NeoSpritesWorkshop.App.Controls.AnimationBar;

/// <summary>
/// Auto-animation playback shared by the scene editor and the capture view (T24): play/pause (P), previous and next
/// frame, the 3-bit counter (0–7) and the speed. Like the LSPC (MAME <c>neogeo_spr.cpp</c>, <c>buffer_vram</c>), the
/// counter advances once every <c>speed + 1</c> video frames. The video frame rate is <see cref="FrameRate"/> = 60 Hz:
/// the real NeoGeo runs at ≈ 59.19 Hz (6 MHz pixel clock, 384 × 264 pixels per frame); the 1.4 % gap is invisible in a
/// preview and 60 Hz matches the display refresh of most monitors (steadier timer).
/// The owner renders with <see cref="Counter"/> as <c>RenderOptions.AutoAnimFrameOverride</c> on <see cref="FrameChanged"/>.
/// </summary>
public sealed partial class AnimationPlayerViewModel : ObservableObject, IDisposable
{
    /// <summary>Video frames per second of the playback (approximation of the NeoGeo's ≈ 59.19 Hz).</summary>
    public const double FrameRate = 60;

    /// <summary>Highest speed value (8-bit field of <c>REG_LSPCMODE</c>).</summary>
    public const int MaxSpeed = 255;

    private readonly IAnimationTicker _ticker;
    private int _countdown;
    private bool _syncing;

    /// <param name="ticker">Video frame clock; null = a <see cref="DispatcherTimer"/> at <see cref="FrameRate"/>.</param>
    public AnimationPlayerViewModel(IAnimationTicker? ticker = null) => _ticker = ticker ?? new DispatcherAnimationTicker();

    /// <summary>The counter changed (step, playback, reset): render again with <see cref="Counter"/>.</summary>
    public event EventHandler? FrameChanged;

    /// <summary>The user changed <see cref="Speed"/> or <see cref="IsEnabled"/> (only when <see cref="CanEditSpeed"/>).</summary>
    public event EventHandler? SettingsEdited;

    /// <summary>The highlight option changed.</summary>
    public event EventHandler? HighlightChanged;

    /// <summary>Auto-animation counter shown (0–7).</summary>
    [ObservableProperty]
    public partial int Counter { get; private set; }

    /// <summary>
    /// The auto-animation runs (scene setting, or capture register not disabled). Otherwise the hardware shows the stored
    /// tiles: playback and steps are disabled.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TogglePlayCommand), nameof(StepForwardCommand), nameof(StepBackwardCommand))]
    public partial bool IsEnabled { get; set; }

    /// <summary>Speed (0–255): the counter advances every <c>Speed + 1</c> frames.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Period), nameof(StepDurationText))]
    public partial int Speed { get; set; }

    /// <summary>The speed and the enabled flag can be edited (scene); read only for a capture.</summary>
    [ObservableProperty]
    public partial bool CanEditSpeed { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StepForwardCommand), nameof(StepBackwardCommand))]
    [NotifyPropertyChangedFor(nameof(PlayGlyph))]
    public partial bool IsPlaying { get; private set; }

    /// <summary>The highlight check box is shown (scene).</summary>
    [ObservableProperty]
    public partial bool CanHighlight { get; set; }

    /// <summary>Tint the auto-animated tiles.</summary>
    [ObservableProperty]
    public partial bool HighlightAnimatedTiles { get; set; }

    /// <summary>Play/pause button glyph.</summary>
    public string PlayGlyph => IsPlaying ? "⏸" : "▶";

    /// <summary>Video frames per counter step.</summary>
    public int Period => Speed + 1;

    /// <summary>Duration of one counter step at <see cref="FrameRate"/>, for the tooltip ("150 ms").</summary>
    public string StepDurationText => FormattableString.Invariant($"{Period * 1000 / FrameRate:0} ms");

    partial void OnSpeedChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, MaxSpeed);
        if (clamped != value)
        {
            Speed = clamped;
            return;
        }

        if (!_syncing && CanEditSpeed)
        {
            SettingsEdited?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (!value && IsPlaying)
        {
            Pause();
        }

        if (!_syncing && CanEditSpeed)
        {
            SettingsEdited?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnHighlightAnimatedTilesChanged(bool value) => HighlightChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Loads the settings of the model (no <see cref="SettingsEdited"/>); the counter is kept unless given.</summary>
    public void Sync(bool enabled, int speed, int? counter = null)
    {
        _syncing = true;
        try
        {
            Speed = Math.Clamp(speed, 0, MaxSpeed);
            IsEnabled = enabled;
        }
        finally
        {
            _syncing = false;
        }

        if (counter is { } c && (c & 7) != Counter)
        {
            Counter = c & 7;
        }
    }

    [RelayCommand(CanExecute = nameof(IsEnabled))]
    private void TogglePlay()
    {
        if (IsPlaying)
        {
            Pause();
        }
        else
        {
            IsPlaying = true;
            _countdown = Period;
            _ticker.Start(TimeSpan.FromSeconds(1 / FrameRate), AdvanceFrame);
        }
    }

    /// <summary>Stops the playback (the counter is kept).</summary>
    public void Pause()
    {
        IsPlaying = false;
        _ticker.Stop();
    }

    private bool CanStep() => IsEnabled && !IsPlaying;

    [RelayCommand(CanExecute = nameof(CanStep))]
    private void StepForward() => SetCounter(Counter + 1);

    [RelayCommand(CanExecute = nameof(CanStep))]
    private void StepBackward() => SetCounter(Counter - 1);

    /// <summary>One video frame of playback: the counter advances every <see cref="Period"/> frames.</summary>
    public void AdvanceFrame()
    {
        if (--_countdown > 0)
        {
            return;
        }

        _countdown = Period;
        SetCounter(Counter + 1);
    }

    /// <summary>Sets the counter (masked to 0–7) and raises <see cref="FrameChanged"/>.</summary>
    public void SetCounter(int value)
    {
        Counter = value & 7;
        FrameChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops the clock (the playing state is kept, like a closed document).</summary>
    public void Dispose() => _ticker.Stop();
}

/// <summary>Video frame clock of <see cref="AnimationPlayerViewModel"/> (replaceable in tests).</summary>
public interface IAnimationTicker
{
    void Start(TimeSpan interval, Action tick);

    void Stop();
}

/// <summary><see cref="IAnimationTicker"/> on a <see cref="DispatcherTimer"/> (UI thread, render priority).</summary>
public sealed class DispatcherAnimationTicker : IAnimationTicker
{
    private DispatcherTimer? _timer;
    private Action? _tick;

    public void Start(TimeSpan interval, Action tick)
    {
        _tick = tick;
        _timer ??= new DispatcherTimer(interval, DispatcherPriority.Render, (_, _) => _tick?.Invoke());
        _timer.Interval = interval;
        _timer.Start();
    }

    public void Stop() => _timer?.Stop();
}
