namespace NeoGeo.Mame;

/// <summary>
/// A MAME executable and its folder. The application never modifies these files: it only runs the executable and
/// reads <c>mame.ini</c>. The folder of the user may contain several executables (<c>Mame.exe</c>,
/// <c>mameOkWithNeoGeo.exe</c>, builds for other machines): the setting chooses one, <c>Mame.exe</c> by default.
/// </summary>
public sealed class MameInstallation
{
    /// <summary>Default executable name on Windows (looked up without regard to case).</summary>
    public const string DefaultWindowsExecutable = "Mame.exe";

    /// <summary>Default executable name on Linux and macOS.</summary>
    public const string DefaultUnixExecutable = "mame";

    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(30);

    // Tools shipped with MAME, never offered as the emulator.
    private static readonly HashSet<string> Tools = new(StringComparer.OrdinalIgnoreCase)
    {
        "castool", "chdman", "floptool", "imgtool", "jedutil", "ldresample", "ldverify", "nltool", "nlwav", "pngcmp",
        "regrep", "romcmp", "split", "srcclean", "unidasm",
    };

    private string? _version;

    /// <summary>Creates an installation for an executable (the file need not exist: see <see cref="ValidateAsync"/>).</summary>
    public MameInstallation(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ExecutablePath = Path.GetFullPath(executablePath);
        Directory = GetInstallationDirectory(ExecutablePath);
    }

    /// <summary>Full path of the executable.</summary>
    public string ExecutablePath { get; }

    /// <summary>
    /// MAME folder: the folder of the executable, or the folder that contains the <c>.app</c> bundle on macOS. MAME is
    /// started there, so that its <c>mame.ini</c> and relative paths apply.
    /// </summary>
    public string Directory { get; }

    /// <summary>Version reported by <c>-version</c> (for example <c>0.276</c>), once <see cref="GetVersionAsync"/> has run.</summary>
    public string? Version => _version;

    /// <summary>Executable names tried in a folder, in order, for the current OS.</summary>
    public static IReadOnlyList<string> DefaultExecutableNames =>
        OperatingSystem.IsWindows() ? [DefaultWindowsExecutable] : [DefaultUnixExecutable, "mame64"];

    /// <summary>
    /// Finds the executable in a folder, without regard to case: <paramref name="executableName"/> if given, otherwise
    /// <see cref="DefaultExecutableNames"/>. On macOS, a <c>mame.app</c> bundle in the folder (or the folder itself
    /// being a bundle) is also accepted. Returns null when nothing is found.
    /// </summary>
    public static MameInstallation? FromDirectory(string directory, string? executableName = null)
    {
        if (string.IsNullOrWhiteSpace(directory) || !System.IO.Directory.Exists(directory))
        {
            return null;
        }

        var names = executableName is null ? DefaultExecutableNames : [executableName];
        foreach (var name in names)
        {
            if (FindFileIgnoreCase(directory, name) is { } file)
            {
                return new MameInstallation(file);
            }
        }

        if (OperatingSystem.IsMacOS() && executableName is null)
        {
            var bundle = directory.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                ? directory
                : System.IO.Directory.EnumerateDirectories(directory, "*.app")
                    .FirstOrDefault(d => Path.GetFileNameWithoutExtension(d).StartsWith("mame", StringComparison.OrdinalIgnoreCase));
            if (bundle is not null && FindFileIgnoreCase(Path.Combine(bundle, "Contents", "MacOS"), DefaultUnixExecutable) is { } inBundle)
            {
                return new MameInstallation(inBundle);
            }
        }

        return null;
    }

