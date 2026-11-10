using System.Text.Json;

namespace NeoGeo.Core.Project;

/// <summary>File format a document was loaded from (README decision D10: a v1 document is saved back as v1 by default).</summary>
public enum ProjectFileFormat
{
    /// <summary>New document, never saved.</summary>
    New,

    /// <summary>Legacy <c>.ngp</c> (old tool / <c>vram_dump.lua</c>), see <c>legacy-ngp-format.md</c>.</summary>
    V1,

    /// <summary>Current format, see <c>project-format-v2.md</c>.</summary>
    V2,
}

/// <summary>What part of the document changed (coarse grain, combinable).</summary>
[Flags]
public enum DocumentChangeScope
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Game code, file path or other project-level metadata.</summary>
    Metadata = 1,

    /// <summary>The palette table (colors, names, added/removed palettes).</summary>
    Palettes = 2,

    /// <summary>The fix layer (cells, source, palette slots).</summary>
    FixLayer = 4,

    /// <summary>The scene list or scene properties.</summary>
    Scenes = 8,

    /// <summary>Objects of a scene (list, properties, columns, tiles).</summary>
    Objects = 16,

    /// <summary>Export settings.</summary>
    Export = 32,

    /// <summary>Everything (e.g. after loading).</summary>
    All = Metadata | Palettes | FixLayer | Scenes | Objects | Export,
}

/// <summary>Arguments of <see cref="NeoProject.DocumentChanged"/>.</summary>
/// <param name="Scope">Changed parts.</param>
/// <param name="Target">The changed element when known (scene, object, palette entry…), otherwise null.</param>
public sealed record DocumentChangedEventArgs(DocumentChangeScope Scope, object? Target);

/// <summary>
/// The edited document. The model is plain mutable classes; observation is coarse:
/// <see cref="PaletteTable"/>, <see cref="FixLayer"/> and the setters of this class raise <see cref="DocumentChanged"/>
/// themselves, while edits of scenes, objects, columns and export settings must be followed by
/// <see cref="NotifyChanged"/> (the undo/redo commands do it).
/// </summary>
public sealed class NeoProject
{
    private string _gameCode;

    /// <summary>Creates a bare project: empty palette table, no scene (the fix slots reference id 0). Used by loaders.</summary>
    public NeoProject(string gameCode = "")
    {
        _gameCode = gameCode;
        Palettes = new PaletteTable(this);
        Fix = new FixLayer(this);
    }

    /// <summary>Creates a valid new document: one black palette (id 0) used by the 16 fix slots and one empty scene.</summary>
    public static NeoProject CreateNew(string gameCode = "", string sceneName = "scene")
    {
        var project = new NeoProject(gameCode);
        project.Palettes.Add(Graphics.Palette.Black);
        project.Scenes.Add(new Scene { Name = sceneName });
        return project;
    }

    /// <summary>Raised after a change of the document.</summary>
    public event EventHandler<DocumentChangedEventArgs>? DocumentChanged;

    /// <summary>MAME short name of the game (e.g. <c>pulstar</c>).</summary>
    public string GameCode
    {
        get => _gameCode;
        set
        {
            if (_gameCode != value)
            {
                _gameCode = value;
                NotifyChanged(DocumentChangeScope.Metadata);
            }
        }
    }

    /// <summary>Palette table, referenced by id from tiles and fix slots.</summary>
    public PaletteTable Palettes { get; }

    /// <summary>The fix layer (40 × 32).</summary>
    public FixLayer Fix { get; }

    /// <summary>Scenes, in order.</summary>
    public List<Scene> Scenes { get; } = [];

    /// <summary>Export settings.</summary>
    public ExportSettings Export { get; set; } = new();

    /// <summary>Optional editor state (<c>editor</c> in the file), kept verbatim, ignored by the CLI.</summary>
    public JsonElement? EditorState { get; set; }

    /// <summary>Unknown top-level properties read from a v2 file, written back unchanged.</summary>
    public Dictionary<string, JsonElement> UnknownProperties { get; } = [];

    /// <summary>Path of the file the document was loaded from or last saved to, null for a new document.</summary>
    public string? FilePath { get; set; }

    /// <summary>Format of <see cref="FilePath"/>; decides the default save format (D10).</summary>
    public ProjectFileFormat FileFormat { get; set; } = ProjectFileFormat.New;

    /// <summary>
    /// Opaque data a legacy importer may attach (e.g. detected v1 variant) for the matching exporter. Not saved in v2.
    /// </summary>
    public object? LegacyState { get; set; }

    /// <summary>Raises <see cref="DocumentChanged"/>.</summary>
    public void NotifyChanged(DocumentChangeScope scope, object? target = null) =>
        DocumentChanged?.Invoke(this, new DocumentChangedEventArgs(scope, target));

    /// <summary>
    /// Number of references to each palette id: one per sprite tile and one per fix slot.
    /// Every id of the table is present (0 when unused).
    /// </summary>
    public Dictionary<int, int> CountPaletteUsages()
    {
        var counts = new Dictionary<int, int>();
        foreach (var entry in Palettes)
        {
            counts[entry.Id] = 0;
        }

        for (var i = 0; i < FixLayer.PaletteCount; i++)
        {
            Increment(counts, Fix.GetPaletteId(i));
        }

        foreach (var scene in Scenes)
        {
            foreach (var obj in scene.Objects)
            {
                foreach (var column in obj.Columns)
                {
                    foreach (var tile in column.Tiles)
                    {
                        Increment(counts, tile.PaletteId);
                    }
                }
            }
        }

        return counts;

        static void Increment(Dictionary<int, int> counts, int id) =>
            counts[id] = counts.GetValueOrDefault(id) + 1;
    }
}
