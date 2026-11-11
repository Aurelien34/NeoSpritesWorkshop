using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

#pragma warning disable IDE1006, SA1300, SA1310 // MAME identifiers are kept as they are, to ease the comparison with the C++ source.

/// <summary>
/// Test oracle: a deliberately literal, unoptimized transliteration of MAME 0.276 (tag <c>mame0276</c>)
/// <c>src/mame/neogeo/neogeo_spr.cpp</c> (<c>parse_sprites</c>, <c>draw_sprites</c>, <c>draw_fixed_layer</c>,
/// <c>draw_fixed_layer_2pixels</c>, <c>neosprite_optimized_device::draw_pixel</c>) and of
/// <c>neogeo_v.cpp</c> (<c>screen_update</c>, <c>set_pens</c>).
/// Variable names, control flow and the 384 × 264 bitmap with its blanking offsets are those of MAME, so that the
/// file can be checked against the C++ source line by line. The production renderer is compared with it.
/// </summary>
internal sealed class MameReference
{
    public const int NEOGEO_HTOTAL = 0x180;
    public const int NEOGEO_HBEND = 0x01c;
    public const int NEOGEO_HBSTART = 0x15c;
    public const int NEOGEO_VTOTAL = 0x108;
    public const int NEOGEO_VBEND = 0x010;
    public const int NEOGEO_VBSTART = 0x0f0;

    public const int FIX_BANKTYPE_STD = 0;
    public const int FIX_BANKTYPE_GAROU = 1;
    public const int FIX_BANKTYPE_KOF2000 = 2;

    private const int MAX_SPRITES_PER_SCREEN = 381;
    private const int MAX_SPRITES_PER_LINE = 96;

    /* horizontal zoom table - verified on real hardware */
    private static readonly ushort[] zoom_x_tables =
    [
        0x0080, 0x0880, 0x0888, 0x2888, 0x288a, 0x2a8a, 0x2aaa, 0xaaaa, 0xaaea, 0xbaea, 0xbaeb, 0xbbeb, 0xbbef, 0xfbef, 0xfbff, 0xffff,
    ];

    private readonly ushort[] m_videoram_drawsource;
    private readonly byte[] m_region_zoomy;
    private readonly byte[] m_spritegfx8;
    private readonly int m_sprite_gfx_address_mask;
    private readonly byte[] m_region_fixed;
    private readonly byte[] m_region_fixedbios;
    private readonly int m_fixed_layer_source;
    private readonly int m_fixed_layer_bank_type;
    private readonly int m_auto_animation_disabled;
    private readonly int m_auto_animation_counter;
    private readonly uint[] m_pens = new uint[0x1000];
    private readonly uint m_bg_pen;
    private readonly uint[] bitmap = new uint[NEOGEO_HTOTAL * NEOGEO_VTOTAL];
    private const int m_bppshift = 4;

    /// <param name="state">Video state (copied: MAME stores the sprite lists in VRAM).</param>
    /// <param name="sprites">Decoded sprite tiles (MAME <c>m_sprite_gfx</c>, padded with zeros up to the address mask).</param>
    /// <param name="fixedRom">Raw game S-ROM (MAME region <c>fixed</c>).</param>
    /// <param name="fixedBiosRom">Raw BIOS SFIX (MAME region <c>fixedbios</c>).</param>
    /// <param name="zoom">L0 ROM (MAME region <c>zoomy</c>).</param>
    /// <param name="fixBankType">One of the <c>FIX_BANKTYPE_*</c> values.</param>
    public MameReference(VideoState state, SpriteTileSet sprites, byte[] fixedRom, byte[] fixedBiosRom, ZoomRom zoom, int fixBankType = FIX_BANKTYPE_STD)
    {
        m_videoram_drawsource = (ushort[])state.Vram.Clone();
        m_region_zoomy = zoom.Data.ToArray();

        // neosprite_optimized_device::optimize_helper: spritegfx.resize(mask + 1), zero filled beyond the region.
        m_spritegfx8 = new byte[(sprites.AddressMask + 1) * 256];
        sprites.Pixels.CopyTo(m_spritegfx8);
        m_sprite_gfx_address_mask = m_spritegfx8.Length - 1;

        m_region_fixed = fixedRom;
        m_region_fixedbios = fixedBiosRom;
        m_fixed_layer_source = state.Registers.FixedLayerSource == FixSource.Game ? 1 : 0;
        m_fixed_layer_bank_type = fixBankType;
        m_auto_animation_disabled = state.Registers.AutoAnimDisabled ? 1 : 0;
        m_auto_animation_counter = state.Registers.AutoAnimCounter & 0xff; // u8

        // neogeo_v.cpp set_pens: pen_base = m_palette->pens() + m_palette_bank + (m_screen_shadow ? 0x2000 : 0);
        // m_bg_pen = pen_base + 0xfff. The pen colors themselves are those of paletteram_w (checked by the NeoColor tests).
        var m_palette_bank = state.PaletteBank != 0 ? 0x1000 : 0;
        for (var i = 0; i < 0x1000; i++)
        {
            var color = new NeoColor(state.PaletteRam[m_palette_bank + i]);
            m_pens[i] = state.Registers.ScreenShadow ? color.ToArgb32Shadow() : color.ToArgb32();
        }

        m_bg_pen = m_pens[0xfff];
    }

