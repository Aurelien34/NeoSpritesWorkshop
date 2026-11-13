using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Mame.Inject;

/// <summary>Parts of the video state written by an injection.</summary>
[Flags]
public enum InjectionContent
{
    None = 0,

    /// <summary>Sprites: SCB1 (VRAM $0000–$6FFF) and SCB2–SCB4 ($8000–$85FF).</summary>
    Sprites = 1,

    /// <summary>Fix map (VRAM $7000–$74FF).</summary>
    Fix = 2,

    /// <summary>Palette RAM (the built bank copied into both banks).</summary>
    Palettes = 4,

    /// <summary>Auto-animation speed and switch, fix layer source.</summary>
    Registers = 8,

    /// <summary>Everything: the whole VRAM is replaced (unused sprites included), as in the app preview.</summary>
    All = Sprites | Fix | Palettes | Registers,
}

/// <summary>Builds the <see cref="InjectionData"/> of a scene or of a video state.</summary>
public static class InjectionBuilder
{
    /// <summary>First word of the fix map.</summary>
    public const int FixStart = VideoState.FixMapBase;

    /// <summary>Words of the fix map (40 × 32).</summary>
    public const int FixWords = VideoState.FixColumns * VideoState.FixRows;

    /// <summary>Words of SCB2–SCB4 ($8000–$85FF).</summary>
    public const int AttributeWords = 3 * VideoState.AttributeSpriteCount;

    /// <summary>
    /// Builds the injection of a scene with <see cref="VramBuilder"/> (the same image as the app preview);
    /// <paramref name="diagnostics"/> receives the diagnostics of the build (NSE010–NSE013).
    /// </summary>
    public static InjectionData FromScene(NeoProject project, Guid sceneId, InjectionContent content = InjectionContent.All,
        ExportSettings? settings = null, ICollection<ProjectDiagnostic>? diagnostics = null)
    {
        var result = VramBuilder.BuildDetailed(project, sceneId, settings);
        if (diagnostics is not null)
        {
            foreach (var d in result.Diagnostics)
            {
                diagnostics.Add(d);
            }
        }

        return FromVideoState(result.State, content);
    }

    /// <summary>
    /// Builds the injection of a video state. The palettes of its active bank are written to both banks, as the old
    /// tool did: the image stays right whatever bank the game selects.
    /// </summary>
    public static InjectionData FromVideoState(VideoState state, InjectionContent content = InjectionContent.All)
    {
        ArgumentNullException.ThrowIfNull(state);
        var vram = new List<WordRange>();
        var words = state.Vram.AsSpan();
        bool sprites = content.HasFlag(InjectionContent.Sprites), fix = content.HasFlag(InjectionContent.Fix);
        if (sprites && fix)
        {
            vram.Add(WordRange.From(words, 0, VideoState.VramWords));
        }
        else
        {
            if (sprites)
            {
                vram.Add(WordRange.From(words, 0, VideoState.Scb1SpriteCount * VideoState.TilesPerSprite * 2));
            }

            if (fix)
            {
                vram.Add(WordRange.From(words, FixStart, FixWords));
            }

            if (sprites)
            {
                vram.Add(WordRange.From(words, VideoState.Scb2Base, AttributeWords));
            }
        }

        var palettes = new List<WordRange>();
        if (content.HasFlag(InjectionContent.Palettes))
        {
            var both = new ushort[VideoState.PaletteRamWords];
            var bank = state.PaletteRam.AsSpan(state.PaletteBank * VideoState.PaletteBankWords, VideoState.PaletteBankWords);
            bank.CopyTo(both);
            bank.CopyTo(both.AsSpan(VideoState.PaletteBankWords));
            palettes.Add(new WordRange(0, both));
        }

        return new InjectionData
        {
            Vram = vram,
            Palettes = palettes,
            Registers = content.HasFlag(InjectionContent.Registers) ? InjectionRegisters.From(state.Registers) : null,
        };
    }
}
