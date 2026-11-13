using System.Diagnostics;

namespace NeoGeo.Mame;

/// <summary>Environment variables read by the nsworkshop plugin (<c>capture-format.md</c> §1).</summary>
public static class PluginEnvironment
{
    /// <summary>Exchange folder. Always set by the launcher: without it the plugin writes into the MAME folder.</summary>
    public const string ExchangeDir = "NEOSPRITES_EXCHANGE_DIR";

    /// <summary>Root of the ROM cache used by <c>dumpRoms</c> when the command gives no <c>cacheDir</c>.</summary>
    public const string RomCacheDir = "NEOSPRITES_ROM_CACHE_DIR";

    /// <summary>Capture hotkey, MAME tokens separated by spaces (<c>KEYCODE_BACKSLASH</c> by default).</summary>
    public const string CaptureKey = "NEOSPRITES_CAPTURE_KEY";

    /// <summary>Name of the plugin.</summary>
    public const string PluginName = "nsworkshop";

    /// <summary>Older experimental plugin that may be enabled globally in the MAME folder of the user (README Q1).</summary>
    public const string LegacyPluginName = "neosprites";
}

/// <summary>Options of <see cref="MameLauncher.Launch"/>.</summary>
public sealed record MameLaunchOptions
{
    /// <summary>Exchange folder (<c>&lt;app data&gt;/exchange/&lt;game&gt;</c>), passed by <c>NEOSPRITES_EXCHANGE_DIR</c>. Required.</summary>
    public required string ExchangeDirectory { get; init; }

    /// <summary>Folder that contains <c>nsworkshop/plugin.json</c>; null = <see cref="MameLauncher.FindBundledPluginsDirectory"/>.</summary>
    public string? PluginsDirectory { get; init; }

    /// <summary>Root of the ROM cache, passed by <c>NEOSPRITES_ROM_CACHE_DIR</c> (optional: <c>dumpRoms</c> also takes it as argument).</summary>
    public string? RomCacheDirectory { get; init; }

    /// <summary>Capture hotkey (<c>NEOSPRITES_CAPTURE_KEY</c>), null = default of the plugin.</summary>
    public string? CaptureKey { get; init; }

    /// <summary><c>-window</c> (otherwise MAME runs full screen).</summary>
    public bool Window { get; init; } = true;

    /// <summary><c>-debug</c>: opens the MAME debugger (the emulation starts paused in it).</summary>
    public bool Debug { get; init; }

    /// <summary><c>-skip_gameinfo</c>.</summary>
    public bool SkipGameInfo { get; init; } = true;

    /// <summary>Working directory; null = the MAME folder, so that <c>mame.ini</c> and its relative paths apply.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary><c>-noreadconfig</c>: ignore the ini files (tests, or a working directory outside the MAME folder).</summary>
    public bool NoReadConfig { get; init; }

    /// <summary><c>-rompath</c>; null = the configuration of MAME (or the <c>rompath</c> of <c>mame.ini</c> with <see cref="NoReadConfig"/>).</summary>
    public IReadOnlyList<string>? RomPaths { get; init; }

    /// <summary>
    /// <c>-noplugin neosprites</c>: null = automatic (when a <c>neosprites</c> plugin exists in the plugin folders of
    /// MAME), so that the older experimental plugin does not run alongside.
    /// </summary>
    public bool? DisableLegacyPlugin { get; init; }

    /// <summary>Delete <c>command.json</c> and <c>status.json</c> left by a previous session before launching.</summary>
    public bool CleanExchangeDirectory { get; init; } = true;

    /// <summary>Other arguments, appended as is (<c>-video none</c>, <c>-seconds_to_run 60</c>…).</summary>
    public IReadOnlyList<string> ExtraArguments { get; init; } = [];

    /// <summary>Other environment variables of the process (a null value removes the variable). Applied before the plugin variables.</summary>
    public IReadOnlyDictionary<string, string?> Environment { get; init; } = new Dictionary<string, string?>();
}