    /// <summary>Runs a whole frame and returns the visible area (320 × 224, row-major).</summary>
    public uint[] RenderVisible()
    {
        for (var scanline = 0; scanline < NEOGEO_VTOTAL; scanline++)
        {
            // sprite_line_timer_callback: the sprites of a scanline are parsed at its beginning and the scanline is
            // drawn (update_partial) at the beginning of the next one. Only visible scanlines are drawn.
            parse_sprites(scanline);
            if (scanline >= NEOGEO_VBEND && scanline < NEOGEO_VBSTART)
            {
                screen_update(scanline);
            }
        }

        const int width = NEOGEO_HBSTART - NEOGEO_HBEND;
        const int height = NEOGEO_VBSTART - NEOGEO_VBEND;
        var visible = new uint[width * height];
        for (var y = 0; y < height; y++)
        {
            Array.Copy(bitmap, ((y + NEOGEO_VBEND) * NEOGEO_HTOTAL) + NEOGEO_HBEND, visible, y * width, width);
        }

        return visible;
    }

    private static bool BIT(int value, int bit) => ((value >> bit) & 1) != 0;

    private void screen_update(int scanline)
    {
        // fill with background color first
        Array.Fill(bitmap, m_bg_pen, scanline * NEOGEO_HTOTAL, NEOGEO_HTOTAL);

        draw_sprites(scanline);

        draw_fixed_layer(scanline);
    }

    private void draw_fixed_layer(int scanline)
    {
        var gfx_base = m_fixed_layer_source != 0 ? m_region_fixed : m_region_fixedbios;
        var addr_mask = (uint)(m_fixed_layer_source != 0 ? m_region_fixed.Length : m_region_fixedbios.Length) - 1;
        var video_data = 0x7000 | (scanline >> 3);
        var pixel_addr = (scanline * NEOGEO_HTOTAL) + NEOGEO_HBEND;

        var garouoffsets = new int[34];
        var banked = m_fixed_layer_source != 0 && (addr_mask > 0x1ffff);

        /* thanks to Mr K for the garou & kof2000 banking info */
        /* Build line banking table for Garou & MS3 before starting render */
        if (banked && m_fixed_layer_bank_type == FIX_BANKTYPE_GAROU)
        {
            var garoubank = 0;
            var k = 0;
            var y = 0;
            while (y < 32)
            {
                if (m_videoram_drawsource[0x7500 + k] == 0x0200 && (m_videoram_drawsource[0x7580 + k] & 0xff00) == 0xff00)
                {
                    garoubank = m_videoram_drawsource[0x7580 + k] & 3;
                    garouoffsets[y++] = garoubank;
                }

                garouoffsets[y++] = garoubank;
                k += 2;
            }
        }

        for (var x = 0; x < 40; x++)
        {
            var code_and_palette = m_videoram_drawsource[video_data];
            var code = (ushort)(code_and_palette & 0x0fff);

            if (banked)
            {
                var y = scanline >> 3;
                switch (m_fixed_layer_bank_type)
                {
                    case FIX_BANKTYPE_GAROU:
                        /* Garou, MSlug 3 */
                        code += (ushort)(0x1000 * (garouoffsets[(y - 2) & 31] ^ 3));
                        break;
                    case FIX_BANKTYPE_KOF2000:
                        code += (ushort)(0x1000 * (((m_videoram_drawsource[0x7500 + ((y - 1) & 31) + (32 * (x / 6))] >> ((5 - (x % 6)) * 2)) & 3) ^ 3));
                        break;
                }
            }

            {
                var gfx_offset = (int)((uint)((code << 5) | (scanline & 0x07)) & addr_mask);

                var char_pens = code_and_palette >> 12 << m_bppshift;

                int[] pix_offsets = [0x10, 0x18, 0x00, 0x08];

                for (var i = 0; i < 4; i++)
                {
                    draw_fixed_layer_2pixels(ref pixel_addr, gfx_offset + pix_offsets[i], gfx_base, char_pens);
                }
            }

            video_data += 0x20;
        }
    }

