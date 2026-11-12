using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Mame;

/// <summary>A Neo-Geo machine of MAME (one <c>&lt;machine&gt;</c> of <c>-listxml</c> that has the Neo-Geo sprite generator).</summary>
/// <param name="Name">MAME short name (<c>pbobblen</c>).</param>
/// <param name="Description">Title (<c>description</c>).</param>
public sealed record NeoGeoGame(string Name, string Description)
{
    /// <summary>Year of release, as written by MAME (may contain <c>?</c>).</summary>
    public string? Year { get; init; }

    /// <summary>Manufacturer.</summary>
    public string? Manufacturer { get; init; }

    /// <summary>Parent game for a clone (<c>cloneof</c>).</summary>
    public string? CloneOf { get; init; }

    /// <summary>Set whose ROMs this one borrows (<c>romof</c>): the parent for a clone, <c>neogeo</c> for a parent game.</summary>
    public string? RomOf { get; init; }

    /// <summary>Driver source file (<c>neogeo/neogeo.cpp</c>, <c>neogeo/neopcb.cpp</c>…).</summary>
    public string? SourceFile { get; init; }

    /// <summary>True for a BIOS set (<c>neogeo</c>): not a game.</summary>
    public bool IsBios { get; init; }

    /// <summary>False when MAME marks the machine as not runnable.</summary>
    public bool IsRunnable { get; init; } = true;

    /// <summary>ROM files of the regions used by the application (<c>sprites</c>, <c>fixed</c>, <c>fixedbios</c>).</summary>
    public IReadOnlyList<RomFileInfo> Roms { get; init; } = [];

    /// <summary>True for a clone.</summary>
    public bool IsClone => CloneOf is not null;
}

/// <summary>A game of the catalogue and where its ROM set was found.</summary>
/// <param name="Game">The game.</param>
/// <param name="RomLocation">Zip, 7z or folder of the set in a <c>rompath</c> entry, or null when absent.</param>
public sealed record GameCatalogEntry(NeoGeoGame Game, string? RomLocation)
{
    /// <summary>True when the ROM set of the game itself is present (its parent and BIOS are not checked).</summary>
    public bool HasRom => RomLocation is not null;

    /// <summary>MAME short name.</summary>
    public string Name => Game.Name;

    /// <summary>Title.</summary>
    public string Description => Game.Description;
}
