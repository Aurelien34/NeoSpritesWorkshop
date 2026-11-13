using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests;

public sealed class MameInstallationTests
{
    [Theory]
    [InlineData("0.276 (mame0276)\n", "0.276")]
    [InlineData("  0.261 (mame0261-dirty)\r\n", "0.261")]
    [InlineData("0.276", "0.276")]
    [InlineData("Unknown option -version", null)]
    [InlineData("", null)]
    public void ParseVersion_ReadsTheFirstToken(string output, string? expected) =>
        Assert.Equal(expected, MameInstallation.ParseVersion(output));

    [Fact]
    public void FromDirectory_FindsTheDefaultExecutableWithoutRegardToCase()
    {
        using var temp = new TempFolder();
        var name = OperatingSystem.IsWindows() ? "MAME.EXE" : "Mame";
        File.WriteAllText(temp.Combine(name), "");

        var mame = MameInstallation.FromDirectory(temp.Path);

        Assert.NotNull(mame);
        Assert.Equal(temp.Combine(name), mame.ExecutablePath);
        Assert.Equal(temp.Path, mame.Directory);
    }

    [Fact]
    public void FromDirectory_UsesTheChosenExecutable()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.Combine(FakeMame.ExecutableName), "");
        File.WriteAllText(temp.Combine("mameOkWithNeoGeo.exe"), "");

        Assert.Equal(temp.Combine("mameOkWithNeoGeo.exe"), MameInstallation.FromDirectory(temp.Path, "MAMEOKWITHNEOGEO.EXE")!.ExecutablePath);
        Assert.Null(MameInstallation.FromDirectory(temp.Path, "missing.exe"));
        Assert.Null(MameInstallation.FromDirectory(temp.Combine("missing")));
    }

    [Fact]
    public void ListExecutables_ExcludesTheMameTools()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows executables (*.exe).");
        }

        using var temp = new TempFolder();
        foreach (var file in new[] { "Mame.exe", "mameOkWithNeoGeo.exe", "phc25.exe", "chdman.exe", "unidasm.exe", "mame.ini" })
        {
            File.WriteAllText(temp.Combine(file), "");
        }

        Assert.Equal(["Mame.exe", "mameOkWithNeoGeo.exe", "phc25.exe"], MameInstallation.ListExecutables(temp.Path));
    }

    [Fact]
    public void Directory_OfAMacOsBundleIsTheFolderOfTheBundle()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "apps"));
        var mame = new MameInstallation(Path.Combine(root, "mame.app", "Contents", "MacOS", "mame"));
        Assert.Equal(root, mame.Directory);
    }

    [Fact]
    public void Detect_ReturnsThePreferredFolderFirstWithoutDuplicates()
    {
        using var temp = new TempFolder();
        FakeMame.Install(temp.Path);

        var found = MameInstallation.Detect([temp.Path, temp.Path]);

        Assert.Equal(temp.Combine(FakeMame.ExecutableName), found[0].ExecutablePath);
        Assert.Single(found, m => m.ExecutablePath == found[0].ExecutablePath);
    }

    [Fact]
    public async Task GetVersionAsync_RunsTheExecutable_InAPathWithSpacesAndNonAsciiCharacters()
    {
        using var temp = new TempFolder();
        var mame = FakeMame.Install(temp.CreateDirectory("MAME dossier é"));

        Assert.Equal("0.276", await mame.GetVersionAsync(TestContext.Current.CancellationToken));
        Assert.Equal("0.276", mame.Version);
    }

    [Fact]
    public async Task ValidateAsync_ReportsAMissingExecutable()
    {
        using var temp = new TempFolder();
        var result = await new MameInstallation(temp.Combine("Mame.exe")).ValidateAsync(TestContext.Current.CancellationToken);

        Assert.False(result.IsValid);
        Assert.Contains("not found", result.Error);
    }

    [Fact]
    public async Task ValidateAsync_ReturnsVersionAndConfiguration()
    {
        using var temp = new TempFolder();
        var mame = FakeMame.Install(temp.Path, mameIni: "rompath roms;more roms\n");

        var result = await mame.ValidateAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsValid, result.Error);
        Assert.Equal("0.276", result.Version);
        Assert.Equal([temp.Combine("roms"), temp.Combine("more roms")], result.Configuration!.RomPaths);
    }

    [Fact]
    public async Task ValidateAsync_ReportsAnExecutableThatIsNotMame()
    {
        using var temp = new TempFolder();
        // the fake fails on purpose when FAKEMAME_EXIT_CODE is set, but that variable cannot be passed to -version:
        // an executable without its files does not start at all.
        File.Copy(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "FakeMame.exe" : "FakeMame"), temp.Combine(FakeMame.ExecutableName));

        var result = await new MameInstallation(temp.Combine(FakeMame.ExecutableName)).ValidateAsync(TestContext.Current.CancellationToken);

        Assert.False(result.IsValid);
        Assert.NotNull(result.Error);
    }

    [RequiresMameFact]
    public async Task RealMame_AnswersVersion()
    {
        var mame = RealMame.Installation ?? Skip<MameInstallation>("No MAME executable in NSW_MAME_DIR.");

        var result = await mame.ValidateAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsValid, result.Error);
        Assert.Matches(@"^0\.\d+$", result.Version);
        Assert.NotEmpty(result.Configuration!.RomPaths);
    }

    private static T Skip<T>(string reason)
    {
        Assert.Skip(reason);
        return default!;
    }
}