    private void draw_fixed_layer_2pixels(ref int pixel_addr, int offset, byte[] gfx_base, int char_pens)
    {
        var data = gfx_base[offset];

        if ((data & 0x0f) != 0)
        {
            bitmap[pixel_addr] = m_pens[char_pens + (data & 0x0f)];
        }

        pixel_addr++;

        if ((data & 0xf0) != 0)
        {
            bitmap[pixel_addr] = m_pens[char_pens + ((data & 0xf0) >> 4)];
        }

        pixel_addr++;
    }

    private static bool sprite_on_scanline(int scanline, int y, int rows)
    {
        return (rows == 0) || (rows >= 0x20) || ((scanline - y) & 0x1ff) < (rows * 0x10);
    }

    private void draw_sprites(int scanline)
    {
        int max_sprite_index;
        var y = 0;
        var x = 0;
        var rows = 0;
        var zoom_y = 0;
        var zoom_x = 0;
        int sprite_list;

        /* select the active list */
        if (BIT(scanline, 0))
        {
            sprite_list = 0x8680;
        }
        else
        {
            sprite_list = 0x8600;
        }

        /* optimization -- find last non-zero entry and only draw that many +1
           sprite.  This is not 100% correct as the hardware will keep drawing
           the #0 sprite over and over, but we need the speed */
        for (max_sprite_index = MAX_SPRITES_PER_LINE - 1; max_sprite_index >= 0; max_sprite_index--)
        {
            if (m_videoram_drawsource[sprite_list + max_sprite_index] != 0)
            {
                break;
            }
        }

        /* add the +1 now, just in case the 0 at the end is real sprite */
        if (max_sprite_index != (MAX_SPRITES_PER_LINE - 1))
        {
            max_sprite_index = max_sprite_index + 1;
        }

        for (var sprite_index = 0; sprite_index <= max_sprite_index; sprite_index++)
        {
            var sprite_number = m_videoram_drawsource[sprite_list + sprite_index] & 0x01ff;
            int y_control = m_videoram_drawsource[0x8200 | sprite_number];
            int zoom_control = m_videoram_drawsource[0x8000 | sprite_number];

            /* if chained, go to next X coordinate and get new X zoom */
            if (BIT(y_control, 6))
            {
                x = (x + zoom_x + 1) & 0x01ff;
                zoom_x = (zoom_control >> 8) & 0x0f;
            }
            /* new block */
            else
            {
                y = 0x200 - (y_control >> 7);
                x = m_videoram_drawsource[0x8400 | sprite_number] >> 7;

                zoom_y = zoom_control & 0xff;

                zoom_x = (zoom_control >> 8) & 0x0f;
                rows = y_control & 0x3f;
            }

            /* skip if falls completely outside the screen */
            if ((x >= 0x140) && (x <= 0x1f0))
            {
                continue;
            }

            /* double check the Y coordinate, in case somebody modified the sprite coordinate
               since we buffered it */
            if (sprite_on_scanline(scanline, y, rows))
            {
                var sprite_line = (scanline - y) & 0x1ff;
                var zoom_line = sprite_line & 0xff;
                var invert = BIT(sprite_line, 8);

                if (invert)
                {
                    zoom_line ^= 0xff;
                }

                if (rows > 0x20)
                {
                    zoom_line = zoom_line % ((zoom_y + 1) << 1);

                    if (zoom_line > zoom_y)
                    {
                        zoom_line = ((zoom_y + 1) << 1) - 1 - zoom_line;
                        invert = !invert;
                    }
                }

                int sprite_y_and_tile = m_region_zoomy[(zoom_y << 8) | zoom_line];

                var sprite_y = sprite_y_and_tile & 0x0f;
                var tile = sprite_y_and_tile >> 4;

                if (invert)
                {
                    sprite_y ^= 0x0f;
                    tile ^= 0x1f;
                }

                var attr_and_code_offs = (sprite_number << 6) | (tile << 1);
                int attr = m_videoram_drawsource[attr_and_code_offs + 1];
                var code = ((attr << 12) & 0xf0000) | m_videoram_drawsource[attr_and_code_offs];

                /* substitute auto animation bits */
                if (m_auto_animation_disabled == 0)
                {
                    if (BIT(attr, 3))
                    {
                        code = (code & ~0x07) | (m_auto_animation_counter & 0x07);
                    }
                    else if (BIT(attr, 2))
                    {
                        code = (code & ~0x03) | (m_auto_animation_counter & 0x03);
                    }
                }

                /* vertical flip? */
                if (BIT(attr, 1))
                {
                    sprite_y ^= 0x0f;
                }

                var zoom_x_table = zoom_x_tables[zoom_x];

                /* compute offset in gfx ROM and mask it to the number of bits available */
                var gfx_base = ((code << 8) | (sprite_y << 4)) & m_sprite_gfx_address_mask;

                var line_pens = attr >> 8 << m_bppshift;

                int x_inc;

                /* horizontal flip? */
                if (BIT(attr, 0))
                {
                    gfx_base = gfx_base + 0x0f;
                    x_inc = -1;
                }
                else
                {
                    x_inc = 1;
                }

                /* draw the line - no wrap-around */
                if (x <= 0x01f0)
                {
                    var pixel_addr = (scanline * NEOGEO_HTOTAL) + x + NEOGEO_HBEND;

                    for (var i = 0; i < 0x10; i++)
                    {
                        if (BIT(zoom_x_table, 15))
                        {
                            draw_pixel(gfx_base, pixel_addr, line_pens);

                            pixel_addr++;
                        }

                        zoom_x_table <<= 1;
                        if (zoom_x_table == 0)
                        {
                            break;
                        }

                        gfx_base += x_inc;
                    }
                }
                /* wrap-around */
                else
                {
                    var x_save = x;
                    var pixel_addr = (scanline * NEOGEO_HTOTAL) + NEOGEO_HBEND;

                    for (var i = 0; i < 0x10; i++)
                    {
                        if (BIT(zoom_x_table, 15))
                        {
                            if (x >= 0x200)
                            {
                                draw_pixel(gfx_base, pixel_addr, line_pens);

                                pixel_addr++;
                            }

                            x++;
                        }

                        zoom_x_table <<= 1;
                        if (zoom_x_table == 0)
                        {
                            break;
                        }

                        gfx_base += x_inc;
                    }

                    x = x_save;
                }
            }
        }
    }

