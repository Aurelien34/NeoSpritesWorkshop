using System.Buffers.Binary;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;

namespace NeoGeo.Core.Video;

/// <summary>
/// Line-by-line software renderer of the NeoGeo video chip (LSPC): backdrop, sprites (horizontal zoom by skip table,
/// vertical zoom through the L0 ROM, sticky chains, auto-animation, hardware limits) and fix layer.
/// </summary>
/// <remarks>
/// <para>Faithful port of MAME 0.276 (tag <c>mame0276</c>), <c>src/mame/neogeo/neogeo_spr.cpp</c>:
/// <c>parse_sprites</c> (l.462-509), <c>draw_sprites</c> (l.283-459), <c>sprite_on_scanline</c> (l.277-280),
/// <c>zoom_x_tables</c> (l.273-274), <c>draw_fixed_layer</c> (l.180-245, in <see cref="FixRenderer"/>), and of
/// <c>neogeo_v.cpp</c>: <c>screen_update</c> (l.160-170) and <c>set_pens</c> (l.67-72). Line numbers in the comments
/// below refer to <c>neogeo_spr.cpp</c> at that tag.</para>
/// <para>MAME renders each scanline from a single VRAM state; this renderer does the same for the whole frame
/// (mid-frame raster effects cannot be reproduced from one <see cref="VideoState"/>). The per-scanline sprite list
/// that MAME stores in VRAM at $8600/$8680 is rebuilt in a private buffer: the state is never modified.</para>
/// <para>The picture is generalized to a viewport of the 512 × 512 sprite plane (both axes wrap, like the 9-bit
/// hardware coordinates). For the visible area this is exactly MAME's clipping: a sprite whose X is in 320-496 is
/// skipped, a sprite at X &gt; 496 wraps around to the left edge.</para>
/// <para>An instance owns its work buffers: after the first call a render allocates nothing. Not thread-safe
/// (use one instance per thread).</para>
/// </remarks>
public sealed class LspcRenderer
{
    /// <summary>Width of the visible area (MAME <c>NEOGEO_HBSTART - NEOGEO_HBEND</c>).</summary>
    public const int VisibleWidth = 320;

    /// <summary>Height of the visible area (MAME <c>NEOGEO_VBSTART - NEOGEO_VBEND</c>).</summary>
    public const int VisibleHeight = 224;

    /// <summary>Width and height of the sprite coordinate plane (9-bit coordinates).</summary>
    public const int PlaneSize = 512;

    /// <summary>Number of sprites scanned by the hardware: sprites 0-380 (MAME <c>MAX_SPRITES_PER_SCREEN</c>, l.268).</summary>
    public const int MaxSpritesPerFrame = 381;

    /// <summary>Maximum number of sprites drawn on a scanline (MAME <c>MAX_SPRITES_PER_LINE</c>, l.269).</summary>
    public const int MaxSpritesPerLine = 96;

    /// <summary>First visible scanline (MAME <c>NEOGEO_VBEND</c>): plane row 0 is scanline 16.</summary>
    public const int FirstVisibleScanline = 16;

    /// <summary>Mask of a 9-bit plane coordinate.</summary>
    internal const int PlaneMask = PlaneSize - 1;

    /// <summary>Number of pens of a palette bank.</summary>
    internal const int PenCount = VideoState.PaletteBankWords;

    /// <summary>Sprites scanned when the hardware limits are not enforced: every sprite that has an SCB1 tilemap.</summary>
    private const int UnlimitedSpriteCount = VideoState.Scb1SpriteCount;

    /// <summary>Horizontal zoom table, "verified on real hardware" (MAME l.272-274): bit 15 is the leftmost tile pixel.</summary>
    private static readonly ushort[] ZoomXTables =
    [
        0x0080, 0x0880, 0x0888, 0x2888, 0x288A, 0x2A8A, 0x2AAA, 0xAAAA,
        0xAAEA, 0xBAEA, 0xBAEB, 0xBBEB, 0xBBEF, 0xFBEF, 0xFBFF, 0xFFFF,
    ];

    /// <summary>
    /// For each horizontal zoom value (16 entries each): the tile columns that are drawn, left to right.
    /// Zoom <c>z</c> draws <c>z + 1</c> columns.
    /// </summary>
    private static readonly byte[] ZoomXColumns = BuildZoomXColumns();

    private readonly uint[] _pens = new uint[PenCount];
    private readonly uint[] _highlightPens = new uint[PenCount];
    private readonly int[] _parseY = new int[UnlimitedSpriteCount];
    private readonly byte[] _parseRows = new byte[UnlimitedSpriteCount];
    private readonly ushort[] _lineList = new ushort[UnlimitedSpriteCount + 1];

