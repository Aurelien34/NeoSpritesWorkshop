using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Graphics;
using NeoGeo.Core.Tests.Rom.Decoding;

namespace NeoGeo.Core.Tests.Export;

public class PngExporterTests
{
    /// <summary>16 tiles; pixel (x, y) of tile n has index (x + y + n) % 16.</summary>
    private static SpriteTileSet Tiles()
    {
        var pixels = new byte[16 * 256];
        for (int n = 0; n < 16; n++)
        {
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    pixels[(n * 256) + (y * 16) + x] = (byte)((x + y + n) % 16);
                }
            }
        }

        var (odd, even) = TileEncoders.EncodeSpritePair(pixels);
        return SpriteTileSet.FromCRomPair(odd, even);
    }

    private static (NeoProject Project, int PaletteId) ProjectWithPalette()
    {
        var p = new NeoProject();
        var colors = new NeoColor[16];
        for (int i = 0; i < 16; i++)
        {
            colors[i] = NeoColor.FromComponents(i * 2, 31 - (i * 2), i);
        }

        return (p, p.Palettes.Add(new Palette(colors)));
    }

    [Fact]
    public void Renders_columns_side_by_side_with_flips_animation_and_transparency()
    {
        var (p, id) = ProjectWithPalette();
        var argb = p.Palettes.GetById(id).Palette.Argb.ToArray();
        var obj = new SpriteObject();
        obj.Columns.Add(new SpriteColumn { Tiles = { new SpriteTileRef(0, id), new SpriteTileRef(1, id, FlipH: true) } });
        obj.Columns.Add(new SpriteColumn { Tiles = { new SpriteTileRef(8, id, FlipV: true, Anim: AutoAnim.TwoBit) } });

        var image = PngExporter.RenderObject(obj, p.Palettes, Tiles(), animCounter: 6);

        Assert.Equal((32, 32), (image.Width, image.Height));
        Assert.Equal(0u, image[0, 0]);                          // index 0: transparent
        Assert.Equal(argb[5], image[2, 3]);                     // tile 0
        Assert.Equal(argb[(14 + 0 + 1) % 16], image[1, 16]);    // tile 1, flipped: x = 1 reads source x = 14
        Assert.Equal(argb[(0 + 15 + 10) % 16], image[16, 0]);   // tile 8 animated to 10 (2-bit, counter 6), flipped: y = 15
        Assert.Equal(0u, image[20, 20]);                        // below the shorter column
    }

    [Fact]
    public void Writes_a_scaled_png()
    {
        var (p, id) = ProjectWithPalette();
        var obj = new SpriteObject();
        obj.Columns.Add(new SpriteColumn { Tiles = { new SpriteTileRef(3, id) } });
        var tiles = Tiles();

        using var ms = new MemoryStream();
        PngExporter.WriteObject(ms, obj, p.Palettes, tiles, scale: 3);
        ms.Position = 0;
        var png = PngReader.Read(ms);

        var native = PngExporter.RenderObject(obj, p.Palettes, tiles);
        Assert.Equal((48, 48), (png.Width, png.Height));
        Assert.Equal(native[5, 7], png[(5 * 3) + 2, (7 * 3) + 1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => PngExporter.Scale(native, 0));
    }

    [Fact]
    public void Missing_palette_throws()
    {
        var obj = new SpriteObject();
        obj.Columns.Add(new SpriteColumn { Tiles = { new SpriteTileRef(0, 99) } });
        Assert.Throws<ExportException>(() => PngExporter.RenderObject(obj, new PaletteTable(), Tiles()));
    }
}