/// <summary>
/// Starts MAME with the nsworkshop plugin: <c>-pluginspath "&lt;app plugins&gt;;&lt;MAME plugins&gt;" -plugin nsworkshop</c>,
/// <c>NEOSPRITES_EXCHANGE_DIR</c> always set. One MAME at a time per launcher (one launcher per project).
/// </summary>
public sealed class MameLauncher : IDisposable
{
    private readonly object _lock = new();
    private MameSession? _current;

    /// <summary>Creates a launcher.</summary>
    /// <param name="installation">MAME executable.</param>
    /// <param name="configuration">Configuration of MAME; null = <c>mame.ini</c> of the installation.</param>
    public MameLauncher(MameInstallation installation, MameConfiguration? configuration = null)
    {
        Installation = installation;
        Configuration = configuration ?? installation.ReadConfiguration();
    }

    /// <summary>MAME executable.</summary>
    public MameInstallation Installation { get; }

    /// <summary>Configuration read from <c>mame.ini</c>.</summary>
    public MameConfiguration Configuration { get; }

    /// <summary>Session running, or null.</summary>
    public MameSession? Current
    {
        get
        {
            lock (_lock)
            {
                return _current is { HasExited: false } ? _current : null;
            }
        }
    }

    /// <summary>True while a MAME started by this launcher runs.</summary>
    public bool IsRunning => Current is not null;

    /// <summary>Raised when a session starts.</summary>
    public event EventHandler<MameSession>? SessionStarted;

    /// <summary>Raised when the MAME process of a session has exited (thread pool).</summary>
    public event EventHandler<MameSession>? SessionExited;

    /// <summary>
    /// Finds the folder that contains <c>nsworkshop/plugin.json</c>, in this order: <c>plugins</c> next to the
    /// application (packaged build), <c>../Resources/plugins</c> (macOS bundle, the executable being in
    /// <c>Contents/MacOS</c>), then <c>mame/plugins</c> next to the application or in a parent folder (development
    /// tree). Null when not found.
    /// </summary>
    public static string? FindBundledPluginsDirectory(string? startDirectory = null)
    {
        var start = new DirectoryInfo(startDirectory ?? AppContext.BaseDirectory);
        var candidates = new List<string> { Path.Combine(start.FullName, "plugins") };
        if (start.Parent is { } contents)
        {
            candidates.Add(Path.Combine(contents.FullName, "Resources", "plugins"));
        }

        for (var dir = start; dir is not null; dir = dir.Parent)
        {
            candidates.Add(Path.Combine(dir.FullName, "mame", "plugins"));
        }

        return candidates.FirstOrDefault(plugins =>
            File.Exists(Path.Combine(plugins, PluginEnvironment.PluginName, "plugin.json")));
    }

    /// <summary>Builds the command line and environment of a launch (without starting anything).</summary>
    public ProcessStartInfo CreateStartInfo(string game, MameLaunchOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(game);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ExchangeDirectory);
        var plugins = options.PluginsDirectory ?? FindBundledPluginsDirectory()
            ?? throw new MameException("The nsworkshop plugin was not found (plugins/nsworkshop next to the application).");
        if (!File.Exists(Path.Combine(plugins, PluginEnvironment.PluginName, "plugin.json")))
        {
            throw new MameException($"The nsworkshop plugin was not found in {plugins}.");
        }

        var start = new ProcessStartInfo(Installation.ExecutablePath)
        {
            WorkingDirectory = options.WorkingDirectory ?? Installation.Directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true,
        };

        var args = start.ArgumentList;
        args.Add(game);
        if (options.NoReadConfig)
        {
            args.Add("-noreadconfig");
        }

