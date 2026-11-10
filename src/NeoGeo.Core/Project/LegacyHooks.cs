namespace NeoGeo.Core.Project;

/// <summary>Context given to an <see cref="ILegacyImporter"/>.</summary>
/// <param name="SourcePath">Path of the file being loaded, or null when loading from a stream.</param>
/// <param name="WasCompressed">True if the file was a zlib stream (ScreenGeneo variant), false for raw JSON (<c>vram_dump.lua</c>).</param>
public sealed record LegacyImportContext(string? SourcePath, bool WasCompressed);

/// <summary>
/// Converts a legacy v1 <c>.ngp</c> into a v2 model (implemented by T07, <c>legacy-ngp-format.md</c> §4).
/// Called by <see cref="ProjectSerializer"/> once the JSON is identified as v1.
/// </summary>
public interface ILegacyImporter
{
    /// <summary>Builds the project from the (decompressed) UTF-8 v1 JSON.</summary>
    /// <param name="utf8Json">The v1 JSON document.</param>
    /// <param name="context">Origin of the data.</param>
    /// <param name="diagnostics">Receives import warnings (detected color variant, approximations…).</param>
    /// <returns>The project; the serializer then sets <see cref="NeoProject.FilePath"/> and <see cref="NeoProject.FileFormat"/>.</returns>
    NeoProject Import(ReadOnlyMemory<byte> utf8Json, LegacyImportContext context, ICollection<ProjectDiagnostic> diagnostics);
}

/// <summary>
/// Writes a project as a legacy v1 <c>.ngp</c> (implemented by T07, <c>legacy-ngp-format.md</c> §5).
/// Called by <see cref="ProjectSerializer.Save"/> when the target format is v1; the serializer handles the
/// atomic write and the <c>.v1.bak</c> copy.
/// </summary>
public interface ILegacyExporter
{
    /// <summary>Lists what the v1 format cannot represent (extra scenes, palette names…), for a warning before saving.</summary>
    IReadOnlyList<ProjectDiagnostic> GetDataLoss(NeoProject project);

    /// <summary>Writes the v1 file content (zlib or raw, at the exporter's choice) to <paramref name="output"/>.</summary>
    void Export(NeoProject project, Stream output, ICollection<ProjectDiagnostic> diagnostics);
}

/// <summary>Invalid, unsupported or future project file.</summary>
public sealed class ProjectFormatException : Exception
{
    /// <summary>Creates the exception.</summary>
    public ProjectFormatException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }

    /// <summary>Creates the exception.</summary>
    public ProjectFormatException()
    {
    }

    /// <summary>Creates the exception.</summary>
    public ProjectFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Format version found in the file, when it is a v2+ file.</summary>
    public int? FileVersion { get; init; }

    /// <summary>True when the file was written by a newer version of the application.</summary>
    public bool IsFutureVersion { get; init; }
}

/// <summary>Result of <see cref="ProjectSerializer.Load(string)"/>.</summary>
/// <param name="Project">The loaded document.</param>
/// <param name="Diagnostics">Warnings collected while loading (legacy import mainly).</param>
public sealed record ProjectLoadResult(NeoProject Project, IReadOnlyList<ProjectDiagnostic> Diagnostics);
