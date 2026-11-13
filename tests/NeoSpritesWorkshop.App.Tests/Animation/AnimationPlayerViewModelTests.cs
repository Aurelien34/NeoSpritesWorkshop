using NeoSpritesWorkshop.App.Controls.AnimationBar;

namespace NeoSpritesWorkshop.App.Tests.Animation;

/// <summary>The shared auto-animation player (T24), with a manual clock.</summary>
public sealed class AnimationPlayerViewModelTests
{
    internal sealed class ManualTicker : IAnimationTicker
    {
        public Action? Tick { get; private set; }

        public TimeSpan Interval { get; private set; }

        public bool Running { get; private set; }

        public void Start(TimeSpan interval, Action tick) => (Interval, Tick, Running) = (interval, tick, true);

        public void Stop() => Running = false;

        public void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Tick!();
            }
        }
    }

    private static (AnimationPlayerViewModel Player, ManualTicker Ticker, List<int> Frames) Create(int speed = 3)
    {
        var ticker = new ManualTicker();
        var player = new AnimationPlayerViewModel(ticker);
        player.Sync(true, speed, 0);
        var frames = new List<int>();
        player.FrameChanged += (_, _) => frames.Add(player.Counter);
        return (player, ticker, frames);
    }

    [Fact]
    public void PlaybackRunsAt60HzAndStepsEverySpeedPlusOneFrames()
    {
        var (player, ticker, frames) = Create(speed: 3);

        player.TogglePlayCommand.Execute(null);

        Assert.True(player.IsPlaying);
        Assert.True(ticker.Running);
        Assert.Equal(TimeSpan.FromSeconds(1 / 60.0), ticker.Interval);
        Assert.Equal(60, AnimationPlayerViewModel.FrameRate);
        Assert.Equal(4, player.Period);
        ticker.Frames(3);
        Assert.Empty(frames);
        ticker.Frames(1);
        Assert.Equal([1], frames);
        ticker.Frames(4 * 8);
        Assert.Equal(1, player.Counter); // wraps at 8
        Assert.Equal(9, frames.Count);
        Assert.Equal("67 ms", player.StepDurationText);

        player.TogglePlayCommand.Execute(null);
        Assert.False(player.IsPlaying);
        Assert.False(ticker.Running);
    }

    [Fact]
    public void StepsWrapAndAreDisabledWhilePlayingOrWithoutAnimation()
    {
        var (player, _, frames) = Create();

        player.StepBackwardCommand.Execute(null);
        Assert.Equal(7, player.Counter);
        player.StepForwardCommand.Execute(null);
        player.StepForwardCommand.Execute(null);
        Assert.Equal(1, player.Counter);
        Assert.Equal([7, 0, 1], frames);

        player.TogglePlayCommand.Execute(null);
        Assert.False(player.StepForwardCommand.CanExecute(null));
        Assert.Equal("⏸", player.PlayGlyph);

        player.IsEnabled = false; // disabling pauses
        Assert.False(player.IsPlaying);
        Assert.False(player.TogglePlayCommand.CanExecute(null));
        Assert.False(player.StepBackwardCommand.CanExecute(null));
        Assert.Equal("▶", player.PlayGlyph);
    }

    [Fact]
    public void SpeedIsClampedAndUserEditsAreReportedOnlyWhenEditable()
    {
        var (player, _, _) = Create();
        var edits = 0;
        player.SettingsEdited += (_, _) => edits++;

        player.Speed = 10;
        Assert.Equal(0, edits); // capture: read only

        player.CanEditSpeed = true;
        player.Speed = 300;
        Assert.Equal(AnimationPlayerViewModel.MaxSpeed, player.Speed);
        player.IsEnabled = false;
        var afterUser = edits;
        Assert.True(afterUser >= 2);

        player.Sync(true, 12, 5); // from the model: no edit
        Assert.Equal(afterUser, edits);
        Assert.Equal((true, 12, 5), (player.IsEnabled, player.Speed, player.Counter));
    }

    [Fact]
    public void DisposeStopsTheClockButKeepsThePlayingState()
    {
        var (player, ticker, _) = Create();
        player.TogglePlayCommand.Execute(null);

        player.Dispose();

        Assert.False(ticker.Running);
        Assert.True(player.IsPlaying);
    }
}
