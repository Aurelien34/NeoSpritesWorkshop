using System.Text.Json;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;

namespace NeoSpritesWorkshop.App.Tests.FixLayers;

/// <summary>Pure editing operations, patterns, character table and settings of the fix layer editor.</summary>
public sealed class FixLayerEditingTests
{
    private static ushort Cell(int tile, int palette) => FixLayerModel.MakeCell(tile, palette);

    [Fact]
    public void APickerBlockHoldsConsecutiveTilesPerRowAndRepeats()
    {
        var pattern = FixPattern.Block(0x141, 3, 2, 16);
        Assert.Equal([0x141, 0x142, 0x143, 0x151, 0x152, 0x153], pattern.Tiles);
        Assert.Equal(0x141, pattern.TileAt(3, 2));
        Assert.Equal(0x153, pattern.TileAt(-1, -1));
        Assert.Equal(0x000, FixPattern.Block(0xFFF, 2, 1, 16).Tiles[1]); // 12-bit wrap
    }

    [Fact]
    public void AStampIsClippedToTheLayer()
    {
        var edits = FixLayerEditing.Stamp(FixPattern.Block(0x10, 2, 2, 16), 3, 39, 31);
        Assert.Equal([new FixCellEdit(39, 31, Cell(0x10, 3))], edits);
    }

    [Fact]
    public void ARectangleIsFilledFromItsTopLeftCornerInAnyDragDirection()
    {
        var pattern = FixPattern.Block(0x20, 2, 1, 16);
        var edits = FixLayerEditing.FillRectangle(pattern, 1, 4, 3, 2, 2);
        Assert.Equal(6, edits.Count);
        Assert.Contains(new FixCellEdit(2, 2, Cell(0x20, 1)), edits);
        Assert.Contains(new FixCellEdit(3, 2, Cell(0x21, 1)), edits);
        Assert.Contains(new FixCellEdit(4, 3, Cell(0x20, 1)), edits);

        // Clipped to the layer.
        Assert.Equal(2 * 2, FixLayerEditing.FillRectangle(pattern, 0, 38, 30, 45, 40).Count);
    }

    [Fact]
    public void AFloodFillCoversTheConnectedCellsWithTheSameWordOnly()
    {
        var fix = new FixLayerModel();
        // A closed box of tile 1 around (5..7, 5..7); inside: default cells.
        for (var i = 4; i <= 8; i++)
        {
            fix[i, 4] = fix[i, 8] = fix[4, i] = fix[8, i] = Cell(1, 0);
        }

        fix[6, 6] = Cell(0xFF, 2); // same tile, other palette: not the same word
        var edits = FixLayerEditing.FloodFill(fix.Cells, FixPattern.Single(7), 5, 5, 5);
        Assert.Equal(8, edits.Count);
        Assert.All(edits, e => Assert.InRange(e.Column, 5, 7));
        Assert.DoesNotContain(edits, e => e.Column == 6 && e.Row == 6);

        // Outside the box: everything else of the default word.
        var outside = FixLayerEditing.FloodFill(fix.Cells, FixPattern.Single(7), 5, 0, 0);
        Assert.Equal((40 * 32) - 25, outside.Count);
    }

    [Fact]
    public void TextIsWrittenThroughTheTableWithLineFeedsAndClippedAtTheRightEdge()
    {
        var mapping = new FixTextMapping(0x100, 1, true, new Dictionary<char, int> { ['!'] = 0x0AB });
        var edits = FixLayerEditing.WriteText("AB !\nC", mapping, 0x0FF, 2, 37, 5, out var endCol, out var endRow);
        Assert.Equal(
            [
                new FixCellEdit(37, 5, Cell(0x141, 2)),
                new FixCellEdit(38, 5, Cell(0x142, 2)),
                new FixCellEdit(39, 5, Cell(0x0FF, 2)), // space = fill tile; '!' is beyond the right edge
                new FixCellEdit(37, 6, Cell(0x143, 2)),
            ],
            edits);
        Assert.Equal((38, 6), (endCol, endRow));

        // Unmapped characters (outside 12 bits) leave their cell and still advance.
        var unmapped = FixLayerEditing.WriteText("é", new FixTextMapping(0xF80, 1, false, new Dictionary<char, int>()), 0, 0, 0, 2, out var c2, out _);
        Assert.Empty(unmapped);
        Assert.Equal(1, c2);
    }

    [Fact]
    public void OnlyEffectiveEditsAreKeptAndTheLastOneOfACellWins()
    {
        var fix = new FixLayerModel();
        var edits = FixLayerEditing.Effective(fix.Cells, [new FixCellEdit(0, 0, FixLayerModel.DefaultCell), new FixCellEdit(1, 0, Cell(1, 0)), new FixCellEdit(1, 0, Cell(2, 0))]);
        Assert.Equal([new FixCellEdit(1, 0, Cell(2, 0))], edits);
    }