        var romPaths = options.RomPaths ?? (options.NoReadConfig ? Configuration.RomPaths : null);
        if (romPaths is { Count: > 0 })
        {
            args.Add("-rompath");
            args.Add(string.Join(';', romPaths.Select(Path.GetFullPath)));
        }

        // the MAME plugin folders must stay in the path: boot.lua is searched there
        var pluginsPath = new List<string> { Path.GetFullPath(plugins) };
        pluginsPath.AddRange(Configuration.PluginsPaths.Where(p => !SamePath(p, plugins)));
        args.Add("-pluginspath");
        args.Add(string.Join(';', pluginsPath));
        args.Add("-plugin");
        args.Add(PluginEnvironment.PluginName);
        if (options.DisableLegacyPlugin ?? Configuration.PluginsPaths.Any(p =>
                File.Exists(Path.Combine(p, PluginEnvironment.LegacyPluginName, "plugin.json"))))
        {
            args.Add("-noplugin");
            args.Add(PluginEnvironment.LegacyPluginName);
        }

        if (options.Window)
        {
            args.Add("-window");
        }

        if (options.Debug)
        {
            args.Add("-debug");
        }

        if (options.SkipGameInfo)
        {
            args.Add("-skip_gameinfo");
        }

        foreach (var extra in options.ExtraArguments)
        {
            args.Add(extra);
        }

        foreach (var (name, value) in options.Environment)
        {
            if (value is null)
            {
                start.Environment.Remove(name);
            }
            else
            {
                start.Environment[name] = value;
            }
        }

        start.Environment[PluginEnvironment.ExchangeDir] = PluginPaths.ForPlugin(options.ExchangeDirectory);
        if (options.RomCacheDirectory is { } cache)
        {
            start.Environment[PluginEnvironment.RomCacheDir] = PluginPaths.ForPlugin(cache);
        }
        else if (!options.Environment.ContainsKey(PluginEnvironment.RomCacheDir))
        {
            start.Environment.Remove(PluginEnvironment.RomCacheDir); // inherited value: the dumps would go elsewhere
        }

        if (options.CaptureKey is { } key)
        {
            start.Environment[PluginEnvironment.CaptureKey] = key;
        }

        return start;
    }

    /// <summary>
    /// Starts MAME on a game. The returned session follows the process and owns the <see cref="PluginChannel"/> of the
    /// exchange folder.
    /// </summary>
    /// <exception cref="InvalidOperationException">A MAME started by this launcher is still running.</exception>
    /// <exception cref="MameException">The plugin is missing or the process cannot be started.</exception>
    public MameSession Launch(string game, MameLaunchOptions options)
    {
        lock (_lock)
        {
            if (_current is { HasExited: false } running)
            {
                throw new InvalidOperationException($"MAME is already running ({running.Game}): only one MAME at a time.");
            }

            var start = CreateStartInfo(game, options);
            var exchange = Path.GetFullPath(options.ExchangeDirectory);
            Directory.CreateDirectory(exchange);
            if (options.CleanExchangeDirectory)
            {
                File.Delete(Path.Combine(exchange, PluginChannel.CommandFileName));
                File.Delete(Path.Combine(exchange, PluginChannel.StatusFileName));
            }

            var channel = new PluginChannel(exchange);
            Process process;
            try
            {
                process = new Process { StartInfo = start, EnableRaisingEvents = true };
                if (!process.Start())
                {
                    throw new MameException($"Cannot start {Installation.ExecutablePath}.");
                }
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
            {
                channel.Dispose();
                throw new MameException($"Cannot start {Installation.ExecutablePath}: {e.Message}", e);
            }
            catch
            {
                channel.Dispose(); // Start() returned false: release the watchers too
                throw;
            }

            var session = new MameSession(game, process, channel);
            session.Exited += (_, _) => SessionExited?.Invoke(this, session);
            _current = session;
            SessionStarted?.Invoke(this, session);
            return session;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _current?.Dispose();
            _current = null;
        }
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'),
            OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
