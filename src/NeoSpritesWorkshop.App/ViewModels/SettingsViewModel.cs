using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Mame;
using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App.ViewModels;

/// <summary>A theme choice in the settings.</summary>
public sealed record ThemeOption(AppTheme Theme, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Settings page: MAME, ROM cache, theme (applied live), language (applied at restart).</summary>
public sealed partial class SettingsViewModel : OverlayViewModel
{
    private readonly ISettingsService _settings;
    private readonly IThemeService _theme;
    private readonly IMameService _mame;
    private readonly IDialogService _dialogs;
    private readonly AppTheme _initialTheme;
    private readonly string _initialLanguage;

    public SettingsViewModel(ISettingsService settings, IThemeService theme, IMameService mame, IDialogService dialogs, MameLocation location)
    {
        _settings = settings;
        _theme = theme;
        _mame = mame;
        _dialogs = dialogs;
        var s = settings.Current;
        MameDirectory = s.MameDirectory ?? string.Empty;
        MameExecutable = s.MameExecutable;
        RomCacheDirectory = s.RomCacheDirectory ?? string.Empty;
        SessionOverride = location.SessionOverride;
        _initialTheme = s.Theme;
        _initialLanguage = Loc.Normalize(s.Language);
        Themes =
        [
            new(AppTheme.Dark, Loc.Get("Theme_Dark")),
            new(AppTheme.Light, Loc.Get("Theme_Light")),
            new(AppTheme.System, Loc.Get("Theme_System")),
        ];
        SelectedTheme = Themes.First(t => t.Theme == s.Theme);
        SelectedLanguage = Languages.First(l => l.CultureName == _initialLanguage);
    }

    public override string Title => Loc.Get("Settings_Title");

    public IReadOnlyList<ThemeOption> Themes { get; }

    public IReadOnlyList<LanguageOption> Languages => Loc.SupportedLanguages;

    /// <summary>MAME directory forced by the command line for this session (shown as a notice).</summary>
    public string? SessionOverride { get; }

    public bool HasSessionOverride => SessionOverride is not null;

    public string RomCacheWatermark => AppPaths.DefaultRomCacheDirectory;

    [ObservableProperty]
    public partial string MameDirectory { get; set; }

    [ObservableProperty]
    public partial string MameExecutable { get; set; }

    [ObservableProperty]
    public partial string RomCacheDirectory { get; set; }

    [ObservableProperty]
    public partial ThemeOption SelectedTheme { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RestartRequired))]
    public partial LanguageOption SelectedLanguage { get; set; }

    [ObservableProperty]
    public partial string? ValidationMessage { get; private set; }

    public bool RestartRequired => SelectedLanguage.CultureName != _initialLanguage;

    partial void OnSelectedThemeChanged(ThemeOption value) => _theme.Apply(value.Theme);

    [RelayCommand]
    private async Task BrowseMameAsync()
    {
        var folder = await _dialogs.PickFolderAsync(Loc.Get("FirstRun_PickFolder"), MameDirectory);
        if (folder is not null)
        {
            MameDirectory = folder;
            await ValidateMameAsync();
        }
    }

    [RelayCommand]
    private async Task BrowseRomCacheAsync()
    {
        var folder = await _dialogs.PickFolderAsync(Loc.Get("Settings_RomCache"), RomCacheDirectory);
        if (folder is not null)
        {
            RomCacheDirectory = folder;
        }
    }

    [RelayCommand]
    private async Task ValidateMameAsync()
    {
        var result = await _mame.ValidateAsync(MameDirectory, MameExecutable);
        ValidationMessage = FirstRunViewModel.Describe(result);
    }

    [RelayCommand]
    private void Save()
    {
        var s = _settings.Current;
        s.MameDirectory = string.IsNullOrWhiteSpace(MameDirectory) ? null : MameDirectory.Trim();
        s.MameExecutable = string.IsNullOrWhiteSpace(MameExecutable) ? AppSettings.DefaultMameExecutable : MameExecutable.Trim();
        s.RomCacheDirectory = string.IsNullOrWhiteSpace(RomCacheDirectory) ? null : RomCacheDirectory.Trim();
        s.Theme = SelectedTheme.Theme;
        s.Language = SelectedLanguage.CultureName;
        _settings.Save();
        Complete(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        _theme.Apply(_initialTheme);
        Complete(false);
    }
}
