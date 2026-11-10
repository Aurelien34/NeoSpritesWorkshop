using System.Globalization;
using System.Resources;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Microsoft.Extensions.Logging;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Logging;
using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App.Tests.Shell;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void SettingsRoundTripThroughJsonFile()
    {
        var service = new JsonSettingsService(_dir);
        var s = service.Current;
        s.FirstRunCompleted = true;
        s.MameDirectory = @"D:\Emu\Mame";
        s.MameExecutable = "mame64.exe";
        s.RomCacheDirectory = @"D:\cache";
        s.Theme = AppTheme.Light;
        s.Language = "fr";
        s.Layout.LeftPanelWidth = 333;
        s.Layout.BottomPanelVisible = false;
        s.Layout.SelectedBottomPanel = "shell.journal";
        service.Save();

        Assert.True(File.Exists(Path.Combine(_dir, JsonSettingsService.FileName)));
        var reloaded = new JsonSettingsService(_dir).Current;
        Assert.True(reloaded.FirstRunCompleted);
        Assert.Equal(@"D:\Emu\Mame", reloaded.MameDirectory);
        Assert.Equal("mame64.exe", reloaded.MameExecutable);
        Assert.Equal(@"D:\cache", reloaded.RomCacheDirectory);
        Assert.Equal(AppTheme.Light, reloaded.Theme);
        Assert.Equal("fr", reloaded.Language);
        Assert.Equal(333, reloaded.Layout.LeftPanelWidth);
        Assert.False(reloaded.Layout.BottomPanelVisible);
        Assert.Equal("shell.journal", reloaded.Layout.SelectedBottomPanel);
    }

    [Fact]
    public void JsonIsReadableWithStringEnums()
    {
        var service = new JsonSettingsService(_dir);
        service.Current.Theme = AppTheme.Light;
        service.Save();
        var json = File.ReadAllText(service.FilePath);
        Assert.Contains("\"theme\": \"Light\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void RecentProjectsAreDeduplicatedAndCapped()
    {
        var service = new JsonSettingsService(_dir);
        for (var i = 0; i < 15; i++)
        {
            service.AddRecentProject(Path.Combine(_dir, $"p{i}.ngp"));
        }

        service.AddRecentProject(Path.Combine(_dir, "p5.ngp"));
        var recent = new JsonSettingsService(_dir).Current.RecentProjects;
        Assert.Equal(AppSettings.MaxRecentProjects, recent.Count);
        Assert.Equal(Path.Combine(_dir, "p5.ngp"), recent[0]);
        Assert.Single(recent, p => p.EndsWith("p5.ngp", StringComparison.Ordinal));

        service.RemoveRecentProject(Path.Combine(_dir, "p5.ngp"));
        Assert.DoesNotContain(service.Current.RecentProjects, p => p.EndsWith("p5.ngp", StringComparison.Ordinal));
    }

    [Fact]
    public void CorruptFileFallsBackToDefaultsAndIsBackedUp()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, JsonSettingsService.FileName);
        File.WriteAllText(path, "{ not json");
        var service = new JsonSettingsService(_dir);
        Assert.False(service.Current.FirstRunCompleted);
        Assert.Equal(AppTheme.Dark, service.Current.Theme);
        Assert.True(File.Exists(path + ".corrupt"));
    }

    [Fact]
    public void DefaultsMatchTheSpecification()
    {
        var s = new JsonSettingsService(_dir).Current;
        Assert.Equal(AppTheme.Dark, s.Theme);
        Assert.Equal("en", s.Language);
        Assert.Equal(OperatingSystem.IsWindows() ? "Mame.exe" : "mame", s.MameExecutable);
        if (Environment.GetEnvironmentVariable("NSW_MAME_DIR") is null && OperatingSystem.IsWindows() && Directory.Exists(@"C:\MameNew"))
        {
            Assert.Equal(@"C:\MameNew", s.MameDirectory);
        }
    }

    [Fact]
    public void ConfigDirectoryFollowsOsConvention()
    {
        var root = AppPaths.GetOsConfigRoot();
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), root);
        }
        else if (OperatingSystem.IsMacOS())
        {
            Assert.EndsWith(Path.Combine("Library", "Application Support"), root, StringComparison.Ordinal);
        }

        Assert.EndsWith(AppPaths.AppFolderName, AppPaths.ConfigDirectory, StringComparison.Ordinal);
    }
}

