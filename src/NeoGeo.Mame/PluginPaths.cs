using System.Runtime.InteropServices;

namespace NeoGeo.Mame;

/// <summary>
/// Paths handed to the Lua plugin. On Windows, MAME's Lua reads environment variables and opens files with the ANSI
/// code page (verified with MAME 0.276: <c>os.getenv</c> returns ANSI bytes, <c>io.open</c> expects them, and the
/// paths written back in <c>status.json</c> are not UTF-8). A path with non-ASCII characters is therefore replaced by
/// its short (8.3) form, which is ASCII, when the volume has short names. Elsewhere paths are UTF-8 and unchanged.
/// </summary>
public static class PluginPaths
{
    /// <summary>
    /// Returns a form of <paramref name="directory"/> that the plugin can use. The folder is created first (a short
    /// name only exists for an existing path). Falls back to the full path when no ASCII short form exists.
    /// </summary>
    public static string ForPlugin(string directory)
    {
        var full = Path.GetFullPath(directory);
        if (!OperatingSystem.IsWindows() || IsAscii(full))
        {
            return full;
        }

        Directory.CreateDirectory(full);
        var shortPath = GetShortPath(full);
        return shortPath is not null && IsAscii(shortPath) ? shortPath : full;
    }

    /// <summary>True when every character is ASCII.</summary>
    public static bool IsAscii(string path) => System.Text.Ascii.IsValid(path);

    private static string? GetShortPath(string path)
    {
        var buffer = new char[1024];
        var length = GetShortPathNameW(path, buffer, (uint)buffer.Length);
        return length > 0 && length < buffer.Length ? new string(buffer, 0, (int)length) : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetShortPathNameW(string longPath, [Out] char[] shortPath, uint bufferLength);
}
