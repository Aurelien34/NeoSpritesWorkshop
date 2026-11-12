using NeoGeo.Core.Export;
using NeoGeo.TestSupport;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using NeoSpritesWorkshop.App.ViewModels.Code;

namespace NeoSpritesWorkshop.App.Tests.Code;

public sealed class CodeGenerationTests
{
    [Fact]
    public void TheTextIsTheOneOfTheExportWithTheCliSettings()
    {
        var project = CodeTestKit.CreateProject(objects: 5, tiles: 3, distinctPalettes: 3);
        var scene = project.Scenes[0];
        var settings = new ExportSettings { Prefix = "gfx", SpritePaletteBase = project.Export.SpritePaletteBase };

        var result = CodeGenerator.Generate(project, scene.Id, settings);

        Assert.True(result.Succeeded);
        Assert.Equal(AsmExporter.Export(project, scene.Id, settings), result.Text);
    }

    [Fact]
    public void WithoutPrefixTheProjectFileNameIsUsedLikeTheExport()
    {
        var project = CodeTestKit.CreateProject(1);
        project.FilePath = Path.Combine(Path.GetTempPath(), "my_game.ngp");

        var result = CodeGenerator.Generate(project);

        Assert.Contains("my_gameFixPalettes_start:", result.Text);
        Assert.Equal(AsmExporter.Export(project, project.Scenes[0].Id), result.Text);
    }

    [RequiresLegacyDataFact]
    [Trait("Category", "RequiresLegacyData")]
    public void LegacyExamplesGiveTheSameTextAsTheCodegenCommand()
    {
        var serializer = DefaultProjectSerializer.Create();
        foreach (var path in Directory.GetFiles(TestEnvironment.LegacyDataDir!, "*.ngp"))
        {
            var project = serializer.Load(path).Project;
            var scene = project.Scenes[0];

            // What `neosprites codegen <project> <name>.s` does: prefix = output name, every block.
            var settings = new ExportSettings { Prefix = Path.GetFileNameWithoutExtension(path), SpritePaletteBase = project.Export.SpritePaletteBase };
            var result = CodeGenerator.Generate(project, scene.Id, settings);

            Assert.True(result.Succeeded, path);
            Assert.Equal(AsmExporter.Export(project, scene.Id, settings), result.Text);
            Assert.NotEmpty(result.Blocks);
        }
    }

    [Fact]
    public void BlocksAreLocatedByLine()
    {
        var project = CodeTestKit.CreateProject(2);
        var result = CodeGenerator.Generate(project, null, new ExportSettings { Prefix = "p" });
        var lines = result.Text!.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);