    private void parse_sprites(int scanline)
    {
        var y = 0;
        var rows = 0;
        int sprite_list;

        var active_sprite_count = 0;

        /* select the active list */
        if (BIT(scanline, 0))
        {
            sprite_list = 0x8680;
        }
        else
        {
            sprite_list = 0x8600;
        }

        /* scan all sprites */
        for (ushort sprite_number = 0; sprite_number < MAX_SPRITES_PER_SCREEN; sprite_number++)
        {
            int y_control = m_videoram_drawsource[0x8200 | sprite_number];

            /* if not chained, get Y position and height, otherwise use previous values */
            if (BIT(~y_control, 6))
            {
                y = 0x200 - (y_control >> 7);
                rows = y_control & 0x3f;
            }

            /* skip sprites with 0 rows */
            if (rows == 0)
            {
                continue;
            }

            if (!sprite_on_scanline(scanline, y, rows))
            {
                continue;
            }

            /* sprite is on this scanline, add it to active list */
            m_videoram_drawsource[sprite_list] = sprite_number;

            sprite_list++;

            /* increment sprite count, and if we reached the max, bail out */
            active_sprite_count++;

            if (active_sprite_count == MAX_SPRITES_PER_LINE)
            {
                break;
            }
        }

        /* fill the rest of the sprite list with 0, including one extra entry */
        Array.Clear(m_videoram_drawsource, sprite_list, MAX_SPRITES_PER_LINE - active_sprite_count + 1);
    }

    // neosprite_optimized_device::draw_pixel
    private void draw_pixel(int romaddr, int dst, int line_pens)
    {
        var gfx = m_spritegfx8[romaddr];

        if (gfx != 0)
        {
            bitmap[dst] = m_pens[line_pens + gfx];
        }
    }
}
