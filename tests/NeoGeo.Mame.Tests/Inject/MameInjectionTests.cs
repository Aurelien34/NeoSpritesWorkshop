using System.Text;
using System.Text.Json.Nodes;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.Core.Video;
using NeoGeo.Mame.Inject;
using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests.Inject;

public sealed class MameInjectionTests
{
    private const int SpriteListBase = 0x8600;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InjectAsync_WritesInjectBinAndSendsARelativeFile()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange é"), watch: false);
        var data = new InjectionData { Vram = [new WordRange(0x7000, [0x1234])] };
        var plugin = Task.Run(async () =>
        {
            var command = await TakeCommandAsync(channel);
            Assert.Equal("inject", command["command"]!.GetValue<string>());
            Assert.Equal("inject.bin", command["args"]!["file"]!.GetValue<string>());
            Assert.False(command["args"]!["freeze"]!.GetValue<bool>());
            var file = InjectFile.Read(File.ReadAllBytes(Path.Combine(channel.ExchangeDirectory, "inject.bin")));
            Assert.Equal(data.Vram, file.Vram);
            WriteStatus(channel, new()
            {
                ["alive"] = true, ["lastCommandId"] = command["id"]!.GetValue<string>(), ["lastResult"] = "ok",
                ["inject"] = new JsonObject { ["state"] = "once", ["file"] = "inject.bin", ["blockedWrites"] = 12 },
            });
        }, Ct);

        await channel.InjectAsync(data, freeze: false, ct: Ct);
        await plugin;

