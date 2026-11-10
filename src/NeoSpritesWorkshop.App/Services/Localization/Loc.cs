using System.Globalization;
using System.Resources;
using Avalonia.Markup.Xaml;

namespace NeoSpritesWorkshop.App.Services.Localization;

/// <summary>A language offered in the settings.</summary>
public sealed record LanguageOption(string CultureName, string NativeName)
{
    public override string ToString() => NativeName;
}

/// <summary>
/// Access to the localized UI strings (<c>Resources/Strings.resx</c>, English, and
/// <c>Strings.fr.resx</c>). The language is chosen once at startup (<see cref="ApplyCulture"/>);
/// changing it in the settings takes effect at the next start.
/// </summary>
public static class Loc
{
    public const string DefaultCulture = "en";

    private static readonly ResourceManager Resources =
        new("NeoSpritesWorkshop.App.Resources.Strings", typeof(Loc).Assembly);

    public static IReadOnlyList<LanguageOption> SupportedLanguages { get; } =
    [
        new("en", "English"),
        new("fr", "Français"),
    ];

    /// <summary>Resource manager of the UI strings (exposed for tests and tooling).</summary>
    public static ResourceManager ResourceManager => Resources;

    /// <summary>Returns the string <paramref name="key"/> in the current UI culture, or <c>[key]</c> if missing.</summary>
    public static string Get(string key) => Get(key, CultureInfo.CurrentUICulture);

    public static string Get(string key, CultureInfo culture) => Resources.GetString(key, culture) ?? $"[{key}]";

    /// <summary>Formats the string <paramref name="key"/> with <paramref name="args"/> (current culture).</summary>
    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>Normalizes a culture name to a supported language (falls back to English).</summary>
    public static string Normalize(string? cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName))
        {
            return DefaultCulture;
        }

        foreach (var lang in SupportedLanguages)
        {
            if (cultureName.Equals(lang.CultureName, StringComparison.OrdinalIgnoreCase)
                || cultureName.StartsWith(lang.CultureName + "-", StringComparison.OrdinalIgnoreCase))
            {
                return lang.CultureName;
            }
        }

        return DefaultCulture;
    }

    /// <summary>Applies the UI culture to the process (call before the UI is created).</summary>
    public static void ApplyCulture(string? cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(Normalize(cultureName));
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
    }
}

/// <summary>
/// XAML markup extension returning a localized string: <c>Text="{l:Tr Menu_File}"</c>.
/// With <see cref="Gesture"/>, the shortcut is appended: <c>ToolTip.Tip="{l:Tr Command_Save, Gesture=Save}"</c>
/// gives "Save (Ctrl+S)".
/// </summary>
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key) => Key = key;

    public string Key { get; set; } = string.Empty;

    /// <summary>Optional name of a <see cref="Shortcuts"/> gesture appended in parentheses.</summary>
    public string? Gesture { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var text = Loc.Get(Key);
        return Gesture is null ? text : $"{text} ({Shortcuts.Display(Gesture)})";
    }
}