    /// <summary>Size in pixels of a render area.</summary>
    public static (int Width, int Height) GetAreaSize(RenderArea area) => area switch
    {
        RenderArea.Visible => (VisibleWidth, VisibleHeight),
        RenderArea.FullPlane => (PlaneSize, PlaneSize),
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, "Unknown render area."),
    };

    /// <summary>
    /// Columns of a 16-pixel tile row drawn for a horizontal zoom value (0-15), left to right (<c>zoomH + 1</c> columns).
    /// </summary>
    public static ReadOnlySpan<byte> GetZoomColumns(int zoomH)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(zoomH);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(zoomH, 15);
        return ZoomXColumns.AsSpan(zoomH << 4, zoomH + 1);
    }

    /// <summary>Renders <paramref name="state"/> with the ROMs of <paramref name="roms"/> (see the main overload).</summary>
    public void Render(VideoState state, RomSet roms, RenderOptions options, FrameBuffer target) =>
        Render(state, roms.Sprites, roms.GameFix, roms.BiosFix, roms.Zoom, options, target);

    /// <summary>
    /// Renders the picture of <paramref name="state"/> into <paramref name="target"/> (cleared first).
    /// </summary>
    /// <param name="state">Video state (VRAM, palette RAM, registers); not modified.</param>
    /// <param name="sprites">Decoded sprite tiles (C-ROM).</param>
    /// <param name="gameFix">Fix tiles of the game (S-ROM); <see cref="FixTileSet.Empty"/> if none.</param>
    /// <param name="biosFix">Fix tiles of the BIOS (SFIX).</param>
    /// <param name="zoom">Vertical zoom ROM (L0).</param>
    /// <param name="options">Render options.</param>
    /// <param name="target">Frame buffer, exactly the size of <see cref="RenderOptions.Area"/>.</param>
    public void Render(
        VideoState state,
        SpriteTileSet sprites,
        FixTileSet gameFix,
        FixTileSet biosFix,
        ZoomRom zoom,
        RenderOptions options,
        FrameBuffer target)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(target);
        CheckTargetSize(target, options.Area);
        RenderViewport(state, sprites, gameFix, biosFix, zoom, options, target, 0, 0);
    }

    /// <summary>
    /// Renders a viewport of the sprite plane: its top-left corner is the plane pixel
    /// (<paramref name="originX"/>, <paramref name="originY"/>), its size is the size of <paramref name="target"/>
    /// (<see cref="RenderOptions.Area"/> is ignored). Plane row 0 is the first visible scanline.
    /// </summary>
    internal void RenderViewport(
        VideoState state,
        SpriteTileSet sprites,
        FixTileSet gameFix,
        FixTileSet biosFix,
        ZoomRom zoom,
        RenderOptions options,
        FrameBuffer target,
        int originX,
        int originY)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(gameFix);
        ArgumentNullException.ThrowIfNull(biosFix);
        ArgumentNullException.ThrowIfNull(zoom);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(target);

        var layers = options.Layers;

        // neogeo_v.cpp set_pens: pens of the active bank (shadow pens when the screen shadow is on),
        // converted once per render.
        BuildPens(state, _pens);

        // neogeo_v.cpp screen_update: "fill with background color first"; m_bg_pen = pen_base + 0xfff.
        target.Clear((layers & RenderLayers.Backdrop) != 0 ? _pens[PenCount - 1] : 0);

        if ((layers & RenderLayers.Sprites) != 0 && target.Width > 0)
        {
            DrawSprites(state, sprites, zoom, options, target, originX, originY);
        }

        if ((layers & RenderLayers.Fix) != 0)
        {
            var fromGame = state.Registers.FixedLayerSource == FixSource.Game;
            FixRenderer.DrawLayer(state.Vram, fromGame ? gameFix : biosFix, fromGame, options.FixBankType, _pens, target, originX, originY);
        }
    }

    /// <summary>
    /// Fills <paramref name="pens"/> (the first <c>pens.Length</c> colors of the active palette bank) with the ARGB
    /// values MAME displays: normal pens, or shadow pens when the screen shadow is on (neogeo_v.cpp <c>set_pens</c>).
    /// </summary>
    internal static void BuildPens(VideoState state, Span<uint> pens)
    {
        var table = state.Registers.ScreenShadow ? NeoColorTables.Shadow : NeoColorTables.Normal;
        var words = state.PaletteRam.AsSpan(state.PaletteBank * VideoState.PaletteBankWords, pens.Length);
        for (var i = 0; i < words.Length; i++)
        {
            pens[i] = table[words[i]];
        }
    }

    /// <summary>Throws when <paramref name="target"/> does not have the size of <paramref name="area"/>.</summary>
    internal static void CheckTargetSize(FrameBuffer target, RenderArea area)
    {
        var (width, height) = GetAreaSize(area);
        if (target.Width != width || target.Height != height)
        {
            throw new ArgumentException(
                $"The frame buffer is {target.Width}x{target.Height} but the render area {area} is {width}x{height}.",
                nameof(target));
        }
    }

    private static byte[] BuildZoomXColumns()
    {
        var columns = new byte[16 * 16];
        for (var zoom = 0; zoom < 16; zoom++)
        {
            // Same walk as the pixel loop of draw_sprites (l.413-427): a set bit 15 draws the current tile column.
            var table = ZoomXTables[zoom];
            var count = 0;
            for (var column = 0; column < 16; column++)
            {
                if ((table & 0x8000) != 0)
                {
                    columns[(zoom << 4) + count++] = (byte)column;
                }

                table <<= 1;
            }
        }

        return columns;
    }

    private static uint Tint(uint argb, uint tint)
    {
        var strength = tint >> 24;
        var keep = 255 - strength;
        var r = ((((argb >> 16) & 0xFF) * keep) + (((tint >> 16) & 0xFF) * strength) + 127) / 255;
        var g = ((((argb >> 8) & 0xFF) * keep) + (((tint >> 8) & 0xFF) * strength) + 127) / 255;
        var b = (((argb & 0xFF) * keep) + ((tint & 0xFF) * strength) + 127) / 255;
        return (argb & 0xFF000000) | (r << 16) | (g << 8) | b;
    }

    private void DrawSprites(
        VideoState state,
        SpriteTileSet sprites,
        ZoomRom zoom,
        RenderOptions options,
        FrameBuffer target,
        int originX,
        int originY)
    {
        var vram = state.Vram;
        var registers = state.Registers;
        var spriteCount = options.EnforceSpriteLimits ? MaxSpritesPerFrame : UnlimitedSpriteCount;
        var lineCapacity = options.EnforceSpriteLimits ? MaxSpritesPerLine : UnlimitedSpriteCount;

        var filter = options.SpriteFilter;
        var highlight = options.HighlightSprites;
        if (highlight is not null && highlight.IsEmpty)
        {
            highlight = null;
        }

        if (highlight is not null)
        {
            var tint = options.HighlightColor;
            for (var i = 0; i < _pens.Length; i++)
            {
                _highlightPens[i] = Tint(_pens[i], tint);
            }
        }

        // parse_sprites l.479-486: a chained (sticky) sprite uses the Y position and height of the previous sprite.
        // The VRAM does not change during the render, so this is resolved once instead of once per scanline.
        var parseY = 0;
        var parseRows = 0;
        for (var sprite = 0; sprite < spriteCount; sprite++)
        {
            int yControl = vram[VideoState.Scb3Base | sprite];
            if ((yControl & 0x40) == 0)
            {
                parseY = 0x200 - (yControl >> 7);
                parseRows = yControl & 0x3F;
            }

            _parseY[sprite] = parseY;
            _parseRows[sprite] = (byte)parseRows;
        }

        var line = new SpriteLine
        {
            Vram = vram,
            Gfx = sprites.Pixels,
            TileMask = sprites.AddressMask,
            TileCount = sprites.TileCount,
            ZoomRom = zoom.Data,
            AnimEnabled = !registers.AutoAnimDisabled,
            AnimCounter = options.AutoAnimFrameOverride ?? registers.AutoAnimCounter,
            Filter = filter,
            Highlight = highlight,
            OriginX = originX & PlaneMask,
        };

        var width = target.Width;
        var height = target.Height;
        var image = target.Image.Pixels;
        for (var row = 0; row < height; row++)
        {
            var scanline = (originY + row + FirstVisibleScanline) & PlaneMask;
            var lastIndex = ParseLine(scanline, spriteCount, lineCapacity);
            line.Scanline = scanline;
            line.Image = image.AsSpan(row * width, width);
            line.OwnerSprite = target.OwnerSprite.AsSpan(row * width, width);
            line.OwnerTile = target.OwnerTile.AsSpan(row * width, width);
            DrawLine(ref line, lastIndex);
        }
    }

    /// <summary>
    /// Builds the list of the sprites of a scanline (port of <c>parse_sprites</c>, l.462-509) and returns the index
    /// of the last list entry that <c>draw_sprites</c> processes (its <c>max_sprite_index</c>, l.299-310).
    /// </summary>
    private int ParseLine(int scanline, int spriteCount, int lineCapacity)
    {
        var list = _lineList;
        var active = 0;

        // l.477-505: scan all sprites.
        for (var sprite = 0; sprite < spriteCount; sprite++)
        {
            int rows = _parseRows[sprite];

            // l.488-490: skip sprites with 0 rows.
            if (rows == 0)
            {
                continue;
            }

            // l.492, sprite_on_scanline (l.277-280): rows >= 0x20 is on every scanline.
            if (rows < 0x20 && ((scanline - _parseY[sprite]) & 0x1FF) >= rows * 0x10)
            {
                continue;
            }

            // l.495-504: add it to the active list, bail out when the maximum is reached.
            list[active++] = (ushort)sprite;
            if (active == lineCapacity)
            {
                break;
            }
        }

        // l.507-508: "fill the rest of the sprite list with 0, including one extra entry".
        Array.Clear(list, active, lineCapacity - active + 1);

        // draw_sprites l.299-310: "find last non-zero entry and only draw that many +1 sprite. This is not 100%
        // correct as the hardware will keep drawing the #0 sprite over and over". The entries after the active
        // sprites are all 0, so the scan can start at the active count.
        int lastIndex;
        for (lastIndex = Math.Min(active, lineCapacity - 1); lastIndex >= 0; lastIndex--)
        {
            if (list[lastIndex] != 0)
            {
                break;
            }
        }

        // "add the +1 now, just in case the 0 at the end is real sprite": unless the list is full, one more entry
        // (sprite #0) is drawn after the active sprites.
        if (lastIndex != lineCapacity - 1)
        {
            lastIndex++;
        }

        return lastIndex;
    }

    /// <summary>Draws the sprites of one scanline (port of <c>draw_sprites</c>, l.312-458).</summary>
    private void DrawLine(ref SpriteLine line, int lastIndex)
    {
        var vram = line.Vram;
        var list = _lineList;
        var scanline = line.Scanline;
        var width = line.Image.Length;
        var originX = line.OriginX;
        var zoomRom = line.ZoomRom;
        var gfx = line.Gfx;

        // l.285-290.
        var y = 0;
        var x = 0;
        var rows = 0;
        var zoomY = 0;
        var zoomX = 0;

        for (var index = 0; index <= lastIndex; index++)
        {
            var sprite = list[index] & 0x01FF;
            int yControl = vram[VideoState.Scb3Base | sprite];
            int zoomControl = vram[VideoState.Scb2Base | sprite];

            if ((yControl & 0x40) != 0)
            {
                // l.318-323: if chained, go to next X coordinate and get new X zoom.
                x = (x + zoomX + 1) & 0x01FF;
                zoomX = (zoomControl >> 8) & 0x0F;
            }
            else
            {
                // l.324-334: new block.
                y = 0x200 - (yControl >> 7);
                x = vram[VideoState.Scb4Base | sprite] >> 7;
                zoomY = zoomControl & 0xFF;
                zoomX = (zoomControl >> 8) & 0x0F;
                rows = yControl & 0x3F;
            }

            // l.336-338: "skip if falls completely outside the screen": (x >= 0x140) && (x <= 0x1f0).
            // Generalized to the viewport: no pixel of the 16 pixel wide sprite can wrap into it.
            var dx = (x - originX) & PlaneMask;
            if (dx >= width && dx <= 0x1F0)
            {
                continue;
            }

            // l.340-342: "double check the Y coordinate" (sprite_on_scanline, l.277-280; rows == 0 passes here).
            if (rows != 0 && rows < 0x20 && ((scanline - y) & 0x1FF) >= rows * 0x10)
            {
                continue;
            }

            if (line.Filter is { } filter && !filter.Contains(sprite))
            {
                continue;
            }

            // l.344-349.
            var spriteLine = (scanline - y) & 0x1FF;
            var zoomLine = spriteLine & 0xFF;
            var invert = (spriteLine & 0x100) != 0;
            if (invert)
            {
                zoomLine ^= 0xFF;
            }

            // l.351-360: more than 32 rows, the shrunk graphics repeat over the whole height.
            if (rows > 0x20)
            {
                zoomLine %= (zoomY + 1) << 1;
                if (zoomLine > zoomY)
                {
                    zoomLine = ((zoomY + 1) << 1) - 1 - zoomLine;
                    invert = !invert;
                }
            }

            // l.362-371: L0 ROM lookup, bits 7-4 = tile, bits 3-0 = line in the tile; mirrored for the second half.
            int zoomEntry = zoomRom[(zoomY << 8) | zoomLine];
            var spriteY = zoomEntry & 0x0F;
            var tile = zoomEntry >> 4;
            if (invert)
            {
                spriteY ^= 0x0F;
                tile ^= 0x1F;
            }

            // l.373-375.
            var tileAddress = (sprite << 6) | (tile << 1);
            int attributes = vram[tileAddress + 1];
            var code = ((attributes << 12) & 0xF0000) | vram[tileAddress];

            // l.377-384: substitute auto animation bits.
            if (line.AnimEnabled)
            {
                if ((attributes & 0x08) != 0)
                {
                    code = (code & ~0x07) | (line.AnimCounter & 0x07);
                }
                else if ((attributes & 0x04) != 0)
                {
                    code = (code & ~0x03) | (line.AnimCounter & 0x03);
                }
            }

            // l.386-388: vertical flip.
            if ((attributes & 0x02) != 0)
            {
                spriteY ^= 0x0F;
            }

            // l.392-393: gfx_base = ((code << 8) | (sprite_y << 4)) & m_sprite_gfx_address_mask. MAME's decoded
            // buffer is padded with zeros up to the mask: a tile beyond the ROM is transparent.
            var gfxTile = code & line.TileMask;
            if (gfxTile >= line.TileCount)
            {
                continue;
            }

            var source = gfx.Slice((gfxTile << 8) | (spriteY << 4), 16);

            // A fully transparent tile line draws nothing (frequent in real graphics): skip it early.
            if ((BinaryPrimitives.ReadUInt64LittleEndian(source) | BinaryPrimitives.ReadUInt64LittleEndian(source[8..])) == 0)
            {
                continue;
            }

            // l.395: line_pens = &m_pens[attr >> 8 << m_bppshift].
            var pens = line.Highlight is { } highlight && highlight.Contains(sprite) ? _highlightPens : _pens;
            var palette = (attributes >> 8) << 4;

            // l.397-406: horizontal flip (gfx_base + 0x0f, x_inc = -1), i.e. tile column ^ 15.
            var flip = (attributes & 0x01) != 0 ? 0x0F : 0;

            // l.408-456: one destination pixel per set bit of zoom_x_tables[zoom_x], no gap between them.
            var count = zoomX + 1;
            var columns = ZoomXColumns.AsSpan(zoomX << 4, count);
            var owner = (ushort)sprite;
            var ownerTile = (byte)tile;

            if (dx + count <= width)
            {
                var destination = line.Image.Slice(dx, count);
                var ownerSprites = line.OwnerSprite.Slice(dx, count);
                var ownerTiles = line.OwnerTile.Slice(dx, count);
                for (var i = 0; i < destination.Length; i++)
                {
                    // draw_pixel (l.711-717): color 0 is transparent. Written without a branch (the destination
                    // is kept through a mask): pixel transparency is noise for the branch predictor.
                    int pixel = source[columns[i] ^ flip];
                    var keep = (uint)((pixel - 1) >> 31); // all ones when the pixel is transparent
                    destination[i] = (destination[i] & keep) | (pens[palette + pixel] & ~keep);
                    ownerSprites[i] = (ushort)((ownerSprites[i] & keep) | (owner & ~keep));
                    ownerTiles[i] = (byte)((ownerTiles[i] & keep) | (ownerTile & ~keep));
                }
            }
            else
            {
                // Clipped by the right edge of the viewport, or wrapping around the plane (l.429-456).
                for (var i = 0; i < columns.Length; i++)
                {
                    var cx = (dx + i) & PlaneMask;
                    int pixel = source[columns[i] ^ flip];
                    if (cx < width && pixel != 0)
                    {
                        line.Image[cx] = pens[palette + pixel];
                        line.OwnerSprite[cx] = owner;
                        line.OwnerTile[cx] = ownerTile;
                    }
                }
            }
        }
    }

    /// <summary>Per-scanline drawing context (spans cannot be stored in the renderer itself).</summary>
    private ref struct SpriteLine
    {
        public ushort[] Vram;
        public ReadOnlySpan<byte> Gfx;
        public int TileMask;
        public int TileCount;
        public ReadOnlySpan<byte> ZoomRom;
        public bool AnimEnabled;
        public int AnimCounter;
        public SpriteSet? Filter;
        public SpriteSet? Highlight;
        public int OriginX;
        public int Scanline;
        public Span<uint> Image;
        public Span<ushort> OwnerSprite;
        public Span<byte> OwnerTile;
    }
}
