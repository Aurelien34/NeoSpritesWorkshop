using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Export;

/// <summary>Options of <see cref="VramBuilder"/>.</summary>
public sealed class VramBuildOptions
{
    /// <summary>
    /// Hardware sprite of the first column of the first object. Default 1: sprite 0 is not used by the scene. Since the
    /// LSPC draws sprite 0 on every scanline even with a size of 0 (MAME <c>neogeo_spr.cpp</c>), an unused sprite 0 is
    /// parked off screen (<see cref="VramBuilder.ParkedSprite0Scb4"/>).
    /// </summary>
    public int FirstSprite { get; init; } = 1;

    /// <summary>Palette bank written and selected (0 or 1).</summary>
    public int PaletteBank { get; init; }

    /// <summary>Default options.</summary>
    public static VramBuildOptions Default { get; } = new();
}

/// <summary>Where an object was placed in VRAM.</summary>
/// <param name="Object">The project object.</param>
/// <param name="FirstSprite">Hardware sprite of its column 0.</param>
/// <param name="SpriteCount">Number of hardware sprites written (columns that fit).</param>
public sealed record VramObjectPlacement(SpriteObject Object, int FirstSprite, int SpriteCount);

/// <summary>Result of <see cref="VramBuilder.BuildDetailed(CompiledScene, VramBuildOptions?)"/>.</summary>
/// <param name="State">The video state.</param>
/// <param name="Placements">One entry per object, in scene order.</param>
/// <param name="Diagnostics">Data that could not be represented (sprites or palettes beyond the hardware, tiles beyond 32).</param>
public sealed record VramBuildResult(VideoState State, IReadOnlyList<VramObjectPlacement> Placements, IReadOnlyList<ProjectDiagnostic> Diagnostics)
{
    /// <summary>The object owning a hardware sprite (e.g. <c>FrameBuffer.OwnerSprite</c>), or null.</summary>
    public SpriteObject? FindObject(int sprite)
    {
        foreach (var p in Placements)
        {
            if (sprite >= p.FirstSprite && sprite < p.FirstSprite + p.SpriteCount)
            {
                return p.Object;
            }
        }

        return null;
    }
}

/// <summary>
/// Builds the VRAM / palette RAM image of a scene (scene preview, injection into MAME) from the
/// <see cref="SceneCompiler"/> output: objects on consecutive sprites from <see cref="VramBuildOptions.FirstSprite"/>,
/// fix palettes 0–15, sprite palettes from <c>spritePaletteBase</c>, the whole fix map (rows 0–31), the backdrop color
/// (palette 255, color 15) when the scene has one, and the auto-animation and fix source registers.
/// </summary>
public static class VramBuilder
{
    /// <summary>Diagnostic: sprites beyond the SCB1 area (sprite 447) were dropped.</summary>
    public const string SpriteOverflowCode = "NSE010";

    /// <summary>Diagnostic: palettes beyond hardware palette 255 were dropped.</summary>
    public const string PaletteOverflowCode = "NSE011";

    /// <summary>Diagnostic: tiles beyond the 32 SCB1 slots of a sprite were dropped.</summary>
    public const string TileOverflowCode = "NSE012";

    /// <summary>Diagnostic: the backdrop color overwrites color 15 of a sprite palette using hardware palette 255.</summary>
    public const string BackdropOverlapCode = "NSE013";

    /// <summary>
    /// SCB4 word written to sprite 0 when the scene does not use it (X = 380, between the right edge of the visible area
    /// and the wrap-around at 496): the LSPC draws sprite 0 on every scanline, even with a size of 0, so leaving it at
    /// X = 0 would show a column of tile 0 on the left of the screen.
    /// </summary>
    public const ushort ParkedSprite0Scb4 = 0xBE00;

    /// <summary>Builds the video state of a scene with the project's export settings.</summary>
    public static VideoState Build(NeoProject project, Guid sceneId, VramBuildOptions? options = null) =>
        BuildDetailed(SceneCompiler.Compile(project, sceneId), options).State;

    /// <summary>Builds the video state of a scene, with object placements and diagnostics.</summary>
    public static VramBuildResult BuildDetailed(NeoProject project, Guid sceneId, ExportSettings? settings = null, VramBuildOptions? options = null) =>
        BuildDetailed(SceneCompiler.Compile(project, sceneId, settings), options);