public sealed class MameConfigurationTests
{
    private const string UserIni = """
        #
        # CORE CONFIGURATION OPTIONS
        #
        readconfig                1
        writeconfig               0

        #
        # CORE SEARCH PATH OPTIONS
        #
        homepath                  .
        rompath                   roms
        hashpath                  hash
        inipath                   .;ini;ini/presets
        pluginspath               plugins

        #
        # CORE OUTPUT DIRECTORY OPTIONS
        #
        cfg_directory             cfg
        state_directory           sta
        snapshot_directory        snap
        """;

    [Fact]
    public void Parse_ResolvesRelativePathsAgainstTheMameFolder()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MAME é"));
        var config = MameConfiguration.Parse(UserIni, root);

        Assert.Equal(root, config.HomePath);
        Assert.Equal([Path.Combine(root, "roms")], config.RomPaths);
        Assert.Equal([Path.Combine(root, "plugins")], config.PluginsPaths);
        Assert.Equal(Path.Combine(root, "sta"), config.StateDirectory);
        Assert.Equal(Path.Combine(root, "snap"), config.SnapshotDirectory);
        Assert.Equal(Path.Combine(root, "cfg"), config.CfgDirectory);
        Assert.Equal([root, Path.Combine(root, "ini"), Path.Combine(root, "ini", "presets")], config.IniPaths);
        Assert.Equal("0", config.Options["writeconfig"]);
    }

    [Fact]
    public void Parse_SplitsListsOnSemicolons_KeepsAbsolutePaths_AndRemovesQuotes()
    {
        var root = Path.GetFullPath(Path.GetTempPath());
        var other = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "other roms"));
        var config = MameConfiguration.Parse($"rompath \"roms; {other} ;;roms\"\n", root);

        Assert.Equal([Path.Combine(root, "roms"), other], config.RomPaths);
    }

    [Fact]
    public void Parse_ExpandsEnvironmentVariables()
    {
        var root = Path.GetFullPath(Path.GetTempPath());
        var name = "NSW_TEST_" + Guid.NewGuid().ToString("N")[..6];
        var value = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "env roms"));
        Environment.SetEnvironmentVariable(name, value);
        try
        {
            var config = MameConfiguration.Parse($"rompath ${name};$({name})/sub\n", root);
            Assert.Equal([value, Path.Combine(value, "sub")], config.RomPaths);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void Defaults_WithoutIniFile()
    {
        using var temp = new TempFolder();
        var config = MameConfiguration.Load(temp.Path);

        Assert.Null(config.IniFile);
        Assert.Equal([temp.Combine("roms")], config.RomPaths);
        Assert.Equal([temp.Combine("plugins")], config.PluginsPaths);
        Assert.Equal(temp.Combine("sta"), config.StateDirectory);
    }

    [Fact]
    public void Load_SearchesTheIniFolder()
    {
        using var temp = new TempFolder();
        temp.CreateDirectory("ini");
        File.WriteAllText(temp.Combine("ini", "mame.ini"), "rompath D:/roms é\nstate_directory states\n");

        var config = MameConfiguration.Load(temp.Path);

        Assert.Equal(temp.Combine("ini", "mame.ini"), config.IniFile);
        Assert.Equal(temp.Combine("states"), config.StateDirectory);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal([Path.GetFullPath("D:/roms é")], config.RomPaths);
        }
    }

    [Fact]
    public void DefaultIniPath_IncludesEtcMameOutsideWindows()
    {
        // Debian/Ubuntu: mame in /usr/games, mame.ini in /etc/mame, ROMs in $HOME/mame/roms
        var entries = MameConfiguration.DefaultIniPath.Split(';');
        if (OperatingSystem.IsWindows())
        {
            Assert.DoesNotContain("/etc/mame", entries);
        }
        else
        {
            Assert.Equal(["$HOME/.mame", ".", "ini", "/etc/mame"], entries);
        }
    }

    [Fact]
    public void Load_FindsAnIniOutsideTheMameFolder_AndExpandsHomeInRompath()
    {
        using var temp = new TempFolder();
        var games = temp.CreateDirectory("usr", "games");
        var etc = temp.CreateDirectory("etc", "mame");
        File.WriteAllText(Path.Combine(etc, "mame.ini"), "rompath $HOME/mame/roms;/usr/share/games/mame/roms\n");

        var config = MameConfiguration.Load(games, $"$HOME/.nsw-missing-{Guid.NewGuid():N};.;ini;{etc}");

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal(Path.Combine(etc, "mame.ini"), config.IniFile);
        Assert.Equal(Path.GetFullPath(Path.Combine(home, "mame", "roms")), config.RomPaths[0]);
    }

    [Fact]
    public void Load_PrefersTheFirstIniPathEntry()
    {
        using var temp = new TempFolder();
        var games = temp.CreateDirectory("games");
        var user = temp.CreateDirectory("home", ".mame");
        var etc = temp.CreateDirectory("etc", "mame");
        File.WriteAllText(Path.Combine(user, "mame.ini"), "rompath user\n");
        File.WriteAllText(Path.Combine(etc, "mame.ini"), "rompath system\n");

        var config = MameConfiguration.Load(games, $"{user};.;ini;{etc}");

        Assert.Equal(Path.Combine(user, "mame.ini"), config.IniFile);
    }

    [RequiresMameFact]
    public void RealMameIni_IsRead()
    {
        var config = MameConfiguration.Load(TestEnvironment.MameDir!);
        Assert.NotNull(config.IniFile);
        Assert.NotEmpty(config.RomPaths);
    }
}
