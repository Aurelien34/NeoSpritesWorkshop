namespace NeoGeo.Core.Project;

/// <summary>Export presets of a project.</summary>
public sealed class ExportSettings
{
    /// <summary>Label prefix; null = project file name without extension.</summary>
    public string? Prefix { get; set; }

    /// <summary>First hardware palette used for sprite palettes (fix uses 0–15).</summary>
    public int SpritePaletteBase { get; set; } = 16;

    /// <summary>Emit the fix palettes block.</summary>
    public bool FixPalettes { get; set; } = true;

    /// <summary>Emit the fix map block.</summary>
    public bool FixMap { get; set; } = true;

    /// <summary>Emit the sprite palettes block.</summary>
    public bool SpritePalettes { get; set; } = true;

    /// <summary>Emit SCB1.</summary>
    public bool Scb1 { get; set; } = true;

    /// <summary>Emit SCB2.</summary>
    public bool Scb2 { get; set; } = true;

    /// <summary>Emit SCB3.</summary>
    public bool Scb3 { get; set; } = true;

    /// <summary>Emit SCB4.</summary>
    public bool Scb4 { get; set; } = true;

    /// <summary>Output path relative to the project file, optional.</summary>
    public string? OutputPath { get; set; }

    /// <summary>Shallow copy.</summary>
    public ExportSettings Clone() => (ExportSettings)MemberwiseClone();
}
