using Avalonia;
using Avalonia.Styling;
using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App.Services;

public interface IThemeService
{
    AppTheme Current { get; }

    /// <summary>Applies the theme immediately (no restart needed).</summary>
    void Apply(AppTheme theme);
}

public sealed class ThemeService : IThemeService
{
    public AppTheme Current { get; private set; } = AppTheme.Dark;

    public static ThemeVariant ToVariant(AppTheme theme) => theme switch
    {
        AppTheme.Light => ThemeVariant.Light,
        AppTheme.System => ThemeVariant.Default,
        _ => ThemeVariant.Dark,
    };

    public void Apply(AppTheme theme)
    {
        Current = theme;
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = ToVariant(theme);
        }
    }
}
