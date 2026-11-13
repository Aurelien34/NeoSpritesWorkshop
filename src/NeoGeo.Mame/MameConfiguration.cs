using System.Text;

namespace NeoGeo.Mame;

/// <summary>
/// The options of <c>mame.ini</c> that the application needs: <c>homepath</c>, <c>rompath</c>, <c>pluginspath</c>,
/// <c>state_directory</c>, <c>snapshot_directory</c>, <c>cfg_directory</c>, <c>inipath</c>. Path lists are separated by
/// <c>;</c> on every OS, as in MAME. Relative paths are resolved against <see cref="BaseDirectory"/>, the folder MAME
/// is started in (the MAME folder): MAME resolves them against its working directory.
/// </summary>
public sealed class MameConfiguration
{
    /// <summary>File name of the main configuration.</summary>
    public const string IniFileName = "mame.ini";

    private readonly Dictionary<string, string> _options;

    private MameConfiguration(string baseDirectory, string? iniFile, Dictionary<string, string> options)
    {
        BaseDirectory = Path.GetFullPath(baseDirectory);
        IniFile = iniFile;
        _options = options;
    }

    /// <summary>Folder against which relative paths are resolved.</summary>
    public string BaseDirectory { get; }

    /// <summary>The <c>mame.ini</c> that was read, or null when none was found (MAME defaults).</summary>
    public string? IniFile { get; }

    /// <summary>All options read from the file (keys in lower case).</summary>
    public IReadOnlyDictionary<string, string> Options => _options;

    /// <summary><c>homepath</c> (base folder of the plugin data), resolved.</summary>
    public string HomePath => Resolve(Get("homepath", "."));

    /// <summary><c>rompath</c> entries, resolved.</summary>
    public IReadOnlyList<string> RomPaths => ResolveList(Get("rompath", "roms"));

    /// <summary><c>pluginspath</c> entries, resolved.</summary>
    public IReadOnlyList<string> PluginsPaths => ResolveList(Get("pluginspath", "plugins"));

    /// <summary><c>inipath</c> entries, resolved.</summary>
    public IReadOnlyList<string> IniPaths => ResolveList(Get("inipath", DefaultIniPath));

    /// <summary><c>state_directory</c>, resolved.</summary>
    public string StateDirectory => Resolve(Get("state_directory", "sta"));

    /// <summary><c>snapshot_directory</c>, resolved.</summary>
    public string SnapshotDirectory => Resolve(Get("snapshot_directory", "snap"));

    /// <summary><c>cfg_directory</c>, resolved.</summary>
    public string CfgDirectory => Resolve(Get("cfg_directory", "cfg"));

    /// <summary>
    /// <c>inipath</c> searched for <c>mame.ini</c> when the file does not set it: the MAME default (<c>.;ini;ini/presets</c>
    /// on Windows, <c>$HOME/.mame;.;ini</c> elsewhere), plus <c>/etc/mame</c> on Linux and macOS, where distribution
    /// packages (Debian, Ubuntu…) build MAME with <c>INI_PATH=$HOME/.mame;/etc/mame</c> and ship their <c>mame.ini</c>.
    /// </summary>
    public static string DefaultIniPath => OperatingSystem.IsWindows() ? ".;ini;ini/presets" : "$HOME/.mame;.;ini;/etc/mame";

    /// <summary>Configuration with the MAME defaults only.</summary>
    public static MameConfiguration Default(string baseDirectory) => new(baseDirectory, null, new(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Reads the first <c>mame.ini</c> found in <see cref="DefaultIniPath"/>, relative to
    /// <paramref name="mameDirectory"/>, as MAME does. Without a file, MAME defaults apply.
    /// </summary>
    public static MameConfiguration Load(string mameDirectory) => Load(mameDirectory, DefaultIniPath);

    /// <summary>Reads the first <c>mame.ini</c> found in <paramref name="iniPath"/> (a <c>;</c>-separated list).</summary>
    internal static MameConfiguration Load(string mameDirectory, string iniPath)
    {
        var defaults = Default(mameDirectory);
        foreach (var dir in defaults.ResolveList(iniPath))
        {
            var file = Path.Combine(dir, IniFileName);
            if (File.Exists(file))
            {
                return Parse(File.ReadAllText(file, Encoding.UTF8), mameDirectory, file);
            }
        }

        return defaults;
    }

    /// <summary>Parses the text of an ini file (<c>key value</c> lines, <c>#</c> comments, optional quotes).</summary>
    public static MameConfiguration Parse(string text, string baseDirectory, string? iniFile = null)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == '<')
            {
                continue;
            }

            var space = line.IndexOfAny([' ', '\t']);
            var key = space < 0 ? line : line[..space];
            var value = space < 0 ? "" : line[(space + 1)..].Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
            }

            options[key] = value;
        }

        return new MameConfiguration(baseDirectory, iniFile, options);
    }

    /// <summary>Value of an option, or <paramref name="fallback"/> when absent.</summary>
    public string Get(string key, string fallback) => _options.TryGetValue(key, out var value) ? value : fallback;

    /// <summary>Resolves a path of the ini file: environment variables (<c>$VAR</c>, <c>$(VAR)</c>, <c>${VAR}</c>, <c>~</c>), then relative to <see cref="BaseDirectory"/>.</summary>
    public string Resolve(string path)
    {
        var expanded = ExpandVariables(path.Trim().Trim('"'));
        if (expanded.Length == 0)
        {
            return BaseDirectory;
        }

        return Path.GetFullPath(Path.IsPathRooted(expanded) ? expanded : Path.Combine(BaseDirectory, expanded));
    }

    /// <summary>Splits a <c>;</c>-separated list and resolves each entry.</summary>
    public IReadOnlyList<string> ResolveList(string list) =>
        list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Resolve).Distinct().ToList();

    private static string ExpandVariables(string value)
    {
        if (value.StartsWith('~'))
        {
            value = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + value[1..];
        }

        if (!value.Contains('$'))
        {
            return value;
        }

        var result = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '$' || i + 1 >= value.Length)
            {
                result.Append(value[i]);
                continue;
            }

            string name;
            var open = value[i + 1];
            if (open is '(' or '{')
            {
                var close = value.IndexOf(open == '(' ? ')' : '}', i + 2);
                if (close < 0)
                {
                    result.Append(value[i]);
                    continue;
                }

                name = value[(i + 2)..close];
                i = close;
            }
            else
            {
                var end = i + 1;
                while (end < value.Length && (char.IsAsciiLetterOrDigit(value[end]) || value[end] == '_'))
                {
                    end++;
                }

                name = value[(i + 1)..end];
                i = end - 1;
            }

            var env = Environment.GetEnvironmentVariable(name)
                ?? (name == "HOME" ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : null);
            result.Append(env ?? "");
        }

        return result.ToString();
    }
}
