using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests;

/// <summary>Temporary folder deleted on dispose; its name contains a space and non-ASCII characters by default.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder(string prefix = "nsw mame é ü ")
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public string CreateDirectory(params string[] parts) => Directory.CreateDirectory(Combine(parts)).FullName;

    public void Dispose()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }

                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100); // a process may still hold a file for a moment
            }
        }
    }
}

/// <summary>Installs the fake MAME executable (FakeMame project) in a folder, under the name MAME has there.</summary>
internal static class FakeMame
{
    public static string ExecutableName => OperatingSystem.IsWindows() ? MameInstallation.DefaultWindowsExecutable : MameInstallation.DefaultUnixExecutable;

    public static string SampleListXml => System.IO.Path.Combine(AppContext.BaseDirectory, "Data", "listxml-sample.xml");

    /// <summary>Copies the fake MAME into <paramref name="directory"/> as <paramref name="executableName"/>, with the sample -listxml output.</summary>
    public static MameInstallation Install(string directory, string? executableName = null, string? mameIni = null)
    {
        Directory.CreateDirectory(directory);
        var appHost = System.IO.Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "FakeMame.exe" : "FakeMame");
        var name = executableName ?? ExecutableName;
        File.Copy(appHost, System.IO.Path.Combine(directory, name), overwrite: true);
        foreach (var file in new[] { "FakeMame.dll", "FakeMame.runtimeconfig.json", "FakeMame.deps.json", "NeoGeo.Core.dll" })
        {
            File.Copy(System.IO.Path.Combine(AppContext.BaseDirectory, file), System.IO.Path.Combine(directory, file), overwrite: true);
        }

        File.Copy(SampleListXml, System.IO.Path.Combine(directory, "listxml.xml"), overwrite: true);
        if (mameIni is not null)
        {
            File.WriteAllText(System.IO.Path.Combine(directory, "mame.ini"), mameIni);
        }

        return new MameInstallation(System.IO.Path.Combine(directory, name));
    }

    /// <summary>Creates an application plugins folder with an (empty) nsworkshop plugin.</summary>
    public static string CreatePluginsFolder(string directory)
    {
        var plugin = Directory.CreateDirectory(System.IO.Path.Combine(directory, "nsworkshop")).FullName;
        File.WriteAllText(System.IO.Path.Combine(plugin, "plugin.json"), """{"plugin":{"name":"nsworkshop"}}""");
        return directory;
    }
}

/// <summary>The real MAME of NSW_MAME_DIR, or null.</summary>
internal static class RealMame
{
    public static MameInstallation? Installation =>
        TestEnvironment.MameDir is { } dir ? MameInstallation.FromDirectory(dir) : null;

    /// <summary>Plugins folder of this repository (mame/plugins), or null.</summary>
    public static string? RepositoryPlugins => MameLauncher.FindBundledPluginsDirectory();
}
