using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Project.Legacy;

/// <summary>Builds synthetic v1 projects (old tool and vram_dump.lua variants) for the always-run tests.</summary>
internal static class LegacySamples
{
    public static readonly ushort[] PuzzleWords =
    [
        0x49CC, 0x7FEB, 0x7FC9, 0x6EA7, 0x2B73, 0x7FCF, 0x7F9C, 0x2E68, 0x0C46, 0x0910, 0x5DFC, 0x1BDA, 0x29B8, 0x4CCD, 0x7FFF, 0x0000,
    ];

    /// <summary>Old tool default palette (SaveStateManager.paletteDefault).</summary>
    public static readonly (int R, int G, int B)[] DefaultPalette =
    [
        (0, 0, 0), (0, 0, 170), (170, 0, 0), (170, 0, 170), (0, 170, 0), (170, 170, 0), (0, 170, 170), (170, 170, 170),
        (85, 85, 85), (85, 85, 255), (255, 85, 85), (255, 85, 255), (85, 255, 85), (255, 255, 85), (85, 255, 255), (255, 255, 255),
    ];

    public static ushort[] Words(ushort seed) => [.. Enumerable.Range(0, 16).Select(i => (ushort)(seed + (i * 0x0111)))];

    /// <summary>ScreenGeneo palette (old tool layout) from NeoGeo words.</summary>
    public static JsonObject V1Palette(params ushort[] words) => new()
    {
        ["Colors"] = new JsonArray([.. words.Select(w => (JsonNode)Rgb(new NeoColor(w).ToLegacyRgb()))]),
    };

    public static JsonObject DefaultPaletteNode() => new()
    {
        ["Colors"] = new JsonArray([.. DefaultPalette.Select(c => (JsonNode)new JsonObject { ["R"] = c.R, ["G"] = c.G, ["B"] = c.B })]),
    };

    public static JsonObject Rgb(LegacyRgb c) => new() { ["R"] = (int)c.R, ["G"] = (int)c.G, ["B"] = (int)c.B };

    public static JsonObject Tile(uint number, JsonObject palette, bool flipH = false, bool flipV = false, int anim = 0) => new()
    {
        ["TileNumber"] = number,
        ["FlipH"] = flipH,
        ["FlipV"] = flipV,
        ["AutoAnim"] = anim,
        ["Palette"] = palette.DeepClone(),
    };

    public static JsonArray Tiles(int count, uint first, JsonObject palette) =>
        [.. Enumerable.Range(0, count).Select(i => (JsonNode)Tile(first + (uint)i, palette))];

    /// <summary>A sprite in the old tool property order.</summary>
    public static JsonObject Sprite(
        JsonArray tiles, int x, int y, long scb1, string? name = null, JsonArray? sticky = null,
        int shrinkH = 15, int shrinkV = 255, bool isSticky = false) => new()
        {
            ["Tiles"] = tiles,
            ["ShrinkingH"] = shrinkH,
            ["ShrinkingV"] = shrinkV,
            ["Sticky"] = isSticky,
            ["PositionX"] = x,
            ["PositionY"] = y,
            ["StickySprites"] = sticky ?? [],
            ["Scb1Address"] = scb1,
            ["Name"] = name,
        };

    public static JsonObject V1Project(string game, JsonArray sprites, JsonArray? fixPalettes, JsonArray? fixItems) => new()
    {
        ["GameCode"] = game,
        ["Sprites"] = sprites,
        ["FixPalettes"] = fixPalettes,
        ["FixLayerItems"] = fixItems,
    };

    public static JsonArray FixPalettes(Func<int, JsonObject> palette) => [.. Enumerable.Range(0, 16).Select(i => palette(i).DeepClone())];

    /// <summary>1200 items: tile = 0x100 + index % 0x80 on row 5, filler 0x0FF elsewhere; palette = row % 16.</summary>
    public static JsonArray FixItems(int count = 1200) =>
        [.. Enumerable.Range(0, count).Select(i => (JsonNode)new JsonObject
        {
            ["TileNumber"] = i / 40 == 5 ? 0x100 + (i % 0x80) : 0xFF,
            ["PaletteNumber"] = i / 40 == 5 ? 3 : 0,
        })];

    /// <summary>
    /// A typical old tool project: object 0 has two sticky columns with junk positions and non sequential
    /// Scb1Address, object 1 is named, uses auto-animation, flips and zoom, and shares a palette with object 0.
    /// Palettes: P1 (obj 0 main), P2 (obj 0 sticky 1), P3 (obj 1 main + obj 0 sticky 2), fix: 16 palettes.
    /// </summary>
    public static JsonObject Typical()
    {
        var p1 = V1Palette(PuzzleWords);
        var p2 = V1Palette(Words(0x8001));
        var p3 = V1Palette(Words(0x1234));
        var sticky1 = Sprite(Tiles(2, 200, p2), 94, 207, 1664, isSticky: true);
        var sticky2 = Sprite(Tiles(2, 300, p3), 300, 207, 1792, isSticky: true);
        var obj0 = Sprite(Tiles(2, 44322, p1), 471, 201, 1728, sticky: [sticky1, sticky2]);
        var obj1Tiles = new JsonArray(Tile(0xF0001, p3, flipH: true, anim: 1), Tile(0x12345, p3, flipV: true, anim: 2), Tile(7, p1));
        var obj1 = Sprite(obj1Tiles, 511, -15, 17216, "win_0", shrinkH: 12, shrinkV: 211);
        return V1Project("magdrop2", [obj0, obj1], FixPalettes(i => V1Palette(Words((ushort)(0x0100 + i)))), FixItems());
    }

    public static string Json(JsonNode node) => node.ToJsonString();

    public static byte[] Zlib(string json)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal))
        {
            z.Write(Encoding.UTF8.GetBytes(json));
        }

        return ms.ToArray();
    }

    public static byte[] Inflate(byte[] data)
    {
        using var z = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        z.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>Exactly what NeoBubbleMan tools/vram_dump.lua writes (raw JSON, scaled colors, no Scb1Address).</summary>
    public static string VramDump(params (int Index, int Pal, int X, int Y, uint[] Tiles, ushort[] Words)[] sprites)
    {
        var parts = sprites.Select(s =>
        {
            var palette = "{\"Colors\":[" + string.Join(",", s.Words.Select(ScaledColor)) + "]}";
            var tiles = string.Join(",", s.Tiles.Select(t =>
                $"{{\"TileNumber\":{t},\"FlipH\":false,\"FlipV\":false,\"AutoAnim\":0,\"Palette\":{palette}}}"));
            return $"{{\"Name\":\"S{s.Index}_p{s.Pal}\",\"PositionX\":{s.X},\"PositionY\":{s.Y},\"ShrinkingH\":15,\"ShrinkingV\":255,\"Sticky\":false,\"StickySprites\":[],\"Tiles\":[{tiles}]}}";
        });
        return "{\"GameCode\":\"dump\",\"Sprites\":[" + string.Join(",", parts) + "],\"FixPalettes\":[],\"FixLayerItems\":[]}";

        static string ScaledColor(ushort c)
        {
            static int Comp(ushort c, int hi, int lo) => ((((c >> hi) & 15) << 1) | ((c >> lo) & 1)) * 255 / 31;
            return $"{{\"R\":{Comp(c, 8, 14)},\"G\":{Comp(c, 4, 13)},\"B\":{Comp(c, 0, 12)}}}";
        }
    }
}
