using NeoGeo.Core.Video;

namespace NeoGeo.Core.Capture;

/// <summary>
/// Content of a <c>.nscap</c> capture file (capture-format.md §3): metadata, video state (VRAM, both palette banks,
/// LSPC registers) and an optional PNG of the MAME screen taken at the same instant.
/// </summary>
public sealed class FrameCapture
{
    public FrameCapture(CaptureMeta meta, VideoState videoState, byte[]? snapshotPng = null)
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(videoState);
        Meta = meta;
        VideoState = videoState;
        SnapshotPng = snapshotPng;
    }

    /// <summary>Metadata (<c>META</c> chunk).</summary>
    public CaptureMeta Meta { get; }

    /// <summary>Video state (<c>VRAM</c>, <c>PALR</c> and <c>REGS</c> chunks); live object.</summary>
    public VideoState VideoState { get; }

    /// <summary>PNG of the MAME screen (<c>SNAP</c> chunk), or null.</summary>
    public byte[]? SnapshotPng { get; }

    /// <summary>
    /// Chunks unknown to this version, kept in file order so that a tool can rewrite a capture without losing them.
    /// </summary>
    public IReadOnlyList<CaptureChunk> ExtraChunks { get; init; } = [];
}

/// <summary>Capture metadata (<c>META</c> chunk).</summary>
/// <param name="Game">MAME short name of the game (e.g. <c>pbobblen</c>).</param>
public sealed record CaptureMeta(string Game)
{
    /// <summary>MAME version (<c>emu.app_version()</c>), e.g. <c>0.276</c>.</summary>
    public string? MameVersion { get; init; }

    /// <summary>Screen frame number (<c>screen:frame_number()</c>).</summary>
    public long Frame { get; init; }

    /// <summary>Emulated time in seconds.</summary>
    public double EmulatedTime { get; init; }

    /// <summary>Wall-clock time of the capture (UTC), or null when absent.</summary>
    public DateTimeOffset? TimestampUtc { get; init; }

    /// <summary>Width of the visible screen area in pixels.</summary>
    public int ScreenWidth { get; init; } = 320;

    /// <summary>Height of the visible screen area in pixels.</summary>
    public int ScreenHeight { get; init; } = 224;
}

/// <summary>A raw chunk of a capture file.</summary>
/// <param name="Id">FourCC identifier (4 ASCII characters).</param>
/// <param name="Payload">Payload bytes.</param>
public sealed record CaptureChunk(string Id, byte[] Payload);

/// <summary>A capture file is invalid: bad magic, unsupported version, truncated or inconsistent chunks.</summary>
public sealed class CaptureFormatException : Exception
{
    public CaptureFormatException(string message, int fileVersion)
        : base(message) => FileVersion = fileVersion;

    public CaptureFormatException()
    {
    }

    public CaptureFormatException(string message)
        : base(message)
    {
    }

    public CaptureFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Format version read in the header, when the header could be read.</summary>
    public int? FileVersion { get; }

    /// <summary>True when the file was written by a newer version of the format.</summary>
    public bool IsFutureVersion => FileVersion > CaptureFile.FormatVersion;
}
