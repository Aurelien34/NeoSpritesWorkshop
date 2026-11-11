using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Rom.Decoding;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>Synthetic ROM data and video states for the renderer tests (no real ROM involved).</summary>
internal static class RenderKit
{
    /// <summary>
    /// The L0 vertical zoom table, generated from its rule: for a zoom value <c>z</c>, the lines kept are the lines
    /// <c>L</c> (0-255) such that <c>bitreverse8(L ^ 0x88) &lt;= z</c>, in increasing order; the unused entries are
    /// <c>0xFF</c>. <c>RealRomRenderTests</c> checks that this is byte for byte the content of <c>000-lo.lo</c>.
    /// </summary>
    public static byte[] BuildL0Table()
    {
        var table = new byte[ZoomRom.UsedSize];
        for (var zoom = 0; zoom < 256; zoom++)
        {
            var count = 0;
            for (var line = 0; line < 256; line++)
            {
                if (Reverse8(line ^ 0x88) <= zoom)
                {
                    table[(zoom << 8) | count++] = (byte)line;
                }
            }

            while (count < 256)
            {
                table[(zoom << 8) | count++] = 0xFF;
            }
        }

        return table;
    }

    /// <summary>The generated L0 table as a <see cref="ZoomRom"/>.</summary>
    public static ZoomRom Zoom { get; } = ZoomRom.FromRom(BuildL0Table());

    /// <summary>The lines (0-255) of the first half of a sprite kept by a vertical zoom value, in display order.</summary>
    public static int[] ZoomLines(int zoomV)
    {
        var lines = new List<int>();
        for (var line = 0; line < 256; line++)
        {
            if (Reverse8(line ^ 0x88) <= zoomV)
            {
                lines.Add(line);
            }
        }

        return [.. lines];
    }

    /// <summary>
    /// Random sprite tiles (color indices 0-15, row-major, 256 bytes per tile).
    /// Tile 0 is fully transparent, so that an unused sprite #0 (drawn on every line by MAME) shows nothing.
    /// </summary>
    /// <param name="count">Number of tiles.</param>
    /// <param name="seed">Random seed.</param>
    /// <param name="opaque">True: only indices 1-15; false: about one transparent pixel out of four.</param>
    public static byte[] RandomTilePixels(int count, int seed, bool opaque = true)
    {
        var random = new Random(seed);
        var pixels = new byte[count * 256];
        for (var i = 256; i < pixels.Length; i++)
        {
            pixels[i] = opaque || random.Next(4) != 0 ? (byte)random.Next(1, 16) : (byte)0;
        }

        return pixels;
    }

    /// <summary>Builds a sprite tile set from decoded pixels by encoding them as a C-ROM pair first.</summary>
    public static SpriteTileSet SpriteTiles(ReadOnlySpan<byte> pixels)
    {
        var (odd, even) = TileEncoders.EncodeSpritePair(pixels);
        return SpriteTileSet.FromCRomPair(odd, even);
    }

    /// <summary>Random fix tiles (64 bytes per tile); tile 0 is fully transparent.</summary>
    public static byte[] RandomFixPixels(int count, int seed, bool opaque = true)
    {
        var random = new Random(seed);
        var pixels = new byte[count * 64];
        for (var i = 64; i < pixels.Length; i++)
        {
            pixels[i] = opaque || random.Next(4) != 0 ? (byte)random.Next(1, 16) : (byte)0;
        }

        return pixels;
    }

    /// <summary>
    /// A state whose palette RAM gives a distinct color to every pen of both banks
    /// (see <see cref="PenWord"/>), so that a displayed color identifies its bank, palette and color index.
    /// VRAM is zeroed: no sprite, fix map filled with the transparent tile 0.
    /// </summary>
    public static VideoState NewState()
    {
        var state = new VideoState();
        for (var bank = 0; bank < 2; bank++)
        {
            for (var pen = 0; pen < VideoState.PaletteBankWords; pen++)
            {
                state.PaletteRam[(bank * VideoState.PaletteBankWords) + pen] = PenWord(bank, pen);
            }
        }

        return state;
    }

    /// <summary>Raw color word of a pen in the states made by <see cref="NewState"/>: unique 15-bit values.</summary>
    public static ushort PenWord(int bank, int pen) =>
        bank == 0 ? (ushort)((pen * 5) + 1) : (ushort)(20480 + (pen * 3));

    /// <summary>ARGB of a pen (palette × 16 + color index) of a bank, normal (non shadow) colors.</summary>
    public static uint PenArgb(int pen, int bank = 0) => new NeoColor(PenWord(bank, pen)).ToArgb32();

    /// <summary>ARGB of the backdrop (pen 0xFFF) of a bank.</summary>
    public static uint BackdropArgb(int bank = 0) => PenArgb(0xFFF, bank);

    /// <summary>Writes the attributes of a sprite.</summary>
    public static void SetSprite(VideoState state, int sprite, int x, int y, int size, int zoomH = 15, int zoomV = 255, bool sticky = false) =>
        state.SetAttributes(sprite, new SpriteAttributes(zoomH, zoomV, y, sticky, size, x));

    /// <summary>Writes one tile of a sprite.</summary>
    public static void SetTile(VideoState state, int sprite, int index, int tile, int palette, bool flipH = false, bool flipV = false, AutoAnim anim = AutoAnim.None) =>
        state.SetTile(sprite, index, new SpriteTileEntry((uint)tile, palette, flipH, flipV, anim));

    /// <summary>Renders the visible area with the generated L0 table and no fix ROM.</summary>
    public static FrameBuffer Render(VideoState state, SpriteTileSet sprites, RenderOptions? options = null)
    {
        options ??= RenderOptions.Default;
        var frame = FrameBuffer.Create(options.Area);
        new LspcRenderer().Render(state, sprites, FixTileSet.Empty, FixTileSet.Empty, Zoom, options, frame);
        return frame;
    }

    /// <summary>Color index (0-15) of a decoded tile pixel.</summary>
    public static int TilePixel(ReadOnlySpan<byte> pixels, int tile, int x, int y) => pixels[(tile * 256) + (y * 16) + x];

    private static int Reverse8(int value)
    {
        var result = 0;
        for (var bit = 0; bit < 8; bit++)
        {
            result = (result << 1) | ((value >> bit) & 1);
        }

        return result;
    }
}
