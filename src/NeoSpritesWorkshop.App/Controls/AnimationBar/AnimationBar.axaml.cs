using Avalonia.Controls;

namespace NeoSpritesWorkshop.App.Controls.AnimationBar;

/// <summary>
/// View of an <see cref="AnimationPlayerViewModel"/> (its data context), hosted by the scene and capture toolbars.
/// The P shortcut is bound by the host (<c>KeyBinding</c> on <c>TogglePlayCommand</c>).
/// </summary>
public partial class AnimationBar : UserControl
{
    public AnimationBar() => InitializeComponent();
}
