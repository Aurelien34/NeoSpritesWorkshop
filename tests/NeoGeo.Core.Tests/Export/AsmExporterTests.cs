using System.Globalization;
using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Tests.Project;

namespace NeoGeo.Core.Tests.Export;

public class AsmExporterTests
{
    private static readonly AsmWriterOptions Lf = new() { NewLine = "\n" };

    [Fact]
    public void Synthetic_project_matches_the_hand_written_expected_file()
    {
        var p = ExportSamples.Build();
        var expected = File.ReadAllText(ExportSamples.ExpectedAsmPath).ReplaceLineEndings("\n");

        var actual = AsmExporter.Export(p, p.Scenes[0].Id, options: Lf);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Default_options_follow_the_old_tool_line_endings()
    {
        var p = ExportSamples.Build();

        var text = AsmExporter.Export(p, p.Scenes[0].Id);

        Assert.Contains("_end " + Environment.NewLine + "\n\tsection text\n" + Environment.NewLine + "; ", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(152, 192, 192, 0x49CC)] // legacy-ngp-format.md §3: the old tool wrote $29CC
    [InlineData(0, 0, 0, 0x0000)]
    [InlineData(252, 252, 252, 0xFFFF)]
    [InlineData(248, 248, 248, 0x7FFF)]
    [InlineData(4, 4, 4, 0x8000)]
    [InlineData(0x98, 0x08, 0x14, 0x6901)]
    public void Palette_words_are_the_exact_conversion_of_legacy_colors(byte r, byte g, byte b, int expected)
    {
        // Rule of legacy-ngp-format.md §4.1, computed independently of NeoColor.
        int d = (((r >> 2) & 1) + ((g >> 2) & 1) + ((b >> 2) & 1)) >= 2 ? 1 : 0;
        int word = (((r >> 4) & 0xF) << 8) | (((g >> 4) & 0xF) << 4) | ((b >> 4) & 0xF)
            | (((r >> 3) & 1) << 14) | (((g >> 3) & 1) << 13) | (((b >> 3) & 1) << 12) | (d << 15);
        Assert.Equal(expected, word);

        var p = ExportSamples.Build();
        var colors = new NeoColor[16];
        colors[3] = NeoColor.FromLegacyRgb(r, g, b);
        p.Palettes.SetPalette(ExportSamples.AId, new Palette(colors));

        var text = AsmExporter.Export(p, p.Scenes[0].Id, options: Lf);

        var spritePalettes = DataLines(text, "synthSpritePalettes");
        var fixPalettes = DataLines(text, "synthFixPalettes");
        Assert.Equal(expected, spritePalettes[0][3]);
        Assert.Equal(expected, fixPalettes[1][3]);
    }

    [Fact]
    public void Palette_blocks_hold_the_raw_words_of_the_palette_table()
    {
        var p = ExportSamples.Build();

        var text = AsmExporter.Export(p, p.Scenes[0].Id, options: Lf);

        var sprite = DataLines(text, "synthSpritePalettes");
        Assert.Equal(ExportSamples.PaletteA.Select(w => (int)w), sprite[0]);
        Assert.Equal(ExportSamples.PaletteB.Select(w => (int)w), sprite[1]);
        Assert.Equal(ExportSamples.PaletteC.Select(w => (int)w), sprite[2]);
    }

    [Fact]
    public void Disabled_blocks_are_omitted_with_their_header_and_footer()
    {
        var p = ExportSamples.Build();
        var settings = p.Export.Clone();
        settings.FixPalettes = false;
        settings.Scb1 = false;
        settings.Scb3 = false;

        var compiled = SceneCompiler.Compile(p, p.Scenes[0], settings);
        var labels = AsmExporter.BuildBlocks(compiled, "x", settings).Select(b => b.Label).ToArray();

        Assert.Equal(
            ["xFixMap", "xSpritePalettes", "xSprites_scb2_header", "xSprite_scb2_ship", "xSprite_scb2_1", "xSprites_scb2_footer",
             "xSprites_scb4_header", "xSprite_scb4_ship", "xSprite_scb4_1", "xSprites_scb4_footer"],
            labels);
    }

    [Fact]
    public void Empty_scene_still_emits_headers_and_footers()
    {
        var p = ExportSamples.Build();
        p.Scenes[0].Objects.Clear();

        var text = AsmExporter.Export(p, p.Scenes[0].Id, options: Lf);

        Assert.Contains("synthSprites_scb1_header_start:\n\tdc.w $0000, $0000\n", text, StringComparison.Ordinal);
        Assert.Contains("; Sprite palette data, 0x16 colors unique palettes.", text, StringComparison.Ordinal);
        Assert.Contains("synthSpritePalettes_start:\nsynthSpritePalettes_end:\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Prefix_comes_from_settings_then_file_name_then_scene_name()
    {
        var p = ExportSamples.Build();
        var scene = p.Scenes[0];
        var settings = new ExportSettings { Prefix = "pre" };

        Assert.Equal("pre", AsmExporter.ResolvePrefix(p, scene, settings));
        settings.Prefix = null;
        Assert.Equal("main", AsmExporter.ResolvePrefix(p, scene, settings));
        p.FilePath = Path.Combine("some", "dir", "back_puzzle.ngp");
        Assert.Equal("back_puzzle", AsmExporter.ResolvePrefix(p, scene, settings));
    }

    [Fact]
    public void Exports_the_requested_scene_and_honours_the_project_settings()
    {
        var p = ProjectSerializerFixture.LoadExample();
        var s0 = p.Scenes[0];

        var text = AsmExporter.Export(p, s0.Id, options: Lf);

        Assert.StartsWith("\tglobal demoFixPalettes_start, demoFixPalettes_end \n", text, StringComparison.Ordinal);
        Assert.Contains("demoSprite_scb1_ship_start:", text, StringComparison.Ordinal);
        Assert.Contains("demoSprite_scb1_1_start:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("scb4", text, StringComparison.Ordinal); // "scb4": false in example.ngp

        var empty = AsmExporter.Export(p, p.Scenes[1].Id, options: Lf);
        Assert.Contains("demoSprites_scb1_header_start:\n\tdc.w $0000, $0000\n", empty, StringComparison.Ordinal);
    }

    [Fact]
    public void CheckLabels_reports_invalid_duplicate_and_case_only_names()
    {
        var p = ExportSamples.Build();
        var objects = p.Scenes[0].Objects;
        Assert.Empty(AsmExporter.CheckLabels(p, p.Scenes[0].Id));

        objects.Add(objects[0].Clone(newId: true));                                  // "ship" twice
        objects.Add(new SpriteObject { Name = "SHIP", Columns = { new SpriteColumn() } });
        objects.Add(new SpriteObject { Name = "bad name", Columns = { new SpriteColumn() } });
        objects.Add(new SpriteObject { Name = "1", Columns = { new SpriteColumn() } });  // clashes with unnamed object 1

        var diags = AsmExporter.CheckLabels(p, p.Scenes[0].Id);

        Assert.Equal(
            [
                (AsmExporter.DuplicateLabelCode, "scenes[0].objects[2]"),
                (AsmExporter.CaseOnlyLabelCode, "scenes[0].objects[3]"),
                (AsmExporter.InvalidLabelCode, "scenes[0].objects[4]"),
                (AsmExporter.DuplicateLabelCode, "scenes[0].objects[5]"),
            ],
            diags.Select(d => (d.Code, d.Location!)));
    }

    [Fact]
    public void CheckLabels_reports_an_invalid_prefix()
    {
        var p = ExportSamples.Build();
        p.Export.Prefix = "9lives";

        var diag = Assert.Single(AsmExporter.CheckLabels(p, p.Scenes[0].Id));

        Assert.Equal(("NSE001", "export.prefix"), (diag.Code, diag.Location!));
    }

    /// <summary>Parses the <c>dc.w</c> lines of a block into words.</summary>
    internal static List<int[]> DataLines(string text, string label)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        int start = Array.IndexOf(lines, label + "_start:");
        int end = Array.IndexOf(lines, label + "_end:");
        Assert.True(start >= 0 && end > start, $"block {label} not found");
        return lines[(start + 1)..end]
            .Select(l => l["\tdc.w ".Length..].Split(", ").Select(w => int.Parse(w[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray())
            .ToList();
    }
}

/// <summary>Loads the committed v2 example.</summary>
internal static class ProjectSerializerFixture
{
    public static NeoProject LoadExample() =>
        new ProjectSerializer().Load(Path.Combine(ProjectSamples.DataDir, "v2", "example.ngp")).Project;
}
