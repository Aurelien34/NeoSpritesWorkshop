using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Video.Rendering;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Extraction;

public class ObjectExtractorTests
{
    private static readonly ExtractionOptions Merge = ExtractionOptions.Default with { MergeNeighbours = true };

    // Tile 0 transparent, tiles 1-15 opaque, tile 16 transparent, tile 17 opaque.
    private static readonly SpriteTileSet Tiles = RenderKit.SpriteTiles(BuildTiles());

    private static byte[] BuildTiles()
    {
        var pixels = RenderKit.RandomTilePixels(32, 7);
        pixels.AsSpan(16 * 256, 256).Clear();
        return pixels;
    }

    private static VideoState NewState() => RenderKit.NewState();

    [Fact]
    public void Native_sticky_chains_become_objects()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 10, 20, 2);
        RenderKit.SetSprite(s, 2, 0, 0, 2, zoomH: 7, sticky: true);
        RenderKit.SetSprite(s, 3, 0, 0, 2, sticky: true);
        RenderKit.SetSprite(s, 4, 200, 100, 1);

        var objects = ObjectExtractor.Extract(s);

        Assert.Equal(2, objects.Count);
        var chain = objects[0];
        Assert.Equal([1, 2, 3], chain.Sprites);
        Assert.Equal([15, 7, 15], chain.ZoomH);
        Assert.Equal(new PixelRect(10, 20, 40, 32), chain.Bounds);
        Assert.Equal(ObjectVisibility.Visible, chain.Visibility);
        Assert.False(chain.IsMerged);
        Assert.Null(chain.IsEmpty);
        Assert.Equal([4], objects[1].Sprites);
    }

    [Fact]
    public void Zero_height_sprites_are_ignored_by_default()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 10, 20, 2);

        Assert.Single(ObjectExtractor.Extract(s));
        var all = ObjectExtractor.Extract(s, ExtractionOptions.Default with { IgnoreZeroHeight = false });
        Assert.Equal(ExtractionOptions.Default.SpriteCount, all.Count);
        Assert.All(all.Where(o => o.FirstSprite != 1), o => Assert.Equal(ObjectVisibility.Offscreen, o.Visibility));
    }

    [Fact]
    public void Sprite_count_limits_the_scan()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 380, 10, 20, 2);
        RenderKit.SetSprite(s, 381, 10, 20, 2);
        RenderKit.SetSprite(s, 447, 10, 20, 2);

        Assert.Equal([380], ObjectExtractor.Extract(s).Select(o => o.FirstSprite));
        Assert.Equal([380, 381, 447], ObjectExtractor.Extract(s, ExtractionOptions.Default with { SpriteCount = 448 }).Select(o => o.FirstSprite));
    }

    [Fact]
    public void Merge_appends_consecutive_adjacent_sprites()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 100, 50, 3, zoomH: 7);
        RenderKit.SetSprite(s, 2, 108, 50, 3);
        RenderKit.SetSprite(s, 3, 124, 50, 3);

        Assert.Equal(3, ObjectExtractor.Extract(s).Count);
        var merged = Assert.Single(ObjectExtractor.Extract(s, Merge));
        Assert.Equal([1, 2, 3], merged.Sprites);
        Assert.True(merged.IsMerged);
        Assert.Equal(40, merged.Width);
    }

    [Fact]
    public void Merge_extends_a_native_chain()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 100, 50, 3);
        RenderKit.SetSprite(s, 2, 0, 0, 3, sticky: true);
        RenderKit.SetSprite(s, 3, 132, 50, 3);

        var merged = Assert.Single(ObjectExtractor.Extract(s, Merge));
        Assert.Equal([1, 2, 3], merged.Sprites);
    }

    [Theory]
    [InlineData(117, 50, 3, 255)] // gap in X
    [InlineData(116, 51, 3, 255)] // other Y
    [InlineData(116, 50, 4, 255)] // other height
    [InlineData(116, 50, 3, 128)] // other vertical zoom
    public void Merge_rejects_sprites_that_do_not_line_up(int x, int y, int size, int zoomV)
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 100, 50, 3);
        RenderKit.SetSprite(s, 2, x, y, size, zoomV: zoomV);

        var objects = ObjectExtractor.Extract(s, Merge);
        Assert.Equal(2, objects.Count);
        Assert.All(objects, o => Assert.False(o.IsMerged));
    }

    [Fact]
    public void Merge_chains_scattered_single_sprites_by_position()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 7, 100, 50, 2);
        RenderKit.SetSprite(s, 9, 300, 10, 1);   // alone
        RenderKit.SetSprite(s, 12, 132, 50, 2);
        RenderKit.SetSprite(s, 20, 116, 50, 2);

        var objects = ObjectExtractor.Extract(s, Merge);

        Assert.Equal(2, objects.Count);
        Assert.Equal([7, 20, 12], objects[0].Sprites);
        Assert.Equal(new PixelRect(100, 50, 48, 32), objects[0].Bounds);
        Assert.True(objects[0].IsMerged);
        Assert.Equal([9], objects[1].Sprites);
    }

    [Fact]
    public void Merge_handles_wrapping_in_x_and_full_rings()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 8, 50, 2);
        RenderKit.SetSprite(s, 5, 504, 50, 2);

        var wrapped = Assert.Single(ObjectExtractor.Extract(s, Merge));
        Assert.Equal([5, 1], wrapped.Sprites);
        Assert.Equal(new PixelRect(-8, 50, 32, 32), wrapped.Bounds);
        Assert.Equal(ObjectVisibility.Partial, wrapped.Visibility);

        // 32 sprites covering the whole 512-pixel ring: one object, starting at the lowest sprite.
        var ring = NewState();
        for (int i = 0; i < 32; i++)
        {
            RenderKit.SetSprite(ring, 1 + (2 * i), (i * 48) & 0x1FF, 30, 1);   // never adjacent in index order
        }

        var obj = Assert.Single(ObjectExtractor.Extract(ring, Merge));
        Assert.Equal(32, obj.ColumnCount);
        Assert.Equal(1, obj.FirstSprite);
        Assert.Equal(512, obj.Width);
    }

    [Fact]
    public void Sticky_chain_wraps_around_the_right_edge()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 500, 200, 4);
        RenderKit.SetSprite(s, 2, 0, 0, 4, sticky: true);

        var obj = Assert.Single(ObjectExtractor.Extract(s));
        Assert.Equal(new PixelRect(-12, 200, 32, 64), obj.Bounds);
        Assert.Equal(ObjectVisibility.Partial, obj.Visibility);
        Assert.Equal(2, obj.SpriteAt(5, 210));    // x 5 = 17 pixels from 500 (mod 512): second column
        Assert.Equal(1, obj.SpriteAt(-10, 210));
        Assert.Equal(1, obj.SpriteAt(502, 210));
        Assert.Equal(-1, obj.SpriteAt(20, 210));
    }

    [Fact]
    public void Visibility_and_offscreen_filter()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 10, 10, 2);     // visible
        RenderKit.SetSprite(s, 2, 310, 10, 2);    // partial (right edge)
        RenderKit.SetSprite(s, 3, 400, 10, 2);    // offscreen in X
        RenderKit.SetSprite(s, 4, 10, 300, 2);    // offscreen in Y
        RenderKit.SetSprite(s, 5, 10, -8, 2);     // partial (top edge)
        RenderKit.SetSprite(s, 6, 10, 0, 32);     // full height window: partial

        var objects = ObjectExtractor.Extract(s);
        Assert.Equal(
            [ObjectVisibility.Visible, ObjectVisibility.Partial, ObjectVisibility.Offscreen, ObjectVisibility.Offscreen, ObjectVisibility.Partial, ObjectVisibility.Partial],
            objects.Select(o => o.Visibility));

        var onScreen = ObjectExtractor.Extract(s, ExtractionOptions.Default with { IgnoreOffscreen = true });
        Assert.Equal([1, 2, 5, 6], onScreen.Select(o => o.FirstSprite));
    }

    [Fact]
    public void Empty_objects_are_detected_with_a_tile_set()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 10, 10, 2);     // tiles 0 and 16: transparent
        RenderKit.SetTile(s, 1, 1, 16, 1);
        RenderKit.SetSprite(s, 2, 50, 10, 1);     // tile 3: opaque
        RenderKit.SetTile(s, 2, 0, 3, 1);
        RenderKit.SetSprite(s, 3, 90, 10, 1);     // tile 16 animated (2 bits): frame 17 is opaque
        RenderKit.SetTile(s, 3, 0, 16, 1, anim: AutoAnim.TwoBit);
        RenderKit.SetSprite(s, 4, 130, 10, 1);    // opaque tile 5 beyond the size: not read
        RenderKit.SetTile(s, 4, 1, 5, 1);

        var objects = ObjectExtractor.Extract(s, null, Tiles);
        Assert.Equal([true, false, false, true], objects.Select(o => o.IsEmpty));

        var kept = ObjectExtractor.Extract(s, ExtractionOptions.Default with { IgnoreEmpty = true }, Tiles);
        Assert.Equal([2, 3], kept.Select(o => o.FirstSprite));
        Assert.Equal(4, ObjectExtractor.Extract(s, ExtractionOptions.Default with { IgnoreEmpty = true }).Count);
    }

    [Theory]
    [InlineData(0, 255, 0u)]
    [InlineData(2, 255, 0x3u)]
    [InlineData(17, 255, 0x1FFFFu)]
    [InlineData(32, 255, 0xFFFFFFFFu)]
    [InlineData(40, 255, 0xFFFFFFFFu)]
    [InlineData(8, 127, 0xFFFFu)]        // 128 lines sample the 16 tiles of the first half
    [InlineData(1, 0, 0x8100u)]          // one useful line (line $88: tile 8), then the last line of tile 15
    public void Used_tile_mask_follows_the_zoom_rom(int size, int zoomV, uint expected)
    {
        Assert.Equal(expected, ObjectExtractor.GetUsedTileMask(size, zoomV));
    }

    [Fact]
    public void Zoomed_columns_reading_beyond_their_size_are_flagged()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 10, 10, 8, zoomV: 127);
        RenderKit.SetSprite(s, 2, 50, 10, 16, zoomV: 100);

        var objects = ObjectExtractor.Extract(s);
        Assert.True(objects[0].UsesTilesBeyondSize);
        Assert.False(objects[1].UsesTilesBeyondSize);
    }

    [Fact]
    public void FindAt_uses_bounds_with_priority_to_the_highest_sprite()
    {
        var s = NewState();
        RenderKit.SetSprite(s, 1, 10, 10, 2);
        RenderKit.SetSprite(s, 2, 0, 0, 2, sticky: true);
        RenderKit.SetSprite(s, 3, 20, 20, 2);

        var objects = ObjectExtractor.Extract(s);
        Assert.Equal(1, ObjectExtractor.FindAt(objects, 12, 12)!.FirstSprite);
        Assert.Equal(3, ObjectExtractor.FindAt(objects, 25, 25)!.FirstSprite);   // also over column 1 of the chain: 3 wins
        Assert.Null(ObjectExtractor.FindAt(objects, 100, 100));

        var inRect = ObjectExtractor.FindInRect(objects, new PixelRect(0, 0, 15, 15));
        Assert.Equal([1], inRect.Select(o => o.FirstSprite));
        Assert.Equal(2, ObjectExtractor.FindInRect(objects, new PixelRect(30, 30, 5, 5)).Count);
        Assert.Single(ObjectExtractor.FindInRect(objects, new PixelRect(-505, 18, 15, 1)));   // modulo 512 -> (7, 18)
    }

    [Fact]
    public void FindAt_uses_the_rendered_owner_map()
    {
        var pixels = RenderKit.RandomTilePixels(4, 3);
        pixels.AsSpan(2 * 256, 128).Clear();               // tile 2: top half transparent
        var tiles = RenderKit.SpriteTiles(pixels);
        var s = NewState();
        s.Vram[VideoState.Scb4Base] = 0xBE00;              // park sprite 0
        RenderKit.SetSprite(s, 1, 10, 10, 1);
        RenderKit.SetTile(s, 1, 0, 1, 1);
        RenderKit.SetSprite(s, 2, 18, 10, 1);
        RenderKit.SetTile(s, 2, 0, 2, 1);

        var objects = ObjectExtractor.Extract(s);
        var frame = RenderKit.Render(s, tiles);

        Assert.Equal(1, ObjectExtractor.FindAt(objects, 20, 12, frame)!.FirstSprite);   // sprite 2 transparent there
        Assert.Equal(2, ObjectExtractor.FindAt(objects, 20, 20, frame)!.FirstSprite);
        Assert.Null(ObjectExtractor.FindAt(objects, 100, 100, frame));
        Assert.Null(ObjectExtractor.FindAt(objects, -1, 0, frame));

        Assert.Equal([1], ObjectExtractor.FindInRect(objects, new PixelRect(18, 10, 8, 8), frame).Select(o => o.FirstSprite));
        Assert.Equal(2, ObjectExtractor.FindInRect(objects, new PixelRect(-5, -5, 100, 100), frame).Count);
    }
}