    /// <summary>Builds the video state of a compiled scene.</summary>
    public static VramBuildResult BuildDetailed(CompiledScene compiled, VramBuildOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(compiled);
        options ??= VramBuildOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegative(options.FirstSprite, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(options.FirstSprite, VideoState.Scb1SpriteCount, nameof(options));

        var state = new VideoState { PaletteBank = options.PaletteBank };
        int bank = options.PaletteBank;
        var diagnostics = new List<ProjectDiagnostic>();
        var placements = new List<VramObjectPlacement>(compiled.Objects.Count);

        // Palettes.
        for (int i = 0; i < compiled.FixPalettes.Count; i++)
        {
            state.SetPaletteWords(bank, i, compiled.FixPalettes[i].RawColors);
        }

        for (int i = 0; i < compiled.SpritePalettes.Count; i++)
        {
            int hw = compiled.SpritePaletteBase + i;
            if (hw is < 0 or >= VideoState.PalettesPerBank)
            {
                diagnostics.Add(new(
                    DiagnosticSeverity.Error,
                    PaletteOverflowCode,
                    $"{compiled.SpritePalettes.Count - i} sprite palette(s) beyond hardware palette 255 were not written."));
                break;
            }

            state.SetPaletteWords(bank, hw, compiled.SpritePalettes[i].RawColors);
        }

        if (compiled.Scene.Backdrop is { } backdrop)
        {
            int last = VideoState.PalettesPerBank - 1;
            if (compiled.SpritePaletteBase + compiled.SpritePalettes.Count > last && compiled.SpritePaletteBase <= last)
            {
                diagnostics.Add(new(DiagnosticSeverity.Warning, BackdropOverlapCode, "The backdrop color replaces color 15 of the sprite palette in hardware palette 255."));
            }

            state.PaletteRam[(bank * VideoState.PaletteBankWords) + (last * Palette.Size) + Palette.Size - 1] = backdrop.Raw;
        }

        // Fix map.
        var cells = compiled.FixCells;
        for (int row = 0; row < VideoState.FixRows; row++)
        {
            for (int col = 0; col < VideoState.FixColumns; col++)
            {
                state.SetFixCell(col, row, new FixCell(cells[col + (row * VideoState.FixColumns)]));
            }
        }

        // Sprites.
        var vram = state.Vram;
        if (options.FirstSprite > 0)
        {
            vram[VideoState.Scb4Base] = ParkedSprite0Scb4;
        }

        int sprite = options.FirstSprite;
        bool overflow = false;
        foreach (var obj in compiled.Objects)
        {
            int first = sprite;
            foreach (var column in obj.Columns)
            {
                if (sprite >= VideoState.Scb1SpriteCount)
                {
                    overflow = true;
                    break;
                }

                int tileWords = Math.Min(column.Scb1.Length, VideoState.TilesPerSprite * 2);
                if (tileWords < column.Scb1.Length)
                {
                    diagnostics.Add(new(
                        DiagnosticSeverity.Error,
                        TileOverflowCode,
                        $"Only the first {VideoState.TilesPerSprite} of {column.TileCount} tiles were written.",
                        $"objects[{obj.Index}]"));
                }

                column.Scb1.AsSpan(0, tileWords).CopyTo(vram.AsSpan(sprite * VideoState.TilesPerSprite * 2));
                vram[VideoState.Scb2Base + sprite] = column.Scb2;
                vram[VideoState.Scb3Base + sprite] = column.Scb3;
                vram[VideoState.Scb4Base + sprite] = column.Scb4;
                sprite++;
            }

            placements.Add(new VramObjectPlacement(obj.Source, first, sprite - first));
        }

        if (overflow)
        {
            diagnostics.Add(new(
                DiagnosticSeverity.Error,
                SpriteOverflowCode,
                $"The scene needs {compiled.ColumnCount} sprites from sprite {options.FirstSprite}; those beyond sprite {VideoState.Scb1SpriteCount - 1} were not written."));
        }

        // Registers.
        state.Registers.AutoAnimSpeed = compiled.Scene.AutoAnimSpeed;
        state.Registers.AutoAnimDisabled = !compiled.Scene.AutoAnimEnabled;
        state.Registers.FixedLayerSource = compiled.FixSource;

        return new VramBuildResult(state, placements, diagnostics);
    }
}
