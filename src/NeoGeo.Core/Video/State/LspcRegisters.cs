using NeoGeo.Core.Project;

namespace NeoGeo.Core.Video;

/// <summary>
/// LSPC and driver registers that are not stored in VRAM and influence rendering
/// (names follow the <c>REGS</c> capture chunk, see capture-format.md).
/// </summary>
public sealed class LspcRegisters : IEquatable<LspcRegisters>
{
    /// <summary>Auto-animation speed (<c>REG_LSPCMODE</c> bits 15-8): the counter advances every <c>speed + 1</c> frames.</summary>
    public int AutoAnimSpeed { get; set; }

    /// <summary>Auto-animation disabled (<c>REG_LSPCMODE</c> bit 3).</summary>
    public bool AutoAnimDisabled { get; set; }

    /// <summary>Auto-animation counter (only the low 3 bits are meaningful for rendering).</summary>
    public int AutoAnimCounter { get; set; }

    /// <summary>Frame counter that drives the auto-animation counter.</summary>
    public int AutoAnimFrameCounter { get; set; }

    /// <summary>Tile source of the fix layer.</summary>
    public FixSource FixedLayerSource { get; set; } = FixSource.Game;

    /// <summary>VRAM address increment applied after each <c>REG_VRAMRW</c> access (<c>REG_MOD</c>); signed 16 bits.</summary>
    public int VramModulo { get; set; } = 1;

    /// <summary>VRAM address register (<c>REG_VRAMADDR</c>).</summary>
    public int VramOffset { get; set; }

    /// <summary>Screen shadow mode (shadow pens are used for display).</summary>
    public bool ScreenShadow { get; set; }

    /// <summary>Auto-animation counter as used by the renderer: <c>counter &amp; 7</c>.</summary>
    public int EffectiveAnimCounter => AutoAnimCounter & 7;

    /// <summary>Copies every register from <paramref name="other"/>.</summary>
    public void CopyFrom(LspcRegisters other)
    {
        AutoAnimSpeed = other.AutoAnimSpeed;
        AutoAnimDisabled = other.AutoAnimDisabled;
        AutoAnimCounter = other.AutoAnimCounter;
        AutoAnimFrameCounter = other.AutoAnimFrameCounter;
        FixedLayerSource = other.FixedLayerSource;
        VramModulo = other.VramModulo;
        VramOffset = other.VramOffset;
        ScreenShadow = other.ScreenShadow;
    }

    /// <summary>Returns an independent copy.</summary>
    public LspcRegisters Clone() => (LspcRegisters)MemberwiseClone();

    /// <inheritdoc/>
    public bool Equals(LspcRegisters? other) =>
        other is not null
        && AutoAnimSpeed == other.AutoAnimSpeed
        && AutoAnimDisabled == other.AutoAnimDisabled
        && AutoAnimCounter == other.AutoAnimCounter
        && AutoAnimFrameCounter == other.AutoAnimFrameCounter
        && FixedLayerSource == other.FixedLayerSource
        && VramModulo == other.VramModulo
        && VramOffset == other.VramOffset
        && ScreenShadow == other.ScreenShadow;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as LspcRegisters);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(AutoAnimSpeed, AutoAnimDisabled, AutoAnimCounter, AutoAnimFrameCounter, FixedLayerSource, VramModulo, VramOffset, ScreenShadow);
}