        Assert.Contains(result.Blocks, b => b.Label == "pFixPalettes");
        Assert.Contains(result.Blocks, b => b.Label == "pSprite_scb1_obj0");
        Assert.Contains(result.Blocks, b => b.Label == "pSprites_scb4_footer");
        foreach (var block in result.Blocks)
        {
            Assert.StartsWith("; ", lines[block.FirstLine - 1]);
            Assert.Equal(block.Label + "_start:", lines[block.FirstLine]);
            Assert.Equal(block.Label + "_end:", lines[block.LastLine - 1]);
            Assert.StartsWith("; " + block.Description, lines[block.FirstLine - 1]);
        }
    }

    [Fact]
    public void DisabledBlocksAreLeftOut()
    {
        var project = CodeTestKit.CreateProject(2);
        var settings = new ExportSettings { Prefix = "p", FixMap = false, Scb2 = false, Scb3 = false, Scb4 = false };

        var result = CodeGenerator.Generate(project, null, settings);

        Assert.DoesNotContain(result.Blocks, b => b.Label.Contains("FixMap") || b.Label.Contains("scb2"));
        Assert.Contains(result.Blocks, b => b.Label.Contains("scb1"));
    }

    [Fact]
    public void BudgetsAndDiagnosticsAreReported()
    {
        var project = CodeTestKit.CreateProject(objects: 7, tiles: 1, distinctPalettes: 7);
        project.Export.SpritePaletteBase = 250;

        var result = CodeGenerator.Generate(project);

        Assert.True(result.Succeeded);
        Assert.Equal(new CodeBudgets(7, 380, 7, 6), result.Budgets);
        Assert.True(result.Budgets!.IsOverBudget);
        Assert.Contains(result.Diagnostics, d => d.Code == "NSP011");
    }

    [Fact]
    public void AnErrorWithoutTextIsReportedNotThrown()
    {
        var project = CodeTestKit.CreateProject(1);
        project.Scenes[0].Objects[0].Columns[0].Tiles[0] = new NeoGeo.Core.Project.SpriteTileRef(1, 999);

        var result = CodeGenerator.Generate(project);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void AProjectWithoutSceneGivesNothing()
    {
        var project = NeoProject.CreateNew("g");
        project.Scenes.Clear();

        Assert.Same(CodeGenerationResult.Empty, CodeGenerator.Generate(project));
    }

    [Fact]
    public void TheSnapshotIsIndependentOfLaterEdits()
    {
        var project = CodeTestKit.CreateProject(2);
        var snapshot = CodeSnapshot.Capture(project, null, new ExportSettings { Prefix = "p" })!;
        var before = CodeGenerator.Generate(snapshot).Text;

        project.Scenes[0].Objects.Clear();

        Assert.Equal(before, CodeGenerator.Generate(snapshot).Text);
    }

    [Fact]
    public void OptionsRoundTripInTheProjectAndKeepTheOtherEditorState()
    {
        var project = CodeTestKit.CreateProject(1);
        project.EditorState = System.Text.Json.JsonDocument.Parse("""{"zoom":3}""").RootElement.Clone();
        var scene = project.Scenes[0].Id;
        var options = new CodeExportOptions(new ExportSettings { Prefix = "x", Scb4 = false, OutputPath = "gen/x.s" }, scene, true);

        options.Apply(project);
        var read = CodeExportOptions.Read(project);

        Assert.Equal(scene, read.SceneId);
        Assert.True(read.ExportOnSave);
        Assert.Equal("x", read.Settings.Prefix);
        Assert.False(read.Settings.Scb4);
        Assert.Equal("gen/x.s", read.Settings.OutputPath);
        Assert.Equal(3, project.EditorState!.Value.GetProperty("zoom").GetInt32());

        // Back to the defaults: the section disappears, the rest stays; a project without other state has none.
        new CodeExportOptions(new ExportSettings(), null, false).Apply(project);
        Assert.False(project.EditorState!.Value.TryGetProperty("codeView", out _));
        Assert.Equal(3, project.EditorState.Value.GetProperty("zoom").GetInt32());
        var fresh = CodeTestKit.CreateProject(1);
        new CodeExportOptions(new ExportSettings(), null, false).Apply(fresh);
        Assert.Null(fresh.EditorState);
    }

    [Fact]
    public void TheOptionsCommandUndoesAndMergesTextEdits()
    {
        var project = CodeTestKit.CreateProject(1);
        var stack = new NeoGeo.Core.Project.Commands.UndoStack(project);

        void Type(string prefix) =>
            stack.Execute(new SetCodeExportOptionsCommand(project, new CodeExportOptions(new ExportSettings { Prefix = prefix }, null, false)));

        Type("a");
        Type("ab");
        Type("abc");
        Assert.Equal(1, stack.UndoCount);
        Assert.Equal("abc", project.Export.Prefix);

        stack.Execute(new SetCodeExportOptionsCommand(project, new CodeExportOptions(new ExportSettings { Prefix = "abc", Scb1 = false }, null, true)));
        Assert.Equal(2, stack.UndoCount);

        stack.Undo();
        Assert.True(project.Export.Scb1);
        Assert.False(CodeExportOptions.Read(project).ExportOnSave);
        stack.Undo();
        Assert.Null(project.Export.Prefix);
        Assert.Null(project.EditorState);
    }
}
