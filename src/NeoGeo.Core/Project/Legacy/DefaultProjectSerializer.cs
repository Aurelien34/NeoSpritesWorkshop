namespace NeoGeo.Core.Project.Legacy;

/// <summary>Factory of the <see cref="ProjectSerializer"/> used by the application and the CLI (v1 import and export wired).</summary>
public static class DefaultProjectSerializer
{
    /// <summary>A serializer that loads v1 and v2 files and saves in either format.</summary>
    public static ProjectSerializer Create() => new(new LegacyProjectImporter(), new LegacyProjectExporter());
}