    [Fact]
    public void TheTextTableMapsAsciiWithOffsetAndStepAndOverridesWin()
    {
        var mapping = new FixTextMapping(-0x20, 2, false, new Dictionary<char, int> { ['A'] = 0x300 });
        Assert.True(mapping.TryMap('B', 0, out var b));
        Assert.Equal(-0x20 + (2 * 'B'), b);
        Assert.True(mapping.TryMap('A', 0, out var a));
        Assert.Equal(0x300, a);
        Assert.True(mapping.TryMap(' ', 0x0FF, out var space));
        Assert.Equal(0x20, space); // not the fill tile: SpaceIsFill is off
        Assert.False(mapping.TryMap('\u0001', 0, out _)); // negative tile

        // Old tool: the picked tile is 'A'.
        Assert.Equal(0x141, FixTextMapping.Default.OffsetFor('A', 0x141) + 'A');
    }

    [Fact]
    public void OverridesRoundTripAsTextAndBadLinesAreReported()
    {
        Assert.True(FixTextMapping.TryParseOverrides("A=$141\r\n\n==0x10\nz=7", out var map, out _));
        Assert.Equal(new Dictionary<char, int> { ['A'] = 0x141, ['='] = 0x10, ['z'] = 7 }, map);
        var mapping = FixTextMapping.Default with { Overrides = map };
        Assert.Equal("==$010\nA=$141\nz=$007", mapping.FormatOverrides());

        Assert.False(FixTextMapping.TryParseOverrides("A=$141\nB:$12", out _, out var bad));
        Assert.Equal(2, bad);
        Assert.False(FixTextMapping.TryParseOverrides("A=$1000", out _, out bad));
        Assert.Equal(1, bad);
    }

    [Theory]
    [InlineData("$141", 0x141)]
    [InlineData("0x0ff", 0xFF)]
    [InlineData(" fff ", 0xFFF)]
    public void HexTileNumbersAreParsed(string text, int expected)
    {
        Assert.True(FixHex.TryParseTile(text, out var tile));
        Assert.Equal(expected, tile);
    }

    [Theory]
    [InlineData("")]
    [InlineData("$1000")]
    [InlineData("xyz")]
    [InlineData("-1")]
    public void InvalidHexTileNumbersAreRejected(string text) => Assert.False(FixHex.TryParseTile(text, out _));

    [Fact]
    public void SignedOffsetsAreParsedAndFormatted()
    {
        Assert.True(FixHex.TryParseOffset("-$20", out var offset));
        Assert.Equal(-0x20, offset);
        Assert.Equal("-$020", FixHex.FormatOffset(-0x20));
    }

    [Fact]
    public void SettingsRoundTripInTheEditorStateAndKeepTheOtherSections()
    {
        var project = NeoProject.CreateNew("game");
        project.EditorState = JsonDocument.Parse("""{"zoom":3}""").RootElement.Clone();
        Assert.Equal(FixEditorSettings.Default, FixEditorSettings.Read(project));
        Assert.Equal(0xFF, FixEditorSettings.Default.ResolveFillTile(project.Fix)); // tile of cell (0, 2)

        var settings = new FixEditorSettings(0x020, new FixTextMapping(-0x10, 2, false, new Dictionary<char, int> { ['A'] = 0x141 }));
        settings.Apply(project);
        var json = ProjectSerializer.Serialize(project);
        var reloaded = ProjectSerializer.Deserialize(json);
        Assert.Equal(settings, FixEditorSettings.Read(reloaded));
        Assert.Equal(0x020, FixEditorSettings.Read(reloaded).ResolveFillTile(reloaded.Fix));
        Assert.Equal(3, reloaded.EditorState!.Value.GetProperty("zoom").GetInt32());

        // Back to the defaults: the section disappears, the others stay.
        FixEditorSettings.Default.Apply(project);
        Assert.False(project.EditorState!.Value.TryGetProperty(FixEditorSettings.Section, out _));
        Assert.Equal(3, project.EditorState.Value.GetProperty("zoom").GetInt32());
    }

    [Fact]
    public void InvalidSettingsValuesFallBackToTheDefaults()
    {
        var project = NeoProject.CreateNew("game");
        project.EditorState = JsonDocument.Parse("""{"fixEditor":{"fillTile":5000,"text":{"offset":"x","step":0,"map":{"AB":1,"C":-1,"D":66}}}}""").RootElement.Clone();
        var settings = FixEditorSettings.Read(project);
        Assert.Null(settings.FillTile);
        Assert.Equal(0, settings.Text.Offset);
        Assert.Equal(1, settings.Text.Step);
        Assert.True(settings.Text.SpaceIsFill);
        Assert.Equal(new Dictionary<char, int> { ['D'] = 66 }, settings.Text.Overrides);
    }

    [Fact]
    public void SettingsCommandsUndoAndMergeTheEditsOfOneField()
    {
        var project = NeoProject.CreateNew("game");
        var stack = new UndoStack(project);
        stack.Execute(new SetFixEditorSettingsCommand(project, FixEditorSettings.Default with { FillTile = 1 }, "f"));
        stack.Execute(new SetFixEditorSettingsCommand(project, FixEditorSettings.Default with { FillTile = 2 }, "f"));
        Assert.Equal(1, stack.UndoCount);
        Assert.Equal(2, FixEditorSettings.Read(project).FillTile);
        stack.Undo();
        Assert.Null(project.EditorState);

        stack.Execute(new SetFixSourceCommand(FixSource.Bios));
        Assert.Equal(FixSource.Bios, project.Fix.Source);
        stack.Undo();
        Assert.Equal(FixSource.Game, project.Fix.Source);
    }
}