public sealed class StartupOptionsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));

    public StartupOptionsTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void NoArguments()
    {
        var o = StartupOptions.Parse([]);
        Assert.Null(o.MameDirectory);
        Assert.Null(o.ProjectPath);
    }

    [Fact]
    public void LegacyTwoArgumentsAreMameDirThenProject()
    {
        // NeoBubbleMan `make edit`: ScreenGeneo.exe "C:\MameNew" $(WIP_NGP_FILE)
        var o = StartupOptions.Parse([_dir, "wip.ngp"]);
        Assert.Equal(Path.GetFullPath(_dir), o.MameDirectory);
        Assert.Equal(Path.GetFullPath("wip.ngp"), o.ProjectPath);
    }

    [Fact]
    public void LegacySingleArgumentIsMameDir()
    {
        // NeoBubbleMan `make sneo`: ScreenGeneo.exe "C:\MameNew"
        var o = StartupOptions.Parse([_dir]);
        Assert.Equal(Path.GetFullPath(_dir), o.MameDirectory);
        Assert.Null(o.ProjectPath);
    }

    [Fact]
    public void SingleProjectArgument()
    {
        var file = Path.Combine(_dir, "scene.dat");
        File.WriteAllText(file, "x");
        Assert.Equal(file, StartupOptions.Parse([file]).ProjectPath);
        Assert.Equal(Path.GetFullPath("missing.ngp"), StartupOptions.Parse(["missing.ngp"]).ProjectPath);
    }

    [Fact]
    public void UnknownOptionsAreIgnored()
    {
        var o = StartupOptions.Parse(["-psn_0_12345", _dir]);
        Assert.Equal(Path.GetFullPath(_dir), o.MameDirectory);
        Assert.Contains("-psn_0_12345", o.IgnoredArguments);
    }
}

public sealed class LocalizationAndThemeTests
{
    [Fact]
    public void EveryEnglishStringHasAFrenchTranslation()
    {
        var neutral = Loc.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!;
        var french = Loc.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo("fr"), createIfNotExists: true, tryParents: false);
        Assert.NotNull(french);
        var keys = neutral.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).ToList();
        Assert.True(keys.Count > 50);
        var missing = keys.Where(k => french.GetString(k) is null).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void StringsResolveInBothLanguages()
    {
        Assert.Equal("_File", Loc.Get("Menu_File", CultureInfo.GetCultureInfo("en")));
        Assert.Equal("_Fichier", Loc.Get("Menu_File", CultureInfo.GetCultureInfo("fr")));
        Assert.Equal("_Fichier", Loc.Get("Menu_File", CultureInfo.GetCultureInfo("fr-CA")));
        Assert.Equal("[No_Such_Key]", Loc.Get("No_Such_Key"));
    }

    [Theory]
    [InlineData(null, "en")]
    [InlineData("fr", "fr")]
    [InlineData("FR-be", "fr")]
    [InlineData("de", "en")]
    public void LanguageNormalization(string? input, string expected) => Assert.Equal(expected, Loc.Normalize(input));

    [Fact]
    public void FormatPlaceholdersMatchBetweenLanguages()
    {
        var neutral = Loc.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var french = Loc.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo("fr"), true, false)!;
        foreach (System.Collections.DictionaryEntry e in neutral)
        {
            var en = (string)e.Value!;
            var fr = french.GetString((string)e.Key)!;
            for (var i = 0; i < 3; i++)
            {
                var token = "{" + i + "}";
                Assert.True(en.Contains(token, StringComparison.Ordinal) == fr.Contains(token, StringComparison.Ordinal), $"{e.Key}: {token}");
            }
        }
    }

    [AvaloniaFact]
    public void ThemeServiceSwitchesVariant()
    {
        var theme = new ThemeService();
        theme.Apply(AppTheme.Light);
        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
        theme.Apply(AppTheme.Dark);
        Assert.Equal(ThemeVariant.Dark, Application.Current.RequestedThemeVariant);
    }

    [Fact]
    public void ShortcutsUseThePlatformCommandModifier()
    {
        var expected = OperatingSystem.IsMacOS() ? Avalonia.Input.KeyModifiers.Meta : Avalonia.Input.KeyModifiers.Control;
        Assert.Equal(expected, Shortcuts.Save.KeyModifiers);
        Assert.Equal(Avalonia.Input.Key.F5, Shortcuts.LaunchMame.Key);
        Assert.Equal(Avalonia.Input.Key.F9, Shortcuts.Capture.Key);
        Assert.NotNull(Shortcuts.Find(nameof(Shortcuts.Undo)));
    }
}

public sealed class LoggingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void RollingFileLoggerWritesAndRolls()
    {
        using (var provider = new RollingFileLoggerProvider(_dir) { MaxFileBytes = 200, RetainedFiles = 3 })
        {
            var logger = provider.CreateLogger("Test.Category");
            for (var i = 0; i < 20; i++)
            {
                logger.LogInformation("Message number {Index} with some padding text", i);
            }

            logger.LogDebug("filtered out");
        }

        var files = Directory.GetFiles(_dir, RollingFileLoggerProvider.FilePrefix + "*.log");
        Assert.InRange(files.Length, 2, 3);
        var all = string.Concat(files.Select(File.ReadAllText));
        Assert.Contains("INF Test.Category: Message number 19", all, StringComparison.Ordinal);
        Assert.DoesNotContain("filtered out", all, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void JournalProviderFeedsTheSink()
    {
        var sink = new JournalSink();
        using var provider = new JournalLoggerProvider(sink);
        provider.CreateLogger("A.B.MyService").LogWarning("Something {What}", "odd");
        var entry = Assert.Single(sink.Entries);
        Assert.Equal("MyService", entry.Category);
        Assert.Equal("Something odd", entry.Message);
        Assert.True(entry.IsWarning);
    }
}
