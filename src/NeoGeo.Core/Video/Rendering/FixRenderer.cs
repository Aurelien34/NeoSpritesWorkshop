using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;

namespace NeoGeo.Core.Video;

/// <summary>
/// Renders the fix layer (40 × 32 tiles of 8 × 8 pixels, above the sprites).
/// Port of MAME 0.276 <c>neosprite_base_device::draw_fixed_layer</c> and <c>draw_fixed_layer_2pixels</c>
/// (<c>src/mame/neogeo/neogeo_spr.cpp</c>, lines 180-260).
/// </summary>
/// <remarks>
/// <para>MAME draws scanline <c>s</c> from the fix row <c>s &gt;&gt; 3</c>: the visible area (scanlines 16-239) shows
/// rows 2-29; rows 0-1 and 30-31 are off screen (they appear in <see cref="RenderArea.FullPlane"/>, rows 0-1 at the
/// bottom because the plane wraps).</para>
/// <para>An instance keeps its pen table between calls and never allocates while rendering. Not thread-safe.</para>
/// </remarks>
public sealed class FixRenderer
{
    /// <summary>Fix layer columns.</summary>
    public const int Columns = VideoState.FixColumns;

    /// <summary>Fix layer rows.</summary>
    public const int Rows = VideoState.FixRows;

    /// <summary>Number of pens used by the fix layer: palettes 0-15 of the active bank.</summary>
    internal const int PenCount = 16 * 16;

    private readonly uint[] _pens = new uint[PenCount];

    /// <summary>
    /// Draws the fix layer of <paramref name="state"/> over the current content of <paramref name="target"/>
    /// (nothing is cleared; transparent fix pixels leave the target untouched).
    /// The tile source follows <see cref="LspcRegisters.FixedLayerSource"/>.
    /// </summary>
    /// <param name="state">Video state (fix map at VRAM $7000, palettes 0-15 of the active bank).</param>
    /// <param name="gameFix">Game S-ROM tiles.</param>
    /// <param name="biosFix">BIOS SFIX tiles.</param>
    /// <param name="target">Frame buffer, exactly the size of <paramref name="area"/>.</param>
    /// <param name="area">Rendered area.</param>
    /// <param name="bankType">Fix bank switching scheme of the cartridge.</param>
    public void Render(
        VideoState state,
        FixTileSet gameFix,
        FixTileSet biosFix,
        FrameBuffer target,
        RenderArea area = RenderArea.Visible,
        FixBankType bankType = FixBankType.Standard)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(gameFix);
        ArgumentNullException.ThrowIfNull(biosFix);
        ArgumentNullException.ThrowIfNull(target);
        LspcRenderer.CheckTargetSize(target, area);

