using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;

namespace NeoSpritesWorkshop.App.ViewModels.Palettes;

/// <summary>
/// Opens a fix palette of the fix layer editor (T25) in the Palettes panel: the panel is brought to the front and the
/// fix slot is selected, ready to edit.
/// </summary>
public sealed class FixPaletteEditorLauncher(PalettesPanelViewModel panel, IToolPanelService panels) : IFixPaletteEditorLauncher
{
    public bool IsAvailable => true;

    public void Open(NeoProject project, int slot)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (!panel.HasProject || (uint)slot >= (uint)panel.FixPalettes.Count)
        {
            return;
        }

        panels.Show(PalettesPanelViewModel.Id);
        panel.SelectCommand.Execute(panel.FixPalettes[slot]);
    }
}
