namespace NeoGeo.Core.Rom;

/// <summary>
/// Everything the renderer needs from the ROMs of one game: decoded sprite tiles, the game fix layer (S-ROM),
/// the BIOS fix layer (SFIX) and the L0 vertical zoom table. Obtained from an
/// <see cref="Sources.IRomSource"/>; the caller does not know where the data came from.
/// </summary>
/// <param name="GameCode">MAME short name of the game (e.g. <c>mslug</c>), lower case.</param>
/// <param name="Sprites">Decoded sprite tiles (MAME region <c>sprites</c>).</param>
/// <param name="GameFix">Game fix tiles (region <c>fixed</c>); <see cref="FixTileSet.Empty"/> when the game has no S-ROM.</param>
/// <param name="BiosFix">BIOS fix tiles (region <c>fixedbios</c>, <c>sfix.sfix</c>).</param>
/// <param name="Zoom">L0 table; <see cref="ZoomRom.Default"/> (computed) for every source.</param>
public sealed record RomSet(string GameCode, SpriteTileSet Sprites, FixTileSet GameFix, FixTileSet BiosFix, ZoomRom Zoom)
{
    /// <summary>Human-readable description of where the data came from (e.g. the cache folder or the zips), for diagnostics.</summary>
    public string? Origin { get; init; }
}