    /// <summary>
    /// Lists the executables of a MAME folder that may be chosen in the settings (Windows: <c>*.exe</c>; elsewhere:
    /// files whose name starts with <c>mame</c>), the MAME tools excluded. File names only, sorted.
    /// </summary>
    public static IReadOnlyList<string> ListExecutables(string directory)
    {
        if (!System.IO.Directory.Exists(directory))
        {
            return [];
        }

        var files = OperatingSystem.IsWindows()
            ? System.IO.Directory.EnumerateFiles(directory, "*.exe")
            : System.IO.Directory.EnumerateFiles(directory).Where(f =>
                Path.GetFileName(f).StartsWith("mame", StringComparison.OrdinalIgnoreCase) && !Path.HasExtension(f));
        return files.Select(Path.GetFileName).OfType<string>()
            .Where(f => !Tools.Contains(Path.GetFileNameWithoutExtension(f)))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Automatic detection: <paramref name="preferred"/> folders first (settings, <c>NSW_MAME_DIR</c>…), then the usual
    /// locations of the OS and the <c>PATH</c>. Installations are returned in that order, without duplicates.
    /// </summary>
    public static IReadOnlyList<MameInstallation> Detect(IEnumerable<string>? preferred = null)
    {
        var found = new List<MameInstallation>();
        var seen = new HashSet<string>(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        foreach (var dir in (preferred ?? []).Concat(CommonLocations()).Concat(PathDirectories()))
        {
            MameInstallation? mame;
            try
            {
                mame = FromDirectory(dir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                continue;
            }

            if (mame is not null && seen.Add(mame.ExecutablePath))
            {
                found.Add(mame);
            }
        }

        return found;
    }

    /// <summary>Runs <c>mame -version</c> and returns the version number (<c>0.276 (mame0276)</c> → <c>0.276</c>).</summary>
    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        if (_version is { } cached)
        {
            return cached;
        }

        var output = await MameProcess.RunAsync(this, ["-version"], VersionTimeout, ct).ConfigureAwait(false);
        var version = ParseVersion(output) ?? throw new MameException($"Unexpected answer to -version from {ExecutablePath}: '{output.Trim()}'.");
        _version = version;
        return version;
    }

    /// <summary>Extracts the version number from the output of <c>-version</c>, or null.</summary>
    public static string? ParseVersion(string output)
    {
        var first = output.AsSpan().Trim();
        var end = first.IndexOfAny(" \r\n\t");
        var token = (end < 0 ? first : first[..end]).ToString();
        return token.Length > 0 && char.IsAsciiDigit(token[0]) && token.Contains('.') ? token : null;
    }

    /// <summary>Reads <c>mame.ini</c> (see <see cref="MameConfiguration.Load"/>).</summary>
    public MameConfiguration ReadConfiguration() => MameConfiguration.Load(Directory);

    /// <summary>Checks that the executable exists and answers <c>-version</c>, and reads <c>mame.ini</c>.</summary>
    public async Task<MameValidationResult> ValidateAsync(CancellationToken ct = default)
    {
        if (!File.Exists(ExecutablePath))
        {
            return new MameValidationResult(false, null, null, $"MAME executable not found: {ExecutablePath}");
        }

        string version;
        try
        {
            version = await GetVersionAsync(ct).ConfigureAwait(false);
        }
        catch (MameException e)
        {
            return new MameValidationResult(false, null, null, e.Message);
        }

        MameConfiguration configuration;
        try
        {
            configuration = ReadConfiguration();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new MameValidationResult(false, version, null, $"Cannot read mame.ini: {e.Message}");
        }

        return new MameValidationResult(true, version, configuration, null);
    }

    public override string ToString() => ExecutablePath;

    private static string GetInstallationDirectory(string executable)
    {
        var dir = Path.GetDirectoryName(executable) ?? ".";
        // <dir>/Mame.app/Contents/MacOS/mame → <dir>
        var macOs = new DirectoryInfo(dir);
        if (macOs.Name == "MacOS" && macOs.Parent is { Name: "Contents" } contents
            && contents.Parent is { } bundle && bundle.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && bundle.Parent is { } parent)
        {
            return parent.FullName;
        }

        return dir;
    }

    private static string? FindFileIgnoreCase(string directory, string name)
    {
        if (!System.IO.Directory.Exists(directory))
        {
            return null;
        }

        var exact = Path.Combine(directory, name);
        if (File.Exists(exact) && OperatingSystem.IsWindows())
        {
            // Windows is case-insensitive: keep the real spelling of the file name.
            return System.IO.Directory.EnumerateFiles(directory, name).FirstOrDefault() ?? exact;
        }

        return System.IO.Directory.EnumerateFiles(directory)
            .Where(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).FirstOrDefault();
    }

    private static IEnumerable<string> CommonLocations()
    {
        if (OperatingSystem.IsWindows())
        {
            var drive = Path.GetPathRoot(Environment.SystemDirectory) is { Length: > 0 } systemRoot ? systemRoot : "C:\\";
            yield return Path.Combine(drive, "MAME");
            yield return Path.Combine(drive, "Emulators", "MAME");
            yield return Path.Combine(drive, "Games", "MAME");

            foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
            {
                var path = Environment.GetFolderPath(root);
                if (!string.IsNullOrEmpty(path))
                {
                    yield return Path.Combine(path, "MAME");
                }
            }

            yield break;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            yield return "/Applications";
            yield return Path.Combine(home, "Applications");
            yield return "/opt/homebrew/bin";
        }

        yield return "/usr/local/bin";
        yield return "/usr/bin";
        yield return "/usr/games";
        yield return "/snap/bin";
        if (!string.IsNullOrEmpty(home))
        {
            yield return Path.Combine(home, "mame");
        }
    }

    private static IEnumerable<string> PathDirectories() =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Trim('"'));
}

/// <summary>Result of <see cref="MameInstallation.ValidateAsync"/>.</summary>
/// <param name="IsValid">The executable answers <c>-version</c> and <c>mame.ini</c> could be read (or is absent).</param>
/// <param name="Version">MAME version, when obtained.</param>
/// <param name="Configuration">Configuration read from <c>mame.ini</c>.</param>
/// <param name="Error">Reason of the failure, or null.</param>
public sealed record MameValidationResult(bool IsValid, string? Version, MameConfiguration? Configuration, string? Error);
