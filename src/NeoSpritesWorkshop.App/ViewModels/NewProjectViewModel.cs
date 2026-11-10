using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Mame;

namespace NeoSpritesWorkshop.App.ViewModels;

/// <summary>New project page (ux-spec P1.2): choice of the game, with search on code and full title.</summary>
public sealed partial class NewProjectViewModel : OverlayViewModel
{
    private readonly IMameService _mame;
    private readonly MameLocation _location;
    private readonly ILogger<NewProjectViewModel> _logger;
    private IReadOnlyList<GameInfo> _allGames = [];

    public NewProjectViewModel(IMameService mame, MameLocation location, ILogger<NewProjectViewModel> logger)
    {
        _mame = mame;
        _location = location;
        _logger = logger;
    }

    public override string Title => Loc.Get("NewProject_Title");

    public ObservableCollection<GameInfo> Games { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial GameInfo? SelectedGame { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial string? Message { get; private set; }

    /// <summary>The chosen game once the page is accepted.</summary>
    public GameInfo? Result { get; private set; }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            _allGames = await _mame.GetAvailableGamesAsync(_location.Directory ?? string.Empty, _location.Executable);
            Message = _allGames.Count == 0 ? Loc.Get("NewProject_NoGames") : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _logger.LogError(ex, "Could not list the games");
            _allGames = [];
            Message = Loc.Get("NewProject_ListError");
        }
        finally
        {
            IsLoading = false;
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var selected = SelectedGame;
        Games.Clear();
        var query = SearchText.Trim();
        foreach (var game in _allGames)
        {
            if (query.Length == 0
                || game.Code.Contains(query, StringComparison.OrdinalIgnoreCase)
                || game.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                Games.Add(game);
            }
        }

        SelectedGame = selected is not null && Games.Contains(selected) ? selected : Games.FirstOrDefault();
    }

    private bool CanCreate() => SelectedGame is not null;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        Result = SelectedGame;
        Complete(true);
    }

    [RelayCommand]
    private void Cancel() => Complete(false);
}