        LspcRenderer.BuildPens(state, _pens);
        var fromGame = state.Registers.FixedLayerSource == FixSource.Game;
        DrawLayer(state.Vram, fromGame ? gameFix : biosFix, fromGame, bankType, _pens, target, 0, 0);
    }

    /// <summary>
    /// Draws the fix layer into a viewport of the plane whose top-left corner is the plane pixel
    /// (<paramref name="originX"/>, <paramref name="originY"/>) and whose size is the size of <paramref name="target"/>.
    /// </summary>
    /// <param name="vram">VRAM (0x8800 words).</param>
    /// <param name="tiles">Tiles of the selected source.</param>
    /// <param name="fromGame">True when <paramref name="tiles"/> is the game S-ROM (MAME <c>m_fixed_layer_source</c> != 0).</param>
    /// <param name="bankType">Fix bank switching scheme.</param>
    /// <param name="pens">ARGB pens of the active palette bank (at least the first 256).</param>
    /// <param name="target">Frame buffer to draw into.</param>
    /// <param name="originX">Plane X of the left column of the target.</param>
    /// <param name="originY">Plane Y (visible row) of the top row of the target.</param>
    internal static void DrawLayer(
        ushort[] vram,
        FixTileSet tiles,
        bool fromGame,
        FixBankType bankType,
        ReadOnlySpan<uint> pens,
        FrameBuffer target,
        int originX,
        int originY)
    {
        var width = target.Width;
        var height = target.Height;
        var gfx = tiles.Pixels;
        var tileMask = tiles.AddressMask;
        var tileCount = tiles.TileCount;
        var image = target.Image.Pixels;
        var fixMask = target.FixMask;

        // MAME l.190: banked = m_fixed_layer_source && (addr_mask > 0x1ffff), i.e. a game S-ROM larger than 128 KiB.
        var banked = fromGame && tileMask > 0xFFF && bankType != FixBankType.Standard;

        // MAME l.189-209: line banking table of Garou / Metal Slug 3, rebuilt from VRAM for every scanline.
        // The VRAM is constant during a render, so it is built once.
        Span<int> garouOffsets = stackalloc int[34];
        garouOffsets.Clear();
        if (banked && bankType == FixBankType.Garou)
        {
            var garouBank = 0;
            var k = 0;
            var y = 0;
            while (y < 32)
            {
                if (vram[0x7500 + k] == 0x0200 && (vram[0x7580 + k] & 0xFF00) == 0xFF00)
                {
                    garouBank = vram[0x7580 + k] & 3;
                    garouOffsets[y++] = garouBank;
                }

                garouOffsets[y++] = garouBank;
                k += 2;
            }
        }

        for (var row = 0; row < height; row++)
        {
            // Plane row 0 is the first visible scanline (NEOGEO_VBEND = 16).
            var scanline = (originY + row + LspcRenderer.FirstVisibleScanline) & LspcRenderer.PlaneMask;
            if (scanline >= Rows * 8)
            {
                // Only 32 fix rows exist (scanlines 0-255); the rest of the plane has no fix layer.
                continue;
            }

            var fixRow = scanline >> 3;
            var tileLine = (scanline & 7) << 3;
            var rowStart = row * width;

            for (var col = 0; col < Columns; col++)
            {
                // MAME l.186, 213, 243: video_data = &vram[0x7000 | (scanline >> 3)], then += 0x20 per column.
                int cell = vram[VideoState.FixMapBase + (col << 5) + fixRow];
                var code = cell & 0x0FFF;

                if (banked)
                {
                    // MAME l.216-229.
                    if (bankType == FixBankType.Garou)
                    {
                        code += 0x1000 * (garouOffsets[(fixRow - 2) & 31] ^ 3);
                    }
                    else
                    {
                        code += 0x1000 * (((vram[0x7500 + ((fixRow - 1) & 31) + (32 * (col / 6))] >> ((5 - (col % 6)) * 2)) & 3) ^ 3);
                    }
                }

                // MAME l.232: gfx_offset = ((code << 5) | (scanline & 7)) & addr_mask; in tiles: code & (rom size / 32 - 1).
                var tile = code & tileMask;
                if (tile >= tileCount)
                {
                    continue;
                }

                var src = gfx.Slice((tile << 6) | tileLine, 8);
                var palette = (cell >> 12) << 4; // MAME l.234: char_pens = &m_pens[code_and_palette >> 12 << m_bppshift]
                var dx = ((col << 3) - originX) & LspcRenderer.PlaneMask;

                if (dx + 8 <= width)
                {
                    var dst = image.AsSpan(rowStart + dx, 8);
                    var mask = fixMask.AsSpan(rowStart + dx, 8);
                    for (var i = 0; i < 8; i++)
                    {
                        // MAME l.248-260 (draw_fixed_layer_2pixels): color 0 is transparent.
                        int pixel = src[i];
                        if (pixel != 0)
                        {
                            dst[i] = pens[palette + pixel];
                            mask[i] = true;
                        }
                    }
                }
                else
                {
                    for (var i = 0; i < 8; i++)
                    {
                        var cx = (dx + i) & LspcRenderer.PlaneMask;
                        int pixel = src[i];
                        if (cx < width && pixel != 0)
                        {
                            image[rowStart + cx] = pens[palette + pixel];
                            fixMask[rowStart + cx] = true;
                        }
                    }
                }
            }
        }
    }
}
