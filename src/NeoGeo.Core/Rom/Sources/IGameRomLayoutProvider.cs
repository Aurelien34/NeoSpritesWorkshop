using System.Diagnostics.CodeAnalysis;

namespace NeoGeo.Core.Rom.Sources;

/// <summary>
/// Describes the ROM files of a game, as MAME does in <c>mame -listxml &lt;game&gt;</c>.
/// The real implementation lives in <c>NeoGeo.Mame</c> (T14); tests use an in-memory implementation.
/// </summary>
public interface IGameRomLayoutProvider
{
    /// <summary>Gets the ROM layout of a game, or false with an error message (unknown game, MAME not found, ...).</summary>
    bool TryGetLayout(string gameCode, [NotNullWhen(true)] out GameRomLayout? layout, out string? error);
}

/// <summary>The ROM files of a game.</summary>
/// <param name="GameCode">MAME short name (<c>machine/@name</c>).</param>
/// <param name="CloneOf">Parent game for a clone (<c>machine/@cloneof</c>), whose zip is searched after the game's.</param>
/// <param name="Bios">BIOS set (<c>romof</c> of the top parent, <c>neogeo</c> for Neo-Geo games), whose zip is searched last.</param>
/// <param name="Roms">ROM files (<c>machine/rom</c>); only the regions <c>sprites</c>, <c>fixed</c> and <c>fixedbios</c> are used.</param>
public sealed record GameRomLayout(string GameCode, string? CloneOf, string? Bios, IReadOnlyList<RomFileInfo> Roms)
{
    /// <summary>Zips to search, in order: the game, its parent, the BIOS (duplicates removed).</summary>
    public IReadOnlyList<string> ZipSearchOrder
    {
        get
        {
            var order = new List<string>(3) { GameCode };
            foreach (var name in new[] { CloneOf, Bios })
            {
                if (!string.IsNullOrWhiteSpace(name) && !order.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    order.Add(name);
                }
            }

            return order;
        }
    }
}

/// <summary>One ROM file, as listed by <c>-listxml</c> (<c>&lt;rom name size crc region offset /&gt;</c>).</summary>
/// <param name="Name">File name in MAME (the name in the zip may differ: files are matched by CRC first).</param>
/// <param name="Region">MAME region tag, e.g. <c>cslot1:sprites</c>, <c>cslot1:fixed</c>, <c>fixedbios</c>; matched on its last component.</param>
/// <param name="Offset">Load offset in the region, in bytes (for a sprite ROM loaded with <c>ROM_LOAD16_BYTE</c>, 0 or 1 modulo 2).</param>
/// <param name="Size">File size in bytes.</param>
/// <param name="Crc32">CRC-32 of the file, or null when unknown (no dump).</param>
public sealed record RomFileInfo(string Name, string Region, long Offset, long Size, uint? Crc32)
{
    /// <summary>Last component of <see cref="Region"/> (<c>cslot1:sprites</c> → <c>sprites</c>).</summary>
    public string RegionName => Region[(Region.LastIndexOf(':') + 1)..];
}