        Assert.Equal(new InjectionState("once", "inject.bin", 12), channel.ReadInjectionState());
        Assert.True(channel.ReadInjectionState().IsActive);
    }

    [Fact]
    public async Task ReleaseInjectionAsync_SendsRestore_AndErrorsAreExceptions()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"), watch: false);
        var plugin = Task.Run(async () =>
        {
            var command = await TakeCommandAsync(channel);
            Assert.Equal("release", command["command"]!.GetValue<string>());
            Assert.False(command["args"]!["restore"]!.GetValue<bool>());
            WriteStatus(channel, new() { ["alive"] = true, ["lastCommandId"] = command["id"]!.GetValue<string>(), ["lastResult"] = "error", ["lastError"] = "boom" });
        }, Ct);

        var e = await Assert.ThrowsAsync<PluginChannelException>(() => channel.ReleaseInjectionAsync(restore: false, ct: Ct));
        await plugin;

        Assert.Contains("boom", e.Message, StringComparison.Ordinal);
        Assert.Equal(InjectionState.None, channel.ReadInjectionState());
    }

    [Fact]
    public void ParseInjectionState_ToleratesMissingOrInvalidContent()
    {
        Assert.Equal(InjectionState.None, MameInjection.ParseInjectionState("""{"alive":true}"""u8));
        Assert.Equal(InjectionState.None, MameInjection.ParseInjectionState("{"u8));
        Assert.Equal(new InjectionState("frozen", "inject.bin"), MameInjection.ParseInjectionState(
            Encoding.Latin1.GetBytes("""{"lastCapture":"C:\\é\\x.nscap","inject":{"state":"frozen","file":"inject.bin"}}""")));
        Assert.False(InjectionState.None.IsActive);
    }

    /// <summary>
    /// Real MAME (headless): a scene built by VramBuilder is injected into pbobblen; the captures taken while it is
    /// frozen hold exactly the injected VRAM and both palette banks, although the game keeps running.
    /// </summary>
    [Trait("Category", "RequiresRoms")]
    [RequiresRomsFact]
    public async Task RealMame_InjectFreezeCaptureAndRelease()
    {
        var mame = RealMame.Installation ?? Skip<MameInstallation>("No MAME executable in NSW_MAME_DIR.");
        var plugins = RealMame.RepositoryPlugins ?? Skip<string>("mame/plugins/nsworkshop not found.");
        if (!File.Exists(Path.Combine(TestEnvironment.RomsDir!, "pbobblen.zip")))
        {
            Assert.Skip("pbobblen.zip not found in NSW_ROMS_DIR.");
        }

        if (!TestEnvironment.HasLegacyData)
        {
            Assert.Skip(TestEnvironment.LegacyDataSkipReason!);
        }

        var project = DefaultProjectSerializer.Create().Load(Path.Combine(TestEnvironment.LegacyDataDir!, "back_puzzle.ngp")).Project;
        var scene = project.Scenes[0];
        var expected = VramBuilder.Build(project, scene.Id);
        var data = InjectionBuilder.FromScene(project, scene.Id);

        using var temp = new TempFolder();
        using var launcher = new MameLauncher(mame, MameConfiguration.Default(mame.Directory));
        using var session = launcher.Launch("pbobblen", new MameLaunchOptions
        {
            ExchangeDirectory = temp.Combine("exchange"),
            PluginsDirectory = plugins,
            NoReadConfig = true,
            RomPaths = [TestEnvironment.RomsDir!],
            WorkingDirectory = temp.Path,
            Window = true,
            ExtraArguments = ["-video", "none", "-sound", "none", "-nothrottle", "-seconds_to_run", "120"],
        });
        try
        {
            var channel = session.Channel;
            // let the game draw its own screens first
            var before = CaptureFile.Read(await channel.CaptureAsync(snapshot: false, ct: Ct));
            await Task.Delay(1500, Ct);

            await channel.InjectAsync(data, ct: Ct);
            Assert.Equal("frozen", channel.ReadInjectionState().State);
            for (var i = 0; i < 3; i++)
            {
                await Task.Delay(500, Ct);   // hundreds of frames with -nothrottle
                AssertInjected(CaptureFile.Read(await channel.CaptureAsync(snapshot: false, ct: Ct)).VideoState);
            }

            Assert.True(channel.ReadInjectionState().BlockedWrites > 0, "the game wrote nothing while frozen?");

            // release with restore: the injected image is gone, the game draws again
            await channel.ReleaseInjectionAsync(ct: Ct);
            Assert.False(channel.ReadInjectionState().IsActive);
            await Task.Delay(1000, Ct);
            var after = CaptureFile.Read(await channel.CaptureAsync(snapshot: false, ct: Ct)).VideoState;
            Assert.NotEqual(expected.Vram, after.Vram);

            // one-shot injection: MAME paused on the image, released when resumed
            await channel.InjectAsync(data, freeze: false, ct: Ct);
            Assert.Equal("once", channel.ReadInjectionState().State);
            // the plugin pauses, steps one frame (machine running for a moment), then publishes the pause again
            await PluginChannelTests.WaitUntil(() => channel.RefreshStatus()?.Paused == true);
            AssertInjected(CaptureFile.Read(await channel.CaptureAsync(snapshot: false, ct: Ct)).VideoState);
            await channel.ResumeAsync(Ct);
            await PluginChannelTests.WaitUntil(() => !channel.ReadInjectionState().IsActive);

            // partial injection (VRMP chunk): the fix map only, the game's sprites stay
            await Task.Delay(500, Ct);
            await channel.InjectAsync(InjectionBuilder.FromVideoState(expected, InjectionContent.Fix), ct: Ct);
            await Task.Delay(300, Ct);
            var partial = CaptureFile.Read(await channel.CaptureAsync(snapshot: false, ct: Ct)).VideoState;
            Assert.Equal(expected.Vram.AsSpan(InjectionBuilder.FixStart, InjectionBuilder.FixWords).ToArray(),
                partial.Vram.AsSpan(InjectionBuilder.FixStart, InjectionBuilder.FixWords).ToArray());
            Assert.NotEqual(expected.Vram.AsSpan(0, 0x7000).ToArray(), partial.Vram.AsSpan(0, 0x7000).ToArray());
            await channel.ReleaseInjectionAsync(restore: false, ct: Ct);
            Assert.False(channel.ReadInjectionState().IsActive);

            Assert.NotEqual(expected.Vram, before.VideoState.Vram);
            Assert.True(await session.StopAsync(TimeSpan.FromSeconds(30), Ct));
        }
        finally
        {
            session.Kill();
            foreach (var line in session.Output)
            {
                TestContext.Current.TestOutputHelper?.WriteLine(line);
            }
        }

        void AssertInjected(VideoState captured)
        {
            // $8600-$87FF: sprite list buffers rewritten by the emulated LSPC itself on every frame
            Assert.Equal(expected.Vram.AsSpan(0, SpriteListBase).ToArray(), captured.Vram.AsSpan(0, SpriteListBase).ToArray());
            var bank = expected.PaletteRam.AsSpan(0, VideoState.PaletteBankWords).ToArray();
            Assert.Equal(bank, captured.PaletteRam.AsSpan(0, VideoState.PaletteBankWords).ToArray());
            Assert.Equal(bank, captured.PaletteRam.AsSpan(VideoState.PaletteBankWords).ToArray());
            Assert.Equal(expected.Registers.AutoAnimSpeed, captured.Registers.AutoAnimSpeed);
            Assert.Equal(expected.Registers.AutoAnimDisabled, captured.Registers.AutoAnimDisabled);
            Assert.Equal(expected.Registers.FixedLayerSource, captured.Registers.FixedLayerSource);
        }
    }

    private static async Task<JsonObject> TakeCommandAsync(PluginChannel channel)
    {
        await PluginChannelTests.WaitUntil(() => File.Exists(channel.CommandPath));
        var command = JsonNode.Parse(await File.ReadAllTextAsync(channel.CommandPath, Ct))!.AsObject();
        File.Delete(channel.CommandPath);
        return command;
    }

    private static void WriteStatus(PluginChannel channel, JsonObject status)
    {
        var tmp = channel.StatusPath + ".tmp";
        File.WriteAllText(tmp, status.ToJsonString());
        File.Delete(channel.StatusPath);
        File.Move(tmp, channel.StatusPath);
    }

    private static T Skip<T>(string reason)
    {
        Assert.Skip(reason);
        return default!;
    }
}
