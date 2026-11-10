using System.Runtime.CompilerServices;

namespace NeoGeo.TestSupport;

/// <summary>
/// Access to the external (non-versioned) test resources, configured through environment variables.
/// This file is linked into every test project.
/// </summary>
public static class TestEnvironment
{
    public const string ExamplesVar = "NSW_EXAMPLES_DIR";
    public const string LegacyVar = "NSW_LEGACY_DIR";
    public const string MameVar = "NSW_MAME_DIR";
    public const string RomsVar = "NSW_ROMS_DIR";
    public const string VasmVar = "NSW_VASM";

    /// <summary>Legacy .ngp example projects (outside Git).</summary>
    public static string? ExamplesDir => GetDirectory(ExamplesVar);

    /// <summary>Legacy NeoGeoExtract tool (outside Git, read-only).</summary>
    public static string? LegacyDir => GetDirectory(LegacyVar);

    /// <summary>MAME installation directory.</summary>
    public static string? MameDir => GetDirectory(MameVar);

    /// <summary>Directory containing the ROM zips. Falls back to "roms" under the MAME directory.</summary>
    public static string? RomsDir => GetDirectory(RomsVar)
        ?? (MameDir is { } mame && Directory.Exists(Path.Combine(mame, "roms")) ? Path.Combine(mame, "roms") : null);

    /// <summary>Path of the vasm executable (vasmm68k_mot).</summary>
    public static string? VasmPath => GetFile(VasmVar);

    public static bool HasExamples => ExamplesDir is not null;
    public static bool HasLegacy => LegacyDir is not null;
    public static bool HasMame => MameDir is not null;
    public static bool HasRoms => RomsDir is not null;
    public static bool HasVasm => VasmPath is not null;

    /// <summary>Returns a skip reason when the variable is missing or invalid, otherwise null.</summary>
    internal static string? SkipReason(string variable, bool available) =>
        available ? null : $"Environment variable {variable} is not set or does not point to an existing path.";

    private static string? GetDirectory(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        return !string.IsNullOrWhiteSpace(value) && Directory.Exists(value) ? value : null;
    }

    private static string? GetFile(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        return !string.IsNullOrWhiteSpace(value) && File.Exists(value) ? value : null;
    }
}

/// <summary>[Fact] skipped when NSW_EXAMPLES_DIR is unavailable. Use with [Trait("Category","RequiresLegacyData")].</summary>
public sealed class RequiresLegacyDataFactAttribute : FactAttribute
{
    public RequiresLegacyDataFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) =>
        Skip = TestEnvironment.SkipReason(TestEnvironment.ExamplesVar, TestEnvironment.HasExamples);
}

/// <summary>[Fact] skipped when NSW_LEGACY_DIR is unavailable.</summary>
public sealed class RequiresLegacyToolFactAttribute : FactAttribute
{
    public RequiresLegacyToolFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) =>
        Skip = TestEnvironment.SkipReason(TestEnvironment.LegacyVar, TestEnvironment.HasLegacy);
}

/// <summary>[Fact] skipped when NSW_MAME_DIR is unavailable.</summary>
public sealed class RequiresMameFactAttribute : FactAttribute
{
    public RequiresMameFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) =>
        Skip = TestEnvironment.SkipReason(TestEnvironment.MameVar, TestEnvironment.HasMame);
}

/// <summary>[Fact] skipped when the ROMs directory is unavailable. Use with [Trait("Category","RequiresRoms")].</summary>
public sealed class RequiresRomsFactAttribute : FactAttribute
{
    public RequiresRomsFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) =>
        Skip = TestEnvironment.SkipReason(TestEnvironment.RomsVar, TestEnvironment.HasRoms);
}

/// <summary>[Fact] skipped when NSW_VASM is unavailable.</summary>
public sealed class RequiresVasmFactAttribute : FactAttribute
{
    public RequiresVasmFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) =>
        Skip = TestEnvironment.SkipReason(TestEnvironment.VasmVar, TestEnvironment.HasVasm);
}
