using NeoGeo.Cli;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.TestSupport;

namespace NeoGeo.Cli.Tests;

public sealed class CliTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("nsw-cli-").FullName;

    private static string Example => Path.Combine(DataDir(), "v2", "example.ngp");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string DataDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "data");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("tests/data not found");
    }

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var o = new StringWriter();
        var e = new StringWriter();
        int code = CliApp.Run(args, o, e);
        return (code, o.ToString(), e.ToString());
    }

    private static string Expected(NeoProject project, string prefix) =>
        AsmExporter.Export(
            project,
            project.Scenes[0].Id,
            new ExportSettings { Prefix = prefix, SpritePaletteBase = project.Export.SpritePaletteBase });

    [Fact]
    public void NoArguments_PrintsUsageWithExitCode1()
    {
        var r = Run();
        Assert.Equal(ExitCodes.Arguments, r.Code);
        Assert.Contains("codegen", r.Out, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("codegen")]
    [InlineData("convert")]
    [InlineData("render")]
    [InlineData("info")]
    public void CommandHelp_ExitsWithZeroAndDescribesOptions(string command)
    {
        var r = Run(command, "--help");
        Assert.Equal(0, r.Code);
        Assert.Contains("Usage: neosprites " + command, r.Out, StringComparison.Ordinal);
        Assert.Contains("--rom-cache-dir", r.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownCommandOrOption_Exits1()
    {
        Assert.Equal(ExitCodes.Arguments, Run("frobnicate").Code);
        Assert.Equal(ExitCodes.Arguments, Run("codegen", Example, "x.s", "--nope").Code);
        Assert.Equal(ExitCodes.Arguments, Run("codegen", Example).Code);
        Assert.Equal(ExitCodes.Arguments, Run("render", Example, "x.png", "--scale", "0").Code);
    }

    [Fact]
    public void Codegen_MissingProject_Exits2()
    {
        var r = Run("codegen", Path.Combine(_dir, "missing.ngp"), Path.Combine(_dir, "out.s"));
        Assert.Equal(ExitCodes.FileNotFound, r.Code);
        Assert.Contains("not found", r.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Codegen_NoOption_UsesOutputNameAsPrefixAndAllBlocks()
    {
        var output = Path.Combine(_dir, "sub", "mylevel.s");
        var r = Run("codegen", Example, output);
        Assert.Equal(0, r.Code);
        var text = File.ReadAllText(output);
        Assert.Contains("mylevelFixPalettes", text, StringComparison.Ordinal);
        Assert.Contains("mylevelSprites_scb1_header", text, StringComparison.Ordinal);
        Assert.Equal(Expected(new ProjectSerializer().Load(Example).Project, "mylevel"), text);
    }

    [Fact]
    public void Codegen_PrefixAndBlocks_AreHonored()
    {
        var output = Path.Combine(_dir, "o.s");
        var r = Run("codegen", Example, output, "--prefix", "abc", "--blocks", "fixmap,scb2");
        Assert.Equal(0, r.Code);
        var text = File.ReadAllText(output);
        Assert.Contains("abcFixMap", text, StringComparison.Ordinal);
        Assert.Contains("abcSprites_scb2_header", text, StringComparison.Ordinal);
        Assert.DoesNotContain("FixPalettes", text, StringComparison.Ordinal);
        Assert.DoesNotContain("scb1", text, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Arguments, Run("codegen", Example, output, "--blocks", "bogus").Code);
    }

    [Fact]
    public void Codegen_FreezeAnim_ExportsTheFrozenScene()
    {
        var output = Path.Combine(_dir, "frozen.s");
        var r = Run("codegen", Example, output, "--freeze-anim", "3");
        Assert.Equal(0, r.Code);
        var project = new ProjectSerializer().Load(Example).Project;
        var expected = AsmExporter.Export(
            project,
            AutoAnimationFreezer.Freeze(project.Scenes[0], 3),
            new ExportSettings { Prefix = "frozen", SpritePaletteBase = project.Export.SpritePaletteBase });
        Assert.Equal(expected, File.ReadAllText(output));
        Assert.Equal(ExitCodes.Arguments, Run("codegen", Example, output, "--freeze-anim", "8").Code);
        Assert.Equal(ExitCodes.Arguments, Run("codegen", Example, output, "--freeze-anim", "x").Code);
    }

    [Fact]
    public void Codegen_UnknownScene_Exits3()
    {
        var r = Run("codegen", Example, Path.Combine(_dir, "o.s"), "--scene", "nope");
        Assert.Equal(ExitCodes.Validation, r.Code);
        Assert.Contains("Available", r.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Codegen_NotAProject_Exits3()
    {
        var bad = Path.Combine(_dir, "bad.ngp");
        File.WriteAllText(bad, "this is not a project");
        Assert.Equal(ExitCodes.Validation, Run("codegen", bad, Path.Combine(_dir, "o.s")).Code);
    }

    [Fact]
    public void Convert_V2ToV1AndBack_KeepsTheScene()
    {
        var v1 = Path.Combine(_dir, "p.v1.ngp");
        Assert.Equal(0, Run("convert", Example, v1, "--to", "v1").Code);
        Assert.Equal(ProjectFileFormat.V1, DefaultProjectSerializer.Create().Load(v1).Project.FileFormat);

        var v2 = Path.Combine(_dir, "p.v2.ngp");
        Assert.Equal(0, Run("convert", v1, v2).Code);
        var back = DefaultProjectSerializer.Create().Load(v2).Project;
        Assert.Equal(ProjectFileFormat.V2, back.FileFormat);
        Assert.Single(back.Scenes);
    }

    [Fact]
    public void Convert_DefaultOutput_DoesNotOverwriteTheInput()
    {
        var copy = Path.Combine(_dir, "level.ngp");
        File.Copy(Example, copy);
        Assert.Equal(0, Run("convert", copy, "--to", "v1").Code);
        Assert.True(File.Exists(Path.Combine(_dir, "level.v1.ngp")));
        Assert.Equal(File.ReadAllBytes(Example), File.ReadAllBytes(copy));
        Assert.Equal(ExitCodes.Arguments, Run("convert", copy, "--scene", "x").Code);
    }

    [Fact]
    public void Info_SummarizesTheProject()
    {
        var r = Run("info", Example);
        Assert.Equal(0, r.Code);
        Assert.Contains("pulstar", r.Out, StringComparison.Ordinal);
        Assert.Contains("hardware sprites", r.Out, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.FileNotFound, Run("info", Path.Combine(_dir, "none.ngp")).Code);
    }

    [Fact]
    public void Render_WithoutRomCache_Exits4()
    {
        var r = Run("render", Example, Path.Combine(_dir, "o.png"), "--rom-cache-dir", Path.Combine(_dir, "nocache"));
        Assert.Equal(ExitCodes.MissingRom, r.Code);
        Assert.False(File.Exists(Path.Combine(_dir, "o.png")));
    }

    [Fact]
    public void Render_InvalidCapture_Exits3()
    {
        var cap = Path.Combine(_dir, "a.nscap");
        File.WriteAllText(cap, "x");
        Assert.Equal(ExitCodes.Validation, Run("render", cap, Path.Combine(_dir, "o.png")).Code);
        Assert.Equal(ExitCodes.FileNotFound, Run("render", Path.Combine(_dir, "no.nscap"), "o.png").Code);
    }

    [Fact]
    public void Render_ValidCapture_LooksUpTheRomsOfItsGame()
    {
        var cap = Path.Combine(_dir, "b.nscap");
        NeoGeo.Core.Capture.CaptureFile.Write(
            new NeoGeo.Core.Capture.FrameCapture(new NeoGeo.Core.Capture.CaptureMeta("pbobblen"), new NeoGeo.Core.Video.VideoState()), cap);

        var r = Run("render", cap, Path.Combine(_dir, "o.png"), "--rom-cache-dir", Path.Combine(_dir, "nocache"));

        Assert.Equal(ExitCodes.MissingRom, r.Code);
        Assert.Contains("pbobblen", r.Err);
    }

    [RequiresLegacyDataFact]
    [Trait("Category", "RequiresLegacyData")]
    public void Codegen_LegacyExamples_MatchTheLibraryOutput()
    {
        foreach (var file in Directory.GetFiles(TestEnvironment.LegacyDataDir!, "*.ngp"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var output = Path.Combine(_dir, name + ".s");
            Assert.Equal(0, Run("codegen", file, output).Code);
            Assert.Equal(Expected(DefaultProjectSerializer.Create().Load(file).Project, name), File.ReadAllText(output));
        }
    }
}
