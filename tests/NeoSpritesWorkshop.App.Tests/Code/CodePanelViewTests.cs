using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Code;
using NeoSpritesWorkshop.App.Views.Code;

namespace NeoSpritesWorkshop.App.Tests.Code;

/// <summary>The generated code panel in the real main window (headless).</summary>
public sealed class CodePanelViewTests
{
    private static async Task<CodePanelView> ShowAsync(ShellTestHost host, NeoProject project, CodePanelViewModel panel)
    {
        var window = host.ShowWindow();
        var path = Path.Combine(host.ConfigDirectory, "demo.ngp");
        new ProjectSerializer().Save(project, path, ProjectFileFormat.V2);
        await host.Services.GetRequiredService<IProjectSession>().OpenAsync(path);
        await panel.WaitForIdleAsync();
        ShellTestHost.Pump();
        var view = window.FindDescendant<CodePanelView>();
        Assert.NotNull(view);
        return view;
    }

    [AvaloniaFact]
    public async Task TheEditorShowsTheGeneratedCodeReadOnlyAndFollowsChanges()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var view = await ShowAsync(host, CodeTestKit.CreateProject(3), panel);

        Assert.True(view.CodeEditor.IsReadOnly);
        Assert.Equal(panel.Text, view.CodeEditor.Document.Text);
        Assert.NotEmpty(panel.Text);

        panel.Prefix = "changed";
        await panel.WaitForIdleAsync();
        ShellTestHost.Pump();
        Assert.Equal(panel.Text, view.CodeEditor.Document.Text);
        Assert.Contains("changedFixPalettes_start:", view.CodeEditor.Document.Text);
    }

    [AvaloniaFact]
    public async Task ControlsAreBoundToTheOptions()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var view = await ShowAsync(host, CodeTestKit.CreateProject(1), panel);

        view.FindControl<TextBox>("PrefixBox")!.Text = "typed";
        view.FindControl<CheckBox>("Scb2Box")!.IsChecked = false;
        view.FindControl<CheckBox>("ExportOnSaveBox")!.IsChecked = true;
        ShellTestHost.Pump();

        Assert.Equal("typed", panel.Prefix);
        Assert.False(panel.Scb2);
        Assert.True(panel.ExportOnSave);
        Assert.Equal(7, view.FindDescendant<WrapPanel>()!.Children.OfType<CheckBox>().Count());
        Assert.Same(panel.Scenes[0], view.FindControl<ComboBox>("SceneBox")!.SelectedItem);
        Assert.Equal(panel.Blocks.Count, view.FindControl<ComboBox>("BlockBox")!.ItemCount);
    }

    [AvaloniaFact]
    public async Task BlocksAreFoldedAndNavigable()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var view = await ShowAsync(host, CodeTestKit.CreateProject(40), panel);
        var editor = view.CodeEditor;

        var foldings = FindFoldingManager(view);
        Assert.NotNull(foldings);
        Assert.Equal(panel.Blocks.Count, foldings.AllFoldings.Count());
        Assert.All(foldings.AllFoldings, f => Assert.False(f.IsFolded));

        // Fold one block, then navigate to it: it unfolds and the caret reaches its first line.
        var block = panel.Blocks.First(b => b.Label.EndsWith("scb1_obj20", StringComparison.Ordinal));
        var fold = foldings.AllFoldings.First(f => f.Title == block.Label || f.StartOffset == editor.Document.GetLineByNumber(block.FirstLine).Offset);
        fold.IsFolded = true;
        panel.SelectedBlock = block;
        ShellTestHost.Pump();

        Assert.False(fold.IsFolded);
        Assert.Equal(block.FirstLine, editor.TextArea.Caret.Line);
    }

    [AvaloniaFact]
    public async Task AFileOverFiveThousandLinesLoadsQuickly()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var project = CodeTestKit.CreateProject(objects: 300, tiles: 32);
        var view = await ShowAsync(host, project, panel);

        Assert.True(panel.LineCount > 5000, $"only {panel.LineCount} lines");
        Assert.Equal(panel.LineCount, view.CodeEditor.Document.LineCount);

        // A change regenerates and refreshes the editor, folds included, within a frame budget a user does not feel.
        panel.Prefix = "big";
        var clock = Stopwatch.StartNew();
        await panel.RegenerateAsync();
        ShellTestHost.Pump();
        clock.Stop();

        Assert.Contains("bigFixPalettes", view.CodeEditor.Document.Text);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"took {clock.Elapsed}");
        Assert.Equal(panel.Blocks.Count, FindFoldingManager(view)!.AllFoldings.Count());
    }

    [AvaloniaFact]
    public async Task TheCodeIsHighlightedWithTheVasmDefinition()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var view = await ShowAsync(host, CodeTestKit.CreateProject(1), panel);

        Assert.NotNull(view.CodeEditor.SyntaxHighlighting);
        Assert.Equal("Asm68k", view.CodeEditor.SyntaxHighlighting!.Name);
        Assert.NotSame(Asm68kHighlighting.Get(dark: true), Asm68kHighlighting.Get(dark: false));
        Assert.Same(Asm68kHighlighting.Get(dark: true), Asm68kHighlighting.Get(Asm68kHighlighting.IsDark(null)));
        Assert.False(Asm68kHighlighting.IsDark(ThemeVariant.Light));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSyntaxDefinitionColorsDirectivesLabelsNumbersAndComments(bool dark)
    {
        var definition = Asm68kHighlighting.Get(dark);
        var document = new TextDocument(
            "\tglobal demoFixPalettes_start, demoFixPalettes_end \n" +
            "; Palette data, 2x16 colors\n" +
            "demoFixPalettes_start:\n" +
            "\tdc.w $0000, $7FFF, 12\n" +
            "* old style comment\n" +
            "\teven\n");
        var highlighter = new DocumentHighlighter(document, definition);

        string Colors(int line) => string.Join(
            ",",
            highlighter.HighlightLine(line).Sections.Select(s => $"{document.GetText(s.Offset, s.Length)}={s.Color.Name}"));

        Assert.Contains("global=Directive", Colors(1));
        Assert.Equal("; Palette data, 2x16 colors=Comment", Colors(2));
        Assert.Contains("demoFixPalettes_start:=Label", Colors(3));
        var data = Colors(4);
        Assert.Contains("dc.w=Directive", data);
        Assert.Contains("$0000=Number", data);
        Assert.Contains("$7FFF=Number", data);
        Assert.Contains("12=Number", data);
        Assert.Equal("* old style comment=Comment", Colors(5));
        Assert.Contains("even=Directive", Colors(6));
    }

    private static AvaloniaEdit.Folding.FoldingManager? FindFoldingManager(CodePanelView view) => view.Folding;
}
