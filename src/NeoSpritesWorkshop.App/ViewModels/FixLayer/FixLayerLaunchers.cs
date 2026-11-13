using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>
/// Opens the editing of a fix palette (slot 0–15) in the palette editor (T26). The fix layer module registers
/// <see cref="NoFixPaletteEditorLauncher"/> with <c>TryAdd</c>; T26 replaces it from its own module with
/// <c>services.AddSingleton&lt;IFixPaletteEditorLauncher, …&gt;()</c> (the last registration wins).
/// </summary>
public interface IFixPaletteEditorLauncher
{
    /// <summary>False while no palette editor exists: the "Edit" button of the fix palettes is disabled.</summary>
    bool IsAvailable { get; }

    /// <summary>Shows the Palettes panel on fix palette <paramref name="slot"/> (0–15) of <paramref name="project"/>.</summary>
    void Open(NeoProject project, int slot);
}

/// <summary>Placeholder until T26: no palette editor.</summary>
public sealed class NoFixPaletteEditorLauncher : IFixPaletteEditorLauncher
{
    public bool IsAvailable => false;

    public void Open(NeoProject project, int slot)
    {
    }
}

/// <summary>
/// Opens (or activates) the fix layer editor document, optionally on a cell: from the scene editor (double click on the
/// fix layer, <see cref="IFixLayerEditorLauncher"/>) and from the "Fix layer" section of the explorer.
/// </summary>
public sealed class FixLayerEditorLauncher(IServiceProvider services, IDocumentService documents) : IFixLayerEditorLauncher
{
    public bool IsAvailable => true;

    public void Open(NeoProject project, int column, int row) => OpenEditor(project).Reveal(column, row);

    /// <summary>The open editor of <paramref name="project"/> (activated) or a new one.</summary>
    public FixLayerEditorViewModel OpenEditor(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (documents.Find(FixLayerEditorViewModel.Id) is FixLayerEditorViewModel open)
        {
            if (ReferenceEquals(open.Project, project))
            {
                documents.ActiveDocument = open;
                return open;
            }

            // Editor of a previous project (normally closed with it): replace it.
            _ = documents.CloseAsync(open);
        }

        var editor = ActivatorUtilities.CreateInstance<FixLayerEditorViewModel>(services);
        return (FixLayerEditorViewModel)documents.Open(editor);
    }
}
