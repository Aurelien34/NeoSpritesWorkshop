namespace NeoGeo.Core.Project;

/// <summary>Severity of a <see cref="ProjectDiagnostic"/>.</summary>
public enum DiagnosticSeverity
{
    /// <summary>Informational (e.g. detected legacy variant).</summary>
    Info,

    /// <summary>Suspicious but usable.</summary>
    Warning,

    /// <summary>Invalid: export would be wrong or impossible.</summary>
    Error,
}

/// <summary>A validation, import or export message.</summary>
/// <param name="Severity">Severity.</param>
/// <param name="Code">Stable machine code (e.g. <c>NSP003</c>).</param>
/// <param name="Message">Human-readable message (English).</param>
/// <param name="Location">Where, e.g. <c>scene 'a' / object 3 / column 1</c>, or null.</param>
public sealed record ProjectDiagnostic(DiagnosticSeverity Severity, string Code, string Message, string? Location = null)
{
    /// <inheritdoc/>
    public override string ToString() =>
        Location is null ? $"{Severity} {Code}: {Message}" : $"{Severity} {Code} ({Location}): {Message}";
}
