using Avalonia.Input;

namespace NeoSpritesWorkshop.App.Services;

/// <summary>
/// Global keyboard shortcuts (ux-spec.md §4). The command modifier is Cmd on macOS and Ctrl elsewhere.
/// View-specific shortcuts (zoom, grid G, animation P...) belong to the views (T21–T24): they must not be
/// global, otherwise they would fire while typing in text boxes.
/// </summary>
public static class Shortcuts
{
    /// <summary>Ctrl, or Cmd (Meta) on macOS.</summary>
    public static KeyModifiers Command { get; } = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    public static KeyGesture NewProject { get; } = new(Key.N, Command);

    public static KeyGesture OpenProject { get; } = new(Key.O, Command);

    public static KeyGesture Save { get; } = new(Key.S, Command);

    public static KeyGesture SaveAs { get; } = new(Key.S, Command | KeyModifiers.Shift);

    public static KeyGesture CloseDocument { get; } = new(Key.W, Command);

    public static KeyGesture Undo { get; } = new(Key.Z, Command);

    /// <summary>Ctrl+Y (Windows/Linux), Cmd+Shift+Z (macOS).</summary>
    public static KeyGesture Redo { get; } = OperatingSystem.IsMacOS()
        ? new(Key.Z, Command | KeyModifiers.Shift)
        : new(Key.Y, Command);

    /// <summary>Secondary redo gesture: Ctrl+Shift+Z (Windows/Linux), Cmd+Y (macOS).</summary>
    public static KeyGesture RedoAlternate { get; } = OperatingSystem.IsMacOS()
        ? new(Key.Y, Command)
        : new(Key.Z, Command | KeyModifiers.Shift);

    public static KeyGesture LaunchMame { get; } = new(Key.F5);

    public static KeyGesture Capture { get; } = new(Key.F9);

    public static KeyGesture Settings { get; } = new(Key.OemComma, Command);

    public static KeyGesture ToggleExplorer { get; } = new(Key.B, Command);

    public static KeyGesture ToggleInspector { get; } = new(Key.I, Command);

    public static KeyGesture ToggleBottomPanel { get; } = new(Key.J, Command);

    public static KeyGesture Exit { get; } = new(Key.Q, Command);

    private static readonly Dictionary<string, KeyGesture> ByName = new(StringComparer.Ordinal)
    {
        [nameof(NewProject)] = NewProject,
        [nameof(OpenProject)] = OpenProject,
        [nameof(Save)] = Save,
        [nameof(SaveAs)] = SaveAs,
        [nameof(CloseDocument)] = CloseDocument,
        [nameof(Undo)] = Undo,
        [nameof(Redo)] = Redo,
        [nameof(LaunchMame)] = LaunchMame,
        [nameof(Capture)] = Capture,
        [nameof(Settings)] = Settings,
        [nameof(ToggleExplorer)] = ToggleExplorer,
        [nameof(ToggleInspector)] = ToggleInspector,
        [nameof(ToggleBottomPanel)] = ToggleBottomPanel,
        [nameof(Exit)] = Exit,
    };

    /// <summary>Gesture by property name (null if unknown).</summary>
    public static KeyGesture? Find(string name) => ByName.GetValueOrDefault(name);

    /// <summary>Human-readable gesture (platform formatting, e.g. ⌘S on macOS).</summary>
    public static string Display(string name) =>
        Find(name) is { } gesture ? gesture.ToString("p", null) : name;
}
