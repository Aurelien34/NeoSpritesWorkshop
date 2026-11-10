using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Mame;
using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App.ViewModels;

/// <summary>First-run wizard (ux-spec P1.1): MAME directory, executable, validation.</summary>
public sealed partial class FirstRunViewModel : OverlayViewModel
{
    private readonly ISettingsService _settings;
    private readonly IMameService _mame;
    private readonly IDialogService _dialogs;
    private int _validationVersion;

    public FirstRunViewModel(ISettingsService settings, IMameService mame, IDialogService dialogs)
    {
        _settings = settings;
        _mame = mame;
        _dialogs = dialogs;
        MameDirectory = settings.Current.MameDirectory ?? mame.SuggestDirectory() ?? string.Empty;
        ExecutableName = settings.Current.MameExecutable;
    }

    public override string Title => Loc.Get("FirstRun_Title");

    [ObservableProperty]
    public partial string MameDirectory { get; set; }

    [ObservableProperty]
    public partial string ExecutableName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    public partial string? ValidationMessage { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FinishCommand))]
    public partial bool IsValid { get; private set; }

    [ObservableProperty]
    public partial bool IsValidating { get; private set; }

    public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);

    partial void OnMameDirectoryChanged(string value) => Invalidate();

    partial void OnExecutableNameChanged(string value) => Invalidate();

    private void Invalidate()
    {
        IsValid = false;
        ValidationMessage = null;
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var folder = await _dialogs.PickFolderAsync(Loc.Get("FirstRun_PickFolder"), MameDirectory);
        if (folder is not null)
        {
            MameDirectory = folder;
            await ValidateAsync();
        }
    }

    [RelayCommand]
    private async Task DetectAsync()
    {
        var suggestion = _mame.SuggestDirectory();
        if (suggestion is null)
        {
            ValidationMessage = Loc.Get("FirstRun_NotDetected");
            return;
        }

        MameDirectory = suggestion;
        await ValidateAsync();
    }

    [RelayCommand]
    public async Task ValidateAsync()
    {
        var version = ++_validationVersion;
        IsValidating = true;
        try
        {
            var result = await _mame.ValidateAsync(MameDirectory, ExecutableName);
            if (version != _validationVersion)
            {
                return;
            }

            IsValid = result.IsValid;
            ValidationMessage = Describe(result);
        }
        finally
        {
            IsValidating = false;
        }
    }

    public static string Describe(MameValidationResult result) => result.Status switch
    {
        MameValidationStatus.Ok when result.Version is not null => Loc.Format("Mame_Valid_Version", result.ExecutablePath, result.Version),
        MameValidationStatus.Ok => Loc.Format("Mame_Valid", result.ExecutablePath),
        MameValidationStatus.DirectoryNotFound => Loc.Get("Mame_DirectoryNotFound"),
        MameValidationStatus.ExecutableNotFound => Loc.Format("Mame_ExecutableNotFound", result.ExecutablePath),
        MameValidationStatus.VersionNotSupported => Loc.Format("Mame_VersionNotSupported", result.Version),
        _ => result.Status.ToString(),
    };

    [RelayCommand(CanExecute = nameof(IsValid))]
    private void Finish()
    {
        _settings.Current.MameDirectory = MameDirectory;
        _settings.Current.MameExecutable = ExecutableName;
        _settings.Current.FirstRunCompleted = true;
        _settings.Save();
        Complete(true);
    }

    /// <summary>Skips the wizard: MAME features stay unavailable until configured in the settings.</summary>
    [RelayCommand]
    private void Skip()
    {
        _settings.Current.FirstRunCompleted = true;
        _settings.Save();
        Complete(false);
    }
}
